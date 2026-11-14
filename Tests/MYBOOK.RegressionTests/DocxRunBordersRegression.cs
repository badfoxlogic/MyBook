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
    /// Проверяет DOCX w:rPr/w:bdr через docDefaults, paragraph/character
    /// styles с basedOn и direct run formatting. Проверяет ST_Border
    /// single/thick/double/dotted/dashed/nil/none, source attributes,
    /// color/themeTint, точный группирующий identity, nullable shadow/frame,
    /// CSS с заданным w:sz, отсутствие CSS для nil/none/unspecified size,
    /// вложенность с fitText, heading/table/header/footnote stories
    /// и явные ошибки malformed OOXML. Fixtures создаются без Books.
    /// </summary>
    private static void TestDocxRunBorders(string directory)
    {
        const string themeXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="RunBorders">
              <a:themeElements>
                <a:clrScheme name="RunBorders">
                  <a:dk1><a:srgbClr val="101010"/></a:dk1>
                  <a:lt1><a:srgbClr val="F0F0F0"/></a:lt1>
                  <a:dk2><a:srgbClr val="202020"/></a:dk2>
                  <a:lt2><a:srgbClr val="E0E0E0"/></a:lt2>
                  <a:accent1><a:srgbClr val="4F81BD"/></a:accent1>
                  <a:accent2><a:srgbClr val="112233"/></a:accent2>
                  <a:accent3><a:srgbClr val="334455"/></a:accent3>
                  <a:accent4><a:srgbClr val="445566"/></a:accent4>
                  <a:accent5><a:srgbClr val="556677"/></a:accent5>
                  <a:accent6><a:srgbClr val="667788"/></a:accent6>
                  <a:hlink><a:srgbClr val="123456"/></a:hlink>
                  <a:folHlink><a:srgbClr val="654321"/></a:folHlink>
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
                    <w:bdr w:val="single" w:sz="8" w:space="0"
                           w:color="auto" w:shadow="false" w:frame="0"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:bdr w:val="double" w:sz="16" w:space="1"
                         w:color="112233" w:shadow="on" w:frame="off"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Plain">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharTheme">
                <w:rPr>
                  <w:bdr w:val="single" w:sz="12" w:space="2"
                         w:color="FF0000" w:themeColor="accent1"
                         w:themeTint="99" w:shadow="true" w:frame="on"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharTheme"/>
                <w:rPr>
                  <w:bdr w:val="dotted" w:sz="4" w:space="0"
                         w:color="AA8800" w:shadow="0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharNil">
                <w:rPr><w:bdr w:val="nil"/></w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharNone">
                <w:rPr><w:bdr w:val="none"/></w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharNoSize">
                <w:rPr><w:bdr w:val="dashed" w:color="auto"/></w:rPr>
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
                  <w:pPr><w:pStyle w:val="Plain"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>Inherited</w:t></w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharTheme"/></w:rPr>
                    <w:t>ThemeBorder</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharDerived"/></w:rPr>
                    <w:t>CharacterDerived</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:bdr w:val="thick" w:sz="24" w:space="2"
                             w:color="FF00FF" w:shadow="1" w:frame="false"/>
                    </w:rPr>
                    <w:t>DirectThick</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:bdr w:val="dashed" w:sz="8" w:space="0"
                             w:color="123456"/>
                    </w:rPr>
                    <w:t>DashedBorder</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:bdr w:val="single" w:sz="8" w:space="0"
                             w:color="AA0000" w:themeColor="accent1"
                             w:themeTint="99" w:themeShade="FF"/>
                    </w:rPr>
                    <w:t>ShadeWins</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:bdr w:val="single" w:sz="8" w:space="0"
                             w:color="ABCDEF" w:themeColor="none"/>
                    </w:rPr>
                    <w:t>ThemeNoneFallback</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharNil"/></w:rPr>
                    <w:t>NilBorder</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharNone"/></w:rPr>
                    <w:t>NoneBorder</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharNoSize"/></w:rPr>
                    <w:t>NoWidth</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:bdr w:val="single" w:sz="97" w:space="0" w:color="112233"/></w:rPr>
                    <w:t>NonstandardWidth</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:bdr w:val="none" w:sz="18446744073709551615" w:space="18446744073709551615"/></w:rPr>
                    <w:t>UnsignedMaximums</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingBorder</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharTheme"/></w:rPr>
                          <w:t>TableBorder</w:t>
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
                <w:r><w:t>HeaderBorder</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharDerived"/></w:rPr>
                    <w:t>FootnoteBorder</w:t>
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
        /// Создаёт автономный DOCX с theme/relationship и опциональными
        /// header/footnote stories. Fixtures не читают пользовательские Books.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml,
            bool includeStories = true,
            bool includeTheme = true)
        {
            var path = Path.Combine(directory, name);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Добавляет UTF-8 XML part в DOCX без BOM.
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

            if (includeTheme)
            {
                AddPart("word/theme/theme1.xml", themeXml);
            }

            if (includeStories)
            {
                AddPart("word/header1.xml", headerXml);
                AddPart("word/footnotes.xml", footnotesXml);
            }

            if (includeTheme || includeStories)
            {
                var relationships = relationshipsXml;

                if (!includeTheme)
                {
                    relationships = relationships.Replace(
                        """
                          <Relationship Id="rIdTheme"
                                        Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme"
                                        Target="theme/theme1.xml"/>
                        """,
                        string.Empty,
                        StringComparison.Ordinal);
                }

                if (!includeStories)
                {
                    relationships = relationships.Replace(
                        """
                          <Relationship Id="rIdHeader"
                                        Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header"
                                        Target="header1.xml"/>
                        """,
                        string.Empty,
                        StringComparison.Ordinal);
                }

                AddPart("word/_rels/document.xml.rels", relationships);
            }

            return path;
        }

        /// <summary>
        /// Возвращает один основной абзац с указанным run text.
        /// </summary>
        DocumentParagraph Paragraph(
            DocumentModel model,
            string text)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline =>
                        inline.Text == text));
        }

        /// <summary>
        /// Проверяет полный source и resolved CT_Border record run.
        /// </summary>
        void AssertBorder(
            DocumentInline inline,
            DocumentRunBorder? border,
            string scenario)
        {
            Assert(
                Equals(inline.RunBorder, border),
                $"DOCX {scenario}: ожидалась граница {border}, получено {inline.RunBorder}.");
        }

        var baseBorder = new DocumentRunBorder(
            "double", 16, 1, "112233",
            null, null, null, true, false, "#112233");
        var defaultsBorder = new DocumentRunBorder(
            "single", 8, 0, "auto",
            null, null, null, false, false, null);
        var themeBorder = new DocumentRunBorder(
            "single", 12, 2, "FF0000",
            "accent1", "99", null, true, true, "#95B3D7");
        var derivedBorder = new DocumentRunBorder(
            "dotted", 4, 0, "AA8800",
            null, null, null, false, null, "#AA8800");
        var thickBorder = new DocumentRunBorder(
            "thick", 24, 2, "FF00FF",
            null, null, null, true, false, "#FF00FF");
        var nilBorder = new DocumentRunBorder(
            "nil", null, null, null,
            null, null, null, null, null, null);
        var noneBorder = new DocumentRunBorder(
            "none", null, null, null,
            null, null, null, null, null, null);
        var noWidthBorder = new DocumentRunBorder(
            "dashed", null, null, "auto",
            null, null, null, null, null, null);

        var path = CreateDocx("docx-run-border.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertBorder(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            baseBorder,
            "default paragraph style");

        AssertBorder(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            defaultsBorder,
            "document run defaults");

        var derived = Paragraph(model, "Inherited");

        /// <summary>
        /// Возвращает конкретный inline из Derived paragraph по тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertBorder(Run("Inherited"), baseBorder, "paragraph basedOn");
        AssertBorder(Run("ThemeBorder"), themeBorder, "character style theme tint");
        AssertBorder(Run("CharacterDerived"), derivedBorder, "character basedOn whole override");
        AssertBorder(Run("DirectThick"), thickBorder, "direct thick border");
        AssertBorder(
            Run("DashedBorder"),
            new DocumentRunBorder(
                "dashed", 8, 0, "123456",
                null, null, null, null, null, "#123456"),
            "direct dashed border");
        AssertBorder(
            Run("ShadeWins"),
            new DocumentRunBorder(
                "single", 8, 0, "AA0000",
                "accent1", "99", "FF", null, null, "#4F81BD"),
            "themeShade takes priority over themeTint");
        AssertBorder(
            Run("ThemeNoneFallback"),
            new DocumentRunBorder(
                "single", 8, 0, "ABCDEF",
                "none", null, null, null, null, "#ABCDEF"),
            "themeColor none uses literal RGB");
        AssertBorder(Run("NilBorder"), nilBorder, "nil border reset");
        AssertBorder(Run("NoneBorder"), noneBorder, "none border reset");
        AssertBorder(Run("NoWidth"), noWidthBorder, "missing optional w:sz");
        AssertBorder(
            Run("NonstandardWidth"),
            new DocumentRunBorder(
                "single", 97, 0, "112233",
                null, null, null, null, null, "#112233"),
            "width outside 2..96 stays in source model");
        AssertBorder(
            Run("UnsignedMaximums"),
            new DocumentRunBorder(
                "none", ulong.MaxValue, ulong.MaxValue, null,
                null, null, null, null, null, null),
            "ST_UnsignedDecimalNumber full 64-bit source range");
        AssertBorder(Run("AfterFormatting"), baseBorder, "later paragraph run");

        var heading = Paragraph(model, "HeadingBorder");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX border heading сохраняет synthetic anchor.");
        AssertBorder(
            heading.Inlines.Single(),
            baseBorder,
            "heading paragraph style");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertBorder(
            tableInline,
            themeBorder,
            "table cell character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region =>
                region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertBorder(
            headerInline,
            baseBorder,
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertBorder(
            footnoteInline,
            derivedBorder,
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "data-run-border-style=\"single\" data-run-border-size-eighth-points=\"12\" data-run-border-space-points=\"2\" data-run-border-literal-color=\"FF0000\" data-run-border-theme-color=\"accent1\" data-run-border-theme-tint=\"99\" data-run-border-color=\"#95B3D7\" data-run-border-shadow=\"true\" data-run-border-frame=\"true\" style=\"border:1.5pt solid #95B3D7;padding:2pt;\"",
            "DOCX theme border metadata and CSS");

        AssertContains(
            html,
            "data-run-border-style=\"double\" data-run-border-size-eighth-points=\"16\" data-run-border-space-points=\"1\" data-run-border-literal-color=\"112233\" data-run-border-color=\"#112233\" data-run-border-shadow=\"true\" data-run-border-frame=\"false\" style=\"border:2pt double #112233;padding:1pt;\"",
            "DOCX double border CSS");

        AssertContains(
            html,
            "data-run-border-style=\"single\" data-run-border-size-eighth-points=\"8\" data-run-border-space-points=\"0\" data-run-border-literal-color=\"auto\" data-run-border-shadow=\"false\" data-run-border-frame=\"false\" style=\"border:1pt solid currentColor;\"",
            "DOCX automatic color uses CSS currentColor");

        AssertContains(
            html,
            "data-run-border-style=\"dashed\" data-run-border-size-eighth-points=\"8\" data-run-border-space-points=\"0\" data-run-border-literal-color=\"123456\" data-run-border-color=\"#123456\" style=\"border:1pt dashed #123456;\"",
            "DOCX dashed border CSS");

        AssertContains(
            html,
            "data-run-border-theme-shade=\"FF\" data-run-border-color=\"#4F81BD\"",
            "DOCX theme shade wins over tint without losing source attributes");

        AssertContains(
            html,
            "data-run-border-theme-color=\"none\" data-run-border-color=\"#ABCDEF\"",
            "DOCX theme none resolves literal fallback");

        AssertContains(
            html,
            "data-run-border-style=\"dotted\" data-run-border-size-eighth-points=\"4\" data-run-border-space-points=\"0\" data-run-border-literal-color=\"AA8800\" data-run-border-color=\"#AA8800\" data-run-border-shadow=\"false\" style=\"border:0.5pt dotted #AA8800;\"",
            "DOCX dotted border CSS");

        AssertContains(
            html,
            "data-run-border-style=\"dashed\" data-run-border-literal-color=\"auto\">NoWidth</span>",
            "DOCX absent size preserves metadata without guessed CSS thickness");

        AssertContains(
            html,
            "data-run-border-style=\"single\" data-run-border-size-eighth-points=\"97\" data-run-border-space-points=\"0\" data-run-border-literal-color=\"112233\" data-run-border-color=\"#112233\">NonstandardWidth</span>",
            "DOCX out-of-range width remains metadata-only");

        AssertContains(
            html,
            "data-run-border-style=\"none\" data-run-border-size-eighth-points=\"18446744073709551615\" data-run-border-space-points=\"18446744073709551615\">UnsignedMaximums</span>",
            "DOCX unsigned 64-bit border measures preserve exact source values");

        AssertContains(
            html,
            "data-run-border-style=\"nil\">NilBorder</span>",
            "DOCX nil border reset remains in HTML");

        AssertContains(
            html,
            "data-run-border-style=\"none\">NoneBorder</span>",
            "DOCX none border reset remains in HTML");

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
                    <w:rPr>
                      <w:bdr w:val="single" w:sz="8" w:space="0" w:color="112233"/>
                    </w:rPr>
                    <w:t>First</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:b/>
                      <w:bdr w:color="112233" w:space="0" w:sz="8" w:val="single"/>
                    </w:rPr>
                    <w:t>Second</w:t>
                  </w:r>
                  <w:r><w:t>Break</w:t></w:r>
                  <w:r>
                    <w:rPr>
                      <w:bdr w:val="single" w:sz="8" w:space="0" w:color="112233"/>
                    </w:rPr>
                    <w:t>Third</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:bdr w:val="single" w:sz="8" w:space="0" w:themeColor="accent2"/>
                    </w:rPr>
                    <w:t>ThemeSameRgb</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:bdr w:val="nil"/></w:rPr>
                    <w:t>Nil</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:bdr w:val="none"/></w:rPr>
                    <w:t>None</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:fitText w:val="960" w:id="7"/>
                      <w:bdr w:val="single" w:sz="8" w:space="0" w:color="112233"/>
                    </w:rPr>
                    <w:t>FitLiteral</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:fitText w:val="960" w:id="7"/>
                      <w:bdr w:val="single" w:sz="8" w:space="0" w:themeColor="accent2"/>
                    </w:rPr>
                    <w:t>FitTheme</w:t>
                  </w:r>
                </w:p>
              </w:body>
            </w:document>
            """;

        var groupPath = CreateDocx(
            "docx-run-border-groups.docx",
            body: groupDocument,
            styles: groupStyles,
            includeStories: false);
        var groupModel = SupportedFormatRegistry.ReadDocument(groupPath);
        var groupParagraph = Paragraph(groupModel, "First");

        Assert(
            groupParagraph.Inlines.Count == 9,
            "DOCX bordered run boundaries сохраняются независимо от одинакового оформления.");

        AssertBorder(
            groupParagraph.Inlines[3],
            new DocumentRunBorder(
                "single", 8, 0, "112233",
                null, null, null, null, null, "#112233"),
            "literal source group");

        AssertBorder(
            groupParagraph.Inlines[4],
            new DocumentRunBorder(
                "single", 8, 0, null,
                "accent2", null, null, null, null, "#112233"),
            "different source but equal resolved RGB");

        var groupHtml = DocumentHtmlRenderer.Render(
            groupModel,
            CreateRenderTheme());

        /// <summary>
        /// Считает точные неперекрывающиеся HTML-фрагменты.
        /// </summary>
        int CountOccurrences(string value, string fragment)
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

        AssertContains(
            groupHtml,
            "data-run-border-color=\"#112233\" style=\"border:1pt solid #112233;\">First<strong>Second</strong></span>",
            "DOCX contiguous run borders share wrapper across bold formatting");

        Assert(
            CountOccurrences(
                groupHtml,
                "data-run-border-style=\"single\"") == 5,
            "DOCX border group breaks at an unbordered run and at different source attributes.");

        Assert(
            CountOccurrences(
                groupHtml,
                "data-run-border-style=\"nil\"") == 1 &&
            CountOccurrences(
                groupHtml,
                "data-run-border-style=\"none\"") == 1,
            "DOCX nil and none preserve separate resets.");

        Assert(
            CountOccurrences(
                groupHtml,
                "data-run-fit-text-width-twips=\"960\" data-run-fit-text-id=\"7\"") == 2,
            "DOCX nested fitText groups split at run border changes to keep HTML balanced.");

        AssertContains(
            groupHtml,
            "FitLiteral</span></span><span class=\"docx-run-border-group\"",
            "DOCX nested fitText closes before the outer border group.");

        var noBorderPath = CreateDocx(
            "docx-run-border-absent.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body><w:p><w:r><w:t>NoBorder</w:t></w:r></w:p></w:body>
                </w:document>
                """,
            styles: groupStyles,
            includeStories: false,
            includeTheme: false);

        AssertBorder(
            Paragraph(
                SupportedFormatRegistry.ReadDocument(noBorderPath),
                "NoBorder").Inlines.Single(),
            null,
            "unconfigured run border");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertBorder(
            Paragraph(repeated, "Inherited").Inlines.Single(inline =>
                inline.Text == "ThemeBorder"),
            themeBorder,
            "repeatable theme resolution");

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
                body: body,
                styles: styles,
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
                $"DOCX {fileName}: ожидались {exceptionType.Name} и {diagnostic}; получено {failure}");
        }

        AssertInvalid(
            "docx-run-border-missing-style.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "требует обязательный w:val");

        AssertInvalid(
            "docx-run-border-unknown-style.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr w:val="triple"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(NotSupportedException),
            "w:val=triple");

        AssertInvalid(
            "docx-run-border-invalid-size.docx",
            groupDocument.Replace(
                "w:sz=\"8\" w:space=\"0\" w:color=\"112233\"",
                "w:sz=\"bad\" w:space=\"0\" w:color=\"112233\"",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "недопустимый w:sz");

        AssertInvalid(
            "docx-run-border-zero-size.docx",
            groupDocument.Replace(
                "w:sz=\"8\" w:space=\"0\" w:color=\"112233\"",
                "w:sz=\"0\" w:space=\"0\" w:color=\"112233\"",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "недопустимый w:sz");

        AssertInvalid(
            "docx-run-border-negative-space.docx",
            groupDocument.Replace(
                "w:sz=\"8\" w:space=\"0\" w:color=\"112233\"",
                "w:sz=\"8\" w:space=\"-1\" w:color=\"112233\"",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "недопустимый w:space");

        AssertInvalid(
            "docx-run-border-invalid-color.docx",
            groupDocument.Replace(
                "w:sz=\"8\" w:space=\"0\" w:color=\"112233\"",
                "w:sz=\"8\" w:space=\"0\" w:color=\"GGGGGG\"",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "недопустимый RGB");

        AssertInvalid(
            "docx-run-border-invalid-shadow.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr w:val="nil" w:shadow="maybe"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "w:shadow");

        AssertInvalid(
            "docx-run-border-invalid-frame.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr w:val="nil" w:frame="maybe"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "w:frame");

        AssertInvalid(
            "docx-run-border-invalid-theme-tint.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr w:val="nil" w:themeColor="accent1" w:themeTint="BAD"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "ST_UcharHexNumber");

        AssertInvalid(
            "docx-run-border-shade-without-theme.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr w:val="nil" w:themeShade="80"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "tint/shade без theme color");

        AssertInvalid(
            "docx-run-border-duplicate.docx",
            groupDocument.Replace(
                """<w:bdr w:val="nil"/>""",
                """<w:bdr w:val="nil"/><w:bdr w:val="none"/>""",
                StringComparison.Ordinal),
            groupStyles,
            typeof(InvalidDataException),
            "повторный w:bdr");
    }
}
