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
    /// Проверяет подсветку w:rPr/w:highlight и заливку w:rPr/w:shd:
    /// named highlights, явное none, pattern/RGB/theme colors,
    /// каскад docDefaults/paragraph/character/direct, basedOn,
    /// приоритет highlight над shading, независимые source metadata,
    /// слияние runs, HTML/CSS и ошибки malformed OpenXML.
    /// Все fixtures создаются во временной директории без Books.
    /// </summary>
    private static void TestDocxRunHighlightShading(string directory)
    {
        const string themeXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="RunShading">
              <a:themeElements>
                <a:clrScheme name="RunShading">
                  <a:dk1><a:srgbClr val="101010"/></a:dk1>
                  <a:lt1><a:srgbClr val="FFFFFF"/></a:lt1>
                  <a:dk2><a:srgbClr val="222222"/></a:dk2>
                  <a:lt2><a:srgbClr val="DDDDDD"/></a:lt2>
                  <a:accent1><a:srgbClr val="112233"/></a:accent1>
                  <a:accent2><a:srgbClr val="808080"/></a:accent2>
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
                    <w:highlight w:val="yellow"/>
                    <w:shd w:val="clear" w:fill="E0E0E0"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:highlight w:val="darkGreen"/>
                  <w:shd w:val="pct20" w:color="00FF00" w:fill="F0F0F0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:shd w:val="solid" w:color="FAFAFA" w:themeColor="accent2"
                         w:themeTint="80" w:fill="111111" w:themeFill="accent3"
                         w:themeFillShade="80"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="NoRunShading">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr>
                  <w:highlight w:val="darkMagenta"/>
                  <w:shd w:val="pct50" w:color="FF0000" w:fill="FFFFFF"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w:highlight w:val="none"/>
                  <w:shd w:val="clear" w:fill="ABCDEF"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharInherited">
                <w:basedOn w:val="CharBase"/>
              </w:style>
            </w:styles>
            """;

        const string documentXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                        xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <w:body>
                <w:p><w:r><w:t>DefaultHighlight</w:t></w:r></w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="NoRunShading"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:highlight w:val="none"/></w:rPr>
                    <w:t>NoHighlight</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:highlight w:val="none"/>
                      <w:shd w:val="pct50" w:color="FF0000" w:fill="FFFFFF"/>
                    </w:rPr>
                    <w:t>Pattern</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:highlight w:val="red"/>
                      <w:shd w:val="pct25" w:color="00FF00" w:fill="0000FF"/>
                    </w:rPr>
                    <w:t>DirectRed</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:highlight w:val="none"/>
                      <w:shd w:val="nil"/>
                    </w:rPr>
                    <w:t>OverrideNone</w:t>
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
                    <w:rPr><w:rStyle w:val="CharInherited"/></w:rPr>
                    <w:t>CharInherited</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:highlight w:val="none"/>
                      <w:shd w:val="pct25" w:color="FF0000" w:themeColor="accent2"
                             w:themeTint="80" w:fill="000000" w:themeFill="accent3"
                             w:themeFillShade="80"/>
                    </w:rPr>
                    <w:t>ThemePattern</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:highlight w:val="none"/>
                      <w:shd w:val="thinDiagCross" w:color="0000FF" w:fill="FFFF00"/>
                    </w:rPr>
                    <w:t>LinePattern</w:t>
                  </w:r>
                  <w:r><w:t>AfterOverrides</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingHighlight</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r><w:t>CellHighlight</w:t></w:r>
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
                <w:r><w:t>HeaderHighlight</w:t></w:r>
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
                    <w:rPr><w:highlight w:val="none"/></w:rPr>
                    <w:t>FootnoteShading</w:t>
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
        /// Записывает самостоятельный DOCX ZIP с WordprocessingML
        /// document/styles/header/footnote и DrawingML Theme part.
        /// Null theme не создаёт запись theme1.xml в ZIP-пакете.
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
            /// Создаёт UTF-8 OpenXML part без BOM.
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

        /// <summary>
        /// Возвращает один абзац главного story по точному тексту
        /// составляющего inline.
        /// </summary>
        DocumentParagraph Paragraph(DocumentModel document, string text)
        {
            return document.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph => paragraph.Inlines.Any(inline =>
                    inline.Text == text));
        }

        /// <summary>
        /// Сравнивает цвета подсветки, нейтральный pattern и
        /// RGB-цвета foreground/background у отдельного inline.
        /// </summary>
        void AssertFormatting(
            DocumentInline inline,
            string? highlight,
            ushort? pattern,
            string? foreground,
            string? background,
            string scenario)
        {
            Assert(
                inline.HighlightColor == highlight &&
                inline.Shading?.Pattern == pattern &&
                inline.Shading?.ForegroundColor == foreground &&
                inline.Shading?.BackgroundColor == background,
                $"DOCX {scenario}: expected highlight={highlight}, pattern={pattern}, " +
                $"foreground={foreground}, background={background}; actual " +
                $"highlight={inline.HighlightColor}, pattern={inline.Shading?.Pattern}, " +
                $"foreground={inline.Shading?.ForegroundColor}, " +
                $"background={inline.Shading?.BackgroundColor}.");
        }

        var path = CreateDocx("docx-run-highlight-shading.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(model, "DefaultHighlight").Inlines.Single(),
            "#008000", 0x0004, "#00FF00", "#F0F0F0",
            "default paragraph style");

        AssertFormatting(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            "#FFFF00", 0x0000, null, "#E0E0E0",
            "document run defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline => inline.Text == "SameOne" ||
                                          inline.Text == "SameTwo") &&
            derived.Inlines.Count == 11,
            "DOCX одинаковые runs объединяются, разные shading/highlight остаются отдельными.");

        /// <summary>
        /// Возвращает один inline оформленного абзаца по тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertFormatting(
            Run("SameOneSameTwo"),
            "#008000", 0x0001, "#BFBFBF", "#202020",
            "derived style theme-shading and inherited highlight");
        AssertFormatting(
            Run("NoHighlight"),
            "none", 0x0001, "#BFBFBF", "#202020",
            "direct highlight none retains inherited shading");
        AssertFormatting(
            Run("Pattern"),
            "none", 0x0008, "#FF0000", "#FFFFFF",
            "direct percentage shading");
        AssertFormatting(
            Run("DirectRed"),
            "#FF0000", 0x0005, "#00FF00", "#0000FF",
            "highlight supersedes direct shading");
        AssertFormatting(
            Run("OverrideNone"),
            "none", 0x0000, null, null,
            "explicit shading nil resets inherited shading");
        AssertFormatting(
            Run("CharBase"),
            "#800080", 0x0008, "#FF0000", "#FFFFFF",
            "character style base shading");
        AssertFormatting(
            Run("CharDerived"),
            "none", 0x0000, null, "#ABCDEF",
            "character basedOn explicit highlight none and clear shading");
        AssertFormatting(
            Run("CharInherited"),
            "#800080", 0x0008, "#FF0000", "#FFFFFF",
            "character basedOn retains shading and highlight");
        AssertFormatting(
            Run("ThemePattern"),
            "none", 0x0005, "#BFBFBF", "#202020",
            "foreground/background theme tint/shade");
        AssertFormatting(
            Run("LinePattern"),
            "none", 0x0019, "#0000FF", "#FFFF00",
            "run thin diagonal cross pattern");
        AssertFormatting(
            Run("AfterOverrides"),
            "#008000", 0x0001, "#BFBFBF", "#202020",
            "subsequent run retains paragraph style");

        var heading = Paragraph(model, "HeadingHighlight");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1" &&
            heading.Inlines.Single().HighlightColor == "#008000",
            "DOCX heading synthetic anchor должен сохранять run highlight.");

        var table = model.Blocks.OfType<DocumentTable>().Single();
        AssertFormatting(
            table.Rows[0].Cells[0].Blocks
                .OfType<DocumentParagraph>().Single().Inlines.Single(),
            "#008000", 0x0001, "#BFBFBF", "#202020",
            "table cell paragraph");

        var header = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single();

        AssertFormatting(
            header.Inlines.Single(),
            "#008000", 0x0001, "#BFBFBF", "#202020",
            "header paragraph");

        var footnote = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote);

        AssertFormatting(
            footnote.Inlines.Single(),
            "none", 0x0001, "#BFBFBF", "#202020",
            "footnote highlighting none reveals run shading");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "background-color:#008000;",
            "DOCX inherited highlight CSS");
        AssertContains(
            html,
            "background-color:#BFBFBF;",
            "DOCX highlight none reveals solid theme shading");
        AssertContains(
            html,
            "background-image:linear-gradient(rgba(255,0,0,0.5)",
            "DOCX run shading pct50 gradient CSS");
        AssertContains(
            html,
            "background-color:#FF0000;",
            "DOCX direct highlight red CSS");
        AssertContains(
            html,
            "background-color:#ABCDEF;",
            "DOCX character basedOn shading CSS");
        AssertContains(
            html,
            "data-run-highlight=\"none\"",
            "DOCX explicit highlight none metadata");
        AssertContains(
            html,
            "data-run-shading-pattern=\"5\"",
            "DOCX run shading percentage metadata");
        AssertContains(
            html,
            "repeating-linear-gradient(45deg,",
            "DOCX run shading thinDiagCross CSS");
        AssertContains(
            html,
            "data-run-shading-foreground=\"#BFBFBF\"",
            "DOCX theme foreground metadata");
        AssertContains(
            html,
            "data-run-shading-background=\"#202020\"",
            "DOCX theme background metadata");

        var reread = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(reread, "SameOneSameTwo").Inlines.Single(inline =>
                inline.Text == "ThemePattern"),
            "none", 0x0005, "#BFBFBF", "#202020",
            "repeatable run theme shading");

        var namedColors = new (string Name, string? Css)[]
        {
            ("none", "none"),
            ("black", "#000000"),
            ("blue", "#0000FF"),
            ("cyan", "#00FFFF"),
            ("green", "#00FF00"),
            ("magenta", "#FF00FF"),
            ("red", "#FF0000"),
            ("yellow", "#FFFF00"),
            ("white", "#FFFFFF"),
            ("darkBlue", "#000080"),
            ("darkCyan", "#008080"),
            ("darkGreen", "#008000"),
            ("darkMagenta", "#800080"),
            ("darkRed", "#800000"),
            ("darkYellow", "#808000"),
            ("darkGray", "#808080"),
            ("lightGray", "#C0C0C0")
        };

        var paletteRuns = string.Join(
            "",
            namedColors.Select(color =>
                $"<w:r><w:rPr><w:highlight w:val=\"{color.Name}\"/></w:rPr>" +
                $"<w:t>{color.Name}</w:t></w:r>"));

        var paletteXml =
            $"""
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body><w:p>{paletteRuns}</w:p></w:body>
            </w:document>
            """;

        var palettePath = CreateDocx(
            "docx-run-highlight-palette.docx",
            body: paletteXml);
        var paletteParagraph = SupportedFormatRegistry.ReadDocument(palettePath)
            .Blocks.OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.Inlines.Any(inline =>
                inline.Text == "none"));

        foreach (var color in namedColors)
        {
            Assert(
                paletteParagraph.Inlines.Single(inline =>
                    inline.Text == color.Name).HighlightColor == color.Css,
                $"DOCX highlight palette {color.Name} должен возвращать {color.Css}.");
        }

        /// <summary>
        /// Создаёт вариант повреждённого DOCX и сопоставляет
        /// диагностический тип исключения и сообщение.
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
                $"DOCX {name}: ожидается {type.Name} и {diagnostic}, фактически: {failure}");
        }

        AssertInvalid(
            "docx-run-highlight-missing-val.docx",
            documentXml,
            stylesXml.Replace(
                """<w:highlight w:val="yellow"/>""",
                """<w:highlight/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "обязательный w:val");

        AssertInvalid(
            "docx-run-highlight-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:highlight w:val="yellow"/>""",
                """<w:highlight w:val="yellow"/><w:highlight w:val="red"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "повторный w:highlight");

        AssertInvalid(
            "docx-run-shading-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:shd w:val="clear" w:fill="E0E0E0"/>""",
                """<w:shd w:val="clear" w:fill="E0E0E0"/><w:shd w:val="nil"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "повторный");

        AssertInvalid(
            "docx-run-highlight-unknown.docx",
            documentXml,
            stylesXml.Replace(
                """<w:highlight w:val="darkGreen"/>""",
                """<w:highlight w:val="ultraviolet"/>""",
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "ultraviolet");

        AssertInvalid(
            "docx-run-shading-invalid-rgb.docx",
            documentXml,
            stylesXml.Replace(
                """w:fill="E0E0E0" """.TrimEnd(),
                """w:fill="GH1234" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(InvalidDataException),
            "w:shd/w:fill");

        AssertInvalid(
            "docx-run-shading-unknown-pattern.docx",
            documentXml,
            stylesXml.Replace(
                """w:val="pct20" """.TrimEnd(),
                """w:val="randomPattern" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "randomPattern");

        AssertInvalid(
            "docx-run-shading-missing-theme.docx",
            documentXml,
            stylesXml,
            null,
            typeof(InvalidDataException),
            "отсутствующий part");

        AssertInvalid(
            "docx-run-shading-unsupported-theme.docx",
            documentXml,
            stylesXml.Replace(
                """w:themeFill="accent3" """.TrimEnd(),
                """w:themeFill="rainbow" """.TrimEnd(),
                StringComparison.Ordinal),
            themeXml,
            typeof(NotSupportedException),
            "rainbow");
    }
}
