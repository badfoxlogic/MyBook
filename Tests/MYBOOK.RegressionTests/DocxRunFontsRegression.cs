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
    /// Проверяет DOCX w:rFonts и размеры w:sz/w:szCs с независимым
    /// наследованием из docDefaults, default/explicit paragraph styles,
    /// character styles с basedOn и прямого w:rPr.
    /// Проверяет DrawingML fontScheme major/minor Latin/EastAsia/Complex,
    /// приоритет theme attributes над literal fonts, half-point units,
    /// w:cs/w:rtl, раздельные font slots, HTML CSS/data-*,
    /// объединение соседних runs и диагностические исключения.
    /// Fixtures создаются в отдельной временной директории без Books.
    /// </summary>
    private static void TestDocxRunFonts(string directory)
    {
        const string themeXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Fonts">
              <a:themeElements>
                <a:clrScheme name="Fonts">
                  <a:dk1><a:srgbClr val="000000"/></a:dk1>
                  <a:lt1><a:srgbClr val="FFFFFF"/></a:lt1>
                  <a:dk2><a:srgbClr val="111111"/></a:dk2>
                  <a:lt2><a:srgbClr val="EEEEEE"/></a:lt2>
                  <a:accent1><a:srgbClr val="112233"/></a:accent1>
                  <a:accent2><a:srgbClr val="223344"/></a:accent2>
                  <a:accent3><a:srgbClr val="334455"/></a:accent3>
                  <a:accent4><a:srgbClr val="445566"/></a:accent4>
                  <a:accent5><a:srgbClr val="556677"/></a:accent5>
                  <a:accent6><a:srgbClr val="667788"/></a:accent6>
                  <a:hlink><a:srgbClr val="0000FF"/></a:hlink>
                  <a:folHlink><a:srgbClr val="800080"/></a:folHlink>
                </a:clrScheme>
                <a:fontScheme name="Fonts">
                  <a:majorFont>
                    <a:latin typeface="Cambria"/>
                    <a:ea typeface="MS Mincho"/>
                    <a:cs typeface="Noto Naskh Arabic"/>
                  </a:majorFont>
                  <a:minorFont>
                    <a:latin typeface="Calibri"/>
                    <a:ea typeface="Meiryo"/>
                    <a:cs typeface="Amiri"/>
                  </a:minorFont>
                </a:fontScheme>
              </a:themeElements>
            </a:theme>
            """;

        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:rFonts w:ascii="Default Serif" w:hAnsi="Default Serif"
                              w:eastAsia="Yu Gothic" w:cs="Default Arabic"/>
                    <w:sz w:val="22"/>
                    <w:szCs w:val="26"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:rFonts w:ascii="Ignored" w:asciiTheme="minorAscii"
                            w:hAnsi="Ignored" w:hAnsiTheme="minorHAnsi"
                            w:cstheme="minorBidi"/>
                  <w:sz w:val="28"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:rFonts w:eastAsiaTheme="minorEastAsia"/>
                  <w:szCs w:val="36"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Independent">
                <w:rPr>
                  <w:rFonts w:ascii="Independent Font" w:hAnsi="Independent Font"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="NoFont">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterBase">
                <w:rPr>
                  <w:rFonts w:ascii="Courier New" w:hAnsi="Courier New"/>
                  <w:sz w:val="30"/>
                  <w:szCs w:val="34"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterDerived">
                <w:basedOn w:val="CharacterBase"/>
                <w:rPr>
                  <w:rFonts w:ascii="Ignored" w:asciiTheme="majorAscii"
                            w:hAnsi="Ignored" w:hAnsiTheme="majorHAnsi"
                            w:cstheme="majorBidi"/>
                  <w:szCs w:val="40"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterComplex">
                <w:rPr>
                  <w:rFonts w:cs="Custom Arabic"/>
                  <w:szCs w:val="44"/>
                  <w:cs/>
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
                <w:p><w:r><w:t>DefaultStyle</w:t></w:r></w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>Derived</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Independent"/></w:pPr>
                  <w:r><w:t>Independent</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="NoFont"/></w:pPr>
                  <w:r><w:t>DocDefaultOnly</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingFonts</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>PlainA</w:t></w:r>
                  <w:r><w:t>PlainB</w:t></w:r>
                  <w:r>
                    <w:rPr>
                      <w:rFonts w:ascii="Georgia" w:hAnsi="Georgia" w:eastAsia="Yu Gothic"/>
                      <w:sz w:val="25"/>
                      <w:szCs w:val="42"/>
                    </w:rPr>
                    <w:t>Direct</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterBase"/></w:rPr>
                    <w:t>CharBase</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterDerived"/></w:rPr>
                    <w:t>CharDerived</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterComplex"/></w:rPr>
                    <w:t>Complex</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rtl/>
                      <w:rFonts w:cs="RTL Font"/>
                      <w:szCs w:val="46"/>
                    </w:rPr>
                    <w:t>RTL</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rStyle w:val="CharacterComplex"/>
                      <w:cs w:val="0"/>
                    </w:rPr>
                    <w:t>ComplexOff</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:szCs w:val="50"/></w:rPr>
                    <w:t>ComplexSizeOnly</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rFonts w:ascii="ASCII Font" w:hAnsi="Other Font"/></w:rPr>
                    <w:t>AsciiOnly</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rFonts w:ascii="ASCII Font" w:hAnsi="Other Font" w:hint="eastAsia"/></w:rPr>
                    <w:t>Неоднозначно</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rFonts w:ascii="Danger &amp; Co" w:hAnsi="Danger &amp; Co"/>
                      <w:sz w:val="27"/>
                    </w:rPr>
                    <w:t>Escaped</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rFonts w:asciiTheme="majorAscii" w:hAnsiTheme="majorHAnsi"/></w:rPr>
                    <w:t>MajorTheme</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rFonts w:ascii="Georgia" w:hAnsi="Georgia"/></w:rPr>
                    <w:t>DirectSame</w:t>
                  </w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r><w:t>TableFonts</w:t></w:r>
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
                <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                <w:r><w:t>HeaderFonts</w:t></w:r>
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
                  <w:r><w:rPr><w:szCs w:val="48"/><w:cs/></w:rPr><w:t>FootnoteFonts</w:t></w:r>
                </w:p>
              </w:footnote>
            </w:footnotes>
            """;

        const string relationshipsXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rIdTheme"
                            Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme"
                            Target="theme/theme1.xml"/>
              <Relationship Id="rIdHeader"
                            Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header"
                            Target="header1.xml"/>
            </Relationships>
            """;

        /// <summary>
        /// Записывает DOCX ZIP из явно заданных WordprocessingML
        /// и DrawingML parts; пустой Theme part задаётся через null.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml,
            string? theme = themeXml)
        {
            var path = Path.Combine(
                directory,
                name);

            using var archive = ZipFile.Open(
                path,
                ZipArchiveMode.Create);

            /// <summary>
            /// Добавляет UTF-8 XML entry без BOM в текущий ZIP.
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
            AddPart("word/header1.xml", headerXml);
            AddPart("word/footnotes.xml", footnotesXml);
            AddPart("word/_rels/document.xml.rels", relationshipsXml);

            if (theme != null)
            {
                AddPart("word/theme/theme1.xml", theme);
            }

            return path;
        }

        var path = CreateDocx(
            "docx-run-fonts.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        /// <summary>
        /// Возвращает единственный абзац основной части по одному
        /// из текстовых fragments без учёта header/footnote stories.
        /// </summary>
        DocumentParagraph Paragraph(string fragment)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph => paragraph.Inlines.Any(inline =>
                    inline.Text == fragment));
        }

        /// <summary>
        /// Сопоставляет рассчитанный CSS font family/size и
        /// отдельно сохранённые source script slots и half-point sizes.
        /// </summary>
        void AssertFonts(
            DocumentInline inline,
            string? cssFont,
            double? cssSize,
            string? ascii,
            string? highAnsi,
            string? eastAsia,
            string? complex,
            double? nonComplexSize,
            double? complexSize,
            bool complexMode,
            string context)
        {
            Assert(
                inline.FontFamily == cssFont &&
                inline.FontSizePoints == cssSize &&
                inline.AsciiFontFamily == ascii &&
                inline.HighAnsiFontFamily == highAnsi &&
                inline.EastAsiaFontFamily == eastAsia &&
                inline.ComplexScriptFontFamily == complex &&
                inline.NonComplexFontSizePoints == nonComplexSize &&
                inline.ComplexScriptFontSizePoints == complexSize &&
                inline.ForcedComplexScript == complexMode,
                $"DOCX {context}: неверный font/font-size/script cascade: " +
                $"css={inline.FontFamily}/{inline.FontSizePoints}, " +
                $"ascii={inline.AsciiFontFamily}, hAnsi={inline.HighAnsiFontFamily}, " +
                $"eastAsia={inline.EastAsiaFontFamily}, cs={inline.ComplexScriptFontFamily}, " +
                $"sizes={inline.NonComplexFontSizePoints}/{inline.ComplexScriptFontSizePoints}, " +
                $"forced={inline.ForcedComplexScript}.");
        }

        AssertFonts(
            Paragraph("DefaultStyle").Inlines.Single(),
            "Calibri", 14, "Calibri", "Calibri", "Yu Gothic", "Amiri",
            14, 13, false, "default paragraph style");

        AssertFonts(
            Paragraph("Derived").Inlines.Single(),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 18, false, "derived paragraph style");

        AssertFonts(
            Paragraph("Independent").Inlines.Single(),
            "Independent Font", 11, "Independent Font", "Independent Font",
            "Yu Gothic", "Default Arabic",
            11, 13, false, "independent paragraph style");

        AssertFonts(
            Paragraph("DocDefaultOnly").Inlines.Single(),
            "Default Serif", 11, "Default Serif", "Default Serif",
            "Yu Gothic", "Default Arabic",
            11, 13, false, "docDefaults without paragraph run formatting");

        var heading = Paragraph("HeadingFonts");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic outline anchor.");

        AssertFonts(
            heading.Inlines.Single(),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 18, false, "heading style");

        var runs = Paragraph("PlainAPlainB");

        AssertEqual(
            13,
            runs.Inlines.Count,
            "DOCX run font formatting должно объединять одинаковые и сохранять различные runs.");

        /// <summary>
        /// Выбирает inline одного оформленного абзаца по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return runs.Inlines.Single(inline => inline.Text == text);
        }

        AssertFonts(
            Run("PlainAPlainB"),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 18, false, "merged equal runs");
        AssertFonts(
            Run("Direct"),
            "Georgia", 12.5, "Georgia", "Georgia", "Yu Gothic", "Amiri",
            12.5, 21, false, "direct fonts and half-points");
        AssertFonts(
            Run("CharBase"),
            "Courier New", 15, "Courier New", "Courier New", "Meiryo", "Amiri",
            15, 17, false, "character style");
        AssertFonts(
            Run("CharDerived"),
            "Cambria", 15, "Cambria", "Cambria", "Meiryo", "Noto Naskh Arabic",
            15, 20, false, "character basedOn and major theme fonts");
        AssertFonts(
            Run("Complex"),
            "Custom Arabic", 22, "Calibri", "Calibri", "Meiryo", "Custom Arabic",
            14, 22, true, "explicit w:cs and cs font");
        AssertFonts(
            Run("RTL"),
            "RTL Font", 23, "Calibri", "Calibri", "Meiryo", "RTL Font",
            14, 23, true, "explicit w:rtl and cs font");
        AssertFonts(
            Run("ComplexOff"),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Custom Arabic",
            14, 22, false, "explicit w:cs false overrides inherited true");
        AssertFonts(
            Run("ComplexSizeOnly"),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 25, false, "w:szCs without forced complex script");
        AssertFonts(
            Run("AsciiOnly"),
            "ASCII Font", 14, "ASCII Font", "Other Font", "Meiryo", "Amiri",
            14, 18, false, "ASCII-only font slot");
        AssertFonts(
            Run("Неоднозначно"),
            null, 14, "ASCII Font", "Other Font", "Meiryo", "Amiri",
            14, 18, false, "mixed script slot ambiguity");
        AssertEqual(
            "eastAsia",
            Run("Неоднозначно").FontHint!,
            "DOCX source w:rFonts/w:hint сохраняется на DocumentInline.");
        AssertFonts(
            Run("Escaped"),
            "Danger & Co", 13.5, "Danger & Co", "Danger & Co", "Meiryo", "Amiri",
            13.5, 18, false, "HTML-safe font family");
        AssertFonts(
            Run("MajorTheme"),
            "Cambria", 14, "Cambria", "Cambria", "Meiryo", "Amiri",
            14, 18, false, "direct majorAscii and majorHAnsi");
        AssertFonts(
            Run("DirectSame"),
            "Georgia", 14, "Georgia", "Georgia", "Meiryo", "Amiri",
            14, 18, false, "direct font independent of inherited size");

        var cellParagraph = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single();

        AssertFonts(
            cellParagraph.Inlines.Single(),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 18, false, "table paragraph");

        var header = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks
            .OfType<DocumentParagraph>()
            .Single();

        AssertFonts(
            header.Inlines.Single(),
            "Calibri", 14, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 18, false, "header paragraph");

        var footnote = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote);

        AssertFonts(
            footnote.Inlines.Single(),
            "Amiri", 24, "Calibri", "Calibri", "Meiryo", "Amiri",
            14, 24, true, "footnote complex script size");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "font-family:&#39;Calibri&#39;;font-size:14pt;",
            "DOCX themed paragraph CSS");
        AssertContains(
            html,
            "font-family:&#39;Georgia&#39;;font-size:12.5pt;",
            "DOCX direct font CSS");
        AssertContains(
            html,
            "font-family:&#39;Custom Arabic&#39;;font-size:22pt;",
            "DOCX forced complex script CSS");
        AssertContains(
            html,
            "data-font-size-cs-pt=\"25\"",
            "DOCX w:szCs metadata for non-complex run");
        AssertContains(
            html,
            "data-font-ascii=\"ASCII Font\" data-font-high-ansi=\"Other Font\"",
            "DOCX differing font slots metadata");
        AssertContains(
            html,
            "data-font-east-asia=\"Meiryo\"",
            "DOCX theme East Asian font metadata");
        AssertContains(
            html,
            "data-font-hint=\"eastAsia\"",
            "DOCX w:rFonts hint metadata");
        AssertContains(
            html,
            "data-font-complex-script=\"Noto Naskh Arabic\"",
            "DOCX theme Bidi font metadata");
        AssertContains(
            html,
            "data-forced-complex-script=\"true\"",
            "DOCX complex script selection metadata");
        AssertContains(
            html,
            "data-font-ascii=\"Danger &amp; Co\"",
            "DOCX font metadata HTML escaping");
        Assert(
            html.Contains("Неоднозначно", StringComparison.Ordinal) &&
            !html.Contains(
                "font-family:&#39;ASCII Font&#39;;font-size:14pt;\">Неоднозначно",
                StringComparison.Ordinal),
            "DOCX неоднозначный набор script fonts не должен создавать выбранный CSS font-family.");

        var singleSlotPath = CreateDocx(
            "docx-run-font-cs-only.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p>
                      <w:r>
                        <w:rPr><w:rFonts w:cs="Only CS"/></w:rPr>
                        <w:t>Я</w:t>
                      </w:r>
                    </w:p>
                  </w:body>
                </w:document>
                """,
            styles:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
                """);
        var singleSlotModel = SupportedFormatRegistry.ReadDocument(singleSlotPath);
        var singleSlotInline = singleSlotModel.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.Inlines.Any(inline => inline.Text == "Я"))
            .Inlines
            .Single();

        AssertFonts(
            singleSlotInline,
            null, null, null, null, null, "Only CS",
            null, null, false,
            "complex-script font without explicit complex-script mode");

        var singleSlotHtml = DocumentHtmlRenderer.Render(
            singleSlotModel,
            CreateRenderTheme());

        AssertContains(
            singleSlotHtml,
            "data-font-complex-script=\"Only CS\"",
            "DOCX script font сохраняется без CSS font selection");
        Assert(
            !singleSlotHtml.Contains(
                "font-family:&#39;Only CS&#39;",
                StringComparison.Ordinal),
            "DOCX один объявленный CS font не применяется к неявному non-complex run.");

        /// <summary>
        /// Создаёт вариант OpenXML fixture с конкретным некорректным
        /// объявлением и проверяет тип/сообщение исключения.
        /// </summary>
        void AssertInvalid(
            string name,
            string document,
            string styles,
            string? theme,
            Type type,
            string diagnostic)
        {
            var brokenPath = CreateDocx(
                name,
                document,
                styles,
                theme);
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
                failure.GetType() == type &&
                failure.Message.Contains(
                    diagnostic,
                    StringComparison.Ordinal),
                $"DOCX {name} должен отклоняться через {type.Name}: {diagnostic}. Фактически: {failure}");
        }

        AssertInvalid(
            "docx-run-font-missing-size.docx",
            documentXml,
            stylesXml.Replace(
                """<w:sz w:val="28"/>""",
                """<w:sz/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "w:sz/w:val");

        AssertInvalid(
            "docx-run-font-zero-size.docx",
            documentXml,
            stylesXml.Replace(
                """<w:szCs w:val="36"/>""",
                """<w:szCs w:val="0"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "w:szCs/w:val");

        AssertInvalid(
            "docx-run-font-negative-size.docx",
            documentXml,
            stylesXml.Replace(
                """<w:sz w:val="28"/>""",
                """<w:sz w:val="-2"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "half-points");

        AssertInvalid(
            "docx-run-font-unsupported-size.docx",
            documentXml,
            stylesXml.Replace(
                """<w:sz w:val="28"/>""",
                """<w:sz w:val="1100"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "512pt");

        AssertInvalid(
            "docx-run-font-empty-name.docx",
            documentXml,
            stylesXml.Replace(
                """w:ascii="Default Serif" """.TrimEnd(),
                """w:ascii="" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "пустой font family");

        AssertInvalid(
            "docx-run-font-unknown-theme.docx",
            documentXml,
            stylesXml.Replace(
                """w:asciiTheme="minorAscii" """.TrimEnd(),
                """w:asciiTheme="majorUnknown" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "majorUnknown");

        AssertInvalid(
            "docx-run-font-no-fontscheme.docx",
            documentXml,
            stylesXml,
            themeXml.Replace(
                "fontScheme",
                "unrecognizedFontScheme",
                StringComparison.Ordinal),
            typeof(NotSupportedException),
            "не имеет typeface");

        AssertInvalid(
            "docx-run-font-no-major.docx",
            documentXml,
            stylesXml,
            themeXml.Replace(
                "majorFont",
                "unrecognizedMajorFont",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "a:majorFont и a:minorFont");

        AssertInvalid(
            "docx-run-font-empty-eastasia.docx",
            documentXml,
            stylesXml,
            themeXml.Replace(
                """<a:ea typeface="Meiryo"/>""",
                """<a:ea typeface=""/>""",
                StringComparison.Ordinal),
            typeof(NotSupportedException),
            "minorEastAsia");

        AssertInvalid(
            "docx-run-font-invalid-hint.docx",
            documentXml.Replace(
                """w:hint="eastAsia" """.TrimEnd(),
                """w:hint="unknown" """.TrimEnd(),
                StringComparison.Ordinal),
            stylesXml,
            themeXml,
            typeof(NotSupportedException),
            "w:hint=unknown");

        AssertInvalid(
            "docx-run-font-invalid-cs-toggle.docx",
            documentXml.Replace(
                """<w:cs w:val="0"/>""",
                """<w:cs w:val="invalid"/>""",
                StringComparison.Ordinal),
            stylesXml,
            themeXml,
            typeof(InvalidDataException),
            "w:cs");

        AssertInvalid(
            "docx-run-font-theme-missing-part.docx",
            documentXml,
            stylesXml,
            null,
            typeof(InvalidDataException),
            "отсутствующий part");
    }
}
