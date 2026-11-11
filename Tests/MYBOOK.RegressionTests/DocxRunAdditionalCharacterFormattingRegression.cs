using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет DOCX w:dstrike, w:caps, w:smallCaps и signed w:spacing.
    /// Проверяет docDefaults, default/explicit paragraph styles с basedOn,
    /// символьные стили с basedOn, прямые w:rPr, отдельные OnOff resets,
    /// преобразование twips в CSS points, исходный текст без изменения
    /// регистра, двойное зачёркивание с подчёркиванием, HTML metadata,
    /// предотвращение объединения различающихся runs, таблицы, heading,
    /// header и footnote stories и явные ошибки malformed declarations.
    /// Все fixtures создаются во временной директории без доступа к Books.
    /// </summary>
    private static void TestDocxRunAdditionalCharacterFormatting(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:dstrike w:val="0"/>
                    <w:caps w:val="0"/>
                    <w:smallCaps/>
                    <w:spacing w:val="10"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:dstrike/>
                  <w:caps/>
                  <w:smallCaps w:val="0"/>
                  <w:spacing w:val="40"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:dstrike w:val="0"/>
                  <w:caps w:val="0"/>
                  <w:smallCaps/>
                  <w:spacing w:val="-15"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="NoRun">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr>
                  <w:dstrike/>
                  <w:caps/>
                  <w:smallCaps w:val="0"/>
                  <w:spacing w:val="120"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w:dstrike w:val="0"/>
                  <w:caps w:val="0"/>
                  <w:smallCaps/>
                  <w:spacing w:val="0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharSingleStrike">
                <w:rPr>
                  <w:strike/>
                  <w:dstrike w:val="0"/>
                </w:rPr>
              </w:style>
            </w:styles>
            """;

        const string documentXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                        xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <w:body>
                <w:p><w:r><w:t>DefaultParagraph</w:t></w:r></w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="NoRun"/></w:pPr>
                  <w:r><w:t>DocumentDefaultsOnly</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:spacing w:val="45"/></w:rPr>
                    <w:t>Expanded</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:spacing w:val="-30"/></w:rPr>
                    <w:t>Condensed</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:spacing w:val="0"/></w:rPr>
                    <w:t>SpacingReset</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:caps/><w:smallCaps w:val="false"/></w:rPr>
                    <w:t>MiXeD Case</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:dstrike/><w:u w:val="single"/></w:rPr>
                    <w:t>DoubleWithUnderline</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharBase"/></w:rPr>
                    <w:t>CharBase</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharDerived"/></w:rPr>
                    <w:t>CharDerived</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharSingleStrike"/></w:rPr>
                    <w:t>SingleStrike</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:smallCaps w:val="0"/></w:rPr>
                    <w:t>SmallCapsOff</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:dstrike w:val="off"/></w:rPr>
                    <w:t>DoubleOff</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingCase</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:spacing w:val="80"/></w:rPr>
                          <w:t>TableSpacing</w:t>
                        </w:r>
                      </w:p>
                    </w:tc>
                  </w:tr>
                </w:tbl>
                <w:sectPr>
                  <w:headerReference w:type="default" r:id="rIdHeader"/>
                </w:sectPr>
              </w:body>
            </w:document>
            """;

        const string headerXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:hdr xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:p>
                <w:pPr><w:pStyle w:val="Base"/></w:pPr>
                <w:r><w:t>HeaderAllCaps</w:t></w:r>
              </w:p>
            </w:hdr>
            """;

        const string footnotesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:footnotes xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:footnote w:id="1">
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r>
                    <w:rPr><w:spacing w:val="-50"/><w:smallCaps w:val="0"/></w:rPr>
                    <w:t>FootnoteCompact</w:t>
                  </w:r>
                </w:p>
              </w:footnote>
            </w:footnotes>
            """;

        const string relationshipsXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rIdHeader"
                            Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header"
                            Target="header1.xml"/>
            </Relationships>
            """;

        /// <summary>
        /// Создаёт автономный DOCX ZIP из явно заданных WordprocessingML
        /// parts. Все объявления кодируются UTF-8 без BOM.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml)
        {
            var path = Path.Combine(directory, name);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Создаёт XML entry с UTF-8 без BOM и точным содержимым.
            /// </summary>
            void AddPart(string name, string xml)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(name).Open(),
                    new UTF8Encoding(false));
                writer.Write(xml);
            }

            AddPart("word/document.xml", body);
            AddPart("word/styles.xml", styles);
            AddPart("word/header1.xml", headerXml);
            AddPart("word/footnotes.xml", footnotesXml);
            AddPart("word/_rels/document.xml.rels", relationshipsXml);

            return path;
        }

        /// <summary>
        /// Выбирает основной абзац модели, содержащий указанный
        /// текстовый fragment без чтения других DOCX stories.
        /// </summary>
        DocumentParagraph Paragraph(DocumentModel document, string text)
        {
            return document.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline =>
                        inline.Text == text));
        }

        /// <summary>
        /// Проверяет итоговые run bool и signed spacing.
        /// Nullable spacing различает отсутствие свойства и явный ноль.
        /// </summary>
        void AssertFormatting(
            DocumentInline inline,
            bool strike,
            bool doubleStrike,
            bool caps,
            bool smallCaps,
            int? spacing,
            string scenario)
        {
            Assert(
                inline.Strikethrough == strike &&
                inline.DoubleStrikethrough == doubleStrike &&
                inline.AllCaps == caps &&
                inline.SmallCaps == smallCaps &&
                inline.CharacterSpacingTwips == spacing,
                $"DOCX {scenario}: ожидались strike={strike}, dstrike={doubleStrike}, " +
                $"caps={caps}, smallCaps={smallCaps}, spacing={spacing}; " +
                $"фактически strike={inline.Strikethrough}, " +
                $"dstrike={inline.DoubleStrikethrough}, caps={inline.AllCaps}, " +
                $"smallCaps={inline.SmallCaps}, spacing={inline.CharacterSpacingTwips}.");
        }

        var path = CreateDocx(
            "docx-run-character-formatting.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(model, "DefaultParagraph").Inlines.Single(),
            false, true, true, false, 40,
            "default paragraph style");

        AssertFormatting(
            Paragraph(model, "DocumentDefaultsOnly").Inlines.Single(),
            false, false, false, true, 10,
            "document defaults with explicit paragraph style without run properties");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline => inline.Text is "SameOne" or "SameTwo"),
            "DOCX одинаковые оформления должны объединять соседние runs.");

        /// <summary>
        /// Выбирает итоговый inline из абзаца с разным
        /// символьным оформлением по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertFormatting(Run("SameOneSameTwo"), false, false, false, true, -15, "paragraph basedOn");
        AssertFormatting(Run("Expanded"), false, false, false, true, 45, "direct positive spacing");
        AssertFormatting(Run("Condensed"), false, false, false, true, -30, "direct negative spacing");
        AssertFormatting(Run("SpacingReset"), false, false, false, true, 0, "direct spacing reset");
        AssertFormatting(Run("MiXeD Case"), false, false, true, false, -15, "direct caps and smallCaps false");
        AssertFormatting(Run("DoubleWithUnderline"), false, true, false, true, -15, "double strike with underline");
        AssertFormatting(Run("CharBase"), false, true, true, false, 120, "character style based on paragraph");
        AssertFormatting(Run("CharDerived"), false, false, false, true, 0, "character basedOn with resets");
        AssertFormatting(Run("SingleStrike"), true, false, false, true, -15, "single strike remains separate");
        AssertFormatting(Run("SmallCapsOff"), false, false, false, false, -15, "explicit smallCaps false");
        AssertFormatting(Run("DoubleOffAfterFormatting"), false, false, false, true, -15, "explicit double strike off and later paragraph style");
        Assert(
            !derived.Inlines.Any(inline => inline.Text is "DoubleOff" or "AfterFormatting"),
            "DOCX равное итоговое оформление объединяет соседние runs даже при явном false.");

        Assert(
            Run("MiXeD Case").Text == "MiXeD Case",
            "DOCX w:caps меняет отображение, а не source текст.");

        var heading = Paragraph(model, "HeadingCase");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic anchor.");

        AssertFormatting(
            heading.Inlines.Single(),
            false, false, false, true, -15,
            "heading basedOn formatting");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines
            .Single();

        AssertFormatting(
            tableInline,
            false, false, false, true, 80,
            "table paragraph direct spacing");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines
            .Single();

        AssertFormatting(
            headerInline,
            false, true, true, false, 40,
            "header paragraph style formatting");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines
            .Single();

        AssertFormatting(
            footnoteInline,
            false, false, false, false, -50,
            "footnote direct style override");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "text-transform:uppercase;",
            "DOCX all-caps CSS");
        AssertContains(
            html,
            "font-variant-caps:small-caps;",
            "DOCX small-caps CSS");
        AssertContains(
            html,
            "letter-spacing:2pt;",
            "DOCX inherited expanded twips to points");
        AssertContains(
            html,
            "letter-spacing:-0.75pt;",
            "DOCX inherited negative twips to points");
        AssertContains(
            html,
            "letter-spacing:2.25pt;",
            "DOCX direct positive fractional-point spacing");
        AssertContains(
            html,
            "letter-spacing:-1.5pt;",
            "DOCX direct negative spacing");
        AssertContains(
            html,
            "letter-spacing:0pt;",
            "DOCX explicit zero spacing");
        AssertContains(
            html,
            "class=\"double-strikethrough\" style=\"text-decoration-line:line-through;text-decoration-style:double;\"",
            "DOCX double strike CSS wrapper");
        AssertContains(
            html,
            "data-run-dstrike=\"true\"",
            "DOCX double strike metadata");
        AssertContains(
            html,
            "data-run-caps=\"true\"",
            "DOCX all caps metadata");
        AssertContains(
            html,
            "data-run-small-caps=\"true\"",
            "DOCX small caps metadata");
        AssertContains(
            html,
            "data-run-character-spacing-twips=\"-15\"",
            "DOCX signed spacing source metadata");
        AssertContains(
            html,
            "data-run-character-spacing-twips=\"0\"",
            "DOCX explicit zero spacing metadata");

        Assert(
            html.Contains("MiXeD Case", StringComparison.Ordinal) &&
            !html.Contains("MIXED CASE", StringComparison.Ordinal),
            "DOCX w:caps не должен подменять исходный Unicode текст.");

        var repeatedModel = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(repeatedModel, "SameOneSameTwo")
                .Inlines.Single(inline => inline.Text == "CharDerived"),
            false, false, false, true, 0,
            "repeatable character style cascade");

        var noRunPropertiesPath = CreateDocx(
            "docx-run-character-no-defaults.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p><w:r><w:t>NoFormatting</w:t></w:r></w:p>
                  </w:body>
                </w:document>
                """,
            styles:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
                """);

        var noFormattingInline = SupportedFormatRegistry.ReadDocument(noRunPropertiesPath)
            .Blocks.OfType<DocumentParagraph>()
            .Single(paragraph =>
                paragraph.Inlines.Any(inline => inline.Text == "NoFormatting"))
            .Inlines.Single();

        AssertFormatting(
            noFormattingInline,
            false, false, false, false, null,
            "no run formatting properties");

        /// <summary>
        /// Создаёт DOCX с повреждённым w:rPr и проверяет точные
        /// тип исключения и подстроку диагностического сообщения.
        /// </summary>
        void AssertInvalid(
            string fileName,
            string body,
            string styles,
            Type exceptionType,
            string diagnostic)
        {
            var brokenPath = CreateDocx(
                fileName,
                body,
                styles);
            Exception? failure = null;

            try
            {
                SupportedFormatRegistry.ReadDocument(brokenPath);
            }
            catch (Exception error)
            {
                failure = error;
            }

            Assert(
                failure != null &&
                failure.GetType() == exceptionType &&
                failure.Message.Contains(
                    diagnostic,
                    StringComparison.Ordinal),
                $"DOCX {fileName}: ожидаются {exceptionType.Name} и {diagnostic}; получено {failure}");
        }

        AssertInvalid(
            "docx-run-character-spacing-missing.docx",
            documentXml,
            stylesXml.Replace(
                """<w:spacing w:val="10"/>""",
                """<w:spacing/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:rPr/w:spacing/w:val");

        AssertInvalid(
            "docx-run-character-spacing-fraction.docx",
            documentXml,
            stylesXml.Replace(
                """<w:spacing w:val="40"/>""",
                """<w:spacing w:val="1.5"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "signed twips");

        AssertInvalid(
            "docx-run-character-spacing-overflow.docx",
            documentXml,
            stylesXml.Replace(
                """<w:spacing w:val="-15"/>""",
                """<w:spacing w:val="9999999999999999999"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "signed twips");

        AssertInvalid(
            "docx-run-character-toggle-invalid.docx",
            documentXml,
            stylesXml.Replace(
                """<w:smallCaps/>""",
                """<w:smallCaps w:val="incorrect"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:smallCaps");

        AssertInvalid(
            "docx-run-character-duplicate-caps.docx",
            documentXml,
            stylesXml.Replace(
                """<w:caps w:val="0"/>""",
                """<w:caps w:val="0"/><w:caps/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный");

        AssertInvalid(
            "docx-run-character-duplicate-spacing.docx",
            documentXml,
            stylesXml.Replace(
                """<w:spacing w:val="10"/>""",
                """<w:spacing w:val="10"/><w:spacing w:val="20"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный");

        AssertInvalid(
            "docx-run-character-duplicate-dstrike.docx",
            documentXml,
            stylesXml.Replace(
                """<w:dstrike w:val="0"/>""",
                """<w:dstrike w:val="0"/><w:dstrike/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный");

        AssertInvalid(
            "docx-run-character-caps-conflict.docx",
            documentXml,
            stylesXml.Replace(
                """<w:smallCaps w:val="0"/>""",
                """<w:smallCaps/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:caps и w:smallCaps");

        AssertInvalid(
            "docx-run-character-strike-conflict.docx",
            documentXml.Replace(
                """<w:rPr><w:dstrike/><w:u w:val="single"/></w:rPr>""",
                """<w:rPr><w:dstrike/><w:strike/><w:u w:val="single"/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:strike и w:dstrike");

        AssertInvalid(
            "docx-run-character-inherited-caps-conflict.docx",
            documentXml.Replace(
                """<w:rPr><w:smallCaps w:val="0"/></w:rPr>""",
                """<w:rPr><w:caps/><w:smallCaps/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:caps и w:smallCaps");
    }
}
