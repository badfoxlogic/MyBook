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
    /// Проверяет DOCX w:shadow, w:outline, w:emboss и w:imprint
    /// через docDefaults, paragraph/character styles с basedOn
    /// и direct w:rPr. Проверяет OnOff resets, допустимое совместное
    /// shadow+outline, взаимно исключающие relief effects, объединение
    /// соседних runs, CSS/data-* representation, heading/table/header/
    /// footnote stories и явные malformed/duplicate diagnostics.
    /// Fixtures создаются во временной директории без доступа к Books.
    /// </summary>
    private static void TestDocxRunCharacterEffects(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w:shadow/>
                    <w:outline w:val="0"/>
                    <w:emboss w:val="0"/>
                    <w:imprint w:val="0"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w:shadow/>
                  <w:outline/>
                  <w:emboss w:val="0"/>
                  <w:imprint w:val="0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w:shadow w:val="0"/>
                  <w:outline/>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="NoEffects">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharEmboss">
                <w:rPr>
                  <w:shadow w:val="0"/>
                  <w:outline w:val="0"/>
                  <w:emboss/>
                  <w:imprint w:val="0"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharImprint">
                <w:rPr>
                  <w:shadow w:val="0"/>
                  <w:outline w:val="0"/>
                  <w:emboss w:val="0"/>
                  <w:imprint/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharReset">
                <w:rPr>
                  <w:shadow w:val="false"/>
                  <w:outline w:val="false"/>
                  <w:emboss w:val="false"/>
                  <w:imprint w:val="false"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharShadowOutline">
                <w:rPr>
                  <w:shadow w:val="on"/>
                  <w:outline w:val="1"/>
                  <w:emboss w:val="off"/>
                  <w:imprint w:val="0"/>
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
                  <w:pPr><w:pStyle w:val="NoEffects"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:shadow/></w:rPr>
                    <w:t>DirectShadow</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:outline w:val="0"/></w:rPr>
                    <w:t>OutlineOff</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:outline w:val="0"/>
                      <w:emboss/>
                    </w:rPr>
                    <w:t>DirectEmboss</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:outline w:val="0"/>
                      <w:imprint/>
                    </w:rPr>
                    <w:t>DirectImprint</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharEmboss"/></w:rPr>
                    <w:t>CharEmboss</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharImprint"/></w:rPr>
                    <w:t>CharImprint</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharReset"/></w:rPr>
                    <w:t>CharReset</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharShadowOutline"/></w:rPr>
                    <w:t>CharShadowOutline</w:t>
                  </w:r>
                  <w:r><w:t>AfterEffects</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingEffects</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharEmboss"/></w:rPr>
                          <w:t>TableEmboss</w:t>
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
                <w:r><w:t>HeaderShadowOutline</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharImprint"/></w:rPr>
                    <w:t>FootnoteImprint</w:t>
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
        /// Создаёт автономный DOCX ZIP с основным story, styles,
        /// header и footnotes для проверки run character effects.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml)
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
            AddPart("word/header1.xml", headerXml);
            AddPart("word/footnotes.xml", footnotesXml);
            AddPart("word/_rels/document.xml.rels", relationshipsXml);

            return path;
        }

        /// <summary>
        /// Возвращает один основной абзац, содержащий указанный inline.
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
        /// Сопоставляет четыре effective Word character effect flags.
        /// </summary>
        void AssertEffects(
            DocumentInline inline,
            bool shadow,
            bool outline,
            bool emboss,
            bool imprint,
            string scenario)
        {
            Assert(
                inline.Shadow == shadow &&
                inline.Outline == outline &&
                inline.Emboss == emboss &&
                inline.Imprint == imprint,
                $"DOCX {scenario}: ожидались shadow={shadow}, outline={outline}, " +
                $"emboss={emboss}, imprint={imprint}; фактически " +
                $"shadow={inline.Shadow}, outline={inline.Outline}, " +
                $"emboss={inline.Emboss}, imprint={inline.Imprint}.");
        }

        var path = CreateDocx("docx-run-character-effects.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertEffects(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            true, true, false, false,
            "default paragraph style shadow+outline");

        AssertEffects(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            true, false, false, false,
            "document run defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "SameOne" or "SameTwo"),
            "DOCX одинаковые character effects объединяют соседние runs.");

        /// <summary>
        /// Возвращает inline из Derived-абзаца по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertEffects(Run("SameOneSameTwo"), false, true, false, false, "paragraph basedOn");
        AssertEffects(Run("DirectShadow"), true, true, false, false, "direct shadow with inherited outline");
        AssertEffects(Run("OutlineOff"), false, false, false, false, "direct outline false");
        AssertEffects(Run("DirectEmboss"), false, false, true, false, "direct emboss");
        AssertEffects(Run("DirectImprint"), false, false, false, true, "direct imprint");
        AssertEffects(Run("CharEmboss"), false, false, true, false, "character style emboss");
        AssertEffects(Run("CharImprint"), false, false, false, true, "character style imprint");
        AssertEffects(Run("CharReset"), false, false, false, false, "character style explicit false reset");
        AssertEffects(Run("CharShadowOutline"), true, true, false, false, "character style shadow+outline");
        AssertEffects(Run("AfterEffects"), false, true, false, false, "later run paragraph style");

        var heading = Paragraph(model, "HeadingEffects");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading должен сохранять synthetic anchor.");
        AssertEffects(
            heading.Inlines.Single(),
            false, true, false, false,
            "heading style inheritance");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertEffects(
            tableInline,
            false, false, true, false,
            "table cell character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertEffects(
            headerInline,
            true, true, false, false,
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertEffects(
            footnoteInline,
            false, false, false, true,
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "[data-run-shadow=\"true\"] { text-shadow: 1px 1px 0 currentColor; }",
            "DOCX LTR shadow CSS");
        AssertContains(
            html,
            "[data-run-shadow=\"true\"]:dir(rtl) { text-shadow: -1px 1px 0 currentColor; }",
            "DOCX RTL shadow CSS");
        AssertContains(
            html,
            "-webkit-text-stroke: 1px currentColor;",
            "DOCX outline CSS");
        AssertContains(
            html,
            "text-shadow: -1px -1px 0 rgba(255,255,255,0.72), 1px 1px 0 rgba(0,0,0,0.48);",
            "DOCX emboss CSS approximation");
        AssertContains(
            html,
            "text-shadow: 1px 1px 0 rgba(255,255,255,0.72), -1px -1px 0 rgba(0,0,0,0.48);",
            "DOCX imprint CSS approximation");
        AssertContains(
            html,
            "data-run-shadow=\"true\"",
            "DOCX shadow metadata");
        AssertContains(
            html,
            "data-run-outline=\"true\"",
            "DOCX outline metadata");
        AssertContains(
            html,
            "data-run-emboss=\"true\"",
            "DOCX emboss metadata");
        AssertContains(
            html,
            "data-run-imprint=\"true\"",
            "DOCX imprint metadata");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertEffects(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline =>
                    inline.Text == "CharShadowOutline"),
            true, true, false, false,
            "repeatable character effect cascade");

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
            "docx-run-effect-invalid-onoff.docx",
            documentXml,
            stylesXml.Replace(
                """<w:shadow/>""",
                """<w:shadow w:val="sometimes"/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "w:shadow");

        AssertInvalid(
            "docx-run-effect-duplicate-outline.docx",
            documentXml,
            stylesXml.Replace(
                """<w:outline w:val="0"/>""",
                """<w:outline w:val="0"/><w:outline/>""",
                StringComparison.Ordinal),
            typeof(InvalidDataException),
            "повторный w:outline");

        AssertInvalid(
            "docx-run-effect-shadow-emboss-conflict.docx",
            documentXml.Replace(
                """<w:rPr><w:shadow/></w:rPr>""",
                """<w:rPr><w:shadow/><w:outline w:val="0"/><w:emboss/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:emboss/w:imprint");

        AssertInvalid(
            "docx-run-effect-outline-imprint-conflict.docx",
            documentXml.Replace(
                """<w:rPr><w:outline w:val="0"/></w:rPr>""",
                """<w:rPr><w:outline/><w:shadow w:val="0"/><w:imprint/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:emboss/w:imprint");

        AssertInvalid(
            "docx-run-effect-emboss-imprint-conflict.docx",
            documentXml.Replace(
                """<w:rPr><w:rStyle w:val="CharEmboss"/></w:rPr>""",
                """<w:rPr><w:shadow w:val="0"/><w:outline w:val="0"/><w:emboss/><w:imprint/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:emboss/w:imprint");

        AssertInvalid(
            "docx-run-effect-inherited-conflict.docx",
            documentXml.Replace(
                """<w:rPr><w:shadow/></w:rPr>""",
                """<w:rPr><w:emboss/></w:rPr>""",
                StringComparison.Ordinal),
            stylesXml,
            typeof(InvalidDataException),
            "w:emboss/w:imprint");
    }
}
