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
    /// Проверяет DOCX w:position, w:w и w:kern через docDefaults,
    /// paragraph/character styles с basedOn и direct w:rPr.
    /// Проверяет signed half-points, Word-compatible scale 1..600%,
    /// decimal/percent forms, независимое наследование и явные resets,
    /// kerning threshold относительно effective font size, CSS/data-*,
    /// объединение runs, heading/table/header/footnote stories и
    /// диагностические исключения. Fixtures не используют Books.
    /// </summary>
    private static void TestDocxRunPositionScaleKerning(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:position w:val="2"/>
                    <w:w w:val="90"/>
                    <w:kern w:val="24"/>
                    <w:sz w:val="20"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:position w:val="4"/>
                  <w:w w:val="120"/>
                  <w:kern w:val="20"/>
                  <w:sz w:val="24"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:position w:val="-6"/>
                  <w:w w:val="75"/>
                  <w:kern w:val="40"/>
                  <w:sz w:val="36"/>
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
                  <w:position w:val="12"/>
                  <w:w w:val="130"/>
                  <w:kern w:val="26"/>
                  <w:sz w:val="26"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w:position w:val="-2"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharReset">
                <w:rPr>
                  <w:position w:val="0"/>
                  <w:w/>
                  <w:kern w:val="0"/>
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
                  <w:pPr><w:pStyle w:val="NoRun"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:position w:val="10"/></w:rPr>
                    <w:t>Raised</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:position w:val="-5"/></w:rPr>
                    <w:t>Lowered</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:position w:val="0"/></w:rPr>
                    <w:t>BaselineReset</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:w w:val="125%"/></w:rPr>
                    <w:t>PercentScale</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:w/></w:rPr>
                    <w:t>ScaleReset</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:w w:val="600"/></w:rPr>
                    <w:t>ScaleMax</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:kern w:val="36"/></w:rPr>
                    <w:t>KernEqual</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:kern w:val="37"/></w:rPr>
                    <w:t>KernAbove</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:kern w:val="0"/></w:rPr>
                    <w:t>KernAlways</w:t>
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
                    <w:rPr><w:rStyle w:val="CharReset"/></w:rPr>
                    <w:t>CharReset</w:t>
                  </w:r>
                  <w:r><w:t>AfterOverrides</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingPosition</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:w w:val="150"/></w:rPr>
                          <w:t>TableScale</w:t>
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
                <w:r><w:t>HeaderPosition</w:t></w:r>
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
                    <w:rPr>
                      <w:position w:val="8"/>
                      <w:kern w:val="20"/>
                    </w:rPr>
                    <w:t>FootnotePosition</w:t>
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
        /// для проверки run formatting во всех поддерживаемых stories.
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
        /// Возвращает один основной абзац, содержащий точный inline.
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
        /// Проверяет effective position/scale/kern и font size, который
        /// используется для принятия решения о CSS font-kerning.
        /// </summary>
        void AssertFormatting(
            DocumentInline inline,
            int? position,
            int? scale,
            int? kern,
            double? fontSize,
            string scenario)
        {
            Assert(
                inline.BaselinePositionHalfPoints == position &&
                inline.CharacterScalePercent == scale &&
                inline.KerningThresholdHalfPoints == kern &&
                inline.FontSizePoints == fontSize,
                $"DOCX {scenario}: ожидались position={position}, scale={scale}, " +
                $"kern={kern}, size={fontSize}; фактически " +
                $"position={inline.BaselinePositionHalfPoints}, " +
                $"scale={inline.CharacterScalePercent}, " +
                $"kern={inline.KerningThresholdHalfPoints}, " +
                $"size={inline.FontSizePoints}.");
        }

        var path = CreateDocx("docx-run-position-scale-kern.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertFormatting(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            4, 120, 20, 12,
            "default paragraph style");

        AssertFormatting(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            2, 90, 24, 10,
            "document run defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "SameOne" or "SameTwo"),
            "DOCX одинаковые position/scale/kern должны объединять соседние runs.");

        /// <summary>
        /// Выбирает inline форматируемого Derived-абзаца по тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertFormatting(Run("SameOneSameTwo"), -6, 75, 40, 18, "paragraph basedOn");
        AssertFormatting(Run("Raised"), 10, 75, 40, 18, "direct positive position");
        AssertFormatting(Run("Lowered"), -5, 75, 40, 18, "direct negative position");
        AssertFormatting(Run("BaselineReset"), 0, 75, 40, 18, "direct position zero");
        AssertFormatting(Run("PercentScale"), -6, 125, 40, 18, "percent text scale");
        AssertFormatting(Run("ScaleReset"), -6, 100, 40, 18, "empty w:w resets to 100 percent");
        AssertFormatting(Run("ScaleMax"), -6, 600, 40, 18, "maximum Word text scale");
        AssertFormatting(Run("KernEqual"), -6, 75, 36, 18, "kerning threshold equals font size");
        AssertFormatting(Run("KernAbove"), -6, 75, 37, 18, "kerning threshold above font size");
        AssertFormatting(Run("KernAlways"), -6, 75, 0, 18, "zero kerning threshold");
        AssertFormatting(Run("CharBase"), 12, 130, 26, 13, "character style");
        AssertFormatting(Run("CharDerived"), -2, 130, 26, 13, "character basedOn position only");
        AssertFormatting(Run("CharReset"), 0, 100, 0, 18, "character style explicit resets");
        AssertFormatting(Run("AfterOverrides"), -6, 75, 40, 18, "later run paragraph style");

        var heading = Paragraph(model, "HeadingPosition");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic anchor.");
        AssertFormatting(
            heading.Inlines.Single(),
            -6, 75, 40, 18,
            "heading basedOn");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertFormatting(
            tableInline,
            -6, 150, 40, 18,
            "table direct horizontal scale");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertFormatting(
            headerInline,
            4, 120, 20, 12,
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertFormatting(
            footnoteInline,
            8, 75, 20, 18,
            "footnote direct position and kern");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "vertical-align:-3pt;",
            "DOCX negative baseline position CSS");
        AssertContains(
            html,
            "vertical-align:5pt;",
            "DOCX positive baseline position CSS");
        AssertContains(
            html,
            "vertical-align:0pt;",
            "DOCX baseline reset CSS");
        AssertContains(
            html,
            "font-stretch:125%;font-width:125%;",
            "DOCX percentage horizontal scale CSS");
        AssertContains(
            html,
            "font-stretch:600%;font-width:600%;",
            "DOCX maximum horizontal scale CSS source value");
        AssertContains(
            html,
            "font-kerning:normal;",
            "DOCX kerning enabled at/equal threshold");
        AssertContains(
            html,
            "font-kerning:none;",
            "DOCX kerning disabled below threshold");
        AssertContains(
            html,
            "data-run-position-half-points=\"-6\"",
            "DOCX position source metadata");
        AssertContains(
            html,
            "data-run-character-scale-percent=\"100\"",
            "DOCX explicit 100 percent scale metadata");
        AssertContains(
            html,
            "data-run-kern-threshold-half-points=\"0\"",
            "DOCX zero kerning threshold metadata");

        var noSizePath = CreateDocx(
            "docx-run-kern-without-size.docx",
            body:
                """
                <?xml version="1.0" encoding="utf-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p>
                      <w:r>
                        <w:rPr><w:kern w:val="24"/></w:rPr>
                        <w:t>KernNoSize</w:t>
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
        var noSizeModel = SupportedFormatRegistry.ReadDocument(noSizePath);
        var noSizeInline = Paragraph(noSizeModel, "KernNoSize").Inlines.Single();

        AssertFormatting(
            noSizeInline,
            null, null, 24, null,
            "kerning threshold without source font size");

        var noSizeHtml = DocumentHtmlRenderer.Render(
            noSizeModel,
            CreateRenderTheme());

        AssertContains(
            noSizeHtml,
            "data-run-kern-threshold-half-points=\"24\"",
            "DOCX unresolved kerning threshold metadata");
        Assert(
            !noSizeHtml.Contains("font-kerning:", StringComparison.Ordinal),
            "DOCX kern без effective source font size не должен угадывать CSS threshold result.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertFormatting(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline => inline.Text == "CharDerived"),
            -2, 130, 26, 13,
            "repeatable character style cascade");

        /// <summary>
        /// Создаёт повреждённый DOCX и проверяет ожидаемый
        /// тип исключения и диагностическую подстроку.
        /// </summary>
        void AssertInvalid(
            string name,
            string body,
            string styles,
            Type type,
            string diagnostic)
        {
            var invalidPath = CreateDocx(
                name,
                body,
                styles);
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
                failure.Message.Contains(
                    diagnostic,
                    StringComparison.Ordinal),
                $"DOCX {name}: ожидаются {type.Name} и {diagnostic}; фактически {failure}");
        }

        AssertInvalid(
            "docx-run-position-missing.docx",
            documentXml,
            stylesXml.Replace(
                """<w:position w:val="2"/>""",
                """<w:position/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:position/w:val");

        AssertInvalid(
            "docx-run-position-fraction.docx",
            documentXml,
            stylesXml.Replace(
                """<w:position w:val="4"/>""",
                """<w:position w:val="1.5"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "signed half-points");

        AssertInvalid(
            "docx-run-position-overflow.docx",
            documentXml,
            stylesXml.Replace(
                """<w:position w:val="-6"/>""",
                """<w:position w:val="999999999999999"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "signed half-points");

        AssertInvalid(
            "docx-run-scale-zero.docx",
            documentXml,
            stylesXml.Replace(
                """<w:w w:val="90"/>""",
                """<w:w w:val="0"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "text scale");

        AssertInvalid(
            "docx-run-scale-too-large.docx",
            documentXml,
            stylesXml.Replace(
                """<w:w w:val="120"/>""",
                """<w:w w:val="601"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "text scale");

        AssertInvalid(
            "docx-run-scale-fraction.docx",
            documentXml,
            stylesXml.Replace(
                """<w:w w:val="75"/>""",
                """<w:w w:val="75.5"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "text scale");

        AssertInvalid(
            "docx-run-scale-percent-invalid.docx",
            documentXml.Replace(
                """<w:w w:val="125%"/>""",
                """<w:w w:val="0%"/>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "text scale");

        AssertInvalid(
            "docx-run-kern-missing.docx",
            documentXml,
            stylesXml.Replace(
                """<w:kern w:val="24"/>""",
                """<w:kern/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:kern/w:val");

        AssertInvalid(
            "docx-run-kern-negative.docx",
            documentXml,
            stylesXml.Replace(
                """<w:kern w:val="20"/>""",
                """<w:kern w:val="-1"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "half-points");

        AssertInvalid(
            "docx-run-position-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:position w:val="2"/>""",
                """<w:position w:val="2"/><w:position w:val="3"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:position");

        AssertInvalid(
            "docx-run-scale-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:w w:val="90"/>""",
                """<w:w w:val="90"/><w:w w:val="110"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:w");

        AssertInvalid(
            "docx-run-kern-duplicate.docx",
            documentXml,
            stylesXml.Replace(
                """<w:kern w:val="24"/>""",
                """<w:kern w:val="24"/><w:kern w:val="20"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:kern");
    }
}
