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
    /// Проверяет стили ST_Underline и цвета w:rPr/w:u через
    /// docDefaults, paragraph/character styles и direct formatting.
    /// Проверяет независимое наследование типа и цвета, явное none/auto,
    /// DrawingML theme tint/shade, CSS, HTML metadata, слияние runs,
    /// таблицы/headers/footnotes и ошибки повреждённых объявлений.
    /// Fixtures записываются во временную директорию без Books.
    /// </summary>
    private static void TestDocxRunUnderlineStyles(string directory)
    {
        const string themeXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Underlines">
              <a:themeElements>
                <a:clrScheme name="Underlines">
                  <a:dk1><a:srgbClr val="000000"/></a:dk1>
                  <a:lt1><a:srgbClr val="FFFFFF"/></a:lt1>
                  <a:dk2><a:srgbClr val="111111"/></a:dk2>
                  <a:lt2><a:srgbClr val="EEEEEE"/></a:lt2>
                  <a:accent1><a:srgbClr val="808080"/></a:accent1>
                  <a:accent2><a:srgbClr val="336699"/></a:accent2>
                  <a:accent3><a:srgbClr val="404040"/></a:accent3>
                  <a:accent4><a:srgbClr val="00FF00"/></a:accent4>
                  <a:accent5><a:srgbClr val="0000FF"/></a:accent5>
                  <a:accent6><a:srgbClr val="FF0000"/></a:accent6>
                  <a:hlink><a:srgbClr val="336699"/></a:hlink>
                  <a:folHlink><a:srgbClr val="993366"/></a:folHlink>
                </a:clrScheme>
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
                    <w:u w:val="dotted" w:color="123456"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:u w:val="double" w:color="112233"
                       w:themeColor="accent1" w:themeTint="80"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:u w:color="FF0000"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="NoUnderline">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr><w:u w:val="wave" w:color="0000FF"/></w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr><w:u w:color="00AA44"/></w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharNone">
                <w:rPr><w:u w:val="none"/></w:rPr>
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
                  <w:pPr><w:pStyle w:val="NoUnderline"/></w:pPr>
                  <w:r><w:t>DocumentDefault</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>PlainOne</w:t></w:r>
                  <w:r><w:t>PlainTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:u w:val="thick"/></w:rPr>
                    <w:t>Thick</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:color="0011AA"/></w:rPr>
                    <w:t>ColorOnly</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:u w:val="wave" w:color="010101"
                           w:themeColor="accent1" w:themeTint="80" w:themeShade="40"/>
                    </w:rPr>
                    <w:t>ThemeTintPriority</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:val="dotted" w:themeColor="accent1" w:themeShade="80"/></w:rPr>
                    <w:t>ThemeShade</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:val="single" w:color="auto" w:themeColor="accent2"/></w:rPr>
                    <w:t>ThemeOverAuto</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u/></w:rPr>
                    <w:t>EmptyUnderline</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:val="none"/></w:rPr>
                    <w:t>None</w:t>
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
                    <w:rPr><w:rStyle w:val="CharNone"/></w:rPr>
                    <w:t>CharNone</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:color="auto"/></w:rPr>
                    <w:t>AutoColor</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:u w:val="dash" w:color="ABCDEF" w:themeColor="none"/>
                    </w:rPr>
                    <w:t>LiteralFallback</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:val="words"/></w:rPr>
                    <w:t>Words Example</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:u w:val="single"/></w:rPr>
                    <w:t>DirectSingle</w:t>
                  </w:r>
                  <w:r><w:t>PlainAgain</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingUnderline</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r><w:t>TableUnderline</w:t></w:r>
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
                <w:r><w:t>HeaderUnderline</w:t></w:r>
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
                    <w:rPr><w:u w:val="dashLong" w:themeColor="accent2"/></w:rPr>
                    <w:t>FootnoteUnderline</w:t>
                  </w:r>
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
        /// Создаёт автономный DOCX ZIP для проверки наследования
        /// и рендеринга underline в body/header/footnote stories.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml,
            string? theme = themeXml)
        {
            var path = Path.Combine(directory, name);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Добавляет XML entry с UTF-8 кодировкой без BOM.
            /// </summary>
            void AddPart(string name, string text)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(name).Open(),
                    new UTF8Encoding(false));
                writer.Write(text);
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

        var path = CreateDocx("docx-run-underline.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        /// <summary>
        /// Находит основной абзац, содержащий текст заданного
        /// inline, исключая таблицы и дополнительные stories.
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
        /// Проверяет эффективный тип линии, цвет, семантический
        /// признак underline и сохранённое run formatting.
        /// </summary>
        void AssertUnderline(
            DocumentInline inline,
            string? kind,
            string? color,
            bool enabled,
            string scenario)
        {
            Assert(
                inline.Underline == enabled &&
                inline.UnderlineFormatting?.Style == kind &&
                inline.UnderlineFormatting?.Color == color,
                $"DOCX {scenario}: ожидались kind={kind}, color={color}, " +
                $"enabled={enabled}, получены " +
                $"kind={inline.UnderlineFormatting?.Style}, " +
                $"color={inline.UnderlineFormatting?.Color}, " +
                $"enabled={inline.Underline}.");
        }

        AssertUnderline(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            "double", "#BFBFBF", true, "default paragraph style");

        AssertUnderline(
            Paragraph(model, "DocumentDefault").Inlines.Single(),
            "dotted", "#123456", true, "docDefaults only");

        var derived = Paragraph(model, "PlainOnePlainTwo");

        /// <summary>
        /// Находит оформленный inline по точному объединённому тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "PlainOne" or "PlainTwo"),
            "DOCX одинаковые runs объединяются при равном underline formatting.");

        AssertUnderline(Run("PlainOnePlainTwo"), "double", "#FF0000", true, "basedOn color-only");
        AssertUnderline(Run("Thick"), "thick", "#FF0000", true, "direct type retains inherited color");
        AssertUnderline(Run("ColorOnly"), "double", "#0011AA", true, "direct color retains inherited type");
        AssertUnderline(Run("ThemeTintPriority"), "wave", "#BFBFBF", true, "themeTint beats themeShade");
        AssertUnderline(Run("ThemeShade"), "dotted", "#404040", true, "themeShade alone");
        AssertUnderline(Run("ThemeOverAuto"), "single", "#336699", true, "themeColor overrides literal auto");
        AssertUnderline(Run("EmptyUnderline"), "double", "#FF0000", true, "empty underline inherits style and color");
        AssertUnderline(Run("None"), "none", "#FF0000", false, "direct none");
        AssertUnderline(Run("CharBase"), "wave", "#0000FF", true, "character style");
        AssertUnderline(Run("CharDerived"), "wave", "#00AA44", true, "character basedOn independent color");
        AssertUnderline(Run("CharNone"), "none", "#FF0000", false, "character style none");
        AssertUnderline(Run("AutoColor"), "double", "auto", true, "explicit auto color");
        AssertUnderline(Run("LiteralFallback"), "dash", "#ABCDEF", true, "themeColor none literal fallback");
        AssertUnderline(Run("Words Example"), "words", "#FF0000", true, "words only semantics");
        AssertUnderline(Run("DirectSingle"), "single", "#FF0000", true, "direct single type");
        AssertUnderline(Run("PlainAgain"), "double", "#FF0000", true, "run after direct overrides");

        var heading = Paragraph(model, "HeadingUnderline");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic anchor.");
        AssertUnderline(
            heading.Inlines.Single(),
            "double", "#FF0000", true, "heading basedOn");

        var tableParagraph = model.Blocks.OfType<DocumentTable>().Single()
            .Rows[0].Cells[0].Blocks.OfType<DocumentParagraph>().Single();
        AssertUnderline(
            tableParagraph.Inlines.Single(),
            "double", "#FF0000", true, "table cell");

        var header = model.Blocks.OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>().Single();
        AssertUnderline(
            header.Inlines.Single(),
            "double", "#FF0000", true, "header");

        var footnote = model.Blocks.OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote);
        AssertUnderline(
            footnote.Inlines.Single(),
            "dashLong", "#336699", true, "footnote theme color");

        var html = DocumentHtmlRenderer.Render(model, CreateRenderTheme());
        AssertContains(
            html,
            "text-decoration-line:underline;text-decoration-style:double;text-decoration-color:#FF0000;",
            "DOCX derived style underline CSS");
        AssertContains(
            html,
            "text-decoration-line:underline;text-decoration-style:solid;text-decoration-color:#FF0000;text-decoration-thickness:2.5px;",
            "DOCX thick underline CSS");
        AssertContains(
            html,
            "text-decoration-line:none;",
            "DOCX underline none CSS");
        AssertContains(
            html,
            "text-decoration-style:wavy;text-decoration-color:#BFBFBF;",
            "DOCX wavy theme underline CSS");
        AssertContains(
            html,
            "data-underline-style=\"words\"",
            "DOCX words underline source metadata");
        AssertContains(
            html,
            "data-underline-color=\"auto\"",
            "DOCX explicit auto source metadata");
        AssertContains(
            html,
            "data-underline-style=\"dashLong\"",
            "DOCX footnote line pattern source metadata");

        var reread = SupportedFormatRegistry.ReadDocument(path);
        AssertUnderline(
            Paragraph(reread, "PlainOnePlainTwo").Inlines.Single(inline =>
                inline.Text == "ThemeTintPriority"),
            "wave", "#BFBFBF", true, "repeatable theme color");

        var underlineTypes = new[]
        {
            "single", "words", "double", "thick", "dotted",
            "dottedHeavy", "dash", "dashedHeavy", "dashLong",
            "dashLongHeavy", "dotDash", "dashDotHeavy", "dotDotDash",
            "dashDotDotHeavy", "wave", "wavyHeavy", "wavyDouble",
            "none"
        };

        var paletteRuns = string.Join(
            "",
            underlineTypes.Select(style =>
                $"<w:r><w:rPr><w:u w:val=\"{style}\"/></w:rPr>" +
                $"<w:t>{style}</w:t></w:r>"));

        var paletteXml =
            $"""
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body><w:p>{paletteRuns}</w:p></w:body>
            </w:document>
            """;

        var palettePath = CreateDocx(
            "docx-run-underline-palette.docx",
            body: paletteXml,
            styles:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
                """);
        var paletteParagraph = SupportedFormatRegistry.ReadDocument(palettePath)
            .Blocks.OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.Inlines.Any(inline =>
                inline.Text == "single"));

        AssertEqual(
            underlineTypes.Length,
            paletteParagraph.Inlines.Count,
            "DOCX все ST_Underline виды должны сохранять разное форматирование.");

        foreach (var style in underlineTypes)
        {
            AssertUnderline(
                paletteParagraph.Inlines.Single(inline => inline.Text == style),
                style,
                null,
                style != "none",
                "underline palette " + style);
        }

        var paletteHtml = DocumentHtmlRenderer.Render(
            SupportedFormatRegistry.ReadDocument(palettePath),
            CreateRenderTheme());

        AssertContains(
            paletteHtml,
            "text-decoration-style:dotted;",
            "DOCX dotted underline");
        AssertContains(
            paletteHtml,
            "text-decoration-style:dashed;",
            "DOCX dash underline");
        AssertContains(
            paletteHtml,
            "text-decoration-style:wavy;",
            "DOCX wavy underline");
        AssertContains(
            paletteHtml,
            "data-underline-style=\"wavyDouble\"",
            "DOCX double wave source metadata");

        var colorOnlyPath = CreateDocx(
            "docx-run-underline-color-only.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p>
                      <w:r><w:rPr><w:u w:color="AABBCC"/></w:rPr><w:t>ColorWithoutStyle</w:t></w:r>
                    </w:p>
                  </w:body>
                </w:document>
                """,
            styles:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
                """);
        var colorOnlyDocument = SupportedFormatRegistry.ReadDocument(colorOnlyPath);
        AssertUnderline(
            Paragraph(colorOnlyDocument, "ColorWithoutStyle").Inlines.Single(),
            null, "#AABBCC", false, "color-only does not infer underline");
        AssertContains(
            DocumentHtmlRenderer.Render(colorOnlyDocument, CreateRenderTheme()),
            "<span data-underline-color=\"#AABBCC\">ColorWithoutStyle</span>",
            "DOCX color-only сохраняет metadata без CSS underline.");

        /// <summary>
        /// Проверяет, что повреждённый DOCX вызывает диагностическое
        /// исключение ожидаемого типа с явно указанным полем.
        /// </summary>
        void AssertInvalid(
            string name,
            string body,
            string styles,
            string? theme,
            Type type,
            string diagnostic)
        {
            var invalidPath = CreateDocx(name, body, styles, theme);
            Exception? failure = null;

            try
            {
                SupportedFormatRegistry.ReadDocument(invalidPath);
            }
            catch (Exception error)
            {
                failure = error;
            }

            Assert(
                failure != null &&
                failure.GetType() == type &&
                failure.Message.Contains(diagnostic, StringComparison.Ordinal),
                $"DOCX {name}: ожидается {type.Name} и {diagnostic}; фактически {failure}");
        }

        AssertInvalid(
            "docx-run-underline-unknown.docx",
            documentXml,
            stylesXml.Replace(
                """w:val="double" """.TrimEnd(),
                """w:val="unrecognized" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "w:val=unrecognized");

        AssertInvalid(
            "docx-run-underline-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:u w:val="dotted" w:color="123456"/>""",
                """<w:u w:val="dotted" w:color="123456"/><w:u w:val="double"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "повторный");

        AssertInvalid(
            "docx-run-underline-invalid-hex.docx",
            documentXml,
            stylesXml.Replace(
                """w:color="FF0000" """.TrimEnd(),
                """w:color="WXYZ12" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "w:rPr/w:u/w:color");

        AssertInvalid(
            "docx-run-underline-invalid-tint.docx",
            documentXml.Replace(
                """w:themeTint="80" w:themeShade="40" """.TrimEnd(),
                """w:themeTint="NOTHEX" w:themeShade="40" """.TrimEnd(),
                StringComparison.Ordinal),
            stylesXml,
            themeXml,
            typeof(InvalidDataException),
            "ST_UcharHexNumber");

        AssertInvalid(
            "docx-run-underline-missing-theme.docx",
            documentXml,
            stylesXml,
            null,
            typeof(InvalidDataException),
            "отсутствующий part");

        AssertInvalid(
            "docx-run-underline-unknown-theme.docx",
            documentXml,
            stylesXml.Replace(
                """w:themeColor="accent1" """.TrimEnd(),
                """w:themeColor="unknownSlot" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "unknownSlot");
    }
}
