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
    /// Проверяет все семь DOCX ST_TextEffect tokens из w:rPr/w:effect,
    /// каскад docDefaults, paragraph/character styles с basedOn
    /// и direct w:rPr, включая explicit none и независимый сброс.
    /// Сравнивает модель, HTML source metadata, merge boundaries,
    /// heading/table/header/footnote stories, повторяемость чтения
    /// и диагностику повреждённых элементов. CSS-анимация не создаётся.
    /// Fixtures записываются во временную папку без обращения к Books.
    /// </summary>
    private static void TestDocxRunTextEffects(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr><w:effect w:val="lights"/></w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr><w:effect w:val="antsBlack"/></w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr><w:effect w:val="shimmer"/></w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Plain">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr><w:effect w:val="antsRed"/></w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharNone">
                <w:basedOn w:val="CharBase"/>
                <w:rPr><w:effect w:val="none"/></w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharSparkle">
                <w:rPr><w:effect w:val="sparkle"/></w:rPr>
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
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
                  <w:r>
                    <w:rPr><w:effect w:val="blinkBackground"/></w:rPr>
                    <w:t>DirectBlink</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:effect w:val="lights"/></w:rPr>
                    <w:t>DirectLights</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharBase"/></w:rPr>
                    <w:t>CharacterBase</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharDerived"/><w:b/></w:rPr>
                    <w:t>CharacterDerived</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharNone"/></w:rPr>
                    <w:t>CharacterNone</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharSparkle"/></w:rPr>
                    <w:t>CharacterSparkle</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rStyle w:val="CharBase"/>
                      <w:effect w:val="lights"/>
                    </w:rPr>
                    <w:t>DirectOverridesCharacter</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:effect w:val="none"/></w:rPr>
                    <w:t>DirectNone</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingEffect</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharNone"/></w:rPr>
                          <w:t>TableEffect</w:t>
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
                <w:r><w:t>HeaderEffect</w:t></w:r>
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
                    <w:t>FootnoteEffect</w:t>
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

        const string minimalStylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>
            """;

        const string minimalDocumentXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p><w:r><w:t>MinimalEffect</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Создаёт автономный DOCX ZIP с основными parts и опциональными
        /// stories для проверки наследования и изоляции fixtures.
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
            /// Добавляет UTF-8 XML part без BOM.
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
        /// Возвращает один основной paragraph по точному inline text.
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
        /// Проверяет точный effective ST_TextEffect token для одного inline.
        /// Null означает отсутствие свойства, none — явное отсутствие анимации.
        /// </summary>
        void AssertEffect(
            DocumentInline inline,
            string? expected,
            string scenario)
        {
            Assert(
                string.Equals(
                    inline.TextAnimationEffect,
                    expected,
                    StringComparison.Ordinal),
                $"DOCX {scenario}: ожидался w:effect={expected ?? "<null>"}, " +
                $"получен {inline.TextAnimationEffect ?? "<null>"}.");
        }

        var path = CreateDocx("docx-run-text-effects.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertEffect(
            Paragraph(model, "BaseDefault").Inlines.Single(),
            "antsBlack",
            "default paragraph style");

        AssertEffect(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            "lights",
            "document run defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "SameOne" or "SameTwo"),
            "DOCX runs с одинаковым ST_TextEffect объединяются.");

        /// <summary>
        /// Выбирает один inline из Derived paragraph по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline =>
                inline.Text == text);
        }

        AssertEffect(
            Run("SameOneSameTwo"),
            "shimmer",
            "paragraph basedOn and explicit override");
        AssertEffect(
            Run("DirectBlink"),
            "blinkBackground",
            "direct effect overrides paragraph style");
        AssertEffect(
            Run("DirectLights"),
            "lights",
            "direct effect overrides paragraph style");
        AssertEffect(
            Run("CharacterBase"),
            "antsRed",
            "character style");
        AssertEffect(
            Run("CharacterDerived"),
            "antsRed",
            "character basedOn inheritance");
        AssertEffect(
            Run("CharacterNone"),
            "none",
            "character style explicit no-animation reset");
        AssertEffect(
            Run("CharacterSparkle"),
            "sparkle",
            "character style sparkle");
        AssertEffect(
            Run("DirectOverridesCharacter"),
            "lights",
            "direct effect takes priority over character style");
        AssertEffect(
            Run("DirectNone"),
            "none",
            "direct no-animation reset");
        AssertEffect(
            Run("AfterFormatting"),
            "shimmer",
            "later paragraph inheritance");

        Assert(
            derived.Inlines.Count == 10,
            "DOCX разные ST_TextEffect tokens сохраняют run boundaries; " +
            "одинаковые adjacent runs объединяются.");

        var heading = Paragraph(model, "HeadingEffect");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX heading сохраняет свой anchor при w:effect.");
        AssertEffect(
            heading.Inlines.Single(),
            "shimmer",
            "heading style");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertEffect(
            tableInline,
            "none",
            "table character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region => region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        AssertEffect(
            headerInline,
            "antsBlack",
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        AssertEffect(
            footnoteInline,
            "antsRed",
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        foreach (var token in new[]
                 {
                     "blinkBackground",
                     "lights",
                     "antsBlack",
                     "antsRed",
                     "shimmer",
                     "sparkle",
                     "none"
                 })
        {
            AssertContains(
                html,
                $"data-run-text-effect=\"{token}\"",
                $"DOCX exact {token} source metadata");
        }

        AssertContains(
            html,
            "data-run-text-effect=\"none\">DirectNone</span>",
            "DOCX explicit none remains HTML metadata");
        AssertContains(
            html,
            "data-run-text-effect=\"shimmer\">SameOneSameTwo</span>",
            "DOCX adjacent runs with equal effect merge");

        const string effectDocumentTemplate =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p>
                  <w:r>
                    <w:rPr><w:effect w:val="EFFECT_TOKEN"/></w:rPr>
                    <w:t>EffectVariant</w:t>
                  </w:r>
                </w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Создаёт прямое w:effect с одним из семи допустимых токенов
        /// и проверяет модель вместе с HTML без анимационного CSS.
        /// </summary>
        void CheckEffect(string token, int index)
        {
            var fixturePath = CreateDocx(
                $"docx-effect-{index}.docx",
                effectDocumentTemplate.Replace(
                    "EFFECT_TOKEN",
                    token,
                    StringComparison.Ordinal),
                minimalStylesXml,
                includeStories: false);
            var fixture = SupportedFormatRegistry.ReadDocument(fixturePath);
            AssertEffect(
                Paragraph(fixture, "EffectVariant").Inlines.Single(),
                token,
                "ST_TextEffect " + token);

            var fixtureHtml = DocumentHtmlRenderer.Render(
                fixture,
                CreateRenderTheme());
            AssertContains(
                fixtureHtml,
                $"<span data-run-text-effect=\"{token}\">EffectVariant</span>",
                "exact HTML metadata for " + token);
            Assert(
                !fixtureHtml.Contains(
                    $"animation-name:{token}",
                    StringComparison.Ordinal) &&
                !fixtureHtml.Contains(
                    $".docx-text-effect-{token}",
                    StringComparison.Ordinal),
                "DOCX text effect не должен получать придуманную CSS-анимацию.");
        }

        var effectTokens = new[]
        {
            "blinkBackground",
            "lights",
            "antsBlack",
            "antsRed",
            "shimmer",
            "sparkle",
            "none"
        };

        for (var i = 0; i < effectTokens.Length; i++)
        {
            CheckEffect(
                effectTokens[i],
                i);
        }

        var noEffectPath = CreateDocx(
            "docx-text-effect-absent.docx",
            minimalDocumentXml,
            minimalStylesXml,
            includeStories: false);
        var noEffect = SupportedFormatRegistry.ReadDocument(noEffectPath);
        AssertEffect(
            Paragraph(noEffect, "MinimalEffect").Inlines.Single(),
            null,
            "no w:effect anywhere");
        var noEffectHtml = DocumentHtmlRenderer.Render(
            noEffect,
            CreateRenderTheme());

        Assert(
            !noEffectHtml.Contains(
                "data-run-text-effect",
                StringComparison.Ordinal),
            "DOCX без w:effect не должен создавать HTML metadata.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertEffect(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline =>
                    inline.Text == "CharacterNone"),
            "none",
            "repeatable effect cascade");

        const string invalidStylesTemplate =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    EFFECT_DECLARATION
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
            </w:styles>
            """;

        /// <summary>
        /// Читает автономный DOCX с повреждённым effect declaration
        /// и проверяет точный exception type и диагностическую подстроку.
        /// </summary>
        void AssertInvalid(
            string name,
            string declaration,
            Type exceptionType,
            string diagnostic)
        {
            var invalidPath = CreateDocx(
                "docx-text-effect-invalid-" + name + ".docx",
                minimalDocumentXml,
                invalidStylesTemplate.Replace(
                    "EFFECT_DECLARATION",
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
                error.GetType() == exceptionType &&
                error.Message.Contains(
                    diagnostic,
                    StringComparison.Ordinal),
                $"DOCX effect {name}: ожидались {exceptionType.Name} и " +
                $"{diagnostic}, получено {error}.");
        }

        AssertInvalid(
            "missing-value",
            """<w:effect/>""",
            typeof(InvalidDataException),
            "w:rPr/w:effect требует обязательный w:val");

        AssertInvalid(
            "unknown-value",
            """<w:effect w:val="rainbow"/>""",
            typeof(NotSupportedException),
            "w:rPr/w:effect w:val=rainbow");

        AssertInvalid(
            "case-sensitive",
            """<w:effect w:val="Shimmer"/>""",
            typeof(NotSupportedException),
            "w:rPr/w:effect w:val=Shimmer");

        AssertInvalid(
            "empty-value",
            """<w:effect w:val=""/>""",
            typeof(NotSupportedException),
            "w:rPr/w:effect w:val=");

        AssertInvalid(
            "duplicate",
            """<w:effect w:val="shimmer"/><w:effect w:val="none"/>""",
            typeof(InvalidDataException),
            "повторный w:effect");
    }
}
