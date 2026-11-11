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
    /// Проверяет тематические и literal цвета DOCX text runs через
    /// docDefaults/rPrDefault, default/explicit paragraph styles,
    /// character styles с basedOn и прямое w:rPr/w:color.
    /// Проверяет приоритет themeColor/themeTint/themeShade, поддержку
    /// settings.xml clrSchemeMapping, явный w:val="auto", независимые
    /// цвета соседних inlines, их слияние при совпадении оформления,
    /// HTML/CSS, заголовки, таблицы, headers/footnotes и диагностику
    /// повреждённых или неподдерживаемых color declarations.
    /// Все DOCX fixtures создаются во временной директории.
    /// </summary>
    private static void TestDocxRunThemeColors(string directory)
    {
        const string themeXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="RunColors">
              <a:themeElements>
                <a:clrScheme name="RunColors">
                  <a:dk1><a:sysClr val="windowText" lastClr="101010"/></a:dk1>
                  <a:lt1><a:srgbClr val="EFEFEF"/></a:lt1>
                  <a:dk2><a:srgbClr val="223344"/></a:dk2>
                  <a:lt2><a:srgbClr val="DDDDDD"/></a:lt2>
                  <a:accent1><a:srgbClr val="808080"/></a:accent1>
                  <a:accent2><a:srgbClr val="112233"/></a:accent2>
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

        const string settingsXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:settings xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:clrSchemeMapping w:t1="light1" w:accent2="accent3"/>
            </w:settings>
            """;

        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:color w:val="FF00FF" w:themeColor="accent1"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:color w:val="CCDD11" w:themeColor="accent2"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:color w:val="AABBCC" w:themeColor="accent1" w:themeTint="80"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Independent">
                <w:rPr>
                  <w:color w:themeColor="text1"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="paragraph" w:styleId="NoRunColor">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterBase">
                <w:rPr>
                  <w:color w:val="00FFFF" w:themeColor="accent5"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterDerived">
                <w:basedOn w:val="CharacterBase"/>
                <w:rPr>
                  <w:color w:val="001122" w:themeColor="accent6" w:themeTint="80"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterInherited">
                <w:basedOn w:val="CharacterBase"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharacterAuto">
                <w:rPr>
                  <w:color w:val="auto"/>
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
                <w:p><w:r><w:t>DefaultColor</w:t></w:r></w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>DerivedOne</w:t></w:r>
                  <w:r><w:t>DerivedTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterBase"/></w:rPr>
                    <w:t>CharBase</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterDerived"/></w:rPr>
                    <w:t>CharDerived</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rStyle w:val="CharacterBase"/>
                      <w:color w:val="00AA44"/>
                    </w:rPr>
                    <w:t>DirectRGB</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:themeColor="accent4" w:themeShade="80"/></w:rPr>
                    <w:t>DirectTheme</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:val="auto"/></w:rPr>
                    <w:t>ResetAuto</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:val="auto"/></w:rPr>
                    <w:t>ResetAutoTwo</w:t>
                  </w:r>
                  <w:r><w:t>AfterReset</w:t></w:r>
                  <w:r>
                    <w:rPr><w:color w:val="abcdef" w:themeColor="none"/></w:rPr>
                    <w:t>ThemeNone</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:val="auto" w:themeColor="accent1"/></w:rPr>
                    <w:t>ThemeOverAuto</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterAuto"/></w:rPr>
                    <w:t>CharacterAuto</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharacterInherited"/></w:rPr>
                    <w:t>CharacterInherited</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:themeColor="accent4"/></w:rPr>
                    <w:t>NoLiteralTheme</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:val="123456" w:themeColor="accent5" w:themeShade="80"/></w:rPr>
                    <w:t>BlueShade</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:color w:val="123456" w:themeColor="accent6" w:themeTint="80"/></w:rPr>
                    <w:t>RedTint</w:t>
                  </w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Independent"/></w:pPr>
                  <w:r><w:t>IndependentColor</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingColor</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="NoRunColor"/></w:pPr>
                  <w:r><w:t>DocDefaultOnly</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:color w:val="00FF00" w:themeColor="accent4" w:themeShade="80"/></w:rPr>
                          <w:t>TableGreen</w:t>
                        </w:r>
                        <w:r><w:t>TableInherited</w:t></w:r>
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
                <w:r><w:t>HeaderColor</w:t></w:r>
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
                    <w:rPr><w:color w:themeColor="followedHyperlink"/></w:rPr>
                    <w:t>FootnoteColor</w:t>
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
              <Relationship Id="rIdSettings"
                            Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/settings"
                            Target="settings.xml"/>
              <Relationship Id="rIdHeader"
                            Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header"
                            Target="header1.xml"/>
            </Relationships>
            """;

        /// <summary>
        /// Создаёт самостоятельный DOCX с основным XML, стилями,
        /// DrawingML темой, settings, header и footnote stories.
        /// Отсутствующая theme/settings часть задаётся через null.
        /// </summary>
        string CreateDocx(
            string fileName,
            string body = documentXml,
            string styles = stylesXml,
            string? theme = themeXml,
            string? settings = settingsXml,
            string relationships = relationshipsXml)
        {
            var path = Path.Combine(
                directory,
                fileName);

            using var archive = ZipFile.Open(
                path,
                ZipArchiveMode.Create);

            /// <summary>
            /// Создаёт OpenXML ZIP entry с UTF-8 кодировкой без BOM.
            /// </summary>
            void AddPart(string name, string value)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(name).Open(),
                    new UTF8Encoding(false));
                writer.Write(value);
            }

            AddPart("word/document.xml", body);
            AddPart("word/styles.xml", styles);

            if (theme != null)
            {
                AddPart("word/theme/theme1.xml", theme);
            }

            if (settings != null)
            {
                AddPart("word/settings.xml", settings);
            }

            AddPart("word/header1.xml", headerXml);
            AddPart("word/footnotes.xml", footnotesXml);
            AddPart("word/_rels/document.xml.rels", relationships);

            return path;
        }

        /// <summary>
        /// Проверяет точный рассчитанный цвет inline, выбирая его
        /// из указанного DocumentParagraph по тексту.
        /// </summary>
        void AssertColor(
            DocumentParagraph paragraph,
            string text,
            string? expectedColor,
            string scenario)
        {
            var inline = paragraph.Inlines.Single(inline => inline.Text == text);

            Assert(
                string.Equals(
                    expectedColor,
                    inline.TextColor,
                    StringComparison.Ordinal),
                $"DOCX {scenario}: ожидается {expectedColor ?? "<null>"}, получено {inline.TextColor ?? "<null>"}.");
        }

        var path = CreateDocx("docx-run-theme-colors.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        /// <summary>
        /// Выбирает абзац основного документа по exact inline text.
        /// </summary>
        DocumentParagraph Paragraph(string text)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline =>
                        inline.Text == text));
        }

        AssertColor(
            Paragraph("DefaultColor"),
            "DefaultColor",
            "#404040",
            "default paragraph style over docDefaults");

        var derived = Paragraph("DerivedOneDerivedTwo");

        AssertEqual(
            14,
            derived.Inlines.Count,
            "DOCX одинаковые цвета объединяются, разные цвета остаются отдельными inlines.");

        AssertColor(derived, "DerivedOneDerivedTwo", "#BFBFBF", "basedOn paragraph style");
        AssertColor(derived, "CharBase", "#0000FF", "character style");
        AssertColor(derived, "CharDerived", "#FF7F7F", "character style basedOn");
        AssertColor(derived, "DirectRGB", "#00AA44", "direct RGB overrides character style");
        AssertColor(derived, "DirectTheme", "#008000", "direct themeShade");
        AssertColor(derived, "ResetAutoResetAutoTwo", null, "direct auto clears inherited color");
        AssertColor(derived, "AfterReset", "#BFBFBF", "inherited color after auto");
        AssertColor(derived, "ThemeNone", "#ABCDEF", "themeColor=none literal fallback");
        AssertColor(derived, "ThemeOverAuto", "#808080", "themeColor overrides literal auto");
        AssertColor(derived, "CharacterAuto", null, "character style explicit auto");
        AssertColor(derived, "CharacterInherited", "#0000FF", "character basedOn retains RGB");
        AssertColor(derived, "NoLiteralTheme", "#00FF00", "direct theme without w:val");
        AssertColor(derived, "BlueShade", "#000080", "blue themeShade preserves hue");
        AssertColor(derived, "RedTint", "#FF7F7F", "red themeTint preserves hue");

        AssertColor(
            Paragraph("IndependentColor"),
            "IndependentColor",
            "#EFEFEF",
            "independent paragraph style uses text1 mapping");

        AssertColor(
            Paragraph("DocDefaultOnly"),
            "DocDefaultOnly",
            "#808080",
            "document run defaults without paragraph run color");

        var heading = Paragraph("HeadingColor");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic anchor.");
        AssertColor(heading, "HeadingColor", "#BFBFBF", "heading basedOn run color");

        var tableParagraph = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single();

        AssertColor(tableParagraph, "TableGreen", "#008000", "cell direct theme");
        AssertColor(tableParagraph, "TableInherited", "#BFBFBF", "cell style color");

        var header = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks
            .OfType<DocumentParagraph>()
            .Single();

        AssertColor(header, "HeaderColor", "#BFBFBF", "header paragraph style");

        var footnote = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote);

        AssertColor(footnote, "FootnoteColor", "#993366", "footnote followedHyperlink");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "style=\"color:#BFBFBF;\">DerivedOneDerivedTwo</span>",
            "DOCX paragraph run themed CSS");
        AssertContains(
            html,
            "style=\"color:#FF7F7F;\">CharDerived</span>",
            "DOCX character run themed CSS");
        AssertContains(
            html,
            "style=\"color:#008000;\">DirectTheme</span>",
            "DOCX direct theme run CSS");
        AssertContains(
            html,
            "style=\"color:#00AA44;\">DirectRGB</span>",
            "DOCX direct literal run CSS");
        AssertContains(
            html,
            "style=\"color:#ABCDEF;\">ThemeNone</span>",
            "DOCX themeColor none literal CSS");
        AssertContains(
            html,
            "style=\"color:#993366;\">FootnoteColor</span>",
            "DOCX footnote themed CSS");

        Assert(
            !html.Contains(
                "style=\"color:#BFBFBF;\">ResetAuto",
                StringComparison.Ordinal) &&
            html.Contains(
                "ResetAutoResetAutoTwo",
                StringComparison.Ordinal),
            "DOCX w:color auto не должен создавать inherited CSS color.");

        var reread = SupportedFormatRegistry.ReadDocument(path);
        var rereadDerived = reread.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.Inlines.Any(inline =>
                inline.Text == "DerivedOneDerivedTwo"));

        AssertColor(
            rereadDerived,
            "CharDerived",
            "#FF7F7F",
            "repeatable character theme color");

        /// <summary>
        /// Проверяет точный тип исключения и диагностику для
        /// недопустимого run color XML и связанных theme parts.
        /// </summary>
        void AssertInvalid(
            string fileName,
            string body,
            string styles,
            string? theme,
            string relationships,
            Type exceptionType,
            string diagnostic)
        {
            var brokenPath = CreateDocx(
                fileName,
                body,
                styles,
                theme,
                settingsXml,
                relationships);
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
                $"DOCX {fileName}: ожидается {exceptionType.Name} и {diagnostic}. Фактически: {failure}");
        }

        AssertInvalid(
            "docx-run-invalid-rgb.docx",
            documentXml,
            stylesXml.Replace(
                """<w:color w:val="CCDD11" w:themeColor="accent2"/>""",
                """<w:color w:val="GGGGGG"/>""",
                StringComparison.Ordinal),
            themeXml,
            relationshipsXml,
            typeof(InvalidDataException),
            "w:rPr/w:color/w:val");

        AssertInvalid(
            "docx-run-empty-color.docx",
            documentXml,
            stylesXml.Replace(
                """<w:color w:val="00FFFF" w:themeColor="accent5"/>""",
                """<w:color/>""",
                StringComparison.Ordinal),
            themeXml,
            relationshipsXml,
            typeof(InvalidDataException),
            "не содержит RGB");

        AssertInvalid(
            "docx-run-unsupported-theme.docx",
            documentXml,
            stylesXml.Replace(
                """<w:color w:val="FF00FF" w:themeColor="accent1"/>""",
                """<w:color w:val="FF00FF" w:themeColor="unmapped"/>""",
                StringComparison.Ordinal),
            themeXml,
            relationshipsXml,
            typeof(NotSupportedException),
            "w:themeColor=unmapped");

        AssertInvalid(
            "docx-run-invalid-tint.docx",
            documentXml.Replace(
                """w:themeColor="accent6" w:themeTint="80" """.TrimEnd(),
                """w:themeColor="accent6" w:themeTint="bad" """.TrimEnd(),
                StringComparison.Ordinal),
            stylesXml,
            themeXml,
            relationshipsXml,
            typeof(InvalidDataException),
            "ST_UcharHexNumber");

        AssertInvalid(
            "docx-run-tint-without-theme.docx",
            documentXml.Replace(
                """<w:color w:val="00AA44"/>""",
                """<w:color w:val="00AA44" w:themeTint="80"/>""",
                StringComparison.Ordinal),
            stylesXml,
            themeXml,
            relationshipsXml,
            typeof(InvalidDataException),
            "без theme color");

        AssertInvalid(
            "docx-run-theme-no-part.docx",
            documentXml,
            stylesXml,
            null,
            relationshipsXml,
            typeof(InvalidDataException),
            "отсутствующий part");

        AssertInvalid(
            "docx-run-theme-no-relationship.docx",
            documentXml,
            stylesXml,
            themeXml,
            relationshipsXml.Replace(
                """officeDocument/2006/relationships/theme""",
                """officeDocument/2006/relationships/not-theme""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "отсутствующий Theme color slot");
    }
}
