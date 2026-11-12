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
    /// Проверяет DOCX w:lang, w:noProof, w:snapToGrid и w:em через
    /// docDefaults, paragraph/character styles с basedOn и direct w:rPr.
    /// Три language slots наследуются независимо и сохраняются дословно.
    /// SnapToGrid различает null, true и false; noProof отображается как
    /// HTML spellcheck=false; emphasis сохраняет весь ST_Em и CSS approximation.
    /// Проверяются merge boundaries, heading/table/header/footnote stories,
    /// отсутствие эвристической language normalization и malformed diagnostics.
    /// Fixtures создаются во временной директории без доступа к Books.
    /// </summary>
    private static void TestDocxRunLanguageProofGridEmphasis(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:lang w:val="en-US" w:eastAsia="ja-JP" w:bidi="ar-SA"/>
                    <w:noProof w:val="0"/>
                    <w:snapToGrid/>
                    <w:em w:val="dot"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:lang w:val="fr-CA"/>
                  <w:noProof/>
                  <w:snapToGrid w:val="0"/>
                  <w:em w:val="circle"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:lang w:eastAsia="zh-CN" w:bidi="he-IL"/>
                  <w:noProof w:val="0"/>
                  <w:snapToGrid/>
                  <w:em w:val="comma"/>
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
                  <w:lang w:val="de-DE" w:bidi="fa-IR"/>
                  <w:noProof/>
                  <w:snapToGrid w:val="0"/>
                  <w:em w:val="underDot"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w:lang w:eastAsia="ko-KR"/>
                  <w:noProof w:val="false"/>
                  <w:snapToGrid/>
                  <w:em w:val="circle"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharNone">
                <w:rPr>
                  <w:lang w:val="custom-language-token"/>
                  <w:noProof w:val="0"/>
                  <w:snapToGrid w:val="off"/>
                  <w:em w:val="none"/>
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
                    <w:rPr><w:lang w:val="es-ES"/></w:rPr>
                    <w:t>DirectLatin</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:lang w:eastAsia="zh-TW"/></w:rPr>
                    <w:t>DirectEastAsia</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:lang w:bidi="ur-PK"/></w:rPr>
                    <w:t>DirectBidi</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:lang/></w:rPr>
                    <w:t>EmptyLanguageElement</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:noProof/></w:rPr>
                    <w:t>NoProofOn</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:snapToGrid w:val="0"/></w:rPr>
                    <w:t>SnapOff</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:em w:val="dot"/></w:rPr>
                    <w:t>DotEmphasis</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:em w:val="circle"/></w:rPr>
                    <w:t>CircleEmphasis</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:em w:val="underDot"/></w:rPr>
                    <w:t>UnderDotEmphasis</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:em w:val="none"/></w:rPr>
                    <w:t>NoEmphasis</w:t>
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
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingLanguage</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharNone"/></w:rPr>
                          <w:t>TableLanguage</w:t>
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
                <w:r><w:t>HeaderLanguage</w:t></w:r>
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
                    <w:t>FootnoteLanguage</w:t>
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
        /// для проверки language/proof/grid/emphasis formatting.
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
        DocumentParagraph Paragraph(DocumentModel document, string text)
        {
            return document.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline =>
                        inline.Text == text));
        }

        /// <summary>
        /// Проверяет три language slots, proof flag, nullable grid flag
        /// и exact ST_Em token одного effective run.
        /// </summary>
        void AssertFormatting(
            DocumentInline inline,
            string? language,
            string? eastAsia,
            string? bidi,
            bool noProof,
            bool? snapToGrid,
            string? emphasis,
            string scenario)
        {
            Assert(
                inline.Language == language &&
                inline.EastAsiaLanguage == eastAsia &&
                inline.BidiLanguage == bidi &&
                inline.NoProof == noProof &&
                inline.SnapToGrid == snapToGrid &&
                inline.EmphasisMark == emphasis,
                $"DOCX {scenario}: ожидались lang={language}, eastAsia={eastAsia}, " +
                $"bidi={bidi}, noProof={noProof}, snap={snapToGrid}, em={emphasis}; " +
                $"фактически lang={inline.Language}, eastAsia={inline.EastAsiaLanguage}, " +
                $"bidi={inline.BidiLanguage}, noProof={inline.NoProof}, " +
                $"snap={inline.SnapToGrid}, em={inline.EmphasisMark}.");
        }

        var path = CreateDocx("docx-run-language-proof-grid-emphasis.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            "fr-CA", "ja-JP", "ar-SA",
            true, false, "circle",
            "default paragraph style");

        AssertFormatting(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            "en-US", "ja-JP", "ar-SA",
            false, true, "dot",
            "document defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "SameOne" or "SameTwo"),
            "DOCX одинаковые language/proof/grid/emphasis свойства объединяют соседние runs.");

        /// <summary>
        /// Выбирает inline из Derived-абзаца по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertFormatting(
            Run("SameOneSameTwo"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "comma",
            "paragraph basedOn");
        AssertFormatting(
            Run("DirectLatin"),
            "es-ES", "zh-CN", "he-IL",
            false, true, "comma",
            "direct Latin language only");
        AssertFormatting(
            Run("DirectEastAsia"),
            "fr-CA", "zh-TW", "he-IL",
            false, true, "comma",
            "direct East Asia language only");
        AssertFormatting(
            Run("DirectBidi"),
            "fr-CA", "zh-CN", "ur-PK",
            false, true, "comma",
            "direct bidi language only");
        AssertFormatting(
            Run("EmptyLanguageElement"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "comma",
            "empty lang element inherits all slots");
        AssertFormatting(
            Run("NoProofOn"),
            "fr-CA", "zh-CN", "he-IL",
            true, true, "comma",
            "direct noProof");
        AssertFormatting(
            Run("SnapOff"),
            "fr-CA", "zh-CN", "he-IL",
            false, false, "comma",
            "direct snapToGrid false");
        AssertFormatting(
            Run("DotEmphasis"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "dot",
            "direct dot emphasis");
        AssertFormatting(
            Run("CircleEmphasis"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "circle",
            "direct circle emphasis");
        AssertFormatting(
            Run("UnderDotEmphasis"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "underDot",
            "direct underDot emphasis");
        AssertFormatting(
            Run("NoEmphasis"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "none",
            "direct emphasis reset");
        AssertFormatting(
            Run("CharBase"),
            "de-DE", "zh-CN", "fa-IR",
            true, false, "underDot",
            "character style independent language slots");
        AssertFormatting(
            Run("CharDerived"),
            "de-DE", "ko-KR", "fa-IR",
            false, true, "circle",
            "character basedOn");
        AssertFormatting(
            Run("CharNone"),
            "custom-language-token", "zh-CN", "he-IL",
            false, false, "none",
            "custom ST_Lang string and explicit resets");
        AssertFormatting(
            Run("AfterFormatting"),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "comma",
            "later paragraph formatting");

        var heading = Paragraph(model, "HeadingLanguage");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic anchor.");
        AssertFormatting(
            heading.Inlines.Single(),
            "fr-CA", "zh-CN", "he-IL",
            false, true, "comma",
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
            "custom-language-token", "zh-CN", "he-IL",
            false, false, "none",
            "table character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertFormatting(
            headerInline,
            "fr-CA", "ja-JP", "ar-SA",
            true, false, "circle",
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertFormatting(
            footnoteInline,
            "de-DE", "ko-KR", "fa-IR",
            false, true, "circle",
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "data-run-language=\"fr-CA\"",
            "DOCX Latin language metadata");
        AssertContains(
            html,
            "data-run-east-asia-language=\"zh-CN\"",
            "DOCX East Asia language metadata");
        AssertContains(
            html,
            "data-run-bidi-language=\"he-IL\"",
            "DOCX bidi language metadata");
        AssertContains(
            html,
            "data-run-language=\"custom-language-token\"",
            "DOCX arbitrary ST_Lang string preserved verbatim");
        AssertContains(
            html,
            "data-run-no-proof=\"true\" spellcheck=\"false\"",
            "DOCX noProof HTML spellcheck");
        AssertContains(
            html,
            "data-run-snap-to-grid=\"true\"",
            "DOCX snapToGrid true metadata");
        AssertContains(
            html,
            "data-run-snap-to-grid=\"false\"",
            "DOCX snapToGrid false metadata");
        AssertContains(
            html,
            "data-run-emphasis=\"dot\"",
            "DOCX emphasis source metadata");
        AssertContains(
            html,
            "text-emphasis-style:dot;",
            "DOCX dot emphasis CSS");
        AssertContains(
            html,
            "text-emphasis-style:&#39;、&#39;;",
            "DOCX comma emphasis CSS in encoded style attribute");
        AssertContains(
            html,
            "text-emphasis-style:circle;",
            "DOCX circle emphasis CSS");
        AssertContains(
            html,
            "text-emphasis-style:dot;text-emphasis-position:under right;",
            "DOCX underDot emphasis CSS");
        AssertContains(
            html,
            "text-emphasis-style:none;",
            "DOCX emphasis none CSS");
        Assert(
            !html.Contains("snap-to-grid:", StringComparison.Ordinal),
            "DOCX run snapToGrid не должен создавать фиктивное CSS-свойство.");
        Assert(
            !html.Contains(" lang=\"custom-language-token\"", StringComparison.Ordinal),
            "DOCX ST_Lang не должен эвристически превращаться в HTML lang.");

        var noFormattingPath = CreateDocx(
            "docx-run-language-no-formatting.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p><w:r><w:t>NoRunProperties</w:t></w:r></w:p>
                  </w:body>
                </w:document>
                """,
            styles:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
                """,
            includeStories: false);

        var noFormattingModel = SupportedFormatRegistry.ReadDocument(noFormattingPath);
        var noFormattingInline = Paragraph(noFormattingModel, "NoRunProperties")
            .Inlines.Single();

        AssertFormatting(
            noFormattingInline,
            null, null, null,
            false, null, null,
            "never specified formatting keeps snapToGrid unresolved");

        var noFormattingHtml = DocumentHtmlRenderer.Render(
            noFormattingModel,
            CreateRenderTheme());

        Assert(
            !noFormattingHtml.Contains("data-run-snap-to-grid", StringComparison.Ordinal) &&
            !noFormattingHtml.Contains("data-run-language", StringComparison.Ordinal) &&
            !noFormattingHtml.Contains("data-run-emphasis", StringComparison.Ordinal),
            "DOCX unspecified language/grid/emphasis не должны создавать metadata.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertFormatting(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline => inline.Text == "CharDerived"),
            "de-DE", "ko-KR", "fa-IR",
            false, true, "circle",
            "repeatable character style cascade");

        /// <summary>
        /// Создаёт повреждённый DOCX и проверяет ожидаемый
        /// тип исключения и диагностическую подстроку.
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
            "docx-run-emphasis-missing.docx",
            documentXml,
            stylesXml.Replace(
                """<w:em w:val="dot"/>""",
                """<w:em/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:rPr/w:em");

        AssertInvalid(
            "docx-run-emphasis-unknown.docx",
            documentXml,
            stylesXml.Replace(
                """<w:em w:val="circle"/>""",
                """<w:em w:val="triangle"/>""",
                StringComparison.Ordinal),
            typeof(NotSupportedException),
            "w:val=triangle");

        AssertInvalid(
            "docx-run-no-proof-invalid.docx",
            documentXml,
            stylesXml.Replace(
                """<w:noProof w:val="0"/>""",
                """<w:noProof w:val="maybe"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:noProof");

        AssertInvalid(
            "docx-run-snap-invalid.docx",
            documentXml,
            stylesXml.Replace(
                """<w:snapToGrid/>""",
                """<w:snapToGrid w:val="sometimes"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:snapToGrid");

        AssertInvalid(
            "docx-run-language-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:lang w:val="en-US" w:eastAsia="ja-JP" w:bidi="ar-SA"/>""",
                """<w:lang w:val="en-US"/><w:lang w:eastAsia="ja-JP"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:lang");

        AssertInvalid(
            "docx-run-no-proof-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:noProof w:val="0"/>""",
                """<w:noProof w:val="0"/><w:noProof/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:noProof");

        AssertInvalid(
            "docx-run-snap-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:snapToGrid/>""",
                """<w:snapToGrid/><w:snapToGrid w:val="0"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:snapToGrid");

        AssertInvalid(
            "docx-run-emphasis-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:em w:val="dot"/>""",
                """<w:em w:val="dot"/><w:em w:val="circle"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:em");
    }
}
