using System.IO;
using System.Text.Json;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет типизированные настройки потокового ридера, независимые
/// переопределения исходных font-family/font-size/bold/italic/colors, target groups,
/// raw HTML selectors, JSON persistence и сохранение source DocumentModel.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Проверяет настройки шрифта, размера, ширины и line-height, независимые
    /// Проверяет font/size/bold/italic/color/background overrides, три целевые группы,
    /// raw HTML targeting, JSON migration и live updates без мутации source DocumentModel.
    /// Fixed-page layout остаётся независимым.
    /// </summary>
    private static void TestReadingTypographySettings()
    {
        var defaults = new DocumentReadingTypography();
        defaults.Validate();
        Assert(defaults.GetCssTextFilter() ==
                "brightness(1) contrast(1) saturate(1)" &&
            defaults.GetCssImageFilter() ==
                "brightness(1) contrast(1) saturate(1)" &&
            defaults.AdjustTextColor("#123456") == "#123456" &&
            defaults.AdjustBackgroundColor("#AABBCC") == "#AABBCC",
            "Neutral visual adjustments must preserve original colors and image filters.");

        Assert(defaults.FontFamily ==
                DocumentReadingFontFamily.Georgia &&
            defaults.FontSizePixels == 19 &&
            defaults.ContentWidthPixels == 980 &&
            defaults.LineHeightPercent == 162 &&
            !defaults.OverrideSourceFontFamily &&
            !defaults.OverrideSourceFontSize &&
            !defaults.OverrideSourceBold &&
            !defaults.OverrideSourceItalic &&
            defaults.OverrideSourceTextColor == null &&
            defaults.OverrideSourceBackgroundColor == null &&
            defaults.TextBrightnessPercent == 100 &&
            defaults.TextContrastPercent == 100 &&
            defaults.TextSaturationPercent == 100 &&
            defaults.BackgroundBrightnessPercent == 100 &&
            defaults.BackgroundContrastPercent == 100 &&
            defaults.BackgroundSaturationPercent == 100 &&
            defaults.ImageBrightnessPercent == 100 &&
            defaults.ImageContrastPercent == 100 &&
            defaults.ImageSaturationPercent == 100 &&
            defaults.ApplyOverridesToBodyText &&
            defaults.ApplyOverridesToHeadings &&
            defaults.ApplyOverridesToNotesAndCaptions &&
            defaults.GetCssLineHeight() == "1.62",
            "Reading typography defaults must match the existing flowing HTML baseline.");

        foreach (var font in
                 Enum.GetValues<DocumentReadingFontFamily>())
        {
            var typography = new DocumentReadingTypography
            {
                FontFamily = font
            };
            typography.Validate();
            Assert(!string.IsNullOrWhiteSpace(
                    typography.GetFontFamilyName()) &&
                !string.IsNullOrWhiteSpace(
                    typography.GetCssFontFamily()),
                $"Reading typography preset {font} must have explicit WPF/CSS font names.");
        }

        var custom = new DocumentReadingTypography
        {
            FontFamily = DocumentReadingFontFamily.SegoeUI,
            FontSizePixels = 24,
            ContentWidthPixels = 760,
            LineHeightPercent = 185,
            OverrideSourceFontFamily = true,
            OverrideSourceFontSize = true,
            OverrideSourceBold = true,
            OverrideSourceItalic = true,
            OverrideSourceTextColor = "#224466",
            OverrideSourceBackgroundColor = "#FAEEDD",
            TextBrightnessPercent = 90,
            TextContrastPercent = 120,
            TextSaturationPercent = 80,
            BackgroundBrightnessPercent = 110,
            BackgroundContrastPercent = 90,
            BackgroundSaturationPercent = 100,
            ImageBrightnessPercent = 125,
            ImageContrastPercent = 115,
            ImageSaturationPercent = 70,
            ApplyOverridesToBodyText = true,
            ApplyOverridesToHeadings = false,
            ApplyOverridesToNotesAndCaptions = true
        };
        custom.Validate();

        var settings = new AppSettings
        {
            ReadingTypography = custom,
            Language = "ru",
            Theme = "Dark"
        };
        var settingsJson = JsonSerializer.Serialize(
            settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(
            settingsJson);

        Assert(restored != null &&
            restored.ReadingTypography == custom &&
            restored.Language == "ru" &&
            restored.Theme == "Dark",
            "Reading typography must round-trip through AppSettings JSON without losing font or layout values.");

        var legacyJson =
            """
            {"Theme":"Light","Language":"auto","RecentDocuments":[]}
            """;
        var rejectedLegacySettings = false;
        try
        {
            JsonSerializer.Deserialize<AppSettings>(
                legacyJson);
        }
        catch (JsonException)
        {
            rejectedLegacySettings = true;
        }

        Assert(rejectedLegacySettings,
            "Settings JSON without required application behavior fields must be rejected.");

        var legacyTypographyJson =
            """
            {"RememberRecentDocuments":true,"OpenLastDocumentOnStartup":false,"ReadingTypography":{"FontFamily":1,"FontSizePixels":20,"ContentWidthPixels":900,"LineHeightPercent":160}}
            """;
        var legacyTypographySettings =
            JsonSerializer.Deserialize<AppSettings>(
                legacyTypographyJson);
        Assert(legacyTypographySettings?.ReadingTypography.OverrideSourceFontFamily == false &&
            legacyTypographySettings.ReadingTypography.OverrideSourceFontSize == false &&
            legacyTypographySettings.ReadingTypography.OverrideSourceBold == false &&
            legacyTypographySettings.ReadingTypography.OverrideSourceItalic == false &&
            legacyTypographySettings.ReadingTypography.OverrideSourceTextColor == null &&
            legacyTypographySettings.ReadingTypography.OverrideSourceBackgroundColor == null &&
            legacyTypographySettings.ReadingTypography.TextBrightnessPercent == 100 &&
            legacyTypographySettings.ReadingTypography.TextContrastPercent == 100 &&
            legacyTypographySettings.ReadingTypography.TextSaturationPercent == 100 &&
            legacyTypographySettings.ReadingTypography.BackgroundBrightnessPercent == 100 &&
            legacyTypographySettings.ReadingTypography.BackgroundContrastPercent == 100 &&
            legacyTypographySettings.ReadingTypography.BackgroundSaturationPercent == 100 &&
            legacyTypographySettings.ReadingTypography.ImageBrightnessPercent == 100 &&
            legacyTypographySettings.ReadingTypography.ImageContrastPercent == 100 &&
            legacyTypographySettings.ReadingTypography.ImageSaturationPercent == 100 &&
            legacyTypographySettings.ReadingTypography.ApplyOverridesToBodyText &&
            legacyTypographySettings.ReadingTypography.ApplyOverridesToHeadings &&
            legacyTypographySettings.ReadingTypography.ApplyOverridesToNotesAndCaptions,
            "Older typography JSON without source override flags must preserve all source font styles.");

        var document = new DocumentModel
        {
            Title = "Typography",
            Blocks =
            [
                new DocumentParagraph
                {
                    HeadingLevel = 1,
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Source heading"
                        }
                    ]
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Source text",
                            FontFamily = "Times New Roman",
                            FontSizePoints = 10,
                            TextColor = "#AA3344",
                            BackgroundColor = "#DDEEFF",
                            Bold = true,
                            Italic = true
                        }
                    ]
                },
                new DocumentParagraph
                {
                    IsNote = true,
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Source note"
                        }
                    ]
                },
                new DocumentHtmlBlock
                {
                    Html = "<section class=\"epub-chapter\"><h2>Raw heading</h2><p>Raw body text</p><aside class=\"epub-note\">Raw note</aside><figure><figcaption>Raw caption</figcaption></figure></section>"
                }
            ]
        };

        var html = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            custom);

        AssertContains(
            html,
            "<body class=\"flow-document override-source-font-family override-source-font-size override-source-bold override-source-italic override-source-text-color override-source-background-color reading-target-body-text reading-target-notes-captions reading-adjust-text-enabled reading-adjust-images-enabled\">",
            "Reading typography must emit only the enabled source font override classes.");
        AssertContains(
            html,
            "--reading-font-family: \"Segoe UI\", Arial, sans-serif;",
            "Reading typography must select its fixed CSS font stack.");
        AssertContains(
            html,
            "--reading-font-size: 24px;",
            "Reading typography must apply the configured base font size.");
        AssertContains(
            html,
            "--reading-content-width: 760px;",
            "Reading typography must apply the configured text-column width.");
        AssertContains(
            html,
            "--reading-line-height: 1.85;",
            "Reading typography must apply the configured unitless line spacing.");
        AssertContains(
            html,
            "--reading-text-color: #224466;",
            "Text color override must preserve the exact configured RGB value.");
        AssertContains(
            html,
            "--reading-background-color: " + custom.AdjustBackgroundColor("#FAEEDD") + ";",
            "Background color override must preserve the configured RGB value after background corrections.");
        AssertContains(
            html,
            "--reading-text-filter: " + custom.GetCssTextFilter() + ";",
            "Text adjustments must be emitted as an independent CSS filter.");
        AssertContains(
            html,
            "--reading-image-filter: " + custom.GetCssImageFilter() + ";",
            "Image adjustments must be emitted as an independent CSS filter.");
        AssertContains(
            html,
            "body.flow-document main {",
            "Reading width must be scoped to reflow content.");
        AssertContains(
            html,
            "body.flow-document.override-source-font-family :is(",
            "Font-family override must target selected reading groups.");
        AssertContains(
            html,
            "body.reading-target-body-text [data-reading-override-target=\"body-text\"]",
            "Font-family override must target selected body text.");
        AssertContains(
            html,
            "body.reading-target-headings [data-reading-override-target=\"headings\"]",
            "Font-family override must expose the independently selectable heading group.");
        AssertContains(
            html,
            "body.reading-target-notes-captions [data-reading-override-target=\"notes-captions\"]",
            "Font-family override must expose the independently selectable notes and captions group.");
        AssertContains(
            html,
            "body.reading-target-body-text main :is(p, li, td, th, blockquote, pre, code)",
            "Body text overrides must also select semantic elements inside generated raw HTML fragments.");
        AssertContains(
            html,
            "body.reading-target-headings main :is(h1, h2, h3, h4, h5, h6)",
            "Heading overrides must also select headings inside generated raw HTML fragments.");
        AssertContains(
            html,
            "body.reading-target-notes-captions main :is(.note-body, .epub-note, .epub-noteref, .epub-pagebreak, figcaption, figure, .author, .flow-region, .embedded-object)",
            "Notes and captions overrides must also select semantic note elements inside generated raw HTML fragments.");
        AssertContains(
            html,
            "font-family: var(--reading-font-family) !important;",
            "Font-family override must supersede explicit source inline styles.");
        AssertContains(
            html,
            "body.flow-document.override-source-font-size :is(",
            "Font-size override must target generated flowing document content.");
        AssertContains(
            html,
            "font-size: var(--reading-font-size) !important;",
            "Font-size override must supersede explicit source inline styles.");
        AssertContains(
            html,
            "body.flow-document.override-source-bold :is(",
            "Bold override must target generated flowing document content.");
        AssertContains(
            html,
            "font-weight: 700 !important;",
            "Bold override must supersede explicit source inline styles.");
        AssertContains(
            html,
            "body.flow-document.override-source-italic :is(",
            "Italic override must target generated flowing document content.");
        AssertContains(
            html,
            "font-style: italic !important;",
            "Italic override must supersede explicit source inline styles.");
        AssertContains(
            html,
            "body.flow-document.override-source-text-color :is(",
            "Text color override must target generated document content.");
        AssertContains(
            html,
            "color: var(--reading-text-color) !important;",
            "Text color override must supersede explicit source text colors.");
        AssertContains(
            html,
            "body.flow-document.override-source-background-color :is(",
            "Background override must target document backgrounds without recoloring image surfaces.");
        AssertContains(
            html,
            "background-color: var(--reading-background-color) !important;",
            "Background override must supersede explicit source backgrounds.");
        AssertContains(
            html,
            "body.flow-document.reading-adjust-text-enabled.reading-target-body-text .reading-adjust-text[data-reading-adjustment-target=\"body-text\"]",
            "Text adjustments must apply to wrapped body text only when its target group is enabled.");
        AssertContains(
            html,
            "body.flow-document .reading-image-surface > img",
            "HTML image corrections must filter image pixels over a separate white surface.");
        AssertContains(
            html,
            "body.reading-adjust-images-enabled svg image",
            "Image corrections must also apply to image nodes inside fixed-page SVG content.");
        AssertContains(
            html,
            "body.reading-adjust-text-enabled svg text",
            "Text corrections must also apply to vector text inside fixed-page SVG content.");
        AssertContains(
            html,
            "new MutationObserver(records =>",
            "Visual adjustments must process HTML content appended after initial document rendering.");
        AssertContains(
            html,
            "wrapper.style.backgroundColor = \"#fff\"",
            "Adjusted HTML images must retain a separate white background surface.");
        AssertContains(
            html,
            "font-family:&#39;Times New Roman&#39;;",
            "Reading typography must preserve explicit source inline font formatting.");
        AssertContains(
            html,
            "color:#AA3344;background-color:#DDEEFF;",
            "Reading typography must preserve original inline colors in the generated HTML.");
        var sourceInline =
            ((DocumentParagraph)document.Blocks[1]).Inlines[0];
        Assert(sourceInline.FontFamily == "Times New Roman" &&
            sourceInline.FontSizePoints == 10 &&
            sourceInline.TextColor == "#AA3344" &&
            sourceInline.BackgroundColor == "#DDEEFF" &&
            sourceInline.Bold &&
            sourceInline.Italic,
            "Reading render overrides must not mutate source font, color or character properties in DocumentModel.");
        AssertContains(
            html,
            "<h1 data-reading-override-target=\"headings\">Source heading</h1>",
            "Generated headings must carry their independent reading target marker.");
        AssertContains(
            html,
            "<p data-reading-override-target=\"body-text\"><span",
            "Generated body paragraphs must carry their independent reading target marker.");
        AssertContains(
            html,
            "<p class=\"note-body\" data-reading-override-target=\"notes-captions\">",
            "Generated note paragraphs must carry their independent reading target marker.");
        AssertContains(
            html,
            "Source text",
            "Reading typography must preserve original content.");
        AssertContains(
            html,
            "Source note",
            "Reading typography must preserve note content.");
        AssertContains(
            html,
            "<section class=\"epub-chapter\"><h2>Raw heading</h2><p>Raw body text</p><aside class=\"epub-note\">Raw note</aside><figure><figcaption>Raw caption</figcaption></figure></section>",
            "Reading target classification must leave original HTML fragments unchanged.");

        var defaultHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme());
        AssertContains(
            defaultHtml,
            "--reading-font-size: 19px;",
            "Default typography must match the prior base font size.");
        AssertContains(
            defaultHtml,
            "--reading-content-width: 980px;",
            "Default typography must match the prior content width.");
        AssertContains(
            defaultHtml,
            "--reading-line-height: 1.62;",
            "Default typography must match the prior line height.");
        AssertContains(
            defaultHtml,
            "<body class=\"flow-document reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Default typography must leave source overrides disabled while enabling all target groups.");

        var familyOnlyHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            defaults with
            {
                OverrideSourceFontFamily = true
            });
        AssertContains(
            familyOnlyHtml,
            "<body class=\"flow-document override-source-font-family reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Font-family override must be independent from font-size override.");

        var sizeOnlyHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            defaults with
            {
                OverrideSourceFontSize = true
            });
        AssertContains(
            sizeOnlyHtml,
            "<body class=\"flow-document override-source-font-size reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Font-size override must be independent from font-family override.");

        var boldOnlyHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            defaults with
            {
                OverrideSourceBold = true
            });
        AssertContains(
            boldOnlyHtml,
            "<body class=\"flow-document override-source-bold reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Bold override must be independent from all other typography overrides.");

        var italicOnlyHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            defaults with
            {
                OverrideSourceItalic = true
            });
        AssertContains(
            italicOnlyHtml,
            "<body class=\"flow-document override-source-italic reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Italic override must be independent from all other typography overrides.");

        var textColorOnlyHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            defaults with
            {
                OverrideSourceTextColor = "#123456"
            });
        AssertContains(
            textColorOnlyHtml,
            "<body class=\"flow-document override-source-text-color reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Text color override must be independent from all other typography overrides.");

        var backgroundOnlyHtml = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme(),
            defaults with
            {
                OverrideSourceBackgroundColor = "#ABCDEF"
            });
        AssertContains(
            backgroundOnlyHtml,
            "<body class=\"flow-document override-source-background-color reading-target-body-text reading-target-headings reading-target-notes-captions\">",
            "Background override must be independent from all other typography overrides.");

        var fixedDocument = new DocumentModel
        {
            Title = "Fixed layout",
            Blocks =
            [
                new DocumentFixedPage
                {
                    PageNumber = 1,
                    WidthPoints = 200,
                    HeightPoints = 250,
                    Presentation = new DocumentFixedPagePresentation
                    {
                        SurroundingBackgroundColor = "#AABBCC"
                    }
                }
            ]
        };

        var fixedHtml = DocumentHtmlRenderer.Render(
            fixedDocument,
            CreateRenderTheme(),
            custom);
        AssertContains(
            fixedHtml,
            "<body class=\"reading-adjust-text-enabled reading-adjust-images-enabled\">",
            "Fixed-page HTML must keep its non-flow body while enabling vector text and image corrections.");
        AssertContains(
            fixedHtml,
            "body.reading-adjust-images-enabled svg image",
            "Fixed-page SVG images must receive the independent image correction filter.");
        AssertContains(
            fixedHtml,
            "--fixed-page-background:" + custom.AdjustBackgroundColor("#AABBCC") + ";",
            "Fixed-page surrounding background must receive the independent RGB background correction.");
        AssertContains(
            fixedHtml,
            "data-surrounding-background=\"#AABBCC\"",
            "Fixed-page metadata must retain the original source background color.");
        Assert(!fixedHtml.Contains(
                "<body class=\"flow-document\">",
                StringComparison.Ordinal),
            "Reading typography must not change fixed-page source geometry.");

        var script =
            DocumentHtmlRenderer.CreateTypographyScript(
                custom,
                CreateRenderTheme());
        AssertContains(
            script,
            "style.setProperty('--reading-font-family',",
            "Typography script must update CSS custom properties on the open generated page.");
        AssertContains(
            script,
            "style.setProperty('--reading-font-size',\"24px\")",
            "Typography script must update validated base font dimensions.");
        AssertContains(
            script,
            "style.setProperty('--reading-content-width',\"760px\")",
            "Typography script must update validated text width.");
        AssertContains(
            script,
            "style.setProperty('--reading-line-height',\"1.85\")",
            "Typography script must update unitless line spacing.");
        AssertContains(
            script,
            "classList.toggle('override-source-font-family',true)",
            "Typography script must enable the source font-family override on the open page.");
        AssertContains(
            script,
            "classList.toggle('override-source-font-size',true)",
            "Typography script must enable the source font-size override on the open page.");
        AssertContains(
            script,
            "classList.toggle('override-source-bold',true)",
            "Typography script must enable the source bold override on the open page.");
        AssertContains(
            script,
            "classList.toggle('override-source-italic',true)",
            "Typography script must enable the source italic override on the open page.");
        AssertContains(
            script,
            "setProperty('--reading-text-color',\"#224466\")",
            "Typography script must update the source text color on the open page.");
        AssertContains(
            script,
            "classList.toggle('override-source-text-color',true)",
            "Typography script must enable the source text color override.");
        AssertContains(
            script,
            "setProperty('--reading-background-color',\"" + custom.AdjustBackgroundColor("#FAEEDD") + "\")",
            "Typography script must update the source background color on the open page.");
        AssertContains(
            script,
            "classList.toggle('override-source-background-color',true)",
            "Typography script must enable the source background override.");
        AssertContains(
            script,
            "setProperty('--reading-text-filter',\"" + custom.GetCssTextFilter() + "\")",
            "Typography script must update text brightness, contrast and saturation live.");
        AssertContains(
            script,
            "setProperty('--reading-image-filter',\"" + custom.GetCssImageFilter() + "\")",
            "Typography script must update image brightness, contrast and saturation live.");
        AssertContains(
            script,
            "classList.toggle('reading-adjust-text-enabled',true)",
            "Typography script must enable text corrections when a text adjustment is non-neutral.");
        AssertContains(
            script,
            "classList.toggle('reading-adjust-images-enabled',true)",
            "Typography script must enable image corrections when an image adjustment is non-neutral.");
        AssertContains(
            script,
            "body.__mybookApplyVisualAdjustments = () => apply(main)",
            "Live typography updates must reapply wrappers to current HTML content.");
        AssertContains(
            script,
            "classList.toggle('reading-target-body-text',true)",
            "Typography script must enable the body text target group.");
        AssertContains(
            script,
            "classList.toggle('reading-target-headings',false)",
            "Typography script must disable the heading target group independently.");
        AssertContains(
            script,
            "classList.toggle('reading-target-notes-captions',true)",
            "Typography script must enable the notes and captions target group.");
        AssertContains(
            script,
            "setProperty('--reading-text-filter',\"" + custom.GetCssTextFilter() + "\")",
            "Typography script must update text brightness, contrast and saturation live.");
        AssertContains(
            script,
            "setProperty('--reading-image-filter',\"" + custom.GetCssImageFilter() + "\")",
            "Typography script must update image brightness, contrast and saturation live.");
        AssertContains(
            script,
            "classList.toggle('reading-adjust-text-enabled',true)",
            "Typography script must enable text corrections when any text adjustment is non-neutral.");
        AssertContains(
            script,
            "classList.toggle('reading-adjust-images-enabled',true)",
            "Typography script must enable image corrections when any image adjustment is non-neutral.");
        AssertContains(
            script,
            "body.__mybookApplyVisualAdjustments = () => apply(main)",
            "Typography script must reapply text and image wrappers after live updates.");
        var noTypographyTargets = defaults with
        {
            ApplyOverridesToBodyText = false,
            ApplyOverridesToHeadings = false,
            ApplyOverridesToNotesAndCaptions = false
        };
        var noTypographyTargetsScript =
            DocumentHtmlRenderer.CreateTypographyScript(
                noTypographyTargets,
                CreateRenderTheme());
        AssertContains(
            noTypographyTargetsScript,
            "classList.toggle('reading-target-body-text',false)",
            "Typography script must disable body text targeting independently.");
        AssertContains(
            noTypographyTargetsScript,
            "classList.toggle('reading-target-headings',false)",
            "Typography script must disable heading targeting independently.");
        AssertContains(
            noTypographyTargetsScript,
            "classList.toggle('reading-target-notes-captions',false)",
            "Typography script must disable notes and captions targeting independently.");
        var defaultScript =
            DocumentHtmlRenderer.CreateTypographyScript(
                defaults,
                CreateRenderTheme());
        AssertContains(
            defaultScript,
            "classList.toggle('override-source-font-family',false)",
            "Typography script must disable a previously enabled source font-family override.");
        AssertContains(
            defaultScript,
            "classList.toggle('override-source-font-size',false)",
            "Typography script must disable a previously enabled source font-size override.");
        AssertContains(
            defaultScript,
            "classList.toggle('override-source-bold',false)",
            "Typography script must disable a previously enabled source bold override.");
        AssertContains(
            defaultScript,
            "classList.toggle('override-source-italic',false)",
            "Typography script must disable a previously enabled source italic override.");
        AssertContains(
            defaultScript,
            "setProperty('--reading-text-filter',\"brightness(1) contrast(1) saturate(1)\")",
            "Default text corrections must remain visually neutral.");
        AssertContains(
            defaultScript,
            "setProperty('--reading-image-filter',\"brightness(1) contrast(1) saturate(1)\")",
            "Default image corrections must remain visually neutral.");
        AssertContains(
            defaultScript,
            "classList.toggle('reading-adjust-text-enabled',false)",
            "Default text corrections must disable visual adjustment wrappers.");
        AssertContains(
            defaultScript,
            "classList.toggle('reading-adjust-images-enabled',false)",
            "Default image corrections must disable image adjustment wrappers.");
        AssertContains(
            defaultScript,
            "setProperty('--reading-text-filter',\"brightness(1) contrast(1) saturate(1)\")",
            "Default text corrections must remain visually neutral.");
        AssertContains(
            defaultScript,
            "setProperty('--reading-image-filter',\"brightness(1) contrast(1) saturate(1)\")",
            "Default image corrections must remain visually neutral.");
        AssertContains(
            defaultScript,
            "classList.toggle('reading-adjust-text-enabled',false)",
            "Default text corrections must disable visual adjustment wrappers.");
        AssertContains(
            defaultScript,
            "classList.toggle('reading-adjust-images-enabled',false)",
            "Default image corrections must preserve the original image surface.");
        AssertContains(
            defaultScript,
            "setProperty('--reading-text-color',\"" + CreateRenderTheme().Text + "\")",
            "Typography script must clear a previously active source text color.");
        AssertContains(
            defaultScript,
            "classList.toggle('override-source-text-color',false)",
            "Typography script must disable a previously enabled source text color override.");
        AssertContains(
            defaultScript,
            "setProperty('--reading-background-color',\"" + defaults.AdjustBackgroundColor(
                CreateRenderTheme().Background) + "\")",
            "Typography script must clear a previously active source background color.");
        AssertContains(
            defaultScript,
            "classList.toggle('override-source-background-color',false)",
            "Typography script must disable a previously enabled source background override.");
        Assert(!script.Contains(
                "Source text",
                StringComparison.Ordinal),
            "Typography script must not embed document text.");

        var invalidSettings = new[]
        {
            custom with
            {
                FontFamily =
                    (DocumentReadingFontFamily)int.MaxValue
            },
            custom with
            {
                FontSizePixels = 11
            },
            custom with
            {
                FontSizePixels = 37
            },
            custom with
            {
                ContentWidthPixels = 479
            },
            custom with
            {
                ContentWidthPixels = 1401
            },
            custom with
            {
                LineHeightPercent = 109
            },
            custom with
            {
                LineHeightPercent = 251
            },
            custom with
            {
                OverrideSourceTextColor = "#12345"
            },
            custom with
            {
                OverrideSourceTextColor = "red"
            },
            custom with
            {
                OverrideSourceBackgroundColor = "#GGGGGG"
            },
            custom with
            {
                OverrideSourceBackgroundColor = " #FFFFFF"
            },
            custom with
            {
                TextBrightnessPercent = -1
            },
            custom with
            {
                TextContrastPercent = 201
            },
            custom with
            {
                TextSaturationPercent = -1
            },
            custom with
            {
                BackgroundBrightnessPercent = 201
            },
            custom with
            {
                BackgroundContrastPercent = -1
            },
            custom with
            {
                BackgroundSaturationPercent = 201
            },
            custom with
            {
                ImageBrightnessPercent = -1
            },
            custom with
            {
                ImageContrastPercent = 201
            },
            custom with
            {
                ImageSaturationPercent = -1
            }
        };

        foreach (var invalid in invalidSettings)
        {
            var rejected = false;
            try
            {
                invalid.Validate();
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }

            Assert(rejected,
                "Reading typography values outside explicit bounds must be rejected instead of silently clamped.");

            var rendererRejected = false;
            try
            {
                _ = DocumentHtmlRenderer.Render(
                    document,
                    CreateRenderTheme(),
                    invalid);
            }
            catch (InvalidDataException)
            {
                rendererRejected = true;
            }

            Assert(rendererRejected,
                "HTML renderer must reject invalid typography before emitting CSS.");

            var scriptRejected = false;
            try
            {
                _ = DocumentHtmlRenderer.CreateTypographyScript(
                    invalid,
                    CreateRenderTheme());
            }
            catch (InvalidDataException)
            {
                scriptRejected = true;
            }

            Assert(scriptRejected,
                "Runtime CSS updates must reject invalid persisted typography values.");
        }
    }
}
