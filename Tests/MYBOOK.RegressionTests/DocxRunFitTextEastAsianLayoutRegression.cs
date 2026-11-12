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
    /// Проверяет DOCX w:fitText и w:eastAsianLayout через docDefaults,
    /// paragraph/character styles с basedOn и direct w:rPr.
    /// FitText сохраняет unsigned twips и optional signed grouping id,
    /// contiguous одинаковые non-null id образуют одну HTML metadata group,
    /// null id сохраняет независимые run boundaries. EastAsianLayout хранит
    /// id/combine/combineBrackets/vert/vertCompress как whole run property.
    /// Проверяются whole-property overrides, empty layout, heading/table/
    /// header/footnote stories, merge boundaries и malformed diagnostics.
    /// Fixtures создаются во временной директории без доступа к Books.
    /// </summary>
    private static void TestDocxRunFitTextEastAsianLayout(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:fitText w:val="720" w:id="10"/>
                    <w:eastAsianLayout w:id="1"
                                       w:combine="on"
                                       w:combineBrackets="round"
                                       w:vert="off"
                                       w:vertCompress="on"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:fitText w:val="1440" w:id="20"/>
                  <w:eastAsianLayout w:id="2" w:vert="on"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
              </w:style>
              <w:style w:type="paragraph" w:styleId="DefaultsOnly">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharFit">
                <w:rPr>
                  <w:fitText w:val="960" w:id="30"/>
                  <w:eastAsianLayout w:id="3"
                                     w:combine="off"
                                     w:combineBrackets="curly"
                                     w:vert="true"
                                     w:vertCompress="false"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharNoId">
                <w:rPr>
                  <w:fitText w:val="480"/>
                  <w:eastAsianLayout w:id="-5"
                                     w:combine="1"
                                     w:combineBrackets="angle"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharEmptyEast">
                <w:rPr>
                  <w:eastAsianLayout/>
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
                <w:p><w:r><w:t>BaseDefault</w:t></w:r></w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="DefaultsOnly"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>InheritedDerived</w:t></w:r>
                  <w:r>
                    <w:rPr>
                      <w:fitText w:val="360" w:id="-1"/>
                      <w:eastAsianLayout w:id="4"
                                         w:combine="on"
                                         w:combineBrackets="square"
                                         w:vert="on"
                                         w:vertCompress="off"/>
                    </w:rPr>
                    <w:t>DirectBoth</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharFit"/></w:rPr>
                    <w:t>CharacterFit</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharNoId"/></w:rPr>
                    <w:t>CharacterNoId</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharEmptyEast"/></w:rPr>
                    <w:t>CharacterEmptyEast</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:fitText w:val="4294967295" w:id="-2147483648"/>
                    </w:rPr>
                    <w:t>MaxFitWidth</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingFit</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharFit"/></w:rPr>
                          <w:t>TableFit</w:t>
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
                <w:r><w:t>HeaderFit</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharNoId"/></w:rPr>
                    <w:t>FootnoteFit</w:t>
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
        /// Создаёт автономный DOCX ZIP. includeStories=false используется
        /// для изолированных fixtures без header/footnote style dependencies.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml,
            bool includeStories = true)
        {
            var path = Path.Combine(directory, name);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Записывает XML part как UTF-8 без BOM.
            /// </summary>
            void AddPart(string name, string content)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(name).Open(),
                    new UTF8Encoding(false));
                writer.Write(content);
            }

            AddPart("word/document.xml", body);
            AddPart("word/styles.xml", styles);

            if (includeStories)
            {
                AddPart("word/header1.xml", headerXml);
                AddPart("word/footnotes.xml", footnotesXml);
                AddPart("word/_rels/document.xml.rels", relationshipsXml);
            }

            return path;
        }

        /// <summary>
        /// Возвращает основной абзац, содержащий указанный inline text.
        /// </summary>
        DocumentParagraph Paragraph(
            DocumentModel document,
            string text)
        {
            return document.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline =>
                        inline.Text == text));
        }

        /// <summary>
        /// Сопоставляет effective fitText и eastAsianLayout.
        /// Record equality проверяет все source/effective attributes.
        /// </summary>
        void AssertFormatting(
            DocumentInline inline,
            DocumentFitText? fitText,
            DocumentEastAsianLayout? eastAsianLayout,
            string scenario)
        {
            Assert(
                Equals(inline.FitText, fitText) &&
                Equals(inline.EastAsianLayout, eastAsianLayout),
                $"DOCX {scenario}: ожидались fit={fitText}, eastAsian={eastAsianLayout}; " +
                $"фактически fit={inline.FitText}, eastAsian={inline.EastAsianLayout}.");
        }

        var path = CreateDocx(
            "docx-run-fit-text-east-asian-layout.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            new DocumentFitText(1440, 20),
            new DocumentEastAsianLayout(
                2,
                null,
                null,
                true,
                null),
            "default paragraph style whole properties");

        AssertFormatting(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            new DocumentFitText(720, 10),
            new DocumentEastAsianLayout(
                1,
                true,
                "round",
                false,
                true),
            "document run defaults");

        var derived = Paragraph(model, "InheritedDerived");

        /// <summary>
        /// Выбирает inline из Derived-абзаца по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline =>
                inline.Text == text);
        }

        AssertFormatting(
            Run("InheritedDerived"),
            new DocumentFitText(1440, 20),
            new DocumentEastAsianLayout(
                2,
                null,
                null,
                true,
                null),
            "paragraph basedOn");

        AssertFormatting(
            Run("DirectBoth"),
            new DocumentFitText(360, -1),
            new DocumentEastAsianLayout(
                4,
                true,
                "square",
                true,
                false),
            "direct fitText and eastAsianLayout");

        AssertFormatting(
            Run("CharacterFit"),
            new DocumentFitText(960, 30),
            new DocumentEastAsianLayout(
                3,
                false,
                "curly",
                true,
                false),
            "character style replacement");

        AssertFormatting(
            Run("CharacterNoId"),
            new DocumentFitText(480, null),
            new DocumentEastAsianLayout(
                -5,
                true,
                "angle",
                null,
                null),
            "character style without fitText id");

        AssertFormatting(
            Run("CharacterEmptyEast"),
            new DocumentFitText(1440, 20),
            new DocumentEastAsianLayout(
                null,
                null,
                null,
                null,
                null),
            "present empty eastAsianLayout replaces inherited element");

        AssertFormatting(
            Run("MaxFitWidth"),
            new DocumentFitText(
                uint.MaxValue,
                int.MinValue),
            new DocumentEastAsianLayout(
                2,
                null,
                null,
                true,
                null),
            "UInt32 fit width and signed minimum id");

        AssertFormatting(
            Run("AfterFormatting"),
            new DocumentFitText(1440, 20),
            new DocumentEastAsianLayout(
                2,
                null,
                null,
                true,
                null),
            "later paragraph style");

        var heading = Paragraph(model, "HeadingFit");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX fitText heading должен сохранять synthetic anchor.");

        AssertFormatting(
            heading.Inlines.Single(),
            new DocumentFitText(1440, 20),
            new DocumentEastAsianLayout(
                2,
                null,
                null,
                true,
                null),
            "heading style inheritance");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();

        AssertFormatting(
            tableInline,
            new DocumentFitText(960, 30),
            new DocumentEastAsianLayout(
                3,
                false,
                "curly",
                true,
                false),
            "table character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region =>
                region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();

        AssertFormatting(
            headerInline,
            new DocumentFitText(1440, 20),
            new DocumentEastAsianLayout(
                2,
                null,
                null,
                true,
                null),
            "header style inheritance");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();

        AssertFormatting(
            footnoteInline,
            new DocumentFitText(480, null),
            new DocumentEastAsianLayout(
                -5,
                true,
                "angle",
                null,
                null),
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "data-run-fit-text-width-twips=\"1440\" data-run-fit-text-id=\"20\"",
            "DOCX fitText metadata");
        AssertContains(
            html,
            "data-run-east-asian-layout=\"true\" data-run-east-asian-layout-id=\"1\" data-run-east-asian-combine=\"true\" data-run-east-asian-combine-brackets=\"round\" data-run-east-asian-vertical=\"false\" data-run-east-asian-vertical-compress=\"true\"",
            "DOCX complete eastAsianLayout metadata");
        AssertContains(
            html,
            "data-run-east-asian-layout=\"true\" data-run-east-asian-layout-id=\"4\" data-run-east-asian-combine=\"true\" data-run-east-asian-combine-brackets=\"square\" data-run-east-asian-vertical=\"true\" data-run-east-asian-vertical-compress=\"false\"",
            "DOCX direct eastAsianLayout metadata");
        AssertContains(
            html,
            "data-run-fit-text-width-twips=\"4294967295\" data-run-fit-text-id=\"-2147483648\"",
            "DOCX fitText UInt32/int32 boundary metadata");
        Assert(
            !html.Contains(
                "docx-fit-text-group {",
                StringComparison.Ordinal),
            "DOCX fitText не должен получать эвристическое CSS glyph scaling.");

        const string groupStyles =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
            """;

        const string groupDocument =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p>
                  <w:r>
                    <w:rPr><w:fitText w:val="1440" w:id="99"/></w:rPr>
                    <w:t>GroupOne</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:b/><w:fitText w:val="1440" w:id="99"/></w:rPr>
                    <w:t>GroupTwo</w:t>
                  </w:r>
                  <w:r><w:t>Break</w:t></w:r>
                  <w:r>
                    <w:rPr><w:fitText w:val="1440" w:id="99"/></w:rPr>
                    <w:t>GroupThree</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:fitText w:val="500"/></w:rPr>
                    <w:t>NoIdOne</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:fitText w:val="500"/></w:rPr>
                    <w:t>NoIdTwo</w:t>
                  </w:r>
                </w:p>
              </w:body>
            </w:document>
            """;

        var groupPath = CreateDocx(
            "docx-fit-text-groups.docx",
            groupDocument,
            groupStyles,
            includeStories: false);
        var groupModel = SupportedFormatRegistry.ReadDocument(
            groupPath);
        var groupParagraph = Paragraph(
            groupModel,
            "GroupOne");

        Assert(
            groupParagraph.Inlines.Count == 6,
            "DOCX fitText должен сохранять run boundaries, включая одинаковое оформление без id.");

        var groupHtml = DocumentHtmlRenderer.Render(
            groupModel,
            CreateRenderTheme());

        /// <summary>
        /// Считает неперекрывающиеся вхождения HTML metadata fragment.
        /// </summary>
        int CountOccurrences(
            string value,
            string fragment)
        {
            var count = 0;
            var offset = 0;

            while ((offset = value.IndexOf(
                       fragment,
                       offset,
                       StringComparison.Ordinal)) >= 0)
            {
                count++;
                offset += fragment.Length;
            }

            return count;
        }

        Assert(
            CountOccurrences(
                groupHtml,
                "data-run-fit-text-width-twips=\"1440\" data-run-fit-text-id=\"99\"") == 2,
            "DOCX одинаковый fitText id должен создавать две wrappers, разделённые non-fit run.");

        Assert(
            CountOccurrences(
                groupHtml,
                "data-run-fit-text-width-twips=\"500\"") == 2,
            "DOCX два adjacent fitText без id должны оставаться двумя независимыми wrappers.");

        AssertContains(
            groupHtml,
            "data-run-fit-text-width-twips=\"1440\" data-run-fit-text-id=\"99\">GroupOne<strong>GroupTwo</strong></span>",
            "DOCX contiguous fitText id group spans differently formatted runs");

        var noFormattingPath = CreateDocx(
            "docx-fit-east-no-formatting.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p><w:r><w:t>NoFitEast</w:t></w:r></w:p>
                  </w:body>
                </w:document>
                """,
            styles: groupStyles,
            includeStories: false);
        var noFormattingInline = Paragraph(
                SupportedFormatRegistry.ReadDocument(noFormattingPath),
                "NoFitEast")
            .Inlines.Single();

        AssertFormatting(
            noFormattingInline,
            null,
            null,
            "absent fitText/eastAsianLayout");

        var repeated = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(repeated, "InheritedDerived")
                .Inlines.Single(inline =>
                    inline.Text == "CharacterFit"),
            new DocumentFitText(960, 30),
            new DocumentEastAsianLayout(
                3,
                false,
                "curly",
                true,
                false),
            "repeatable character style cascade");

        /// <summary>
        /// Создаёт повреждённый DOCX и проверяет точный exception type
        /// и диагностическую подстроку.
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
                styles,
                includeStories: false);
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
            "docx-fit-text-missing-val.docx",
            groupDocument.Replace(
                """<w:fitText w:val="500"/>""",
                """<w:fitText/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "w:fitText/w:val");

        AssertInvalid(
            "docx-fit-text-negative-val.docx",
            groupDocument.Replace(
                """<w:fitText w:val="500"/>""",
                """<w:fitText w:val="-1"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "unsigned twips");

        AssertInvalid(
            "docx-fit-text-overflow-val.docx",
            groupDocument.Replace(
                """<w:fitText w:val="500"/>""",
                """<w:fitText w:val="4294967296"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "unsigned twips");

        AssertInvalid(
            "docx-fit-text-invalid-id.docx",
            groupDocument.Replace(
                """<w:fitText w:val="1440" w:id="99"/>""",
                """<w:fitText w:val="1440" w:id="2147483648"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "w:fitText/w:id");

        AssertInvalid(
            "docx-fit-text-group-width-conflict.docx",
            groupDocument.Replace(
                """<w:b/><w:fitText w:val="1440" w:id="99"/>""",
                """<w:b/><w:fitText w:val="720" w:id="99"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "разные w:val");

        AssertInvalid(
            "docx-fit-text-duplicate.docx",
            groupDocument.Replace(
                """<w:fitText w:val="500"/>""",
                """<w:fitText w:val="500"/><w:fitText w:val="600"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "повторный w:fitText");

        AssertInvalid(
            "docx-east-asian-invalid-id.docx",
            documentXml.Replace(
                "w:id=\"4\"",
                "w:id=\"2147483648\"",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:eastAsianLayout/w:id");

        AssertInvalid(
            "docx-east-asian-invalid-combine.docx",
            documentXml.Replace(
                "w:combine=\"on\"",
                "w:combine=\"yes\"",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:combine");

        AssertInvalid(
            "docx-east-asian-invalid-brackets.docx",
            documentXml.Replace(
                "w:combineBrackets=\"square\"",
                "w:combineBrackets=\"brace\"",
                StringComparison.Ordinal),
            stylesXml,
            typeof(NotSupportedException),
            "w:combineBrackets=brace");

        AssertInvalid(
            "docx-east-asian-duplicate.docx",
            documentXml.Replace(
                "w:vertCompress=\"off\"/>",
                "w:vertCompress=\"off\"/><w:eastAsianLayout w:id=\"5\" w:vert=\"on\"/>",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "повторный w:eastAsianLayout");
    }
}
