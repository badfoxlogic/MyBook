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
    /// Проверяет Office 2010 DOCX w14:textFill и w14:textOutline:
    /// независимое наследование document defaults, paragraph/character
    /// styles c basedOn и direct w:rPr, noFill/solidFill/gradFill,
    /// stroke attributes/dash/join, full normalized source XML,
    /// HTML-escaped data-* без CSS approximations, merge boundaries,
    /// heading/table/header/footnote и диагностику malformed OOXML.
    /// Синтетические fixtures не обращаются к пользовательским Books.
    /// </summary>
    private static void TestDocxModernTextFillOutline(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                      xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
              <w:docDefaults>
                <w:rPrDefault>
                  <w:rPr>
                    <w14:textFill>
                      <w14:solidFill>
                        <w14:srgbClr w14:val="F07020">
                          <w14:alpha w14:val="80000"/>
                        </w14:srgbClr>
                      </w14:solidFill>
                    </w14:textFill>
                    <w14:textOutline w14:w="25400" w14:cap="flat">
                      <w14:solidFill>
                        <w14:schemeClr w14:val="accent1">
                          <w14:shade w14:val="80000"/>
                        </w14:schemeClr>
                      </w14:solidFill>
                      <w14:prstDash w14:val="dot"/>
                      <w14:round/>
                    </w14:textOutline>
                  </w:rPr>
                </w:rPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:styleId="Base" w:default="1">
                <w:rPr>
                  <w14:textFill>
                    <w14:gradFill>
                      <w14:gsLst>
                        <w14:gs w14:pos="0">
                          <w14:srgbClr w14:val="123456"/>
                        </w14:gs>
                        <w14:gs w14:pos="100000">
                          <w14:schemeClr w14:val="accent2">
                            <w14:tint w14:val="35000"/>
                          </w14:schemeClr>
                        </w14:gs>
                      </w14:gsLst>
                      <w14:lin w14:ang="5400000" w14:scaled="true"/>
                    </w14:gradFill>
                  </w14:textFill>
                  <w14:textOutline w14:w="12700" w14:cap="rnd"
                                   w14:cmpd="dbl" w14:algn="in">
                    <w14:solidFill>
                      <w14:srgbClr w14:val="ABCDEF"/>
                    </w14:solidFill>
                    <w14:prstDash w14:val="dash"/>
                    <w14:bevel/>
                  </w14:textOutline>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Derived">
                <w:basedOn w:val="Base"/>
                <w:rPr>
                  <w14:textOutline>
                    <w14:noFill/>
                  </w14:textOutline>
                </w:rPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Plain">
                <w:pPr><w:jc w:val="left"/></w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Heading1">
                <w:basedOn w:val="Derived"/>
              </w:style>
              <w:style w:type="character" w:styleId="CharNoFill">
                <w:rPr>
                  <w14:textFill><w14:noFill/></w14:textFill>
                </w:rPr>
              </w:style>
              <w:style w:type="character" w:styleId="CharSolid">
                <w:basedOn w:val="CharNoFill"/>
                <w:rPr>
                  <w14:textFill>
                    <w14:solidFill>
                      <w14:schemeClr w14:val="accent3">
                        <w14:lumMod w14:val="65000"/>
                      </w14:schemeClr>
                    </w14:solidFill>
                  </w14:textFill>
                  <w14:textOutline w14:w="0" w14:cmpd="tri">
                    <w14:solidFill/>
                    <w14:prstDash/>
                    <w14:miter w14:lim="120000"/>
                  </w14:textOutline>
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
                  <w:r><w:t>DefaultStyle</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharNoFill"/></w:rPr>
                    <w:t>CharacterNoFill</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr><w:rStyle w:val="CharSolid"/></w:rPr>
                    <w:t>CharacterSolid</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:textFill/>
                    </w:rPr>
                    <w:t>EmptyTextFill</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:textOutline/>
                    </w:rPr>
                    <w:t>EmptyTextOutline</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:textFill>
                        <w14:gradFill>
                          <w14:gsLst>
                            <w14:gs w14:pos="0">
                              <w14:srgbClr w14:val="0055AA"/>
                            </w14:gs>
                            <w14:gs w14:pos="100000">
                              <w14:srgbClr w14:val="55AA00">
                                <w14:alpha w14:val="30000"/>
                              </w14:srgbClr>
                            </w14:gs>
                          </w14:gsLst>
                          <w14:path w14:path="circle">
                            <w14:fillToRect w14:l="10000" w14:t="20000"/>
                          </w14:path>
                        </w14:gradFill>
                      </w14:textFill>
                      <w14:textOutline w14:w="20116800" w14:cap="sq"
                                       w14:cmpd="thickThin" w14:algn="ctr">
                        <w14:gradFill>
                          <w14:gsLst>
                            <w14:gs w14:pos="0">
                              <w14:srgbClr w14:val="AA0000"/>
                            </w14:gs>
                            <w14:gs w14:pos="100000">
                              <w14:srgbClr w14:val="0000AA"/>
                            </w14:gs>
                          </w14:gsLst>
                        </w14:gradFill>
                        <w14:prstDash w14:val="lgDashDotDot"/>
                        <w14:round/>
                      </w14:textOutline>
                    </w:rPr>
                    <w:t>DirectGradient</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w:rStyle w:val="CharSolid"/>
                      <w14:textFill><w14:noFill/></w14:textFill>
                    </w:rPr>
                    <w:t>DirectNoFillWins</w:t>
                  </w:r>
                  <w:r>
                    <w:rPr>
                      <w14:textFill>
                        <w14:solidFill/>
                      </w14:textFill>
                    </w:rPr>
                    <w:t>DefaultBlackSolid</w:t>
                  </w:r>
                  <w:r><w:t>AfterFormatting</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Heading1"/></w:pPr>
                  <w:r><w:t>HeadingFill</w:t></w:r>
                </w:p>
                <w:tbl>
                  <w:tr>
                    <w:tc>
                      <w:p>
                        <w:pPr><w:pStyle w:val="Derived"/></w:pPr>
                        <w:r>
                          <w:rPr><w:rStyle w:val="CharSolid"/></w:rPr>
                          <w:t>TableFill</w:t>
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
                <w:r><w:t>HeaderFill</w:t></w:r>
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
                    <w:rPr><w:rStyle w:val="CharNoFill"/></w:rPr>
                    <w:t>FootnoteFill</w:t>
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
                <w:p><w:r><w:t>NoModernEffects</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        /// <summary>
        /// Создаёт автономный DOCX из WordprocessingML XML parts.
        /// includeStories=false исключает header/footnotes/relationships
        /// для отдельных negative cases без внешних style dependencies.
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
            /// Создаёт один XML ZIP entry в UTF-8 без BOM.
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

            if (includeStories)
            {
                AddPart("word/header1.xml", headerXml);
                AddPart("word/footnotes.xml", footnotesXml);
                AddPart("word/_rels/document.xml.rels", relationshipsXml);
            }

            return path;
        }

        /// <summary>
        /// Находит основной paragraph по точному тексту одного inline.
        /// </summary>
        DocumentParagraph Paragraph(DocumentModel model, string text)
        {
            return model.Blocks
                .OfType<DocumentParagraph>()
                .Single(paragraph =>
                    paragraph.Inlines.Any(inline => inline.Text == text));
        }

        /// <summary>
        /// Проверяет effective modern fill и outline свойства.
        /// Вложенное XML используется только для source validation.
        /// </summary>
        void AssertEffects(
            DocumentInline inline,
            string? fillKind,
            string? outlineKind,
            int? outlineWidth,
            string scenario)
        {
            Assert(
                inline.TextFill?.Kind == fillKind &&
                inline.TextOutline?.FillKind == outlineKind &&
                inline.TextOutline?.WidthEmu == outlineWidth,
                $"DOCX {scenario}: fill={inline.TextFill}, outline={inline.TextOutline}");
        }

        var path = CreateDocx("docx-modern-text-fill-outline.docx");
        var model = SupportedFormatRegistry.ReadDocument(path);

        AssertEffects(
            Paragraph(model, "DefaultStyle").Inlines.Single(),
            "gradient",
            "solid",
            12700,
            "default paragraph style");

        AssertEffects(
            Paragraph(model, "DocumentDefaults").Inlines.Single(),
            "solid",
            "solid",
            25400,
            "document run defaults");

        var derived = Paragraph(model, "SameOneSameTwo");

        /// <summary>
        /// Возвращает один run по точному тексту в Derived paragraph.
        /// </summary>
        DocumentInline Run(string text)
        {
            return derived.Inlines.Single(inline => inline.Text == text);
        }

        AssertEffects(
            Run("SameOneSameTwo"),
            "gradient",
            "none",
            null,
            "paragraph basedOn with independent outline reset");

        Assert(
            !derived.Inlines.Any(inline => inline.Text is "SameOne" or "SameTwo"),
            "DOCX adjacent runs с одинаковыми modern effects объединяются.");

        AssertEffects(
            Run("CharacterNoFill"),
            "none",
            "none",
            null,
            "character style noFill reset");

        AssertEffects(
            Run("CharacterSolid"),
            "solid",
            "solid",
            0,
            "character style basedOn with whole-property overrides");

        AssertEffects(
            Run("EmptyTextFill"),
            "default",
            "none",
            null,
            "present empty textFill uses Word default solid black");

        AssertEffects(
            Run("EmptyTextOutline"),
            "gradient",
            "default",
            null,
            "present empty textOutline clears inherited outline attributes");

        AssertEffects(
            Run("DirectGradient"),
            "gradient",
            "gradient",
            20116800,
            "direct path and gradient outline");

        AssertEffects(
            Run("DirectNoFillWins"),
            "none",
            "solid",
            0,
            "direct noFill overrides character solid while preserving its outline");

        AssertEffects(
            Run("DefaultBlackSolid"),
            "solid",
            "none",
            null,
            "empty solidFill preserves implicit black default");

        AssertEffects(
            Run("AfterFormatting"),
            "gradient",
            "none",
            null,
            "later inherited paragraph formatting");

        Assert(
            derived.Inlines.Count == 9,
            "DOCX modern text effects preserve distinct formatting boundaries.");

        Assert(
            Run("DirectGradient").TextOutline is
            {
                Cap: "sq",
                Compound: "thickThin",
                Alignment: "ctr",
                Dash: "lgDashDotDot",
                Join: "round"
            },
            "DOCX outline width/cap/compound/alignment/dash/join сохраняются независимо.");

        AssertContains(
            Run("SameOneSameTwo").TextFill!.SourceXml,
            "35000",
            "DOCX gradient tint XML source");
        AssertContains(
            Run("DirectGradient").TextFill!.SourceXml,
            "fillToRect",
            "DOCX path gradient source subtree");
        AssertContains(
            Run("DirectGradient").TextOutline!.SourceXml,
            "AA0000",
            "DOCX outline gradient nested color source");
        AssertContains(
            Run("CharacterSolid").TextOutline!.SourceXml,
            "lim=\"120000\"",
            "DOCX outline miter source attribute");

        var heading = Paragraph(model, "HeadingFill");

        Assert(
            heading.HeadingLevel == 1 &&
            heading.AnchorId == "docx-heading-1",
            "DOCX modern text effects сохраняют heading anchor.");
        AssertEffects(
            heading.Inlines.Single(),
            "gradient",
            "none",
            null,
            "heading style");

        var tableInline = model.Blocks
            .OfType<DocumentTable>()
            .Single()
            .Rows[0].Cells[0].Blocks
            .OfType<DocumentParagraph>()
            .Single()
            .Inlines.Single();

        AssertEffects(
            tableInline,
            "solid",
            "solid",
            0,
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
            "gradient",
            "solid",
            12700,
            "header paragraph style");

        var footnoteInline = model.Blocks
            .OfType<DocumentParagraph>()
            .Single(paragraph => paragraph.IsNote)
            .Inlines.Single();

        AssertEffects(
            footnoteInline,
            "none",
            "none",
            null,
            "footnote character noFill");

        var html = DocumentHtmlRenderer.Render(model, CreateRenderTheme());

        AssertContains(
            html,
            "data-run-text-fill-kind=\"gradient\"",
            "DOCX fill gradient HTML metadata");
        AssertContains(
            html,
            "data-run-text-fill-kind=\"none\"",
            "DOCX explicit noFill metadata");
        AssertContains(
            html,
            "data-run-text-fill-kind=\"default\"",
            "DOCX empty textFill metadata");
        AssertContains(
            html,
            "data-run-text-outline-fill-kind=\"gradient\"",
            "DOCX outline gradient metadata");
        AssertContains(
            html,
            "data-run-text-outline-width-emu=\"20116800\"",
            "DOCX full ST_LineWidth boundary metadata");
        AssertContains(
            html,
            "data-run-text-outline-cap=\"sq\"",
            "DOCX cap metadata");
        AssertContains(
            html,
            "data-run-text-outline-compound=\"thickThin\"",
            "DOCX compound line metadata");
        AssertContains(
            html,
            "data-run-text-outline-alignment=\"ctr\"",
            "DOCX pen alignment metadata");
        AssertContains(
            html,
            "data-run-text-outline-dash=\"lgDashDotDot\"",
            "DOCX preset dash metadata");
        AssertContains(
            html,
            "data-run-text-outline-join=\"round\"",
            "DOCX line join metadata");

        AssertContains(
            html,
            "data-run-text-fill-xml=\"" +
            WebUtility.HtmlEncode(Run("DirectGradient").TextFill!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped fill XML");

        AssertContains(
            html,
            "data-run-text-outline-xml=\"" +
            WebUtility.HtmlEncode(Run("DirectGradient").TextOutline!.SourceXml) +
            "\"",
            "DOCX complete HTML-escaped outline XML");

        var gradientTextPosition = html.IndexOf(
            ">DirectGradient</span>",
            StringComparison.Ordinal);
        var gradientSpanPosition = gradientTextPosition < 0
            ? -1
            : html.LastIndexOf(
                "<span",
                gradientTextPosition,
                StringComparison.Ordinal);

        Assert(
            gradientTextPosition > gradientSpanPosition &&
            gradientSpanPosition >= 0 &&
            !html.Substring(
                gradientSpanPosition,
                gradientTextPosition - gradientSpanPosition)
                .Contains(
                    " style=",
                    StringComparison.Ordinal),
            "DOCX modern fill/outline не добавляет CSS style к самому run.");

        var repeated = SupportedFormatRegistry.ReadDocument(path);
        AssertEffects(
            Paragraph(repeated, "SameOneSameTwo")
                .Inlines.Single(inline => inline.Text == "CharacterSolid"),
            "solid",
            "solid",
            0,
            "repeatable modern text effect cascade");

        var absentPath = CreateDocx(
            "docx-modern-text-effects-absent.docx",
            minimalDocument,
            minimalStyles,
            includeStories: false);
        var absentModel = SupportedFormatRegistry.ReadDocument(absentPath);
        var absentInline = Paragraph(
                absentModel,
                "NoModernEffects")
            .Inlines.Single();

        AssertEffects(
            absentInline,
            null,
            null,
            null,
            "absent modern text effects");
        var absentHtml = DocumentHtmlRenderer.Render(
            absentModel,
            CreateRenderTheme());

        Assert(
            !absentHtml.Contains(
                "data-run-text-fill-",
                StringComparison.Ordinal) &&
            !absentHtml.Contains(
                "data-run-text-outline-",
                StringComparison.Ordinal),
            "DOCX without modern text effects emits no related HTML metadata.");

        const string invalidStylesTemplate =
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
        /// Создаёт автономный DOCX с повреждённой декларацией modern
        /// text effect и проверяет точный exception type и диагностику.
        /// </summary>
        void AssertInvalid(
            string name,
            string declaration,
            Type exceptionType,
            string diagnostic)
        {
            var invalidPath = CreateDocx(
                "docx-modern-text-effect-invalid-" + name + ".docx",
                minimalDocument,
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
                $"DOCX invalid {name}: ожидались {exceptionType.Name} и {diagnostic}; " +
                $"получено {error}");
        }

        AssertInvalid(
            "duplicate-text-fill",
            """<w14:textFill/><w14:textFill/>""",
            typeof(InvalidDataException),
            "повторный w14:textFill");

        AssertInvalid(
            "duplicate-text-outline",
            """<w14:textOutline/><w14:textOutline/>""",
            typeof(InvalidDataException),
            "повторный w14:textOutline");

        AssertInvalid(
            "multiple-fill-choices",
            """<w14:textFill><w14:noFill/><w14:solidFill/></w14:textFill>""",
            typeof(InvalidDataException),
            "несколько EG_FillProperties");

        AssertInvalid(
            "unknown-fill",
            """<w14:textFill><w14:blipFill/></w14:textFill>""",
            typeof(NotSupportedException),
            "w14:textFill/blipFill");

        AssertInvalid(
            "multiple-solid-colors",
            """<w14:textFill><w14:solidFill><w14:srgbClr w14:val="000000"/><w14:srgbClr w14:val="FFFFFF"/></w14:solidFill></w14:textFill>""",
            typeof(InvalidDataException),
            "несколько цветов");

        AssertInvalid(
            "invalid-rgb",
            """<w14:textFill><w14:solidFill><w14:srgbClr w14:val="GGBB11"/></w14:solidFill></w14:textFill>""",
            typeof(InvalidDataException),
            "6 RGB hex digits");

        AssertInvalid(
            "unknown-scheme-color",
            """<w14:textFill><w14:solidFill><w14:schemeClr w14:val="accent7"/></w14:solidFill></w14:textFill>""",
            typeof(NotSupportedException),
            "schemeClr/@val=accent7");

        AssertInvalid(
            "missing-color-transform-value",
            """<w14:textFill><w14:solidFill><w14:srgbClr w14:val="010203"><w14:alpha/></w14:srgbClr></w14:solidFill></w14:textFill>""",
            typeof(InvalidDataException),
            "alpha требует w14:val");

        AssertInvalid(
            "unknown-transform",
            """<w14:textFill><w14:solidFill><w14:srgbClr w14:val="010203"><w14:foo w14:val="10"/></w14:srgbClr></w14:solidFill></w14:textFill>""",
            typeof(NotSupportedException),
            "srgbClr/foo");

        AssertInvalid(
            "one-gradient-stop",
            """<w14:textFill><w14:gradFill><w14:gsLst><w14:gs w14:pos="0"><w14:srgbClr w14:val="010203"/></w14:gs></w14:gsLst></w14:gradFill></w14:textFill>""",
            typeof(InvalidDataException),
            "требует 2..10");

        AssertInvalid(
            "gradient-stop-without-position",
            """<w14:textFill><w14:gradFill><w14:gsLst><w14:gs><w14:srgbClr w14:val="010203"/></w14:gs><w14:gs w14:pos="100000"><w14:srgbClr w14:val="112233"/></w14:gs></w14:gsLst></w14:gradFill></w14:textFill>""",
            typeof(InvalidDataException),
            "gradFill/gs/@pos");

        AssertInvalid(
            "gradient-unknown-path",
            """<w14:textFill><w14:gradFill><w14:path w14:path="triangle"/></w14:gradFill></w14:textFill>""",
            typeof(NotSupportedException),
            "gradFill/path/@path=triangle");

        AssertInvalid(
            "negative-outline-width",
            """<w14:textOutline w14:w="-1"/>""",
            typeof(InvalidDataException),
            "ST_LineWidth");

        AssertInvalid(
            "outline-width-overflow",
            """<w14:textOutline w14:w="20116801"/>""",
            typeof(InvalidDataException),
            "ST_LineWidth");

        AssertInvalid(
            "unknown-outline-cap",
            """<w14:textOutline w14:cap="sharp"/>""",
            typeof(NotSupportedException),
            "textOutline/@cap=sharp");

        AssertInvalid(
            "unknown-outline-compound",
            """<w14:textOutline w14:cmpd="quad"/>""",
            typeof(NotSupportedException),
            "textOutline/@cmpd=quad");

        AssertInvalid(
            "unknown-outline-alignment",
            """<w14:textOutline w14:algn="outside"/>""",
            typeof(NotSupportedException),
            "textOutline/@algn=outside");

        AssertInvalid(
            "unknown-outline-dash",
            """<w14:textOutline><w14:prstDash w14:val="zigzag"/></w14:textOutline>""",
            typeof(NotSupportedException),
            "prstDash/@val=zigzag");

        AssertInvalid(
            "duplicate-joins",
            """<w14:textOutline><w14:round/><w14:bevel/></w14:textOutline>""",
            typeof(InvalidDataException),
            "повторное line join");

        AssertInvalid(
            "duplicate-fill-in-outline",
            """<w14:textOutline><w14:noFill/><w14:solidFill/></w14:textOutline>""",
            typeof(InvalidDataException),
            "повторное или неупорядоченное fill");

        AssertInvalid(
            "outline-fill-after-dash",
            """<w14:textOutline><w14:prstDash/><w14:noFill/></w14:textOutline>""",
            typeof(InvalidDataException),
            "повторное или неупорядоченное fill");

        AssertInvalid(
            "unknown-outline-child",
            """<w14:textOutline><w14:reflection/></w14:textOutline>""",
            typeof(NotSupportedException),
            "textOutline/reflection");

        AssertInvalid(
            "unknown-outline-attribute",
            """<w14:textOutline w14:extrusion="100"/>""",
            typeof(NotSupportedException),
            "textOutline/@extrusion");

        AssertInvalid(
            "nonempty-no-fill",
            """<w14:textFill><w14:noFill>invalid</w14:noFill></w14:textFill>""",
            typeof(InvalidDataException),
            "noFill содержит неожиданный текст");

        AssertInvalid(
            "nested-color-transform",
            """<w14:textFill><w14:solidFill><w14:srgbClr w14:val="010203"><w14:tint w14:val="12000"><w14:other/></w14:tint></w14:srgbClr></w14:solidFill></w14:textFill>""",
            typeof(InvalidDataException),
            "tint не допускает дочерние элементы");

        AssertInvalid(
            "nested-preset-dash",
            """<w14:textOutline><w14:prstDash><w14:other/></w14:prstDash></w14:textOutline>""",
            typeof(InvalidDataException),
            "prstDash не допускает дочерние элементы");

        AssertInvalid(
            "nested-line-join",
            """<w14:textOutline><w14:round><w14:other/></w14:round></w14:textOutline>""",
            typeof(InvalidDataException),
            "round не допускает дочерние элементы");

        AssertInvalid(
            "oversized-linear-angle",
            """<w14:textFill><w14:gradFill><w14:lin w14:ang="21600001"/></w14:gradFill></w14:textFill>""",
            typeof(InvalidDataException),
            "ST_PositiveFixedAngle");
    }
}
