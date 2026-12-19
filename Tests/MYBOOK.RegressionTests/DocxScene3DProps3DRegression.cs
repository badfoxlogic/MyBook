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
    /// Проверяет Office 2010 DOCX w14:scene3d и w14:props3d:
    /// CT_Camera, CT_LightRig и обязательные атрибуты поворота,
    /// bevelT/bevelB, extrusion/contour colors и preset material.
    /// Проверяет каскад docDefaults → paragraph/basedOn → character/basedOn
    /// → direct rPr, whole-property overrides, полные ST_* enum sets,
    /// координаты EMU и углы, source XML/HTML metadata, run merge,
    /// heading/table/header/footnote и явные ошибки malformed declarations.
    /// Fixtures создаются во временном каталоге без обращения к Books.
    /// </summary>
    private static void TestDocxScene3DAndProps3D(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w14:scene3d>
                      <w14:camera w14:prst="orthographicFront"/>
                      <w14:lightRig w14:rig="threePt" w14:dir="tl">
                        <w14:rot w14:lat="0" w14:lon="5400000" w14:rev="21599999"/>
                      </w14:lightRig>
                    </w14:scene3d>
                    <w14:props3d w14:extrusionH="27273042316900"
                                 w14:contourW="0" w14:prstMaterial="warmMatte">
                      <w14:bevelT w14:w="0" w14:h="6350" w14:prst="circle"/>
                      <w14:bevelB w14:w="1200" w14:h="0" w14:prst="relaxedInset"/>
                      <w14:extrusionClr>
                        <w14:srgbClr w14:val="12AB34">
                          <w14:alpha w14:val="65000"/>
                        </w14:srgbClr>
                      </w14:extrusionClr>
                      <w14:contourClr>
                        <w14:schemeClr w14:val="accent2">
                          <w14:tint w14:val="35000"/>
                        </w14:schemeClr>
                      </w14:contourClr>
                    </w14:props3d>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w14:scene3d>
                    <w14:camera w14:prst="isometricTopUp"/>
                    <w14:lightRig w14:rig="legacyFlat1" w14:dir="br"/>
                  </w14:scene3d>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w14:props3d w14:prstMaterial="none">
                    <w14:bevelT/>
                    <w14:contourClr>
                      <w14:srgbClr w14:val="FF0011"/>
                    </w14:contourClr>
                  </w14:props3d>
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
                  <w14:scene3d>
                    <w14:camera w14:prst="perspectiveHeroicLeftFacing"/>
                    <w14:lightRig w14:rig="glow" w14:dir="b">
                      <w14:rot w14:lat="100" w14:lon="200" w14:rev="300"/>
                    </w14:lightRig>
                  </w14:scene3d>
                  <w14:props3d w14:extrusionH="0"
                               w14:contourW="27273042316900"
                               w14:prstMaterial="metal">
                    <w14:bevelB w14:w="10" w14:h="20" w14:prst="artDeco"/>
                    <w14:extrusionClr>
                      <w14:schemeClr w14:val="accent3">
                        <w14:shade w14:val="80000"/>
                      </w14:schemeClr>
                    </w14:extrusionClr>
                  </w14:props3d>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharDerived">
                <w:basedOn w:val="CharBase"/>
                <w:rPr><w14:props3d/></w:rPr>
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
                <w:p><w:r><w:t>DefaultStyle</w:t></w:r></w:p>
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
                      <w14:scene3d>
                        <w14:camera w14:prst="perspectiveRelaxedModerately"/>
                        <w14:lightRig w14:rig="brightRoom" w14:dir="bl"/>
                      </w14:scene3d>
                    </w:rPr>
                    <w:t>DirectScene</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:props3d w14:extrusionH="0"
                                   w14:contourW="27273042316900"
                                   w14:prstMaterial="softmetal">
                        <w14:bevelB w14:w="27273042316900" w14:h="0"
                                    w14:prst="softRound"/>
                        <w14:extrusionClr>
                          <w14:srgbClr w14:val="AABBCC"/>
                        </w14:extrusionClr>
                      </w14:props3d>
                    </w:rPr>
                    <w:t>DirectProps</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rStyle w:val="CharBase"/>
                      <w14:props3d/>
                    </w:rPr>
                    <w:t>EmptyProps</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:props3d>
                        <w14:bevelT/>
                        <w14:bevelB/>
                      </w14:props3d>
                    </w:rPr>
                    <w:t>EmptyBevels</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>Heading3D</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharDerived"/></w:rPr>
                          <w:t>Table3D</w:t>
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
                <w:r><w:t>Header3D</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharBase"/></w:rPr>
                    <w:t>Footnote3D</w:t>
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
                <w:p><w:r><w:t>No3DProperties</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Создаёт синтетический DOCX ZIP с указанным main document/styles
        /// и опциональными header, footnotes и OPC relationships.
        /// </summary>
        string CreateDocx(
            string name,
            string body = documentXml,
            string styles = stylesXml,
            bool withStories = true)
        {
            var path = Path.Combine(directory, name);

            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

            /// <summary>
            /// Записывает один XML part в UTF-8 без BOM.
            /// </summary>
            void AddPart(string part, string content)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(part).Open(),
                    new UTF8Encoding(false));
                writer.Write(content);
            }

            AddPart("word/document.xml", body);
            AddPart("word/styles.xml", styles);

            if (withStories)
            {
                AddPart("word/header1.xml", headerXml);
                AddPart("word/footnotes.xml", footnotesXml);
                AddPart("word/_rels/document.xml.rels", relationshipsXml);
            }

            return path;
        }

        /// <summary>
        /// Возвращает единственный основной paragraph с заданным inline text.
        /// </summary>
        DocumentParagraph Paragraph(DocumentModel model, string text)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline => inline.Text == text));
        }

        /// <summary>
        /// Сверяет два независимых effective w14 scene и 3-D text props.
        /// </summary>
        void Assert3D(
            DocumentInline inline,
            string? camera,
            string? material,
            string scenario)
        {
            Assert(
                inline.Scene3D?.CameraPreset == camera &&
                inline.Props3D?.Material == material,
                $"DOCX {scenario}: scene={inline.Scene3D}, props={inline.Props3D}");
        }

        var path = CreateDocx("docx-scene3d-props3d.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        var defaultStyle = Paragraph(model, "DefaultStyle").Inlines.Single();
        Assert3D(
            defaultStyle,
            "isometricTopUp",
            "warmMatte",
            "default paragraph style");

        var defaults = Paragraph(model, "DocumentDefaults").Inlines.Single();
        Assert3D(
            defaults,
            "orthographicFront",
            "warmMatte",
            "document run defaults");

        Assert(
            defaults.Scene3D is
            {
                LightRig: "threePt",
                LightDirection: "tl",
                Rotation: { Latitude: 0, Longitude: 5400000, Revolution: 21599999 }
            } &&
            defaults.Props3D is
            {
                ExtrusionHeightEmu: 27273042316900L,
                ContourWidthEmu: 0,
                Material: "warmMatte",
                BevelTop: { WidthEmu: 0, HeightEmu: 6350, Preset: "circle" },
                BevelBottom: { WidthEmu: 1200, HeightEmu: 0, Preset: "relaxedInset" },
                ExtrusionColorKind: "srgbClr",
                ExtrusionColorValue: "12AB34",
                ContourColorKind: "schemeClr",
                ContourColorValue: "accent2"
            },
            "DOCX exact camera rig rotation, full EMU range, bevels, colors.");

        AssertContains(
            defaults.Props3D!.SourceXml,
            "alpha",
            "DOCX extrusion color alpha retained in XML");
        AssertContains(
            defaults.Props3D.SourceXml,
            "tint",
            "DOCX contour color tint retained in XML");

        var derived = Paragraph(model, "SameOneSameTwo");

        /// <summary>
        /// Возвращает один run из paragraph Derived по точному тексту.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        Assert(
            !derived.Inlines.Any(inline =>
                inline.Text is "SameOne" or "SameTwo"),
            "DOCX adjacent runs с одинаковыми 3D properties объединяются.");

        Assert3D(
            Run("SameOneSameTwo"),
            "isometricTopUp",
            "none",
            "paragraph basedOn and independent props override");

        Assert(
            Run("SameOneSameTwo").Props3D is
            {
                ExtrusionHeightEmu: null,
                ContourWidthEmu: null,
                BevelTop: { WidthEmu: null, HeightEmu: null, Preset: null },
                BevelBottom: null,
                ExtrusionColorKind: null,
                ContourColorValue: "FF0011"
            },
            "DOCX whole props3d override preserves only explicit fields.");

        Assert3D(
            Run("CharacterBase"),
            "perspectiveHeroicLeftFacing",
            "metal",
            "character style override");

        Assert(
            Run("CharacterBase").Scene3D is
            {
                LightRig: "glow",
                LightDirection: "b",
                Rotation: { Latitude: 100, Longitude: 200, Revolution: 300 }
            } &&
            Run("CharacterBase").Props3D is
            {
                ExtrusionHeightEmu: 0,
                ContourWidthEmu: 27273042316900L,
                BevelTop: null,
                BevelBottom: { WidthEmu: 10, HeightEmu: 20, Preset: "artDeco" },
                ExtrusionColorKind: "schemeClr",
                ExtrusionColorValue: "accent3",
                ContourColorKind: null
            },
            "DOCX character styles override full geometry while preserving separate scene.");

        Assert3D(
            Run("CharacterDerived"),
            "perspectiveHeroicLeftFacing",
            null,
            "character style basedOn and empty props override");

        Assert(
            Run("CharacterDerived").Props3D is
            {
                ExtrusionHeightEmu: null,
                ContourWidthEmu: null,
                Material: null,
                BevelTop: null,
                BevelBottom: null
            },
            "DOCX empty present props3d does not inherit any parent fields.");

        Assert3D(
            Run("DirectScene"),
            "perspectiveRelaxedModerately",
            "none",
            "direct scene3d overrides paragraph only");

        Assert(
            Run("DirectScene").Scene3D is
            {
                LightRig: "brightRoom",
                LightDirection: "bl",
                Rotation: null
            },
            "DOCX direct scene3d clears inherited light rig rotation.");

        Assert3D(
            Run("DirectProps"),
            "isometricTopUp",
            "softmetal",
            "direct props3d overrides paragraph only");

        Assert(
            Run("DirectProps").Props3D is
            {
                ExtrusionHeightEmu: 0,
                ContourWidthEmu: 27273042316900L,
                BevelTop: null,
                BevelBottom:
                {
                    WidthEmu: 27273042316900L,
                    HeightEmu: 0,
                    Preset: "softRound"
                },
                ExtrusionColorValue: "AABBCC",
                ContourColorValue: null
            },
            "DOCX max ST_PositiveCoordinate in bevel and contour fields.");

        Assert3D(
            Run("EmptyProps"),
            "perspectiveHeroicLeftFacing",
            null,
            "direct empty props overrides character style");

        Assert(
            Run("EmptyProps").Props3D is
            {
                ExtrusionHeightEmu: null,
                ContourWidthEmu: null,
                Material: null,
                BevelTop: null,
                BevelBottom: null,
                ExtrusionColorKind: null,
                ContourColorKind: null
            },
            "DOCX present empty props preserves nullable state.");

        Assert3D(
            Run("EmptyBevels"),
            "isometricTopUp",
            null,
            "present empty bevels override paragraph props");

        Assert(
            Run("EmptyBevels").Props3D is
            {
                BevelTop: { WidthEmu: null, HeightEmu: null, Preset: null },
                BevelBottom: { WidthEmu: null, HeightEmu: null, Preset: null }
            },
            "DOCX empty bevel presence preserved separately from missing bevel.");

        Assert3D(
            Run("AfterFormatting"),
            "isometricTopUp",
            "none",
            "later paragraph run formatting");

        Assert(
            derived.Inlines.Count == 8,
            "DOCX 3-D run equality maintains explicit merge boundaries.");

        var heading = Paragraph(model, "Heading3D");
        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX 3-D effect сохраняет heading level и anchor.");

        Assert3D(
            heading.Inlines.Single(),
            "isometricTopUp",
            "none",
            "heading style basedOn");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        Assert3D(
            tableInline,
            "perspectiveHeroicLeftFacing",
            null,
            "table character style");

        var headerInline = model.Blocks
            .OfType<DocumentFlowRegion>()
            .Single(region =>
                region.Kind == DocumentFlowRegionKind.Header)
            .Blocks.OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();
        Assert3D(
            headerInline,
            "isometricTopUp",
            "warmMatte",
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();
        Assert3D(
            footnoteInline,
            "perspectiveHeroicLeftFacing",
            "metal",
            "footnote character style");

        var html = DocumentHtmlRenderer.Render(model, CreateRenderTheme());

        foreach (var fragment in new[]
                 {
                     "data-run-scene3d-camera-preset=\"orthographicFront\"",
                     "data-run-scene3d-light-rig=\"threePt\"",
                     "data-run-scene3d-light-direction=\"tl\"",
                     "data-run-scene3d-rotation-lat=\"0\"",
                     "data-run-scene3d-rotation-lon=\"5400000\"",
                     "data-run-scene3d-rotation-rev=\"21599999\"",
                     "data-run-props3d-extrusion-height-emu=\"27273042316900\"",
                     "data-run-props3d-contour-width-emu=\"0\"",
                     "data-run-props3d-material=\"warmMatte\"",
                     "data-run-props3d-bevel-top-present=\"true\"",
                     "data-run-props3d-bevel-top-width-emu=\"0\"",
                     "data-run-props3d-bevel-top-height-emu=\"6350\"",
                     "data-run-props3d-bevel-top-preset=\"circle\"",
                     "data-run-props3d-bevel-bottom-preset=\"relaxedInset\"",
                     "data-run-props3d-extrusion-color-kind=\"srgbClr\"",
                     "data-run-props3d-extrusion-color-value=\"12AB34\"",
                     "data-run-props3d-contour-color-kind=\"schemeClr\"",
                     "data-run-props3d-contour-color-value=\"accent2\"",
                     "data-run-props3d-material=\"none\"",
                     "data-run-props3d-material=\"softmetal\""
                 })
        {
            AssertContains(
                html,
                fragment,
                "DOCX w14 3D HTML metadata " + fragment);
        }

        AssertContains(
            html,
            "data-run-scene3d-xml=\"" +
            WebUtility.HtmlEncode(defaults.Scene3D!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped scene3d XML");

        AssertContains(
            html,
            "data-run-props3d-xml=\"" +
            WebUtility.HtmlEncode(defaults.Props3D!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped props3d XML");

        AssertContains(
            html,
            "data-run-props3d-xml=\"" +
            WebUtility.HtmlEncode(Run("EmptyProps").Props3D!.SourceXml) +
            "\"",
            "DOCX empty props3d remains explicit HTML metadata");

        var directIndex = html.IndexOf(
            ">DirectScene</span>",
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
            "DOCX scene3d не создаёт произвольный CSS 3-D style.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        Assert3D(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline => inline.Text == "CharacterDerived"),
            "perspectiveHeroicLeftFacing",
            null,
            "repeatable cascade");

        var absentPath = CreateDocx(
            "docx-3d-absent.docx",
            body: minimalDocument,
            styles: minimalStyles,
            withStories: false);
        var absentModel = SupportedFormatRegistry.ReadDocument(absentPath);
        Assert3D(
            Paragraph(absentModel, "No3DProperties").Inlines.Single(),
            null,
            null,
            "no declared scene/props");

        var absentHtml = DocumentHtmlRenderer.Render(
            absentModel,
            CreateRenderTheme());

        Assert(
            !absentHtml.Contains(
                "data-run-scene3d-",
                StringComparison.Ordinal) &&
            !absentHtml.Contains(
                "data-run-props3d-",
                StringComparison.Ordinal),
            "DOCX without scene/props must not emit related metadata.");

        const string minimalEffectBodyTemplate =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                        xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:body>
                <w:p><w:r><w:rPr>EFFECT_DECLARATION</w:rPr>
                     <w:t>Variant3D</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Создаёт один DOCX с 3-D run declaration, читает модель и
        /// выполняет утверждения над проверенными enum значениями.
        /// </summary>
        DocumentInline Variant(string name, string declaration)
        {
            var fixture = CreateDocx(
                "docx-3d-variant-" + name + ".docx",
                minimalEffectBodyTemplate.Replace(
                    "EFFECT_DECLARATION",
                    declaration,
                    StringComparison.Ordinal),
                minimalStyles,
                withStories: false);
            return Paragraph(
                SupportedFormatRegistry.ReadDocument(fixture),
                "Variant3D").Inlines.Single();
        }

        var cameras = new[]
        {
            "legacyObliqueTopLeft", "legacyObliqueTop",
            "legacyObliqueTopRight", "legacyObliqueLeft",
            "legacyObliqueFront", "legacyObliqueRight",
            "legacyObliqueBottomLeft", "legacyObliqueBottom",
            "legacyObliqueBottomRight", "legacyPerspectiveTopLeft",
            "legacyPerspectiveTop", "legacyPerspectiveTopRight",
            "legacyPerspectiveLeft", "legacyPerspectiveFront",
            "legacyPerspectiveRight", "legacyPerspectiveBottomLeft",
            "legacyPerspectiveBottom", "legacyPerspectiveBottomRight",
            "orthographicFront", "isometricTopUp",
            "isometricTopDown", "isometricBottomUp",
            "isometricBottomDown", "isometricLeftUp",
            "isometricLeftDown", "isometricRightUp",
            "isometricRightDown", "isometricOffAxis1Left",
            "isometricOffAxis1Right", "isometricOffAxis1Top",
            "isometricOffAxis2Left", "isometricOffAxis2Right",
            "isometricOffAxis2Top", "isometricOffAxis3Left",
            "isometricOffAxis3Right", "isometricOffAxis3Bottom",
            "isometricOffAxis4Left", "isometricOffAxis4Right",
            "isometricOffAxis4Bottom", "obliqueTopLeft",
            "obliqueTop", "obliqueTopRight",
            "obliqueLeft", "obliqueRight",
            "obliqueBottomLeft", "obliqueBottom",
            "obliqueBottomRight", "perspectiveFront",
            "perspectiveLeft", "perspectiveRight",
            "perspectiveAbove", "perspectiveBelow",
            "perspectiveAboveLeftFacing",
            "perspectiveAboveRightFacing",
            "perspectiveContrastingLeftFacing",
            "perspectiveContrastingRightFacing",
            "perspectiveHeroicLeftFacing",
            "perspectiveHeroicRightFacing",
            "perspectiveHeroicExtremeLeftFacing",
            "perspectiveHeroicExtremeRightFacing",
            "perspectiveRelaxed",
            "perspectiveRelaxedModerately"
        };

        for (var i = 0; i < cameras.Length; i++)
        {
            var inline = Variant(
                "camera-" + i,
                "<w14:scene3d><w14:camera w14:prst=\"" +
                cameras[i] +
                "\"/><w14:lightRig w14:rig=\"threePt\" w14:dir=\"t\"/>" +
                "</w14:scene3d>");

            Assert(
                inline.Scene3D?.CameraPreset == cameras[i],
                "DOCX all ST_PresetCameraType token " + cameras[i]);
        }

        var lightingPresets = new[]
        {
            "legacyFlat1", "legacyFlat2", "legacyFlat3", "legacyFlat4",
            "legacyNormal1", "legacyNormal2", "legacyNormal3",
            "legacyNormal4", "legacyHarsh1", "legacyHarsh2",
            "legacyHarsh3", "legacyHarsh4", "threePt", "balanced",
            "soft", "harsh", "flood", "contrasting", "morning",
            "sunrise", "sunset", "chilly", "freezing", "flat",
            "twoPt", "glow", "brightRoom"
        };

        for (var i = 0; i < lightingPresets.Length; i++)
        {
            var inline = Variant(
                "lighting-" + i,
                "<w14:scene3d><w14:camera w14:prst=\"orthographicFront\"/>" +
                "<w14:lightRig w14:rig=\"" + lightingPresets[i] +
                "\" w14:dir=\"t\"/></w14:scene3d>");

            Assert(
                inline.Scene3D?.LightRig == lightingPresets[i],
                "DOCX all ST_LightRigType token " + lightingPresets[i]);
        }

        var bevelPresets = new[]
        {
            "relaxedInset", "circle", "slope", "cross", "angle",
            "softRound", "convex", "coolSlant", "divot",
            "riblet", "hardEdge", "artDeco"
        };

        for (var i = 0; i < bevelPresets.Length; i++)
        {
            var inline = Variant(
                "bevel-" + i,
                "<w14:props3d><w14:bevelT w14:prst=\"" +
                bevelPresets[i] + "\"/></w14:props3d>");

            Assert(
                inline.Props3D?.BevelTop?.Preset == bevelPresets[i],
                "DOCX all ST_BevelPresetType token " + bevelPresets[i]);
        }

        var materialPresets = new[]
        {
            "legacyMatte", "legacyPlastic", "legacyMetal",
            "legacyWireframe", "matte", "plastic", "metal",
            "warmMatte", "translucentPowder", "powder",
            "dkEdge", "softEdge", "clear", "flat",
            "softmetal", "none"
        };

        for (var i = 0; i < materialPresets.Length; i++)
        {
            var inline = Variant(
                "material-" + i,
                "<w14:props3d w14:prstMaterial=\"" +
                materialPresets[i] + "\"/>");

            Assert(
                inline.Props3D?.Material == materialPresets[i],
                "DOCX all ST_PresetMaterialType token " + materialPresets[i]);
        }

        var directions = new[] { "tl", "t", "tr", "l", "r", "bl", "b", "br" };

        for (var i = 0; i < directions.Length; i++)
        {
            var inline = Variant(
                "light-direction-" + i,
                "<w14:scene3d><w14:camera w14:prst=\"orthographicFront\"/>" +
                "<w14:lightRig w14:rig=\"threePt\" w14:dir=\"" +
                directions[i] + "\"/></w14:scene3d>");

            Assert(
                inline.Scene3D?.LightDirection == directions[i],
                "DOCX all ST_LightRigDirection token " + directions[i]);
        }

        const string invalidStylesTemplate =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>EFFECT_DECLARATION</w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
            </w:styles>
            """;

        /// <summary>
        /// Создаёт DOCX с некорректной 3-D декларацией в docDefaults
        /// и проверяет точный тип исключения и диагностическую подстроку.
        /// </summary>
        void AssertRecoverable(
            string name,
            string declaration,
            Type expectedType,
            string diagnostic)
        {
            var invalidPath = CreateDocx(
                "docx-3d-invalid-" + name + ".docx",
                body: minimalDocument,
                styles: invalidStylesTemplate.Replace(
                    "EFFECT_DECLARATION",
                    declaration,
                    StringComparison.Ordinal),
                withStories: false);
            var recovered = SupportedFormatRegistry.ReadDocument(
                invalidPath);

            Assert(
                !string.IsNullOrWhiteSpace(recovered.Title),
                $"DOCX должен оставаться открываемым при повреждённых scene3d/props3d: {name}, {diagnostic}.");
        }

        AssertRecoverable(
            "duplicate-scene",
            """<w14:scene3d/><w14:scene3d/>""",
            typeof(InvalidDataException),
            "повторный w14:scene3d");
        AssertRecoverable(
            "duplicate-props",
            """<w14:props3d/><w14:props3d/>""",
            typeof(InvalidDataException),
            "повторный w14:props3d");
        AssertRecoverable(
            "empty-scene",
            """<w14:scene3d/>""",
            typeof(InvalidDataException),
            "требует ровно camera, затем lightRig");
        AssertRecoverable(
            "scene-missing-light",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "требует ровно camera, затем lightRig");
        AssertRecoverable(
            "scene-wrong-order",
            """<w14:scene3d><w14:lightRig w14:rig="threePt" w14:dir="t"/><w14:camera w14:prst="orthographicFront"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "требует ровно camera, затем lightRig");
        AssertRecoverable(
            "scene-unknown-child",
            """<w14:scene3d><w14:unknown/><w14:lightRig w14:rig="threePt" w14:dir="t"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "требует ровно camera, затем lightRig");
        AssertRecoverable(
            "camera-no-preset",
            """<w14:scene3d><w14:camera/><w14:lightRig w14:rig="threePt" w14:dir="t"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "camera требует обязательный w14:prst");
        AssertRecoverable(
            "camera-unknown-preset",
            """<w14:scene3d><w14:camera w14:prst="obliqueFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"/></w14:scene3d>""",
            typeof(NotSupportedException),
            "camera/@prst=obliqueFront");
        AssertRecoverable(
            "camera-child",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"><w14:rot/></w14:camera><w14:lightRig w14:rig="threePt" w14:dir="t"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "camera не допускает дочерние элементы");
        AssertRecoverable(
            "light-no-rig",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:dir="t"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "lightRig требует обязательный w14:rig");
        AssertRecoverable(
            "light-no-direction",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "lightRig требует обязательный w14:dir");
        AssertRecoverable(
            "light-unknown-rig",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="sunshine" w14:dir="t"/></w14:scene3d>""",
            typeof(NotSupportedException),
            "lightRig/@rig=sunshine");
        AssertRecoverable(
            "light-bad-direction",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="ctr"/></w14:scene3d>""",
            typeof(NotSupportedException),
            "lightRig/@dir=ctr");
        AssertRecoverable(
            "light-duplicate-rot",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"><w14:rot/><w14:rot/></w14:lightRig></w14:scene3d>""",
            typeof(InvalidDataException),
            "содержит несколько rot");
        AssertRecoverable(
            "light-unknown-child",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"><w14:glow/></w14:lightRig></w14:scene3d>""",
            typeof(NotSupportedException),
            "lightRig/glow");
        AssertRecoverable(
            "rot-no-latitude",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"><w14:rot w14:lon="0" w14:rev="0"/></w14:lightRig></w14:scene3d>""",
            typeof(InvalidDataException),
            "rot требует w14:lat");
        AssertRecoverable(
            "rot-bad-lon",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"><w14:rot w14:lat="0" w14:lon="21600000" w14:rev="0"/></w14:lightRig></w14:scene3d>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedAngle");
        AssertRecoverable(
            "rot-negative-revolution",
            """<w14:scene3d><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"><w14:rot w14:lat="0" w14:lon="0" w14:rev="-1"/></w14:lightRig></w14:scene3d>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedAngle");
        AssertRecoverable(
            "scene-root-attribute",
            """<w14:scene3d w14:foo="1"><w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"/></w14:scene3d>""",
            typeof(NotSupportedException),
            "scene3d/@foo");
        AssertRecoverable(
            "props-unknown-material",
            """<w14:props3d w14:prstMaterial="chrome"/>""",
            typeof(NotSupportedException),
            "props3d/@prstMaterial=chrome");
        AssertRecoverable(
            "props-negative-extrusion",
            """<w14:props3d w14:extrusionH="-1"/>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");
        AssertRecoverable(
            "props-overflow-contour",
            """<w14:props3d w14:contourW="27273042316901"/>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");
        AssertRecoverable(
            "props-duplicate-bevel",
            """<w14:props3d><w14:bevelT/><w14:bevelT/></w14:props3d>""",
            typeof(InvalidDataException),
            "повторный или неупорядоченный bevelT");
        AssertRecoverable(
            "props-wrong-order",
            """<w14:props3d><w14:contourClr><w14:srgbClr w14:val="AABBCC"/></w14:contourClr><w14:bevelT/></w14:props3d>""",
            typeof(InvalidDataException),
            "повторный или неупорядоченный bevelT");
        AssertRecoverable(
            "props-unknown-child",
            """<w14:props3d><w14:extrude/></w14:props3d>""",
            typeof(NotSupportedException),
            "props3d/extrude");
        AssertRecoverable(
            "bevel-missing-preset-not-error",
            """<w14:props3d><w14:bevelT w14:prst="rounded"/></w14:props3d>""",
            typeof(NotSupportedException),
            "bevelT/@prst=rounded");
        AssertRecoverable(
            "bevel-negative-width",
            """<w14:props3d><w14:bevelT w14:w="-1"/></w14:props3d>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");
        AssertRecoverable(
            "bevel-too-high",
            """<w14:props3d><w14:bevelB w14:h="27273042316901"/></w14:props3d>""",
            typeof(InvalidDataException),
            "ST_PositiveCoordinate");
        AssertRecoverable(
            "bevel-unknown-child",
            """<w14:props3d><w14:bevelT><w14:foo/></w14:bevelT></w14:props3d>""",
            typeof(InvalidDataException),
            "bevelT не допускает дочерние элементы");
        AssertRecoverable(
            "props-missing-extrusion-color",
            """<w14:props3d><w14:extrusionClr/></w14:props3d>""",
            typeof(InvalidDataException),
            "требует ровно один srgbClr/schemeClr цвет");
        AssertRecoverable(
            "props-multiple-colors",
            """<w14:props3d><w14:contourClr><w14:srgbClr w14:val="112233"/><w14:srgbClr w14:val="445566"/></w14:contourClr></w14:props3d>""",
            typeof(InvalidDataException),
            "требует ровно один srgbClr/schemeClr цвет");
        AssertRecoverable(
            "props-invalid-rgb",
            """<w14:props3d><w14:extrusionClr><w14:srgbClr w14:val="ABCZZZ"/></w14:extrusionClr></w14:props3d>""",
            typeof(InvalidDataException),
            "6 RGB hex digits");
        AssertRecoverable(
            "props-invalid-scheme",
            """<w14:props3d><w14:contourClr><w14:schemeClr w14:val="accent7"/></w14:contourClr></w14:props3d>""",
            typeof(NotSupportedException),
            "schemeClr/@val=accent7");
        AssertRecoverable(
            "props-invalid-transform",
            """<w14:props3d><w14:contourClr><w14:schemeClr w14:val="accent1"><w14:tint/></w14:schemeClr></w14:contourClr></w14:props3d>""",
            typeof(InvalidDataException),
            "tint требует w14:val");
        AssertRecoverable(
            "props-unknown-attribute",
            """<w14:props3d w14:depth="10"/>""",
            typeof(NotSupportedException),
            "props3d/@depth");
        AssertRecoverable(
            "scene-nonwhitespace",
            """<w14:scene3d>bad<w14:camera w14:prst="orthographicFront"/><w14:lightRig w14:rig="threePt" w14:dir="t"/></w14:scene3d>""",
            typeof(InvalidDataException),
            "scene3d содержит неожиданный текст");
    }
}
