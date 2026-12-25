using System.IO;
using System.Text.Json;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет per-document историю CSS-pixel scroll positions, локальное
/// settings.json и строгий WebView2 runtime протокол без WPF-окон.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Проверяет независимость путей, сохранение нулевой позиции, bounded
    /// LRU history, JSON migration/atomic persistence, protocol tokens,
    /// capture/restore JavaScript и invalid message rejection.
    /// </summary>
    private static void TestReadingPositions(
        string directory)
    {
        static void AssertInvalid(
            Action action,
            string message)
        {
            var rejected = false;
            try
            {
                action();
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }

            Assert(rejected, message);
        }

        var pathA = Path.GetFullPath(
            Path.Combine(directory, "chapter-A.epub"));
        var pathB = Path.GetFullPath(
            Path.Combine(directory, "chapter-B.pdf"));
        var pathHtml = Path.GetFullPath(
            Path.Combine(directory, "reader.html"));
        var settings = new AppSettings();

        Assert(ReadingPositionService.GetPosition(
                settings,
                pathA) == 0 &&
            settings.ReadingPositions.Count == 0,
            "Unknown documents must begin at CSS scroll offset zero without a stored entry.");

        Assert(!ReadingPositionService.RecordPosition(
                settings,
                pathA,
                0) &&
            settings.ReadingPositions.Count == 0,
            "Initial zero position must not allocate a saved reading entry.");

        Assert(ReadingPositionService.RecordPosition(
                settings,
                pathA,
                1800) &&
            ReadingPositionService.RecordPosition(
                settings,
                pathB,
                470) &&
            ReadingPositionService.RecordPosition(
                settings,
                pathHtml,
                95,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                textBlockIndex: 3,
                textOffset: 28) &&
            settings.ReadingPositions.Count == 3 &&
            ReadingPositionService.GetPosition(
                settings,
                pathA.ToUpperInvariant()) == 1800 &&
            ReadingPositionService.GetPosition(
                settings,
                pathB) == 470 &&
            ReadingPositionService.GetPosition(
                settings,
                pathHtml) == 95 &&
            ReadingPositionService.GetReadingPosition(
                settings,
                pathHtml).TextBlockIndex == 3 &&
            ReadingPositionService.GetReadingPosition(
                settings,
                pathHtml).TextOffset == 28,
            "Flow documents must retain an independent block and character bookmark keyed by the full path.");

        Assert(!ReadingPositionService.RecordPosition(
                settings,
                pathA,
                1800) &&
            settings.ReadingPositions[0].DocumentPath == pathHtml,
            "Unchanged scroll coordinates must not trigger new writes or reorder the history.");

        Assert(ReadingPositionService.RecordPosition(
                settings,
                pathA,
                0) &&
            ReadingPositionService.GetPosition(
                settings,
                pathA) == 0 &&
            settings.ReadingPositions[0].DocumentPath == pathA,
            "Returning to the document start must overwrite the previous saved offset.");

        Assert(ReadingPositionService.RecordPosition(
                settings,
                pathB,
                470,
                pageNumber: 12,
                pageOffsetRatio: 0.375,
                viewMode: "book"),
            "A fixed-page document must persist its current page, page offset and book view mode.");
        var bookPosition =
            ReadingPositionService.GetReadingPosition(
                settings,
                pathB);
        Assert(bookPosition.PageNumber == 12 &&
            Math.Abs(bookPosition.PageOffsetRatio - 0.375) < 0.000001 &&
            bookPosition.ViewMode == "book" &&
            bookPosition.ScrollTopPixels == 470,
            "A document reading position must preserve page identity, relative offset, scroll coordinate and view mode.");

        var settingsPath = Path.Combine(
            directory,
            "reading-position-settings.json");
        var store = new AppSettingsStore(
            settingsPath);

        var empty = store.Load();
        Assert(empty.ReadingPositions.Count == 0 &&
            empty.ReadingTypography ==
                new DocumentReadingTypography(),
            "Absent settings file must load neutral defaults and an empty position history.");

        store.Save(settings);
        var savedJson = File.ReadAllText(
            settingsPath);
        var loaded = store.Load();
        Assert(loaded.ReadingPositions.Count == 3 &&
            ReadingPositionService.GetPosition(
                loaded,
                pathA) == 0 &&
            ReadingPositionService.GetPosition(
                loaded,
                pathB) == 470 &&
            ReadingPositionService.GetPosition(
                loaded,
                pathHtml) == 95 &&
            ReadingPositionService.GetReadingPosition(
                loaded,
                pathB).PageNumber == 12 &&
            Math.Abs(
                ReadingPositionService.GetReadingPosition(
                    loaded,
                    pathB).PageOffsetRatio - 0.375) < 0.000001 &&
            ReadingPositionService.GetReadingPosition(
                loaded,
                pathB).ViewMode == "book" &&
            ReadingPositionService.GetReadingPosition(
                loaded,
                pathHtml).TextBlockIndex == 3 &&
            ReadingPositionService.GetReadingPosition(
                loaded,
                pathHtml).TextOffset == 28 &&
            !File.Exists(settingsPath + ".tmp"),
            "Atomic settings save/load must preserve independent page anchors and reading modes for each document.");

        var visualPath = Path.GetFullPath(
            Path.Combine(
                directory,
                "cover-book.epub"));
        var visualSettings = new AppSettings();
        Assert(
            ReadingPositionService.RecordPosition(
                visualSettings,
                visualPath,
                820,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                textBlockIndex: 4,
                textOffset: null,
                textElementPath: "0/2/1",
                textElementOffsetX: 0.5,
                textElementOffsetY: 0.375),
            "A flow image must persist its DOM path and the center point inside the image.");

        var visualSettingsPath = Path.Combine(
            directory,
            "visual-book-reading-position-settings.json");
        var visualStore = new AppSettingsStore(
            visualSettingsPath);
        visualStore.Save(visualSettings);
        var visualPosition =
            ReadingPositionService.GetReadingPosition(
                visualStore.Load(),
                visualPath);
        Assert(
            visualPosition.TextBlockIndex == 4 &&
            visualPosition.TextOffset == null &&
            visualPosition.TextElementPath == "0/2/1" &&
            visualPosition.TextElementOffsetX == 0.5 &&
            visualPosition.TextElementOffsetY == 0.375,
            "DOM image path and normalized center coordinates must survive settings serialization.");

        Assert(ReadingPositionService.RecordPosition(
                loaded,
                pathA,
                int.MaxValue),
            "The full Int32 CSS-pixel offset range must be supported.");
        store.Save(loaded);
        Assert(ReadingPositionService.GetPosition(
                store.Load(),
                pathA) == int.MaxValue,
            "The maximum CSS-pixel offset must survive JSON serialization.");

        var oldSettingsJson =
            """
            {"Theme":"Light","Language":"auto","RememberRecentDocuments":true,"OpenLastDocumentOnStartup":false,"RecentDocuments":[]}
            """;
        File.WriteAllText(
            settingsPath,
            oldSettingsJson);
        var migrated = store.Load();
        Assert(migrated.ReadingPositions.Count == 0,
            "Settings saved before reading position support must load an empty history.");

        var legacyPositionsJson = JsonSerializer.Serialize(new
        {
            Theme = "Light",
            Language = "auto",
            RememberRecentDocuments = true,
            OpenLastDocumentOnStartup = false,
            ReadingPositions = new[]
            {
                new
                {
                    DocumentPath = pathA,
                    ScrollTopPixels = 1250,
                    PageNumber = (int?)null,
                    PageOffsetRatio = (double)0,
                    TextBlockIndex = (int?)5,
                    TextOffset = (int?)null,
                    TextElementPath = (string?)null,
                    TextElementOffsetX = (double?)null,
                    TextElementOffsetY = (double?)null,
                    ViewMode = "scroll"
                },
                new
                {
                    DocumentPath = pathB,
                    ScrollTopPixels = 740,
                    PageNumber = (int?)12,
                    PageOffsetRatio = 1.5,
                    TextBlockIndex = (int?)null,
                    TextOffset = (int?)null,
                    TextElementPath = (string?)null,
                    TextElementOffsetX = (double?)null,
                    TextElementOffsetY = (double?)null,
                    ViewMode = "page"
                },
                new
                {
                    DocumentPath = pathHtml,
                    ScrollTopPixels = 320,
                    PageNumber = (int?)null,
                    PageOffsetRatio = (double)0,
                    TextBlockIndex = (int?)null,
                    TextOffset = (int?)28,
                    TextElementPath = (string?)null,
                    TextElementOffsetX = (double?)null,
                    TextElementOffsetY = (double?)null,
                    ViewMode = "unknown"
                }
            }
        });
        File.WriteAllText(
            settingsPath,
            legacyPositionsJson);

        var normalizedLegacy = store.Load();
        Assert(
            normalizedLegacy.ReadingPositions.Count == 3 &&
            normalizedLegacy.ReadingPositions[0].ScrollTopPixels == 1250 &&
            normalizedLegacy.ReadingPositions[0].TextBlockIndex == null &&
            normalizedLegacy.ReadingPositions[0].TextOffset == null &&
            normalizedLegacy.ReadingPositions[1].ScrollTopPixels == 740 &&
            normalizedLegacy.ReadingPositions[1].PageNumber == null &&
            normalizedLegacy.ReadingPositions[1].PageOffsetRatio == 0 &&
            normalizedLegacy.ReadingPositions[2].ScrollTopPixels == 320 &&
            normalizedLegacy.ReadingPositions[2].TextBlockIndex == null &&
            normalizedLegacy.ReadingPositions[2].TextOffset == null &&
            normalizedLegacy.ReadingPositions[2].ViewMode == "scroll",
            "Legacy incomplete bookmarks, invalid page offsets and unknown modes must normalize without blocking settings or document opening.");

        ReadingPositionService.Validate(
            normalizedLegacy.ReadingPositions);
        var normalizedJson =
            JsonSerializer.Deserialize<AppSettings>(
                File.ReadAllText(settingsPath));
        Assert(
            normalizedJson != null &&
            normalizedJson.ReadingPositions.Count == 3 &&
            normalizedJson.ReadingPositions[0].TextBlockIndex == null,
            "Normalized reading positions must be persisted for subsequent application starts.");

        store.Save(settings);
        var originalSettingsJson =
            File.ReadAllText(settingsPath);

        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                -1),
            "Negative scroll positions must be explicitly rejected.");
        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                100,
                pageNumber: 12,
                pageOffsetRatio: 1.5,
                viewMode: "page"),
            "Page offsets outside the normalized 0..1 range must be rejected.");
        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                100,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                textBlockIndex: 3,
                textOffset: null),
            "A text bookmark must contain both its block index and character offset.");
        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                100,
                pageNumber: 12,
                pageOffsetRatio: 0.5,
                viewMode: "page",
                textBlockIndex: 3,
                textOffset: 20),
            "Fixed-page positions must not also contain a flow-text bookmark.");
        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                100,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                textBlockIndex: 3,
                textOffset: null,
                textElementPath: "0/1",
                textElementOffsetX: 1.5,
                textElementOffsetY: 0.5),
            "Visual flow anchors must reject normalized element coordinates outside 0..1.");
        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                100,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                textBlockIndex: 3,
                textOffset: null,
                textElementPath: "0/../2",
                textElementOffsetX: 0.5,
                textElementOffsetY: 0.5),
            "Visual flow anchors must reject malformed DOM child paths.");
        AssertInvalid(
            () => ReadingPositionService.RecordPosition(
                settings,
                pathA,
                100,
                pageNumber: 12,
                pageOffsetRatio: 0.5,
                viewMode: "columns"),
            "Unknown reading view modes must be rejected.");
        AssertInvalid(
            () => ReadingPositionService.GetPosition(
                settings,
                "relative-book.epub"),
            "Relative document paths must not be used as history keys.");
        AssertInvalid(
            () => ReadingPositionService.Validate(
                null),
            "Null reading position history must be rejected.");
        AssertInvalid(
            () => ReadingPositionService.Validate(
                new List<DocumentReadingPosition>
                {
                    new()
                    {
                        DocumentPath = pathB,
                        ScrollTopPixels = -5
                    }
                }),
            "Negative persisted CSS scroll coordinates must be rejected.");

        AssertInvalid(
            () => ReadingPositionService.Validate(
                new List<DocumentReadingPosition>
                {
                    new()
                    {
                        DocumentPath = pathA,
                        ScrollTopPixels = 100
                    },
                    new()
                    {
                        DocumentPath = pathA.ToUpperInvariant(),
                        ScrollTopPixels = 200
                    }
                }),
            "Persisted case-insensitive duplicate paths must be rejected.");

        AssertInvalid(
            () => ReadingPositionService.Validate(
                new List<DocumentReadingPosition>
                {
                    new()
                    {
                        DocumentPath = Path.Combine(
                            directory,
                            ".",
                            "not-normalized.epub"),
                        ScrollTopPixels = 100
                    }
                }),
            "Persisted noncanonical absolute paths must be rejected.");

        settings.ReadingPositions.Add(
            new DocumentReadingPosition
            {
                DocumentPath = pathA,
                ScrollTopPixels = -1
            });
        AssertInvalid(
            () => store.Save(settings),
            "Invalid reading positions must reject Save before replacing the settings file.");
        Assert(File.ReadAllText(settingsPath) ==
            originalSettingsJson,
            "Invalid Save must preserve the complete previous settings JSON.");
        settings.ReadingPositions.RemoveAt(
            settings.ReadingPositions.Count - 1);

        File.WriteAllText(
            settingsPath,
            """
            {"RememberRecentDocuments":true,"OpenLastDocumentOnStartup":false,"ReadingPositions":[{"DocumentPath":"relative.epub","ScrollTopPixels":100}]}
            """);
        var loadedWithoutInvalidPath = store.Load();
        Assert(
            loadedWithoutInvalidPath.ReadingPositions.Count == 0 &&
            JsonSerializer.Deserialize<AppSettings>(
                File.ReadAllText(settingsPath))?.ReadingPositions.Count == 0,
            "Malformed persisted relative position keys must be skipped and normalized without blocking settings or document opening.");

        var capacitySettings = new AppSettings();
        for (var index = 0;
             index < ReadingPositionService.MaximumPositions + 1;
             index++)
        {
            var path = Path.Combine(
                directory,
                $"capacity-{index}.epub");
            Assert(
                ReadingPositionService.RecordPosition(
                    capacitySettings,
                    path,
                    index + 1),
                "Distinct positions must be stored until the bounded history limit.");
        }

        Assert(capacitySettings.ReadingPositions.Count ==
                ReadingPositionService.MaximumPositions &&
            ReadingPositionService.GetPosition(
                capacitySettings,
                Path.Combine(
                    directory,
                    "capacity-0.epub")) == 0 &&
            ReadingPositionService.GetPosition(
                capacitySettings,
                Path.Combine(
                    directory,
                    "capacity-1.epub")) == 2 &&
            ReadingPositionService.GetPosition(
                capacitySettings,
                Path.Combine(
                    directory,
                    "capacity-200.epub")) == 201,
            "Reading position history must retain exactly 200 newest distinct files.");

        ReadingPositionService.Validate(
            capacitySettings.ReadingPositions);

        AssertInvalid(
            () => ReadingPositionService.Validate(
                Enumerable.Range(
                    0,
                    ReadingPositionService.MaximumPositions + 1)
                    .Select(index =>
                        new DocumentReadingPosition
                        {
                            DocumentPath = Path.Combine(
                                directory,
                                $"oversized-{index}.txt"),
                            ScrollTopPixels = index
                        })
                    .ToArray()),
            "Persisted history larger than 200 records must be rejected.");

        var generatedUri = new Uri(
            "file:///C:/Users/User/AppData/Local/MYBOOK/Reader/book.html");
        var localHtmlUri = new Uri(
            "https://book-abc.invalid/chapter.html");

        Assert(DocumentReadingPositionScript.IsSameDocumentUri(
                generatedUri,
                generatedUri.AbsoluteUri + "#page-42") &&
            DocumentReadingPositionScript.IsSameDocumentUri(
                generatedUri,
                generatedUri.AbsoluteUri.ToUpperInvariant() + "#chapter") &&
            DocumentReadingPositionScript.IsSameDocumentUri(
                localHtmlUri,
                localHtmlUri.AbsoluteUri + "#notes") &&
            !DocumentReadingPositionScript.IsSameDocumentUri(
                generatedUri,
                generatedUri.AbsoluteUri + "?different=1") &&
            !DocumentReadingPositionScript.IsSameDocumentUri(
                generatedUri,
                "file:///C:/Users/User/AppData/Local/MYBOOK/Reader/other.html") &&
            !DocumentReadingPositionScript.IsSameDocumentUri(
                localHtmlUri,
                "https://other.invalid/chapter.html") &&
            !DocumentReadingPositionScript.IsSameDocumentUri(
                localHtmlUri,
                "https://book-abc.invalid/chapter.html?x=1") &&
            !DocumentReadingPositionScript.IsSameDocumentUri(
                generatedUri,
                "not-a-uri"),
            "WebView2 source validation must accept same-document anchor fragments without trusting another path, query or origin.");

        var token =
            Guid.NewGuid().ToString("N");
        var anotherToken =
            Guid.NewGuid().ToString("N");
        var installation =
            DocumentReadingPositionScript.CreateInstallScript(
                1570,
                token);

        AssertContains(
            installation,
            "top: 1570",
            "Reading position installation script must restore the exact stored pixel coordinate.");
        AssertContains(
            installation,
            "behavior: \"instant\"",
            "Reading position restore must avoid browser smooth-scroll animation.");
        AssertContains(
            installation,
            "root.addEventListener(\"scroll\"",
            "Reading position script must subscribe directly to the document scrolling element.");
        AssertContains(
            installation,
            "capture: true, passive: true",
            "Reading position script must capture scroll events from nested scrolling elements.");
        AssertContains(
            installation,
            "captureFlowAnchor",
            "Flow documents must capture a text block, character position or visual element.");
        AssertContains(
            installation,
            "restoreFlowAnchor",
            "Flow documents must restore their text block, character position or visual element.");
        AssertContains(
            installation,
            "captureZoomAnchor",
            "Zoom changes must capture the centered text, visual element or fixed-page anchor.");
        AssertContains(
            installation,
            "restoreZoomAnchor",
            "Zoom changes must restore the captured document anchor after each animation frame.");
        AssertContains(
            installation,
            "kind: \"flow\"",
            "Flow-document zoom anchors must retain a semantic DOM position across text reflow.");
        AssertContains(
            installation,
            "kind: \"page\"",
            "Fixed-page zoom anchors must retain the page-relative center position.");
        AssertContains(
            installation,
            "window.addEventListener(\"scroll\"",
            "Reading position script must subscribe to window scrolling.");
        AssertContains(
            installation,
            "window.addEventListener(\"blur\"",
            "Reading position script must flush when the reader loses focus.");
        AssertContains(
            installation,
            "window.addEventListener(\"pagehide\"",
            "Reading position script must flush on page navigation.");
        AssertContains(
            installation,
            "window.setTimeout(report, 350)",
            "Reading position scroll reports must be debounced.");
        AssertContains(
            installation,
            "section.fixed-page[id^='page-']",
            "Reading position must identify the fixed page nearest the viewport center.");
        AssertContains(
            installation,
            "root.clientHeight / 2",
            "Reading position page anchors must use the vertical viewport center.");
        AssertContains(
            installation,
            "getDistanceFromCenter(bounds)",
            "When multiple fixed pages are visible, the page nearest the viewport center must be selected.");
        AssertContains(
            installation,
            "anchorY - viewportCenterY",
            "Page restoration must return the saved point to the active reading viewport center.");
        AssertContains(
            installation,
            "currentViewMode !== \"scroll\" && main !== null",
            "Fixed-page anchors must use the scrollable page container in page and book modes.");
        AssertContains(
            installation,
            "viewModeRestorePending &&",
            "A pending view-mode transition must retain its requested page anchor until layout restoration completes.");
        AssertContains(
            installation,
            "main.scrollTop = 0",
            "Changing reading modes must reset the inner page viewport before restoring the selected page.");
        AssertContains(
            installation,
            "offsetRatio",
            "Reading position anchors must preserve the center offset as a ratio of page height.");
        AssertContains(
            installation,
            "bounds.height * anchor.offsetRatio",
            "Reading position restoration must account for the resized page height.");
        AssertContains(
            installation,
            "new ResizeObserver",
            "Reading position anchors must be restored when document layout dimensions change.");
        AssertContains(
            installation,
            "scheduleViewportAnchorRestore",
            "Reading position anchors must be restored after viewport resize and zoom changes.");
        AssertContains(
            installation,
            "const scheduleViewportResizeEnd = () => {",
            "Repeated native resize events must share one deferred viewport restoration.");
        AssertContains(
            installation,
            "viewportResizeTimer = window.setTimeout(",
            "Viewport anchor restoration must wait until native resizing settles.");
        AssertContains(
            installation,
            "if (viewportResizeTimer === 0)",
            "ResizeObserver callbacks must not repeat anchor restoration while native resizing is active.");
        AssertContains(
            installation,
            "window.visualViewport?.addEventListener(",
            "WebView2 visual viewport zoom changes must trigger center-anchor restoration.");
        AssertContains(
            installation,
            "window.visualViewport?.removeEventListener(",
            "Visual viewport listeners must be released with the reading session.");
        AssertContains(
            installation,
            "onFlowResourceLoad",
            "A late image load must trigger visual-anchor restoration.");
        AssertContains(
            installation,
            "\"load\",",
            "Flow images must be observed for load completion.");
        AssertContains(
            installation,
            "if (mainElement !== null)",
            "Flow content size changes must trigger visual-anchor restoration.");
        AssertContains(
            installation,
            "viewportResizeObserver.observe(",
            "The main flow container must be observed for image size changes.");
        AssertContains(
            installation,
            "lastFlowAnchor =",
            "Flow documents must retain the viewport-center text or visual anchor before layout changes.");
        AssertContains(
            installation,
            "captureFlowAnchor()",
            "Flow documents must capture the centered text or visual anchor before layout changes.");
        AssertContains(
            installation,
            "restoreFlowAnchor(",
            "Flow documents must restore their centered text or visual anchor after layout changes.");
        AssertContains(
            installation,
            "root.clientWidth / 2",
            "Flow anchors must use the horizontal viewport center.");
        AssertContains(
            installation,
            "root.clientHeight / 2",
            "Flow anchors must use the vertical viewport center.");
        AssertContains(
            installation,
            "document.elementFromPoint(",
            "Flow documents must identify visual content at the viewport center.");
        AssertContains(
            installation,
            "img,svg,video,canvas,figure",
            "Flow documents must recognize centered image and media elements.");
        AssertContains(
            installation,
            "getElementPath",
            "Visual flow anchors must preserve the DOM path to the image.");
        AssertContains(
            installation,
            "resolveElementPath",
            "Visual flow anchors must resolve the saved DOM path after reopening.");
        AssertContains(
            installation,
            "elementOffsetX",
            "Visual flow anchors must preserve their horizontal relative point.");
        AssertContains(
            installation,
            "elementOffsetY",
            "Visual flow anchors must preserve their vertical relative point.");
        AssertContains(
            installation,
            "element.loading = \"eager\"",
            "A saved lazy-loaded cover must begin loading before its center anchor is restored.");
        AssertContains(
            installation,
            "block: \"center\"",
            "A lazy-loaded visual anchor must be brought into the viewport before its final point is restored.");
        AssertContains(
            installation,
            "document.documentElement.style.overflowAnchor = \"none\"",
            "Browser scroll anchoring must not compete with fixed-page center anchoring.");
        AssertContains(
            installation,
            "if (event.defaultPrevented)",
            "Reading navigation must ignore keys already consumed by the browser.");
        AssertContains(
            installation,
            "setViewMode: mode",
            "The reading-position controller must expose runtime view mode switching.");
        AssertContains(
            installation,
            "data-reader-page-visible",
            "Page and book modes must restrict the DOM to the active page or spread.");
        AssertContains(
            installation,
            "page.closest(\".fixed-page-slot\")",
            "Pages without an extra viewport wrapper must use their slot as the visibility container.");
        AssertContains(
            installation,
            "bounds.width <= 0",
            "Hidden page elements must not participate in the active page anchor calculation.");
        AssertContains(
            installation,
            "currentViewMode !== \"scroll\" && main !== null",
            "Page and book modes must capture the active page from the inner scroll viewport.");
        AssertContains(
            installation,
            "currentIndex < 0",
            "A reading position must be unavailable when every fixed page is hidden.");
        AssertContains(
            installation,
            "moveReadingPage(1)",
            "Wheel and keyboard navigation must advance pages in paginated modes.");
        AssertContains(
            installation,
            "goToPage: pageNumber",
            "Page navigation from outline and thumbnails must select the correct page in every mode.");
        AssertContains(
            installation,
            "Math.ceil(root.scrollHeight / viewportHeight)",
            "Flow documents must derive virtual page count from document height and viewport height.");
        AssertContains(
            installation,
            "currentPageNumber: currentPageNumber",
            "Reading-position messages must report the current virtual page number.");
        AssertContains(
            installation,
            "totalPageCount: totalPageCount",
            "Reading-position messages must report the current virtual page count.");
        AssertContains(
            installation,
            "if (pageElements.length === 0)",
            "Flow documents must navigate by viewport-sized virtual pages.");
        AssertContains(
            installation,
            "root.scrollTo({",
            "Flow page navigation must scroll to the start of the requested viewport page.");

        var bookModeInstallation =
            DocumentReadingPositionScript.CreateInstallScript(
                1570,
                12,
                0.375,
                "book",
                token);
        AssertContains(
            bookModeInstallation,
            "const initialPageNumber = 12",
            "Reading position installation must restore the saved page number.");
        AssertContains(
            bookModeInstallation,
            "const initialPageOffsetRatio = 0.375",
            "Reading position installation must restore the saved relative page offset.");
        AssertContains(
            bookModeInstallation,
            "const initialViewMode = \"book\"",
            "Reading position installation must restore the document reading mode.");

        AssertContains(
            bookModeInstallation,
            "let pendingInitialPageAnchor =",
            "A saved fixed-page anchor must remain pending until its page is available in the streamed DOM.");
        AssertContains(
            bookModeInstallation,
            "const restorePendingInitialPageAnchor = () =>",
            "The reading-position controller must retry a saved page anchor after more pages are appended.");
        AssertContains(
            bookModeInstallation,
            "if (pendingInitialPageAnchor !== null) {",
            "Position capture must remain suspended while a saved page is still being streamed.");
        AssertContains(
            bookModeInstallation,
            "restorePendingInitialPageAnchor();",
            "Initial installation and streamed page updates must retry the saved page anchor.");
        AssertContains(
            bookModeInstallation,
            "pendingInitialPageAnchor ??",
            "Viewport resize restoration must continue using the saved page while it is pending.");
        AssertContains(
            bookModeInstallation,
            "if (pendingInitialPageAnchor !== null) {",
            "Scroll events must not replace a saved page anchor before its page enters the DOM.");

        var flowModeInstallation =
            DocumentReadingPositionScript.CreateInstallScript(
                1570,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                sessionToken: token,
                textBlockIndex: 5,
                textOffset: 128);
        AssertContains(
            flowModeInstallation,
            "const initialTextBlockIndex = 5",
            "Flow document installation must restore the saved text block.");
        AssertContains(
            flowModeInstallation,
            "const initialTextOffset = 128",
            "Flow document installation must restore the saved character offset.");
        AssertContains(
            flowModeInstallation,
            "range.setEnd(",
            "Text bookmark restoration must position from a measurable character range.");

        var visualModeInstallation =
            DocumentReadingPositionScript.CreateInstallScript(
                1570,
                pageNumber: null,
                pageOffsetRatio: 0,
                viewMode: "scroll",
                sessionToken: token,
                textBlockIndex: 4,
                textOffset: null,
                textElementPath: "0/2/1",
                textElementOffsetX: 0.5,
                textElementOffsetY: 0.375);
        AssertContains(
            visualModeInstallation,
            "const initialTextElementPath = \"0/2/1\"",
            "Flow image installation must restore the DOM path of the centered image.");
        AssertContains(
            visualModeInstallation,
            "const initialTextElementOffsetX = 0.5",
            "Flow image installation must restore the horizontal image point.");
        AssertContains(
            visualModeInstallation,
            "const initialTextElementOffsetY = 0.375",
            "Flow image installation must restore the vertical image point.");

        AssertContains(
            installation,
            "return true;",
            "Reading position installation must return a checked completion result.");
        AssertContains(
            installation,
            token,
            "Reading position script must bind the session token.");
        Assert(!installation.Contains(
                pathA,
                StringComparison.Ordinal),
            "Reading position JavaScript must not expose local document file paths.");

        AssertContains(
            DocumentReadingPositionScript.CaptureScript,
            "document.scrollingElement",
            "Capture script must read the browser scrolling element.");

        var validMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-reading-position-v1",
                token,
                scrollTopPixels = 2310,
                pageNumber = 12,
                pageOffsetRatio = 0.375,
                currentPageNumber = 12,
                totalPageCount = 294,
                viewMode = "book"
            });

        Assert(DocumentReadingPositionScript.TryParseMessage(
                validMessage,
                token,
                out int receivedPixels) &&
            receivedPixels == 2310 &&
            DocumentReadingPositionScript.TryParseMessage(
                validMessage,
                token,
                out DocumentReadingPositionSnapshot receivedPosition) &&
            receivedPosition.ScrollTopPixels == 2310 &&
            receivedPosition.PageNumber == 12 &&
            Math.Abs(receivedPosition.PageOffsetRatio - 0.375) < 0.000001 &&
            receivedPosition.CurrentPageNumber == 12 &&
            receivedPosition.TotalPageCount == 294 &&
            receivedPosition.ViewMode == "book" &&
            DocumentReadingPositionScript.ParseCapturedReadingPosition(
                validMessage).PageNumber == 12 &&
            DocumentReadingPositionScript.ParseCapturedPosition(
                "2310") == 2310 &&
            DocumentReadingPositionScript.ParseCapturedPosition(
                "0") == 0 &&
            DocumentReadingPositionScript.ParseCapturedPosition(
                int.MaxValue.ToString()) == int.MaxValue,
            "WebView2 message and script result must accept exact nonnegative Int32 coordinates.");

        var invalidPageCountMessages = new[]
        {
            validMessage.Replace(
                "\"totalPageCount\":294",
                "\"totalPageCount\":11",
                StringComparison.Ordinal),
            JsonSerializer.Serialize(new
            {
                type = "mybook-reading-position-v1",
                token,
                scrollTopPixels = 2310,
                pageNumber = 12,
                pageOffsetRatio = 0.375,
                currentPageNumber = 0,
                totalPageCount = 294,
                viewMode = "book"
            }),
            JsonSerializer.Serialize(new
            {
                type = "mybook-reading-position-v1",
                token,
                scrollTopPixels = 2310,
                pageNumber = 12,
                pageOffsetRatio = 0.375,
                currentPageNumber = 12,
                totalPageCount = 0,
                viewMode = "book"
            })
        };

        foreach (var invalid in invalidPageCountMessages)
        {
            Assert(!DocumentReadingPositionScript.TryParseMessage(
                    invalid,
                    token,
                    out DocumentReadingPositionSnapshot _),
                "Reading-position messages must reject page counts outside the current page range.");
        }

        Assert(
            DocumentReadingPositionScript.TryParseMessage(
                JsonSerializer.Serialize(new
                {
                    type = "mybook-reading-position-v1",
                    token,
                    scrollTopPixels = 2310,
                    pageNumber = (int?)null,
                    pageOffsetRatio = 0,
                    viewMode = "scroll"
                }),
                token,
                out DocumentReadingPositionSnapshot legacyFlowSnapshot) &&
            legacyFlowSnapshot.CurrentPageNumber == 1 &&
            legacyFlowSnapshot.TotalPageCount == 1,
            "Older reading-position messages must retain the default single-page range until the viewport report arrives.");

        var validTextMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-reading-position-v1",
                token,
                scrollTopPixels = 2310,
                pageNumber = (int?)null,
                pageOffsetRatio = 0,
                currentPageNumber = 4,
                totalPageCount = 37,
                textBlockIndex = 5,
                textOffset = 128,
                viewMode = "scroll"
            });

        Assert(
            DocumentReadingPositionScript.TryParseMessage(
                validTextMessage,
                token,
                out DocumentReadingPositionSnapshot textPosition) &&
            textPosition.PageNumber == null &&
            textPosition.CurrentPageNumber == 4 &&
            textPosition.TotalPageCount == 37 &&
            textPosition.TextBlockIndex == 5 &&
            textPosition.TextOffset == 128 &&
            DocumentReadingPositionScript.ParseCapturedReadingPosition(
                validTextMessage).TextOffset == 128,
            "WebView2 protocol must preserve text block and character offsets for flow documents.");

        var validVisualMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-reading-position-v1",
                token,
                scrollTopPixels = 2310,
                pageNumber = (int?)null,
                pageOffsetRatio = 0,
                textBlockIndex = 4,
                textOffset = (int?)null,
                textElementPath = "0/2/1",
                textElementOffsetX = 0.5,
                textElementOffsetY = 0.375,
                viewMode = "scroll"
            });

        Assert(
            DocumentReadingPositionScript.TryParseMessage(
                validVisualMessage,
                token,
                out DocumentReadingPositionSnapshot visualSnapshot) &&
            visualSnapshot.TextBlockIndex == 4 &&
            visualSnapshot.TextOffset == null &&
            visualSnapshot.TextElementPath == "0/2/1" &&
            visualSnapshot.TextElementOffsetX == 0.5 &&
            visualSnapshot.TextElementOffsetY == 0.375 &&
            DocumentReadingPositionScript.ParseCapturedReadingPosition(
                validVisualMessage).TextElementPath == "0/2/1",
            "WebView2 protocol must preserve the image DOM path and center point for visual flow bookmarks.");

        var pageWithTextMessage = validTextMessage.Replace(
            "\"pageNumber\":null",
            "\"pageNumber\":12",
            StringComparison.Ordinal);

        Assert(
            !DocumentReadingPositionScript.TryParseMessage(
                pageWithTextMessage,
                token,
                out DocumentReadingPositionSnapshot _),
            "A reading position message must not combine a fixed page and a flow-text bookmark.");

        var invalidMessages = new[]
        {
            "{}",
            "null",
            "not-json",
            "[]",
            validMessage.Replace(
                token,
                anotherToken,
                StringComparison.Ordinal),
            validMessage.Replace(
                "mybook-reading-position-v1",
                "unknown-protocol",
                StringComparison.Ordinal),
            validMessage.Replace(
                "2310",
                "-1",
                StringComparison.Ordinal),
            validMessage.Replace(
                "2310",
                "2310.5",
                StringComparison.Ordinal),
            validMessage.Replace(
                "2310",
                "\"2310\"",
                StringComparison.Ordinal),
            validMessage.Replace(
                "2310",
                "2147483648",
                StringComparison.Ordinal),
            validMessage.Replace(
                "\"pageNumber\":12",
                "\"pageNumber\":0",
                StringComparison.Ordinal),
            validMessage.Replace(
                "\"pageOffsetRatio\":0.375",
                "\"pageOffsetRatio\":1.5",
                StringComparison.Ordinal),
            validMessage.Replace(
                "\"viewMode\":\"book\"",
                "\"viewMode\":\"columns\"",
                StringComparison.Ordinal),
            "{\"type\":\"mybook-reading-position-v1\",\"token\":\"" +
                token + "\"}",
            new string('X', 513)
        };

        foreach (var invalid in invalidMessages)
        {
            Assert(!DocumentReadingPositionScript.TryParseMessage(
                    invalid,
                    token,
                    out DocumentReadingPositionSnapshot _),
                "Unrelated and malformed WebView2 messages must never change reading position history.");
        }

        foreach (var invalidCapture in
                 new[]
                 {
                     "null",
                     "\"100\"",
                     "-1",
                     "1.5",
                     "2147483648"
                 })
        {
            AssertInvalid(
                () => DocumentReadingPositionScript.ParseCapturedPosition(
                    invalidCapture),
                "WebView2 capture results outside the exact nonnegative Int32 profile must be rejected.");
        }

        AssertContains(
            installation,
            "mybook-exit-fullscreen-v1",
            "Generated document script must send Escape to the main window for fullscreen exit.");
        AssertContains(
            installation,
            "event.key === \"F5\"",
            "F5 must prevent the browser default action and request a visible-page refresh.");
        AssertContains(
            installation,
            "mybook-refresh-visible-pages-v1",
            "F5 must send a visible-page refresh request through the reading-position bridge.");
        AssertContains(
            installation,
            "getVisiblePageNumbers: () => {",
            "The reading-position bridge must identify fixed pages intersecting the current viewport.");
        AssertContains(
            installation,
            "bounds.bottom <= 0",
            "Visible fixed-page selection must exclude pages above the viewport.");
        AssertContains(
            installation,
            "data-reader-page-visible",
            "Visible fixed-page selection must exclude pages hidden by page and book reading modes.");
        AssertContains(
            installation,
            "handleKey: key => handleKey(",
            "Generated document must expose the same keyboard navigation handler to the WPF window.");
        AssertContains(
            installation,
            "root.scrollBy(",
            "Generated document must scroll directly when PageUp/PageDown and arrow keys are pressed in scroll mode.");
        Assert(
            !installation.Contains(
                "mybook-scrollbar-zone",
                StringComparison.Ordinal),
            "Generated document must use the native WebView2 scrollbar instead of a custom overlay.");

        var exitFullScreenMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-exit-fullscreen-v1",
                token
            });
        Assert(DocumentReadingPositionScript.TryParseExitFullScreenMessage(
                exitFullScreenMessage,
                token) &&
            !DocumentReadingPositionScript.TryParseExitFullScreenMessage(
                exitFullScreenMessage,
                anotherToken),
            "Fullscreen exit messages must be restricted to the active document session token.");

        var refreshVisiblePagesMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-refresh-visible-pages-v1",
                token
            });
        Assert(
            DocumentReadingPositionScript.TryParseRefreshVisiblePagesMessage(
                refreshVisiblePagesMessage,
                token) &&
            !DocumentReadingPositionScript.TryParseRefreshVisiblePagesMessage(
                refreshVisiblePagesMessage,
                anotherToken) &&
            !DocumentReadingPositionScript.TryParseRefreshVisiblePagesMessage(
                exitFullScreenMessage,
                token) &&
            !DocumentReadingPositionScript.TryParseRefreshVisiblePagesMessage(
                new string('X', 513),
                token),
            "Visible-page refresh messages must validate their message type, payload size and active document session token.");

        AssertContains(
            installation,
            "event.ctrlKey",
            "Ctrl+mouse wheel must be intercepted inside the WebView2 document.");
        AssertContains(
            installation,
            "mybook-zoom-v1",
            "Ctrl+mouse wheel must send a zoom message through the WebView2 bridge.");

        var zoomInMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-zoom-v1",
                token,
                direction = 1
            });
        var zoomOutMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-zoom-v1",
                token,
                direction = -1
            });
        var invalidZoomDirectionMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-zoom-v1",
                token,
                direction = 0
            });
        Assert(
            DocumentReadingPositionScript.TryParseZoomMessage(
                zoomInMessage,
                token,
                out var zoomInDirection) &&
            zoomInDirection == 1 &&
            DocumentReadingPositionScript.TryParseZoomMessage(
                zoomOutMessage,
                token,
                out var zoomOutDirection) &&
            zoomOutDirection == -1 &&
            !DocumentReadingPositionScript.TryParseZoomMessage(
                zoomInMessage,
                anotherToken,
                out _) &&
            !DocumentReadingPositionScript.TryParseZoomMessage(
                invalidZoomDirectionMessage,
                token,
                out _) &&
            !DocumentReadingPositionScript.TryParseZoomMessage(
                new string('X', 513),
                token,
                out _),
            "Ctrl+mouse wheel zoom messages must validate direction, payload size and active document session.");

        var pageImageInstallation =
            DocumentFixedPageImageScript.CreateInstallScript(
                token);
        AssertContains(
            pageImageInstallation,
            "firstVisibleIndex - 2",
            "Fixed-page image loading must include two pages before the visible page range.");
        AssertContains(
            pageImageInstallation,
            "lastVisibleIndex + 2",
            "Fixed-page image loading must include two pages after the visible page range.");
        AssertContains(
            pageImageInstallation,
            "image.dataset.requested === \"true\"",
            "Only unfinished image requests must be cancelled when a page leaves the visible area and adjacent preload pages.");
        AssertContains(
            pageImageInstallation,
            "image.dataset.loaded === \"true\"",
            "A completed raster must be identified before its WebView image source is detached.");
        AssertContains(
            pageImageInstallation,
            "image.removeAttribute(\"href\")",
            "A raster outside the visible area and adjacent preload pages must release its decoded WebView image surface.");
        AssertContains(
            pageImageInstallation,
            "delete image.dataset.loaded",
            "A page returning to the active window must attach its raster from the process cache.");
        Assert(
            !pageImageInstallation.Contains(
                "postMessage(\n                            \"release\"",
                StringComparison.Ordinal),
            "Leaving the active window must not delete a completed PNG or JPEG from the process cache.");
        Assert(
            !pageImageInstallation.Contains(
                "window.addEventListener(\"wheel\"",
                StringComparison.Ordinal),
            "A wheel event by itself must not suspend fixed-page raster rendering.");
        AssertContains(
            pageImageInstallation,
            "resizeTimeout = window.setTimeout(",
            "Fixed-page viewport synchronization must be deferred until window resizing settles.");
        AssertContains(
            pageImageInstallation,
            "const imagesByPage = new Map();",
            "Fixed-page scroll updates must access images through their owning page instead of scanning every image in the document.");
        AssertContains(
            pageImageInstallation,
            "animationFrame = window.requestAnimationFrame(update);",
            "Scroll events must update the visible-page and adjacent preload window on the next animation frame.");
        AssertContains(
            pageImageInstallation,
            "const onScroll = () => {",
            "Scroll events must have a dedicated viewport update handler.");
        AssertContains(
            pageImageInstallation,
            "{ capture: true, passive: true }",
            "Fixed-page image preloading must observe scrolling in the inner page and book viewport.");
        AssertContains(
            pageImageInstallation,
            "const onScroll = () => {",
            "Scroll events must not use a separate wheel-based cancellation handler.");
        AssertContains(
            pageImageInstallation,
            "querySelectorAll(\"image[data-mybook-page-image]\")",
            "Fixed-page raster requests must discover every deferred image run on each page.");
        AssertContains(
            pageImageInstallation,
            "imageIndex: Number(",
            "Fixed-page raster requests must retain each image run index.");
        AssertContains(
            pageImageInstallation,
            "item.imageIndex);",
            "Fixed-page load and cancel messages must identify individual image runs.");
        var visiblePagePriorityOffset = pageImageInstallation.IndexOf(
            "for (let index = firstVisibleIndex;",
            StringComparison.Ordinal);
        var lowerPrefetchPriorityOffset = pageImageInstallation.IndexOf(
            "for (let index = lastVisibleIndex + 1;",
            StringComparison.Ordinal);
        var upperPrefetchPriorityOffset = pageImageInstallation.IndexOf(
            "for (let index = firstVisibleIndex - 1;",
            StringComparison.Ordinal);

        Assert(
            visiblePagePriorityOffset >= 0 &&
            lowerPrefetchPriorityOffset > visiblePagePriorityOffset &&
            upperPrefetchPriorityOffset > lowerPrefetchPriorityOffset,
            "Fixed-page raster requests must prioritize visible pages from top to bottom, then two pages below and two pages above.");
        AssertContains(
            pageImageInstallation,
            "getVisiblePageRange",
            "Fixed-page raster scheduling must use the complete visible viewport range.");
        AssertContains(
            pageImageInstallation,
            "desiredPageOrder = orderedPageNumbers.slice();",
            "Fixed-page raster scheduling must retain the page priority order between scroll updates.");
        AssertContains(
            pageImageInstallation,
            "\"requeue\"",
            "Fixed-page raster scheduling must requeue waiting requests when the visible priority order changes.");

        var pageImageLoadMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-fixed-page-image-v2",
                token,
                action = "load",
                pageNumber = 7,
                imageIndex = 2
            });
        var pageImageCancelMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-fixed-page-image-v2",
                token,
                action = "cancel",
                pageNumber = 7,
                imageIndex = 2
            });
        var pageImageRequeueMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-fixed-page-image-v2",
                token,
                action = "requeue",
                pageNumber = 7,
                imageIndex = 2
            });
        var pageImageReleaseMessage = JsonSerializer.Serialize(
            new
            {
                type = "mybook-fixed-page-image-v2",
                token,
                action = "release",
                pageNumber = 7,
                imageIndex = 2
            });
        Assert(DocumentFixedPageImageScript.TryParseMessage(
                pageImageLoadMessage,
                token,
                out var requestedPage,
                out var requestedImage,
                out var loadAction) &&
            requestedPage == 7 &&
            requestedImage == 2 &&
            loadAction == "load" &&
            DocumentFixedPageImageScript.GetPageImageUri(
                7,
                2,
                "image/jpeg") ==
                "https://mybook-images.localhost/page-7-2.jpg" &&
            DocumentFixedPageImageScript.TryParseMessage(
                pageImageCancelMessage,
                token,
                out var cancelledPage,
                out var cancelledImage,
                out var cancelAction) &&
            cancelledPage == 7 &&
            cancelledImage == 2 &&
            cancelAction == "cancel" &&
            DocumentFixedPageImageScript.TryParseMessage(
                pageImageRequeueMessage,
                token,
                out var requeuedPage,
                out var requeuedImage,
                out var requeueAction) &&
            requeuedPage == 7 &&
            requeuedImage == 2 &&
            requeueAction == "requeue" &&
            DocumentFixedPageImageScript.TryParseMessage(
                pageImageReleaseMessage,
                token,
                out var releasedPage,
                out var releasedImage,
                out var releaseAction) &&
            releasedPage == 7 &&
            releasedImage == 2 &&
            releaseAction == "release" &&
            DocumentFixedPageImageScript.GetPageImageUri(7, 2) ==
                "https://mybook-images.localhost/page-7-2.png",
            "Fixed-page load, cancel, requeue and release messages must retain page number, image index and document token.");

        var viewSettingsPath = Path.GetFullPath(
            Path.Combine(directory, "rotated-book.pdf"));
        Assert(ReadingPositionService.RecordPosition(
                settings,
                viewSettingsPath,
                840,
                pageNumber: 4,
                pageOffsetRatio: 0.35,
                viewMode: "page") &&
            ReadingPositionService.RecordViewSettings(
                settings,
                viewSettingsPath,
                90,
                1.4),
            "A book must save page rotation and percentage zoom alongside its reading position.");
        var savedViewSettings = ReadingPositionService.GetReadingPosition(
            settings,
            viewSettingsPath);
        Assert(
            savedViewSettings.PageRotationDegrees == 90 &&
            savedViewSettings.ZoomFactor == 1.4 &&
            savedViewSettings.PageNumber == 4 &&
            savedViewSettings.PageOffsetRatio == 0.35 &&
            savedViewSettings.ViewMode == "page",
            "Changing the view settings must preserve the saved page anchor and reading mode.");

        var pageViewInstallation = DocumentPageViewScript.CreateInstallScript(
            270,
            1.5);
        AssertContains(
            pageViewInstallation,
            "deg) scale(",
            "Page rotation and scaling must be applied as a DOM transform after raster rendering.");
        AssertContains(
            pageViewInstallation,
            "scale(",
            "Page percentage zoom must scale the rendered page surface.");
        AssertContains(
            pageViewInstallation,
            "slot.style.margin = \"auto\"",
            "Oversized rotated pages must retain a reachable scroll origin while smaller pages remain centered.");
        AssertContains(
            pageViewInstallation,
            "setPointerCapture",
            "Page dragging must retain pointer input beyond the original pointer target.");
        AssertContains(
            pageViewInstallation,
            "window.__mybookFixedTextSelection?.isTextAtPoint",
            "Page dragging must defer to the text hit test before capturing the pointer.");
        AssertContains(
            pageViewInstallation,
            "body.dataset.pointerTarget = \"pan\"",
            "A PAN gesture must set the matching cursor target before scrolling starts.");

        var textSelectionInstallation =
            DocumentFixedTextSelectionScript.CreateInstallScript();
        AssertContains(
            textSelectionInstallation,
            "return position?.distance === 0",
            "Text selection must start only when the pointer intersects an actual text character.");
        AssertContains(
            textSelectionInstallation,
            "body.dataset.pointerTarget",
            "The pointer cursor must follow the detected text or page surface.");
        AssertContains(
            textSelectionInstallation,
            "document.body.dataset.pointerTarget = \"text\"",
            "A text gesture must set the text cursor before browser selection starts.");
        AssertContains(
            textSelectionInstallation,
            "isNativeTextAtPoint",
            "Native HTML text must use browser caret hit testing.");
        AssertContains(
            textSelectionInstallation,
            "document.body.dataset.panActive === \"true\"",
            "Pointer hover must preserve the grabbing cursor while a PAN drag is active.");
        AssertContains(
            textSelectionInstallation,
            "activeNativeTextSelectionPointerId !== null",
            "Native HTML text selection must retain the text cursor until the pointer is released.");
        Assert(
            !pageViewInstallation.Contains(
                "data-interaction-mode",
                StringComparison.Ordinal) &&
            !pageViewInstallation.Contains(
                "event.key === \"Alt\"",
                StringComparison.Ordinal) &&
            !pageViewInstallation.Contains(
                "event.code === \"Space\"",
                StringComparison.Ordinal),
            "The page view controller must not retain persistent pointer modes or temporary mode shortcuts.");
        AssertContains(
            DocumentPageViewScript.CreateSetViewSettingsScript(
                180,
                0.8),
            "setViewSettings(180,0.8)",
            "Page rotation and zoom updates must not reinstall the pointer handlers.");
        AssertInvalid(
            () => DocumentPageViewScript.CreateInstallScript(
                45,
                1.0),
            "Page rotation must be restricted to quarter turns.");
        AssertInvalid(
            () => DocumentPageViewScript.CreateInstallScript(
                0,
                2.1),
            "Page zoom must remain inside the persisted zoom range.");
        AssertInvalid(
            () => DocumentReadingPositionScript.CreateInstallScript(
                -1,
                token),
            "Negative restored scroll coordinates must be rejected.");
        AssertInvalid(
            () => DocumentReadingPositionScript.CreateInstallScript(
                100,
                "script-token"),
            "Script injection must reject tokens outside exact GUID N syntax.");
    }
}
