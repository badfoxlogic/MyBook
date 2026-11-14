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
    /// Проверяет Office 2010 DOCX w14:ligatures, numForm, numSpacing,
    /// cntxtAlts и stylisticSets из document defaults, paragraph/character
    /// styles с basedOn и direct w:rPr. Проверяет все 16 ST_Ligatures,
    /// все числовые варианты, explicit false и пустые stylistic sets,
    /// наборы 1..20, merge boundaries, CSS OpenType features, HTML metadata,
    /// heading/table/header/footnote и диагностику malformed OOXML.
    /// Синтетические DOCX создаются без чтения пользовательских Books.
    /// </summary>
    private static void TestDocxRunOpenType(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w14:ligatures w14:val="standardContextual"/>
                    <w14:numForm w14:val="lining"/>
                    <w14:numSpacing w14:val="tabular"/>
                    <w14:cntxtAlts/>
                    <w14:stylisticSets>
                      <w14:styleSet w14:id="1"/>
                      <w14:styleSet w14:id="4" w14:val="off"/>
                      <w14:styleSet w14:id="20" w14:val="on"/>
                    </w14:stylisticSets>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr><w14:ligatures w14:val="historical"/></w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w14:numSpacing w14:val="default"/>
                  <w14:cntxtAlts w14:val="off"/>
                  <w14:stylisticSets>
                    <w14:styleSet w14:id="4" w14:val="1"/>
                  </w14:stylisticSets>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Plain">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr>
                  <w14:ligatures w14:val="all"/>
                  <w14:numForm w14:val="oldStyle"/>
                  <w14:stylisticSets>
                    <w14:styleSet w14:id="1" w14:val="true"/>
                    <w14:styleSet w14:id="2" w14:val="false"/>
                    <w14:styleSet w14:id="20"/>
                  </w14:stylisticSets>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w14:numForm w14:val="default"/>
                  <w14:numSpacing w14:val="proportional"/>
                  <w14:cntxtAlts w14:val="true"/>
                  <w14:stylisticSets/>
                </w:rPr>
              </w:style>
            </w:styles>
            """;

        const string documentXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                        xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml"
                        xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <w:body>
                <w:p><w:r><w:t>BaseDefault</w:t></w:r></w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Plain"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w14:numForm w14:val="oldStyle"/></w:rPr>
                    <w:t>DirectOldStyle</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w14:ligatures w14:val="none"/></w:rPr>
                    <w:t>DirectNoLigatures</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w14:cntxtAlts/></w:rPr>
                    <w:t>DirectContextualOn</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w14:stylisticSets/></w:rPr>
                    <w:t>EmptyStylisticSets</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:stylisticSets>
                        <w14:styleSet w14:id="1" w14:val="off"/>
                        <w14:styleSet w14:id="20" w14:val="true"/>
                      </w14:stylisticSets>
                    </w:rPr>
                    <w:t>DirectStylisticSets</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharBase"/></w:rPr>
                    <w:t>CharacterBase</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharDerived"/></w:rPr>
                    <w:t>CharacterDerived</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:ligatures w14:val="none"/>
                      <w14:numForm w14:val="default"/>
                      <w14:numSpacing w14:val="default"/>
                      <w14:cntxtAlts w14:val="0"/>
                      <w14:stylisticSets>
                        <w14:styleSet w14:id="4" w14:val="0"/>
                      </w14:stylisticSets>
                    </w:rPr>
                    <w:t>ExplicitResets</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingOpenType</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharBase"/></w:rPr>
                          <w:t>TableOpenType</w:t>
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
                <w:r><w:t>HeaderOpenType</w:t></w:r>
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
                    <w:t>FootnoteOpenType</w:t>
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

        const string minimalDocumentXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p><w:r><w:t>MinimalOpenType</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        const string minimalStylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml"/>
            """;

        /// <summary>
        /// Создаёт UTF-8 DOCX ZIP с document/styles и опциональными stories.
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
            void AddPart(string entryName, string xml)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(entryName).Open(),
                    new UTF8Encoding(false));
                writer.Write(xml);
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
        /// Находит один основной paragraph по точному inline text.
        /// </summary>
        DocumentParagraph Paragraph(DocumentModel model, string text)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline =>
                        inline.Text == text));
        }

        /// <summary>
        /// Сверяет effective Word 2010 OpenType properties с моделью.
        /// </summary>
        void AssertOpenType(
            DocumentInline inline,
            DocumentOpenTypeFormatting? expected,
            string scenario)
        {
            Assert(
                Equals(inline.OpenType, expected),
                $"DOCX {scenario}: ожидались OpenType {expected}; " +
                $"получены {inline.OpenType}.");
        }

        var baseOpenType = new DocumentOpenTypeFormatting(
            "historical",
            "lining",
            "tabular",
            true,
            new DocumentOpenTypeStylisticSets(
                1u | (1u << 19),
                1u << 3));
        var defaultsOpenType = baseOpenType with
        {
            Ligatures = "standardContextual"
        };
        var derivedOpenType = baseOpenType with
        {
            NumberSpacing = "default",
            ContextualAlternates = false,
            StylisticSets = new DocumentOpenTypeStylisticSets(
                1u << 3,
                0)
        };
        var characterOpenType = derivedOpenType with
        {
            Ligatures = "all",
            NumberForm = "oldStyle",
            StylisticSets = new DocumentOpenTypeStylisticSets(
                1u | (1u << 19),
                1u << 1)
        };
        var characterDerivedOpenType = characterOpenType with
        {
            NumberForm = "default",
            NumberSpacing = "proportional",
            ContextualAlternates = true,
            StylisticSets = new DocumentOpenTypeStylisticSets(
                0, 0)
        };

        var path = CreateDocx("docx-run-open-type.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertOpenType(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            baseOpenType,
            "default paragraph style");

        AssertOpenType(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            defaultsOpenType,
            "document run defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            derived.Inlines.Count == 10,
            "DOCX одинаковый OpenType объединяет adjacent runs, " +
            "а различные source properties разделяют.");

        /// <summary>
        /// Находит один run по точному тексту в Derived paragraph.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline =>
                inline.Text == text);
        }

        AssertOpenType(
            Run("SameOneSameTwo"),
            derivedOpenType,
            "paragraph style basedOn");

        AssertOpenType(
            Run("DirectOldStyle"),
            derivedOpenType with { NumberForm = "oldStyle" },
            "direct numeral form overrides one property");

        AssertOpenType(
            Run("DirectNoLigatures"),
            derivedOpenType with { Ligatures = "none" },
            "direct no-ligatures reset");

        AssertOpenType(
            Run("DirectContextualOn"),
            derivedOpenType with { ContextualAlternates = true },
            "presence-only w14:cntxtAlts is true");

        AssertOpenType(
            Run("EmptyStylisticSets"),
            derivedOpenType with
            {
                StylisticSets = new DocumentOpenTypeStylisticSets(0, 0)
            },
            "empty stylisticSets overrides inherited set list");

        AssertOpenType(
            Run("DirectStylisticSets"),
            derivedOpenType with
            {
                StylisticSets = new DocumentOpenTypeStylisticSets(
                    1u << 19,
                    1u)
            },
            "independent stylistic sets true/false");

        AssertOpenType(
            Run("CharacterBase"),
            characterOpenType,
            "character style property overrides");

        AssertOpenType(
            Run("CharacterDerived"),
            characterDerivedOpenType,
            "character style basedOn and explicit defaults");

        AssertOpenType(
            Run("ExplicitResets"),
            new DocumentOpenTypeFormatting(
                "none",
                "default",
                "default",
                false,
                new DocumentOpenTypeStylisticSets(
                    0,
                    1u << 3)),
            "all direct OpenType resets");

        AssertOpenType(
            Run("AfterFormatting"),
            derivedOpenType,
            "later inherited formatting");

        var heading = Paragraph(model, "HeadingOpenType");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading сохраняет anchor при OpenType formatting.");
        AssertOpenType(
            heading.Inlines.Single(),
            derivedOpenType,
            "heading style cascade");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertOpenType(
            tableInline,
            characterOpenType,
            "table cell character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region =>
                region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertOpenType(
            headerInline,
            baseOpenType,
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertOpenType(
            footnoteInline,
            characterDerivedOpenType,
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "data-run-open-type-ligatures=\"standardContextual\"",
            "DOCX original ST_Ligatures metadata");
        AssertContains(
            html,
            "data-run-open-type-num-form=\"lining\"",
            "DOCX numeral form metadata");
        AssertContains(
            html,
            "data-run-open-type-num-spacing=\"tabular\"",
            "DOCX numeral spacing metadata");
        AssertContains(
            html,
            "data-run-open-type-contextual-alternates=\"false\"",
            "DOCX contextual alternates explicit false metadata");
        AssertContains(
            html,
            "data-run-open-type-stylistic-sets=\"1:on,4:off,20:on\"",
            "DOCX defaults stylistic sets metadata");
        AssertContains(
            html,
            "data-run-open-type-stylistic-sets=\"1:off,20:on\"",
            "DOCX direct stylistic sets metadata");
        AssertContains(
            html,
            "data-run-open-type-stylistic-sets=\"\"",
            "DOCX empty stylistic set source property metadata");
        AssertContains(
            html,
            "font-feature-settings:&#39;liga&#39; 0, &#39;clig&#39; 0, &#39;hlig&#39; 1, &#39;dlig&#39; 0",
            "DOCX historical ligatures CSS OpenType features");
        AssertContains(
            html,
            "&#39;lnum&#39; 1, &#39;onum&#39; 0, &#39;pnum&#39; 0, &#39;tnum&#39; 1, &#39;calt&#39; 1",
            "DOCX numeral and contextual feature mappings");
        AssertContains(
            html,
            "&#39;ss01&#39; 1, &#39;ss02&#39; 0",
            "DOCX stylistic set 1 true and set 2 false CSS");
        AssertContains(
            html,
            "&#39;ss20&#39; 1",
            "DOCX stylistic set 20 CSS");
        AssertContains(
            html,
            "&#39;ss20&#39; 0",
            "DOCX empty stylisticSets disables inherited OpenType features");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertOpenType(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline =>
                    inline.Text == "CharacterDerived"),
            characterDerivedOpenType,
            "repeatable OpenType resolution");

        var noFormattingPath = CreateDocx(
            "docx-open-type-absent.docx",
            body: minimalDocumentXml,
            styles: minimalStylesXml,
            includeStories: false);
        var noFormattingModel = SupportedFormatRegistry.ReadDocument(
            noFormattingPath);
        var noFormattingInline = Paragraph(
                noFormattingModel,
                "MinimalOpenType")
            .Inlines.Single();
        AssertOpenType(
            noFormattingInline,
            null,
            "no declared OpenType formatting");

        var noFormattingHtml = DocumentHtmlRenderer.Render(
            noFormattingModel,
            CreateRenderTheme());
        Assert(
            !noFormattingHtml.Contains(
                "data-run-open-type-",
                StringComparison.Ordinal) &&
            !noFormattingHtml.Contains(
                "font-feature-settings:",
                StringComparison.Ordinal),
            "DOCX without OpenType declarations не создаёт CSS или metadata.");

        const string ligatureDocumentTemplate =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                        xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:body>
                <w:p>
                  <w:r>
                    <w:rPr><w14:ligatures w14:val="LIGATURE_TOKEN"/></w:rPr>
                    <w:t>LigatureVariant</w:t>
                  </w:r>
                </w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Проверяет все ST_Ligatures значения и четыре OpenType feature
        /// flags без динамического распознавания имён.
        /// </summary>
        void CheckLigatures(
            string token,
            int mask,
            int index)
        {
            var fixturePath = CreateDocx(
                $"docx-opentype-ligatures-{index}.docx",
                body: ligatureDocumentTemplate.Replace(
                    "LIGATURE_TOKEN",
                    token,
                    StringComparison.Ordinal),
                styles: minimalStylesXml,
                includeStories: false);
            var fixture = SupportedFormatRegistry.ReadDocument(fixturePath);
            var inline = Paragraph(
                    fixture,
                    "LigatureVariant")
                .Inlines.Single();
            AssertOpenType(
                inline,
                new DocumentOpenTypeFormatting(
                    token, null, null, null, null),
                $"all ST_Ligatures token {token}");

            var css = DocumentHtmlRenderer.Render(
                fixture,
                CreateRenderTheme());
            var expectedFeatures =
                "font-feature-settings:" +
                "&#39;liga&#39; " + ((mask & 1) != 0 ? "1" : "0") + ", " +
                "&#39;clig&#39; " + ((mask & 2) != 0 ? "1" : "0") + ", " +
                "&#39;hlig&#39; " + ((mask & 4) != 0 ? "1" : "0") + ", " +
                "&#39;dlig&#39; " + ((mask & 8) != 0 ? "1" : "0") + ";";

            AssertContains(
                css,
                expectedFeatures,
                $"DOCX exact ligature mask {token}");
        }

        var ligatures = new (string Token, int Mask)[]
        {
            ("none", 0),
            ("standard", 1),
            ("contextual", 2),
            ("historical", 4),
            ("discretional", 8),
            ("standardContextual", 3),
            ("standardHistorical", 5),
            ("contextualHistorical", 6),
            ("standardDiscretional", 9),
            ("contextualDiscretional", 10),
            ("historicalDiscretional", 12),
            ("standardContextualHistorical", 7),
            ("standardContextualDiscretional", 11),
            ("standardHistoricalDiscretional", 13),
            ("contextualHistoricalDiscretional", 14),
            ("all", 15)
        };

        for (var i = 0; i < ligatures.Length; i++)
        {
            CheckLigatures(
                ligatures[i].Token,
                ligatures[i].Mask,
                i);
        }

        const string invalidStylesTemplate =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    OPEN_TYPE_DECLARATION
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
            </w:styles>
            """;

        /// <summary>
        /// Создаёт DOCX с одним повреждённым w14 run property и сверяет
        /// точный тип исключения вместе с ожидаемой диагностикой.
        /// </summary>
        void AssertInvalid(
            string name,
            string declaration,
            Type expectedType,
            string diagnostic)
        {
            var invalidPath = CreateDocx(
                "docx-opentype-invalid-" + name + ".docx",
                body: minimalDocumentXml,
                styles: invalidStylesTemplate.Replace(
                    "OPEN_TYPE_DECLARATION",
                    declaration,
                    StringComparison.Ordinal),
                includeStories: false);
            Exception? error = null;

            try
            {
                SupportedFormatRegistry.ReadDocument(invalidPath);
            }
            catch (Exception caught)
            {
                error = caught;
            }

            Assert(
                error != null &&
                error.GetType() == expectedType &&
                error.Message.Contains(
                    diagnostic,
                    StringComparison.Ordinal),
                $"DOCX invalid {name}: ожидаются {expectedType.Name} и {diagnostic}; " +
                $"получено {error}");
        }

        AssertInvalid(
            "ligatures-missing",
            """<w14:ligatures/>""",
            typeof(InvalidDataException),
            "w14:ligatures требует обязательный w14:val");

        AssertInvalid(
            "ligatures-unsupported",
            """<w14:ligatures w14:val="standardCustom"/>""",
            typeof(NotSupportedException),
            "w14:ligatures w14:val=standardCustom");

        AssertInvalid(
            "ligatures-duplicate",
            """<w14:ligatures w14:val="none"/><w14:ligatures w14:val="all"/>""",
            typeof(InvalidDataException),
            "повторный w14:ligatures");

        AssertInvalid(
            "num-form-missing",
            """<w14:numForm/>""",
            typeof(InvalidDataException),
            "w14:numForm требует обязательный w14:val");

        AssertInvalid(
            "num-form-unknown",
            """<w14:numForm w14:val="hanging"/>""",
            typeof(NotSupportedException),
            "w14:numForm w14:val=hanging");

        AssertInvalid(
            "num-form-duplicate",
            """<w14:numForm w14:val="lining"/><w14:numForm w14:val="oldStyle"/>""",
            typeof(InvalidDataException),
            "повторный w14:numForm");

        AssertInvalid(
            "num-spacing-missing",
            """<w14:numSpacing/>""",
            typeof(InvalidDataException),
            "w14:numSpacing требует обязательный w14:val");

        AssertInvalid(
            "num-spacing-unknown",
            """<w14:numSpacing w14:val="fixed"/>""",
            typeof(NotSupportedException),
            "w14:numSpacing w14:val=fixed");

        AssertInvalid(
            "num-spacing-duplicate",
            """<w14:numSpacing w14:val="tabular"/><w14:numSpacing w14:val="default"/>""",
            typeof(InvalidDataException),
            "повторный w14:numSpacing");

        AssertInvalid(
            "contextual-unknown",
            """<w14:cntxtAlts w14:val="maybe"/>""",
            typeof(InvalidDataException),
            "w14:cntxtAlts/w14:val");

        AssertInvalid(
            "contextual-duplicate",
            """<w14:cntxtAlts/><w14:cntxtAlts w14:val="false"/>""",
            typeof(InvalidDataException),
            "повторный w14:cntxtAlts");

        AssertInvalid(
            "sets-duplicate",
            """<w14:stylisticSets/><w14:stylisticSets/>""",
            typeof(InvalidDataException),
            "повторный w14:stylisticSets");

        AssertInvalid(
            "set-id-missing",
            """<w14:stylisticSets><w14:styleSet/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "w14:id в диапазоне 1..20");

        AssertInvalid(
            "set-id-zero",
            """<w14:stylisticSets><w14:styleSet w14:id="0"/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "w14:id в диапазоне 1..20");

        AssertInvalid(
            "set-id-twenty-one",
            """<w14:stylisticSets><w14:styleSet w14:id="21"/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "w14:id в диапазоне 1..20");

        AssertInvalid(
            "set-id-negative",
            """<w14:stylisticSets><w14:styleSet w14:id="-1"/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "w14:id в диапазоне 1..20");

        AssertInvalid(
            "set-id-overflow",
            """<w14:stylisticSets><w14:styleSet w14:id="4294967295"/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "w14:id в диапазоне 1..20");

        AssertInvalid(
            "set-duplicate-id",
            """<w14:stylisticSets><w14:styleSet w14:id="2"/><w14:styleSet w14:id="2" w14:val="off"/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "повторный w14:styleSet w14:id=2");

        AssertInvalid(
            "set-bad-onoff",
            """<w14:stylisticSets><w14:styleSet w14:id="3" w14:val="maybe"/></w14:stylisticSets>""",
            typeof(InvalidDataException),
            "w14:styleSet/w14:val");

        AssertInvalid(
            "sets-unknown-child",
            """<w14:stylisticSets><w14:other/></w14:stylisticSets>""",
            typeof(NotSupportedException),
            "w14:stylisticSets/w14:other");
    }
}
