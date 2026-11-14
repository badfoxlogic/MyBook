using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет современные w14:glow, shadow и reflection DOCX.
    /// Сверяет наследование через document defaults, paragraph/character
    /// styles с basedOn и direct w:rPr, отдельно от legacy w:shadow;
    /// обязательные цвета, точные EMU/angle/percentage ranges,
    /// nullable атрибуты и пустое reflection, merge boundaries,
    /// HTML-escaped metadata, heading/table/header/footnote stories,
    /// повторное чтение и ошибки malformed XML без использования Books.
    /// </summary>
    private static void TestDocxGlowShadowReflection(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w14:glow w14:rad="27273042316900">
                      <w14:srgbClr w14:val="A0B1C2">
                        <w14:alpha w14:val="65000"/>
                      </w14:srgbClr>
                    </w14:glow>
                    <w14:shadow w14:blurRad="6000" w14:dist="12000"
                                w14:dir="0" w14:sx="-20000" w14:sy="100000"
                                w14:kx="-180000" w14:ky="180000" w14:algn="br">
                      <w14:schemeClr w14:val="accent1">
                        <w14:tint w14:val="35000"/>
                      </w14:schemeClr>
                    </w14:shadow>
                    <w14:reflection w14:blurRad="0" w14:stA="0"
                                    w14:stPos="0" w14:endA="100000"
                                    w14:endPos="100000" w14:dist="0"
                                    w14:dir="0" w14:fadeDir="21599999"
                                    w14:sx="-100000" w14:sy="120000"
                                    w14:kx="-200000" w14:ky="200000"
                                    w14:algn="none"/>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w14:glow w14:rad="6350">
                    <w14:schemeClr w14:val="accent2">
                      <w14:shade w14:val="80000"/>
                    </w14:schemeClr>
                  </w14:glow>
                  <w14:shadow w14:algn="tl">
                    <w14:srgbClr w14:val="112233"/>
                  </w14:shadow>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr><w14:reflection/></w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Plain">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharBase">
                <w:rPr>
                  <w14:glow w14:rad="0">
                    <w14:srgbClr w14:val="778899"/>
                  </w14:glow>
                  <w14:shadow w14:dist="0" w14:algn="tr">
                    <w14:srgbClr w14:val="ABCDEF"/>
                  </w14:shadow>
                  <w14:reflection w14:stA="45000" w14:dist="1000"
                                  w14:algn="b"/>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr>
                  <w14:shadow w14:dir="21599999" w14:algn="none">
                    <w14:schemeClr w14:val="accent5"/>
                  </w14:shadow>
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
                <w:p>
                  <w:r><w:t>BaseDefault</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Plain"/></w:pPr>
                  <w:r><w:t>DocumentDefaults</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                  <w:r><w:t>SameOne</w:t></w:r>
                  <w:r><w:t>SameTwo</w:t></w:r>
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
                      <w14:glow>
                        <w14:srgbClr w14:val="010203"/>
                      </w14:glow>
                    </w:rPr>
                    <w:t>DirectGlow</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:shadow w14:blurRad="0"
                                  w14:dist="27273042316900"
                                  w14:dir="21599999"
                                  w14:sx="-2147483648" w14:sy="2147483647"
                                  w14:kx="-5399999" w14:ky="5399999"
                                  w14:algn="br">
                        <w14:srgbClr w14:val="556677"/>
                      </w14:shadow>
                    </w:rPr>
                    <w:t>DirectShadow</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:reflection w14:blurRad="27273042316900"
                                      w14:stA="0" w14:stPos="100000"
                                      w14:endA="100000" w14:endPos="0"
                                      w14:dist="27273042316900"
                                      w14:dir="21599999" w14:fadeDir="21599999"
                                      w14:sx="-2147483648" w14:sy="2147483647"
                                      w14:kx="-5399999" w14:ky="5399999"
                                      w14:algn="br"/>
                    </w:rPr>
                    <w:t>DirectReflection</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rStyle w:val="CharBase"/>
                      <w14:reflection/>
                    </w:rPr>
                    <w:t>EmptyReflection</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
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
                          <w:rPr><w:rStyle w:val="CharBase"/></w:rPr>
                          <w:t>TableEffects</w:t>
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
                <w:r><w:t>HeaderEffects</w:t></w:r>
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
                    <w:t>FootnoteEffects</w:t>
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

        const string minimalStyles =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml"/>
            """;

        const string minimalDocument =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p><w:r><w:t>NoModernGeometry</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Создаёт один DOCX ZIP с WordprocessingML document/styles,
        /// а также необязательными header/footnotes relationships.
        /// Все fixtures создаются во временном каталоге regression.
        /// </summary>
        string CreateDocx(
            string fileName,
            string body = documentXml,
            string styles = stylesXml,
            bool includeStories = true)
        {
            var path = Path.Combine(directory, fileName);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Записывает XML part как UTF-8 без BOM.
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
        /// Возвращает основной paragraph по тексту одного из его inlines.
        /// </summary>
        DocumentParagraph Paragraph(DocumentModel model, string text)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline => inline.Text == text));
        }

        /// <summary>
        /// Проверяет обязательный source color glow/shadow и
        /// присутствие или отсутствие reflection. Числовые атрибуты
        /// сверяются отдельными утверждениями.
        /// </summary>
        void AssertEffects(
            DocumentInline inline,
            string? glowColor,
            string? shadowColor,
            bool reflection,
            string scenario)
        {
            Assert(
                inline.Glow?.ColorValue == glowColor &&
                inline.ModernShadow?.ColorValue == shadowColor &&
                (inline.Reflection != null) == reflection,
                $"DOCX {scenario}: glow={inline.Glow}, " +
                $"shadow={inline.ModernShadow}, reflection={inline.Reflection}");
        }

        var path = CreateDocx("docx-glow-shadow-reflection.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        var baseDefault = Paragraph(
            model,
            "BaseDefault").Inlines.Single();

        AssertEffects(
            baseDefault,
            "accent2",
            "112233",
            true,
            "default paragraph style");
        Assert(
            baseDefault.Glow?.RadiusEmu == 6350 &&
            baseDefault.Glow.ColorKind == "schemeClr" &&
            baseDefault.ModernShadow?.Alignment == "tl" &&
            baseDefault.ModernShadow.BlurRadiusEmu == null &&
            baseDefault.Reflection?.FadeDirection == 21599999,
            "DOCX Base default paragraph replaces entire glow/shadow " +
            "but inherits independent reflection from docDefaults.");

        var defaults = Paragraph(
            model,
            "DocumentDefaults").Inlines.Single();

        AssertEffects(
            defaults,
            "A0B1C2",
            "accent1",
            true,
            "document defaults without paragraph override");

        Assert(
            defaults.Glow?.RadiusEmu == 27273042316900L &&
            defaults.ModernShadow?.BlurRadiusEmu == 6000 &&
            defaults.ModernShadow.DistanceEmu == 12000 &&
            defaults.ModernShadow.Direction == 0 &&
            defaults.ModernShadow.ScaleX == -20000 &&
            defaults.ModernShadow.ScaleY == 100000 &&
            defaults.ModernShadow.SkewX == -180000 &&
            defaults.ModernShadow.SkewY == 180000 &&
            defaults.ModernShadow.Alignment == "br" &&
            defaults.Reflection?.BlurRadiusEmu == 0 &&
            defaults.Reflection.StartAlpha == 0 &&
            defaults.Reflection.StartPosition == 0 &&
            defaults.Reflection.EndAlpha == 100000 &&
            defaults.Reflection.EndPosition == 100000 &&
            defaults.Reflection.DistanceEmu == 0 &&
            defaults.Reflection.Direction == 0 &&
            defaults.Reflection.FadeDirection == 21599999 &&
            defaults.Reflection.ScaleX == -100000 &&
            defaults.Reflection.ScaleY == 120000 &&
            defaults.Reflection.SkewX == -200000 &&
            defaults.Reflection.SkewY == 200000 &&
            defaults.Reflection.Alignment == "none",
            "DOCX exact numeric typed source fields for all three w14 effects.");

        var derived = Paragraph(model, "SameOneSameTwo");

        /// <summary>
        /// Находит effective inline по точному объединённому run text.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        Assert(
            derived.Inlines.Count == 8,
            "DOCX same source effects merge adjacent runs; " +
            "different effects preserve separate run boundaries.");

        AssertEffects(
            Run("SameOneSameTwo"),
            "accent2",
            "112233",
            true,
            "paragraph basedOn and reflection whole-property override");

        Assert(
            Run("SameOneSameTwo").Reflection is
            {
                BlurRadiusEmu: null,
                StartAlpha: null,
                DistanceEmu: null,
                Alignment: null
            },
            "DOCX present empty reflection clears all inherited attributes.");

        AssertEffects(
            Run("CharacterBase"),
            "778899",
            "ABCDEF",
            true,
            "character style overrides three independent properties");

        Assert(
            Run("CharacterBase").Glow?.RadiusEmu == 0 &&
            Run("CharacterBase").ModernShadow?.DistanceEmu == 0 &&
            Run("CharacterBase").ModernShadow!.Alignment == "tr" &&
            Run("CharacterBase").Reflection?.StartAlpha == 45000 &&
            Run("CharacterBase").Reflection!.DistanceEmu == 1000 &&
            Run("CharacterBase").Reflection!.Alignment == "b",
            "DOCX explicit zero versus null preserved in character style.");

        AssertEffects(
            Run("CharacterDerived"),
            "778899",
            "accent5",
            true,
            "character basedOn shadow whole-property override");

        Assert(
            Run("CharacterDerived").ModernShadow is
            {
                Direction: 21599999,
                Alignment: "none",
                DistanceEmu: null
            } &&
            Run("CharacterDerived").Reflection?.StartAlpha == 45000,
            "DOCX derived character style shadow does not inherit missing " +
            "attributes from parent shadow, other effects inherit independently.");

        AssertEffects(
            Run("DirectGlow"),
            "010203",
            "112233",
            true,
            "direct glow overrides whole property");

        Assert(
            Run("DirectGlow").Glow?.RadiusEmu == null,
            "DOCX direct glow without rad does not inherit parent radius.");

        AssertEffects(
            Run("DirectShadow"),
            "accent2",
            "556677",
            true,
            "direct shadow overrides whole property");

        Assert(
            Run("DirectShadow").ModernShadow is
            {
                BlurRadiusEmu: 0,
                DistanceEmu: 27273042316900L,
                Direction: 21599999,
                ScaleX: int.MinValue,
                ScaleY: int.MaxValue,
                SkewX: -5399999,
                SkewY: 5399999,
                Alignment: "br"
            },
            "DOCX shadow full numeric EMU/angle/percentage bounds.");

        AssertEffects(
            Run("DirectReflection"),
            "accent2",
            "112233",
            true,
            "direct reflection alone");

        Assert(
            Run("DirectReflection").Reflection is
            {
                BlurRadiusEmu: 27273042316900L,
                StartAlpha: 0,
                StartPosition: 100000,
                EndAlpha: 100000,
                EndPosition: 0,
                DistanceEmu: 27273042316900L,
                Direction: 21599999,
                FadeDirection: 21599999,
                ScaleX: int.MinValue,
                ScaleY: int.MaxValue,
                SkewX: -5399999,
                SkewY: 5399999,
                Alignment: "br"
            },
            "DOCX reflection full numeric source fields and bounds.");

        AssertEffects(
            Run("EmptyReflection"),
            "778899",
            "ABCDEF",
            true,
            "direct empty reflection resets character style while other effects inherit");

        Assert(
            Run("EmptyReflection").Reflection is
            {
                BlurRadiusEmu: null,
                StartAlpha: null,
                StartPosition: null,
                EndAlpha: null,
                EndPosition: null,
                DistanceEmu: null
            },
            "DOCX empty reflection overrides inherited nonempty source.");

        AssertEffects(
            Run("AfterFormatting"),
            "accent2",
            "112233",
            true,
            "later paragraph run inheritance");

        AssertContains(
            defaults.Glow!.SourceXml,
            "alpha",
            "DOCX glow full color transform source");
        AssertContains(
            defaults.ModernShadow!.SourceXml,
            "tint",
            "DOCX shadow schemeClr tint source");

        var heading = Paragraph(model, "HeadingEffects");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX modern geometry effects preserve heading anchors.");

        AssertEffects(
            heading.Inlines.Single(),
            "accent2",
            "112233",
            true,
            "heading style cascade");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();

        AssertEffects(
            tableInline,
            "778899",
            "ABCDEF",
            true,
            "table character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region =>
                region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();

        AssertEffects(
            headerInline,
            "accent2",
            "112233",
            true,
            "header base paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();

        AssertEffects(
            footnoteInline,
            "778899",
            "accent5",
            true,
            "footnote character style basedOn");

        var html = DocumentHtmlRenderer.Render(model, CreateRenderTheme());

        foreach (var fragment in new[]
                 {
                     "data-run-glow-radius-emu=\"27273042316900\"",
                     "data-run-glow-color-kind=\"srgbClr\"",
                     "data-run-glow-color-value=\"A0B1C2\"",
                     "data-run-glow-color-kind=\"schemeClr\"",
                     "data-run-modern-shadow-blur-radius-emu=\"6000\"",
                     "data-run-modern-shadow-distance-emu=\"12000\"",
                     "data-run-modern-shadow-direction=\"0\"",
                     "data-run-modern-shadow-scale-x=\"-20000\"",
                     "data-run-modern-shadow-skew-y=\"180000\"",
                     "data-run-modern-shadow-alignment=\"br\"",
                     "data-run-modern-shadow-color-value=\"accent1\"",
                     "data-run-reflection-blur-radius-emu=\"0\"",
                     "data-run-reflection-start-alpha=\"0\"",
                     "data-run-reflection-end-alpha=\"100000\"",
                     "data-run-reflection-fade-direction=\"21599999\"",
                     "data-run-reflection-scale-x=\"-100000\"",
                     "data-run-reflection-alignment=\"none\""
                 })
        {
            AssertContains(
                html,
                fragment,
                "DOCX original modern effect HTML attribute " + fragment);
        }

        AssertContains(
            html,
            "data-run-glow-xml=\"" +
            WebUtility.HtmlEncode(defaults.Glow!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped glow XML");
        AssertContains(
            html,
            "data-run-modern-shadow-xml=\"" +
            WebUtility.HtmlEncode(defaults.ModernShadow!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped shadow XML");
        AssertContains(
            html,
            "data-run-reflection-xml=\"" +
            WebUtility.HtmlEncode(defaults.Reflection!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped reflection XML");

        AssertContains(
            html,
            "data-run-modern-shadow-distance-emu=\"27273042316900\"",
            "DOCX shadow max EMU in HTML metadata");
        AssertContains(
            html,
            "data-run-reflection-start-position=\"100000\"",
            "DOCX reflection full fixed-percentage in HTML metadata");
        AssertContains(
            html,
            "data-run-reflection-skew-x=\"-5399999\"",
            "DOCX reflection negative fixed angle in HTML metadata");

        var directIndex = html.IndexOf(
            ">DirectShadow</span>",
            StringComparison.Ordinal);
        var directSpanIndex = directIndex < 0
            ? -1
            : html.LastIndexOf(
                "<span",
                directIndex,
                StringComparison.Ordinal);

        Assert(
            directSpanIndex >= 0 &&
            directIndex > directSpanIndex &&
            !html.Substring(
                    directSpanIndex,
                    directIndex - directSpanIndex)
                .Contains(
                    " style=",
                    StringComparison.Ordinal),
            "DOCX modern shadow run uses only metadata, not CSS text-shadow.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertEffects(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline =>
                    inline.Text == "CharacterDerived"),
            "778899",
            "accent5",
            true,
            "repeatable effect cascade");

        var absentPath = CreateDocx(
            "docx-modern-geometry-absent.docx",
            body: minimalDocument,
            styles: minimalStyles,
            includeStories: false);
        var absentModel = SupportedFormatRegistry.ReadDocument(absentPath);
        var absent = Paragraph(
                absentModel,
                "NoModernGeometry")
            .Inlines.Single();

        AssertEffects(
            absent,
            null,
            null,
            false,
            "absent modern effects");

        var absentHtml = DocumentHtmlRenderer.Render(
            absentModel,
            CreateRenderTheme());

        Assert(
            !absentHtml.Contains(
                "data-run-glow-",
                StringComparison.Ordinal) &&
            !absentHtml.Contains(
                "data-run-modern-shadow-",
                StringComparison.Ordinal) &&
            !absentHtml.Contains(
                "data-run-reflection-",
                StringComparison.Ordinal),
            "DOCX absent modern effects do not create HTML attributes.");

        const string invalidStyles =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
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
        /// Проверяет тип исключения и диагностическую подстроку при чтении
        /// повреждённого w14 effect из rPrDefault, не читая Books.
        /// </summary>
        void AssertInvalid(
            string name,
            string declaration,
            Type exceptionType,
            string diagnostic)
        {
            var invalidPath = CreateDocx(
                "docx-modern-geometry-invalid-" + name + ".docx",
                body: minimalDocument,
                styles: invalidStyles.Replace(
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
                $"DOCX invalid {name}: ожидались {exceptionType.Name} и " +
                $"{diagnostic}; получено {error}");
        }

        AssertInvalid(
            "duplicate-glow",
            """<w14:glow><w14:srgbClr w14:val="112233"/></w14:glow><w14:glow><w14:srgbClr w14:val="445566"/></w14:glow>""",
            typeof(InvalidDataException),
            "повторный w14:glow");

        AssertInvalid(
            "duplicate-shadow",
            """<w14:shadow><w14:srgbClr w14:val="112233"/></w14:shadow><w14:shadow><w14:srgbClr w14:val="445566"/></w14:shadow>""",
            typeof(InvalidDataException),
            "повторный w14:shadow");

        AssertInvalid(
            "duplicate-reflection",
            """<w14:reflection/><w14:reflection/>""",
            typeof(InvalidDataException),
            "повторный w14:reflection");

        AssertInvalid(
            "glow-missing-color",
            """<w14:glow w14:rad="10"/>""",
            typeof(InvalidDataException),
            "требует ровно один srgbClr/schemeClr цвет");

        AssertInvalid(
            "shadow-missing-color",
            """<w14:shadow w14:dist="10"/>""",
            typeof(InvalidDataException),
            "требует ровно один srgbClr/schemeClr цвет");

        AssertInvalid(
            "glow-multiple-colors",
            """<w14:glow><w14:srgbClr w14:val="112233"/><w14:srgbClr w14:val="445566"/></w14:glow>""",
            typeof(InvalidDataException),
            "требует ровно один srgbClr/schemeClr цвет");

        AssertInvalid(
            "glow-unsupported-color",
            """<w14:glow><w14:hslClr w14:val="11"/></w14:glow>""",
            typeof(NotSupportedException),
            "glow/hslClr");

        AssertInvalid(
            "glow-invalid-rgb",
            """<w14:glow><w14:srgbClr w14:val="ZZ0000"/></w14:glow>""",
            typeof(InvalidDataException),
            "6 RGB hex digits");

        AssertInvalid(
            "glow-invalid-scheme",
            """<w14:glow><w14:schemeClr w14:val="accent7"/></w14:glow>""",
            typeof(NotSupportedException),
            "schemeClr/@val=accent7");

        AssertInvalid(
            "glow-missing-transform-value",
            """<w14:glow><w14:srgbClr w14:val="AABBCC"><w14:alpha/></w14:srgbClr></w14:glow>""",
            typeof(InvalidDataException),
            "alpha требует w14:val");

        AssertInvalid(
            "glow-unknown-transform",
            """<w14:glow><w14:srgbClr w14:val="AABBCC"><w14:spin w14:val="2"/></w14:srgbClr></w14:glow>""",
            typeof(NotSupportedException),
            "srgbClr/spin");

        AssertInvalid(
            "glow-negative-radius",
            """<w14:glow w14:rad="-1"><w14:srgbClr w14:val="112233"/></w14:glow>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");

        AssertInvalid(
            "glow-radius-overflow",
            """<w14:glow w14:rad="27273042316901"><w14:srgbClr w14:val="112233"/></w14:glow>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");

        AssertInvalid(
            "glow-unknown-attribute",
            """<w14:glow w14:diameter="120"><w14:srgbClr w14:val="112233"/></w14:glow>""",
            typeof(NotSupportedException),
            "glow/@diameter");

        AssertInvalid(
            "shadow-invalid-distance",
            """<w14:shadow w14:dist="-12"><w14:srgbClr w14:val="112233"/></w14:shadow>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");

        AssertInvalid(
            "shadow-angle-overflow",
            """<w14:shadow w14:dir="21600000"><w14:srgbClr w14:val="112233"/></w14:shadow>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedAngle");

        AssertInvalid(
            "shadow-skew-overflow",
            """<w14:shadow w14:kx="-5400000"><w14:srgbClr w14:val="112233"/></w14:shadow>""",
            typeof(InvalidDataException),
            "ST_FixedAngle");

        AssertInvalid(
            "shadow-scale-overflow",
            """<w14:shadow w14:sx="2147483648"><w14:srgbClr w14:val="112233"/></w14:shadow>""",
            typeof(InvalidDataException),
            "ST_Percentage");

        AssertInvalid(
            "shadow-alignment-unsupported",
            """<w14:shadow w14:algn="outside"><w14:srgbClr w14:val="112233"/></w14:shadow>""",
            typeof(NotSupportedException),
            "shadow/@algn=outside");

        AssertInvalid(
            "shadow-nonempty-color-transform",
            """<w14:shadow><w14:srgbClr w14:val="112233"><w14:alpha w14:val="50000"><w14:extra/></w14:alpha></w14:srgbClr></w14:shadow>""",
            typeof(InvalidDataException),
            "alpha не допускает дочерние элементы");

        AssertInvalid(
            "reflection-alpha-overflow",
            """<w14:reflection w14:stA="100001"/>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedPercentage");

        AssertInvalid(
            "reflection-negative-position",
            """<w14:reflection w14:endPos="-1"/>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedPercentage");

        AssertInvalid(
            "reflection-distance-overflow",
            """<w14:reflection w14:dist="27273042316901"/>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");

        AssertInvalid(
            "reflection-fade-direction-overflow",
            """<w14:reflection w14:fadeDir="21600000"/>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedAngle");

        AssertInvalid(
            "reflection-skew-overflow",
            """<w14:reflection w14:ky="5400000"/>""",
            typeof(InvalidDataException),
            "ST_FixedAngle");

        AssertInvalid(
            "reflection-alignment",
            """<w14:reflection w14:algn="north"/>""",
            typeof(NotSupportedException),
            "reflection/@algn=north");

        AssertInvalid(
            "reflection-child",
            """<w14:reflection><w14:srgbClr w14:val="112233"/></w14:reflection>""",
            typeof(InvalidDataException),
            "reflection не допускает дочерние элементы");

        AssertInvalid(
            "reflection-unknown-attribute",
            """<w14:reflection w14:transparency="25"/>""",
            typeof(NotSupportedException),
            "reflection/@transparency");

        AssertInvalid(
            "glow-unexpected-text",
            """<w14:glow>invalid<w14:srgbClr w14:val="112233"/></w14:glow>""",
            typeof(InvalidDataException),
            "glow содержит неожиданный текст");
    }
}
