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
    /// Проверяет DOCX w:vanish, w:webHidden и w:specVanish через
    /// docDefaults, paragraph/character styles с basedOn и direct w:rPr.
    /// Проверяет независимые OnOff resets, сохранение скрытого source text,
    /// WebView-скрытие vanish/webHidden, metadata-only specVanish для
    /// обычных текстовых runs, объединение соседних runs, heading/table/
    /// header/footnote stories и malformed/duplicate diagnostics.
    /// Fixtures создаются во временной директории без доступа к Books.
    /// </summary>
    private static void TestDocxRunHiddenText(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:vanish/>
                    <w:webHidden w:val="0"/>
                    <w:specVanish w:val="0"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:vanish w:val="0"/>
                  <w:webHidden/>
                  <w:specVanish/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:vanish/>
                  <w:webHidden w:val="0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="DefaultsOnly">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr>
                  <w:vanish/>
                  <w:webHidden/>
                  <w:specVanish w:val="0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w:vanish w:val="false"/>
                  <w:specVanish/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharVisible">
                <w:rPr>
                  <w:vanish w:val="off"/>
                  <w:webHidden w:val="0"/>
                  <w:specVanish w:val="false"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharSpecOnly">
                <w:rPr>
                  <w:vanish w:val="0"/>
                  <w:webHidden w:val="false"/>
                  <w:specVanish/>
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
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr>
                      <w:vanish w:val="0"/>
                      <w:webHidden w:val="0"/>
                      <w:specVanish w:val="0"/>
                    </w:rPr>
                    <w:t>DirectVisible</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:vanish w:val="0"/>
                      <w:webHidden/>
                      <w:specVanish w:val="0"/>
                    </w:rPr>
                    <w:t>DirectWebHidden</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:vanish w:val="0"/>
                      <w:webHidden w:val="0"/>
                      <w:specVanish/>
                    </w:rPr>
                    <w:t>DirectSpecOnly</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:vanish/>
                      <w:webHidden w:val="0"/>
                      <w:specVanish w:val="0"/>
                    </w:rPr>
                    <w:t>DirectVanish</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:vanish/>
                      <w:webHidden/>
                      <w:specVanish/>
                    </w:rPr>
                    <w:t>AllHiddenFlags</w:t>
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
                    <w:rPr><w:rStyle w:val="CharVisible"/></w:rPr>
                    <w:t>CharVisible</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharSpecOnly"/></w:rPr>
                    <w:t>CharSpecOnly</w:t>
                  </w:r>
                  <w:r><w:t>AfterHidden</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr>
                    <w:pStyle w:val="Heading1"/>
                    <w:rPr><w:specVanish w:val="0"/></w:rPr>
                  </w:pPr>
                  <w:r><w:t>HeadingHidden</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharVisible"/></w:rPr>
                          <w:t>TableVisible</w:t>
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
                <w:r><w:t>HeaderWebHidden</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharSpecOnly"/></w:rPr>
                    <w:t>FootnoteSpecOnly</w:t>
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
        /// Создаёт автономный DOCX ZIP с document/styles/header/footnotes
        /// для проверки hidden text formatting во всех поддерживаемых stories.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml)
        {
            var path = Path.Combine(directory, name);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Записывает один UTF-8 XML part без BOM.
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

            return path;
        }

        /// <summary>
        /// Возвращает основной абзац, содержащий указанный inline text.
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
        /// Сопоставляет три effective OOXML hidden flags.
        /// specVanish сохраняется независимо от визуального скрытия run.
        /// </summary>
        void AssertHidden(
            DocumentInline inline,
            bool vanish,
            bool webHidden,
            bool specVanish,
            string scenario)
        {
            Assert(
                inline.HiddenText == vanish &&
                inline.WebHidden == webHidden &&
                inline.SpecVanish == specVanish,
                $"DOCX {scenario}: ожидались vanish={vanish}, " +
                $"webHidden={webHidden}, specVanish={specVanish}; фактически " +
                $"vanish={inline.HiddenText}, webHidden={inline.WebHidden}, " +
                $"specVanish={inline.SpecVanish}.");
        }

        var path = CreateDocx("docx-run-hidden-text.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        var baseDefault = Paragraph(model, "BaseDefault");
        AssertHidden(
            baseDefault.Inlines.Single(),
            false, true, true,
            "default paragraph style");
        Assert(
            baseDefault.ParagraphMarkSpecVanish,
            "DOCX default paragraph style specVanish должен применяться к paragraph mark.");

        var documentDefaults = Paragraph(model, "DocumentDefaults");
        AssertHidden(
            documentDefaults.Inlines.Single(),
            true, false, false,
            "document run defaults");
        Assert(
            !documentDefaults.ParagraphMarkSpecVanish,
            "DOCX paragraph mark должен использовать false из document run defaults.");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "SameOne" or "SameTwo"),
            "DOCX одинаковые hidden flags объединяют соседние runs.");

        /// <summary>
        /// Выбирает inline из Derived-абзаца по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertHidden(Run("SameOneSameTwo"), true, false, true, "paragraph basedOn");
        AssertHidden(Run("DirectVisible"), false, false, false, "direct visible reset");
        AssertHidden(Run("DirectWebHidden"), false, true, false, "direct web hidden");
        AssertHidden(Run("DirectSpecOnly"), false, false, true, "direct specVanish only");
        AssertHidden(Run("DirectVanish"), true, false, false, "direct vanish");
        AssertHidden(Run("AllHiddenFlags"), true, true, true, "all source hidden flags");
        AssertHidden(Run("CharBase"), true, true, false, "character style base");
        AssertHidden(Run("CharDerived"), false, true, true, "character basedOn independent resets");
        AssertHidden(Run("CharVisible"), false, false, false, "character explicit visible reset");
        AssertHidden(Run("CharSpecOnly"), false, false, true, "character specVanish only");
        AssertHidden(Run("AfterHidden"), true, false, true, "later paragraph style");

        var heading = Paragraph(model, "HeadingHidden");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX hidden heading должен сохранять synthetic anchor.");
        AssertHidden(
            heading.Inlines.Single(),
            true, false, true,
            "heading style inheritance");
        Assert(
            !heading.ParagraphMarkSpecVanish,
            "DOCX direct w:pPr/w:rPr/w:specVanish=false должен сбрасывать inherited paragraph-mark flag.");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertHidden(
            tableInline,
            false, false, false,
            "table character style visible reset");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertHidden(
            headerInline,
            false, true, true,
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertHidden(
            footnoteInline,
            false, false, true,
            "footnote specVanish-only style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "[data-run-vanish=\"true\"],",
            "DOCX vanish CSS selector");
        AssertContains(
            html,
            "[data-run-web-hidden=\"true\"] {\n    display: none;",
            "DOCX webHidden CSS selector");
        AssertContains(
            html,
            "data-run-vanish=\"true\"",
            "DOCX vanish metadata");
        AssertContains(
            html,
            "data-run-web-hidden=\"true\"",
            "DOCX webHidden metadata");
        AssertContains(
            html,
            "data-run-spec-vanish=\"true\"",
            "DOCX specVanish metadata");
        AssertContains(
            html,
            "data-paragraph-mark-spec-vanish=\"true\"",
            "DOCX paragraph mark specVanish metadata");
        AssertContains(
            html,
            "data-run-vanish=\"true\" data-run-spec-vanish=\"true\">SameOneSameTwo</span>",
            "DOCX hidden source text remains in HTML");
        AssertContains(
            html,
            "<span data-run-spec-vanish=\"true\">DirectSpecOnly</span>",
            "DOCX specVanish-only run remains visible in HTML markup");
        Assert(
            !html.Contains(
                "[data-run-spec-vanish=\"true\"]",
                StringComparison.Ordinal),
            "DOCX specVanish не должен становиться CSS hide-selector для обычного run.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertHidden(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline => inline.Text == "CharDerived"),
            false, true, true,
            "repeatable character hidden cascade");

        /// <summary>
        /// Создаёт повреждённый DOCX и проверяет точный тип
        /// исключения вместе с диагностической подстрокой.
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
            "docx-run-vanish-invalid.docx",
            documentXml,
            stylesXml.Replace(
                """<w:vanish/>""",
                """<w:vanish w:val="sometimes"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:vanish");

        AssertInvalid(
            "docx-run-web-hidden-invalid.docx",
            documentXml,
            stylesXml.Replace(
                """<w:webHidden/>""",
                """<w:webHidden w:val="maybe"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:webHidden");

        AssertInvalid(
            "docx-run-spec-vanish-invalid.docx",
            documentXml,
            stylesXml.Replace(
                """<w:specVanish/>""",
                """<w:specVanish w:val="yes"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:specVanish");

        AssertInvalid(
            "docx-run-vanish-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:vanish/>""",
                """<w:vanish/><w:vanish w:val="0"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:vanish");

        AssertInvalid(
            "docx-run-web-hidden-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:webHidden w:val="0"/>""",
                """<w:webHidden w:val="0"/><w:webHidden/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:webHidden");

        AssertInvalid(
            "docx-paragraph-mark-spec-vanish-duplicate.docx",
            documentXml.Replace(
                """<w:rPr><w:specVanish w:val="0"/></w:rPr>""",
                """<w:rPr><w:specVanish w:val="0"/><w:specVanish/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:pPr/w:rPr");

        AssertInvalid(
            "docx-run-spec-vanish-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:specVanish w:val="0"/>""",
                """<w:specVanish w:val="0"/><w:specVanish/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:specVanish");
    }
}
