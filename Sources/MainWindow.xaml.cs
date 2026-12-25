using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;
using FlagCatalog = Flags.Flags;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Book.Documents;
using Book.Diagnostics;
using Book.Formats;
using Book.Formats.Pdf;
using Book.Rendering;
using MYBOOK.Services;
using MYBOOK.UI;
using NeoUI;

namespace MYBOOK;

/// <summary>
/// Отображает главное окно MYBOOK, открывает поддерживаемые документы,
/// преобразует их в нейтральную модель, рендерит через единый HTML/WebView2
/// слой, сохраняет per-document reading positions и предоставляет
/// боковую навигацию по оглавлению и фиксированным страницам.
/// </summary>
public partial class MainWindow : Window
{
    private readonly AppSettingsStore settingsStore_;
    private readonly AppSettings settings_;
    private readonly string? startupDocumentPath_;
    private const double MinimumZoomFactor = 0.5;
    private const double MaximumZoomFactor = 2.0;
    private const double ZoomStep = 0.1;
    private const int MaximumRecentDocuments = 10;
    private const int InitialFixedPageRenderCount = 1;
    private const int FixedPageRenderBatchSize = 3;
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;

    /// <summary>
    /// Представляет точку в координатах Win32.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    /// <summary>
    /// Представляет прямоугольную область в координатах Win32.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>
    /// Содержит ограничения размера и положения окна для WM_GETMINMAXINFO.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    /// <summary>
    /// Содержит границы монитора и его рабочей области.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct NativeMonitorInfo
    {
        public int Size;
        public NativeRectangle Monitor;
        public NativeRectangle Work;
        public uint Flags;
    }

    /// <summary>
    /// Возвращает монитор, содержащий окно, или ближайший к нему монитор.
    /// </summary>
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(
        IntPtr windowHandle,
        uint flags);

    /// <summary>
    /// Заполняет границы монитора и его рабочей области.
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(
        IntPtr monitorHandle,
        ref NativeMonitorInfo monitorInfo);

    private readonly SemaphoreSlim documentOpenSemaphore_ = new(1, 1);
    private readonly HashSet<string> droppedDocumentsInProgress_ = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? documentOpenCancellation_;
    private CancellationTokenSource? fixedPageRenderingCancellation_;
    private Task? fixedPageRenderingTask_;
    private IReadOnlyList<DocumentBlock>? pendingFixedPageBlocks_;
    private string? pendingFixedPageSessionToken_;
    private Stopwatch? documentNavigationStopwatch_;

    private bool readerInitialized_;
    private bool generatedDocumentOpen_;
    private string? localHtmlVirtualHost_;
    private bool navigationPanelOpen_;
    private bool synchronizingPageSelection_;
    private bool windowCloseStarted_;
    private bool fullScreen_;
    private bool navigationPanelOpenBeforeFullScreen_;
    private WindowState windowStateBeforeFullScreen_ = WindowState.Normal;
    private NavigationMode navigationMode_ = NavigationMode.Contents;
    private double zoomFactor_ = 1.0;
    private double? requestedZoomFactor_;

    /// <summary>
    /// Инициализирует окно, очищает кеш изображений завершившихся процессов,
    /// загружает общую иконку и настраивает панель инструментов.
    /// </summary>
internal MainWindow(
        AppSettingsStore settingsStore,
        AppSettings settings,
        string? documentPath)
    {
        InitializeComponent();
        Reader.RefreshVisiblePagesRequested += Reader_OnRefreshVisiblePagesRequested;
        Reader.NavigationStarting += Reader_OnNavigationStarting;
        InitializeFixedPageImageCache();

        settingsStore_ = settingsStore;
        settings_ = settings;
        startupDocumentPath_ = documentPath;
        readingPositionSaveTimer_.Tick +=
            ReadingPositionSaveTimer_OnTick;

        Icon = AppIconService.Load();
        TitleBar.IconSource = Icon;

        var version =
            typeof(MainWindow).Assembly.GetName().Version
            ?? throw new InvalidOperationException(
                "MYBOOK assembly version is unavailable.");
        TitleBar.VersionText =
            $"{version.Major}.{version.Minor}.{version.Build}";

        SettingsIcon.Source = NeoAssetService.LoadImage(NeoAssetPaths.Settings);

        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;

        ApplyLocalization();
        UpdateToolBarButtons();
    }

    /// <summary>
    /// Подключает обработчик ограничений максимизации окна к рабочей области монитора.
    /// </summary>
    protected override void OnSourceInitialized(
        EventArgs e)
    {
        base.OnSourceInitialized(e);

        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WindowMessageHook);
        }

        StateChanged += MainWindow_OnStateChanged;
        UpdateWindowChromeResizeBorder();
    }

    /// <summary>
    /// Обновляет границы изменения размера при переключении состояния окна.
    /// </summary>
    private void MainWindow_OnStateChanged(
        object? sender,
        EventArgs e)
    {
        UpdateWindowChromeResizeBorder();
    }

    /// <summary>
    /// Сохраняет боковые и нижнюю границы изменения размера в обычном окне
    /// и освобождает всю верхнюю полосу шапки от non-client hit-test при максимизации.
    /// </summary>
    private void UpdateWindowChromeResizeBorder()
    {
        var windowChrome = WindowChrome.GetWindowChrome(this)
            ?? throw new InvalidOperationException(
                "MYBOOK window chrome is unavailable.");

        if (windowChrome.IsFrozen)
        {
            windowChrome = (WindowChrome)windowChrome.Clone();
            WindowChrome.SetWindowChrome(
                this,
                windowChrome);
        }

        windowChrome.ResizeBorderThickness =
            WindowState == WindowState.Maximized
                ? new Thickness(0, 0, 0, 6)
                : new Thickness(6, 0, 6, 6);
    }

    /// <summary>
    /// Ограничивает максимальный размер окна рабочей областью монитора,
    /// сохраняя место системной панели задач и доступность нижней панели чтения.
    /// В режиме чтения F11 используется стандартная обработка WindowChrome.
    /// </summary>
    private IntPtr WindowMessageHook(
        IntPtr windowHandle,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message != WmGetMinMaxInfo ||
            fullScreen_ ||
            lParam == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var monitorHandle = MonitorFromWindow(
            windowHandle,
            MonitorDefaultToNearest);
        if (monitorHandle == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var monitorInfo = new NativeMonitorInfo
        {
            Size = Marshal.SizeOf<NativeMonitorInfo>()
        };

        if (!GetMonitorInfo(
                monitorHandle,
                ref monitorInfo))
        {
            return IntPtr.Zero;
        }

        var minMaxInfo = Marshal.PtrToStructure<NativeMinMaxInfo>(
            lParam);

        minMaxInfo.MaxPosition.X =
            monitorInfo.Work.Left - monitorInfo.Monitor.Left;
        minMaxInfo.MaxPosition.Y =
            monitorInfo.Work.Top - monitorInfo.Monitor.Top;
        minMaxInfo.MaxSize.X =
            monitorInfo.Work.Right - monitorInfo.Work.Left;
        minMaxInfo.MaxSize.Y =
            monitorInfo.Work.Bottom - monitorInfo.Work.Top;

        Marshal.StructureToPtr(
            minMaxInfo,
            lParam,
            false);

        handled = true;
        return IntPtr.Zero;
    }

    /// <summary>
    /// Инициализирует WebView2 после загрузки окна, показывает индикатор подготовки
    /// и открывает документ из аргумента командной строки либо последний документ,
    /// выбранный настройкой восстановления запуска.
    /// </summary>
    private async void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(startupDocumentPath_))
        {
            SetDocumentLoading(true);
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(startupDocumentPath_))
            {
                using (ParserTrace.BeginDocument(
                           startupDocumentPath_,
                           "startup"))
                {
                    var startupStopwatch = Stopwatch.StartNew();
                    ParserTrace.Write(
                        "startup",
                        "webview-initialization-started");
                    await EnsureReaderAsync();
                    ParserTrace.Write(
                        "startup",
                        $"webview-initialization-completed elapsed-ms={startupStopwatch.ElapsedMilliseconds}");
                }

                await OpenDocumentAsync(startupDocumentPath_);
            }
            else
            {
                await EnsureReaderAsync();
            }
        }
        catch (Exception error)
        {
            SetDocumentLoading(false);
            ShowOpenError(error);
        }
    }

    /// <summary>
    /// Показывает или скрывает центральный индикатор подготовки документа.
    /// </summary>
    private void SetDocumentLoading(bool isLoading)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        DocumentLoadingOverlay.Visibility = isLoading
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (isLoading)
        {
            EmptyStateTextBlock.Visibility = Visibility.Collapsed;
            return;
        }

        if (readingDocumentPath_ == null)
        {
            Reader.Visibility = Visibility.Collapsed;
            EmptyStateTextBlock.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyStateTextBlock.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Останавливает сохранение позиции и анимацию масштаба, снимает обработчики
    /// WebView2, удаляет кеш растров текущего процесса и освобождает WebView2.
    /// </summary>
protected override void OnClosed(EventArgs e)
    {
        windowCloseStarted_ = true;
        documentOpenCancellation_?.Cancel();
        readingPositionSaveTimer_.Stop();
        readingPositionSaveTimer_.Tick -=
            ReadingPositionSaveTimer_OnTick;
        readingPositionReady_ = false;
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
        StopZoomAnimation();

        var core = Reader.CoreWebView2;
        if (readerInitialized_ && core != null)
        {
            UnregisterReadingPositionEvents(
                core);
        }

        DisposeFixedPageImageCache(core);

        Reader.UnregisterAcceleratorKeyHandler();

        if (readerInitialized_)
        {
            Reader.ZoomFactorChanged -= Reader_OnZoomFactorChanged;
            Reader.Dispose();
        }

        base.OnClosed(e);
    }

    /// <summary>
    /// Применяет локализованные строки к шапке, панели инструментов
    /// и пустому состоянию окна.
    /// </summary>
    private void ApplyLocalization()
    {
        Title = LocalizationService.Text("app_name");
        TitleBar.TitleText = LocalizationService.Text("app_name");
        TitleBar.SubtitleText = LocalizationService.Text("app_subtitle");
        TitleBar.MinimizeToolTip = LocalizationService.Text("tooltip_minimize");
        TitleBar.MaximizeToolTip = LocalizationService.Text("tooltip_maximize");
        TitleBar.CloseToolTip = LocalizationService.Text("tooltip_close");

        OpenButtonText.Text = LocalizationService.Text("open");
        OpenButton.ToolTip = LocalizationService.Text("open");
        RecentDocumentsButtonText.Text = LocalizationService.Text("recent_documents");
        RecentDocumentsButton.ToolTip = LocalizationService.Text("recent_documents");
        NavigationButtonText.Text = LocalizationService.Text("navigation");
        NavigationButton.ToolTip = LocalizationService.Text("tooltip_navigation");
        PageReadingModeButtonText.Text = LocalizationService.Text("reading_mode_page");
        BookReadingModeButtonText.Text = LocalizationService.Text("reading_mode_book");
        ScrollReadingModeButtonText.Text = LocalizationService.Text("reading_mode_scroll");
        PageReadingModeButton.ToolTip = LocalizationService.Text("tooltip_reading_mode_page");
        BookReadingModeButton.ToolTip = LocalizationService.Text("tooltip_reading_mode_book");
        ScrollReadingModeButton.ToolTip = LocalizationService.Text("tooltip_reading_mode_scroll");
        ContentsModeButtonText.Text = LocalizationService.Text("contents");
        PagesModeButtonText.Text = LocalizationService.Text("pages");
        BookmarksModeButtonText.Text = LocalizationService.Text("bookmarks");
        AddBookmarkButtonText.Text = LocalizationService.Text("add_bookmark");
        AddBookmarkButton.ToolTip = LocalizationService.Text("tooltip_add_bookmark");
        GoToBookmarkButton.Content = LocalizationService.Text("bookmark_go");
        DeleteBookmarkButton.Content = LocalizationService.Text("bookmark_remove");
        BookmarksEmptyTextBlock.Text = LocalizationService.Text("bookmarks_empty");
        PageJumpLabelText.Text = LocalizationService.Text("page");
        GoToPageButtonText.Text = LocalizationService.Text("go");
        FullScreenButton.ToolTip = LocalizationService.Text("tooltip_fullscreen");
        ZoomOutButton.ToolTip = LocalizationService.Text("tooltip_zoom_out");
        ZoomResetButton.ToolTip = LocalizationService.Text("tooltip_zoom_reset");
        ZoomInButton.ToolTip = LocalizationService.Text("tooltip_zoom_in");
        InitializePageViewControls();
        SettingsButton.ToolTip = LocalizationService.Text("settings");
        LanguageToolButton.ToolTip = LocalizationService.Text("tooltip_language");
        ThemeToolButton.ToolTip = LocalizationService.Text("tooltip_theme");
        EmptyStateTextBlock.Text = LocalizationService.Text("book_not_selected");

        UpdateToolBarButtons();
    }

    /// <summary>
    /// Обновляет флаг текущего языка и значок активной темы
    /// на отдельной панели инструментов.
    /// </summary>
    private void UpdateToolBarButtons()
    {
        LanguageIcon.Source =
            FlagCatalog.Load(WpfLanguageMenuService.GetCurrentLanguageFlagCountryCode());

        var themePath = NeoThemePalettes.IsDarkTheme(settings_.Theme)
            ? NeoAssetPaths.ThemeDark
            : NeoAssetPaths.ThemeLight;

        ThemeIcon.Source = NeoAssetService.LoadImage(themePath);
    }

    /// <summary>
    /// Инициализирует WebView2, browser settings и обработчики безопасных
    /// сообщений позиции чтения. Browser accelerators остаются доступны
    /// для Ctrl+F поиска в flow и selectable fixed-page overlays.
    /// </summary>
    /// <summary>
    /// Инициализирует WebView2, проверяет установленный Runtime, задаёт
    /// параметры браузера и закрепляет белый фон для HTML-изображений.
    /// </summary>
    private async Task EnsureReaderAsync()
    {
        if (windowCloseStarted_ ||
            readerInitialized_)
        {
            return;
        }

        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
            await Reader.EnsureCoreWebView2Async();
        }
        catch (WebView2RuntimeNotFoundException error)
        {
            throw new InvalidOperationException(
                LocalizationService.Text("webview2_runtime_missing"),
                error);
        }

        if (windowCloseStarted_)
        {
            return;
        }

        var core = Reader.CoreWebView2
                   ?? throw new InvalidOperationException("WebView2 не удалось инициализировать.");

        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;

        await core.AddScriptToExecuteOnDocumentCreatedAsync(
            """
            (() => {
                const style = document.createElement("style");
                style.textContent = "img { background-color: #fff !important; }";

                const install = () => {
                    const parent =
                        document.head ??
                        document.documentElement;

                    if (parent !== null &&
                        !style.isConnected) {
                        parent.appendChild(style);
                    }
                };

                install();
                document.addEventListener(
                    "DOMContentLoaded",
                    install,
                    { once: true });
            })();
            """);

        RegisterReadingPositionEvents(
            core);
        core.Find.MatchCountChanged += (_, _) =>
        {
            ParserTrace.Write(
                "find",
                $"match-count={core.Find.MatchCount} active-match-index={core.Find.ActiveMatchIndex}");
        };
        Reader.ZoomFactorChanged += Reader_OnZoomFactorChanged;
        Reader.ZoomFactor = zoomFactor_;
        readerInitialized_ = true;
        UpdateZoomControls();
    }
    /// <summary>
    /// Показывает стандартный диалог выбора поддерживаемого документа,
    /// начиная с папки последнего успешно открытого файла.
    /// </summary>
    private async Task ShowOpenDocumentDialogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Filter = SupportedFormatRegistry.BuildOpenFileDialogFilter(
                LocalizationService.Text("supported_documents")),
            CheckFileExists = true,
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(settings_.LastBookDirectory) &&
            Directory.Exists(settings_.LastBookDirectory))
        {
            dialog.InitialDirectory = settings_.LastBookDirectory;
        }

        if (dialog.ShowDialog(this) == true)
        {
            await OpenDocumentAsync(dialog.FileName);
        }
    }

    private void OpenLocalHtmlDocument(
        string fullPath)
    {
        var core =
            Reader.CoreWebView2
            ?? throw new InvalidOperationException(
                "WebView2 не удалось инициализировать.");

        activeDocument_ = null;
        ClearFixedPageImageMapping(
            core);
        ClearLocalHtmlMapping();

        var mapping =
            HtmlLocalResourceService.CreateMapping(
                fullPath);

        core.SetVirtualHostNameToFolderMapping(
            mapping.HostName,
            mapping.RootDirectory,
            CoreWebView2HostResourceAccessKind.Deny);

        localHtmlVirtualHost_ =
            mapping.HostName;

        ActivateReadingDocument(
            fullPath,
            mapping.DocumentUri);
        core.Navigate(
            mapping.DocumentUri.AbsoluteUri);
    }

    private void ClearLocalHtmlMapping()
    {
        if (localHtmlVirtualHost_ == null)
        {
            return;
        }

        Reader.CoreWebView2?
            .ClearVirtualHostNameToFolderMapping(
                localHtmlVirtualHost_);
        localHtmlVirtualHost_ = null;
    }

    /// <summary>
    /// Открывает документ, сохраняя позицию предыдущей книги и показывая
    /// индикатор подготовки до завершения навигации WebView2. Чтение исходного
    /// файла и построение HTML выполняются вне UI-потока; новый запрос отменяет
    /// предыдущий, а активный документ получает отдельный идентификатор сеанса.
    /// Стадии открытия записываются в parser trace, если он включён.
    /// </summary>
    private async Task OpenDocumentAsync(string path)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        var openStopwatch = Stopwatch.StartNew();
        SetDocumentLoading(true);

        fixedPageRenderingCancellation_?.Cancel();

        if (fixedPageRenderingTask_ is { } previousPageRendering)
        {
            await previousPageRendering;
        }

        fixedPageRenderingCancellation_ = null;
        fixedPageRenderingTask_ = null;
        pendingFixedPageBlocks_ = null;
        pendingFixedPageSessionToken_ = null;

        var cancellation = new CancellationTokenSource();
        var previousCancellation = documentOpenCancellation_;
        documentOpenCancellation_ = cancellation;
        previousCancellation?.Cancel();

        var cancellationToken = cancellation.Token;
        var semaphoreEntered = false;

        try
        {
            await documentOpenSemaphore_.WaitAsync(
                cancellationToken);
            semaphoreEntered = true;

            await EnsureReaderAsync();
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = Path.GetFullPath(path);
            DocumentInputGuard.ValidateFile(
                fullPath);

            var format = SupportedFormatRegistry.GetByPath(
                fullPath);
            using var traceSession = ParserTrace.BeginDocument(
                fullPath,
                format.Extension);
            ParserTrace.Write(
                "open",
                $"reader-ready elapsed-ms={openStopwatch.ElapsedMilliseconds}");

            if (format.OpenDirectlyInWebView)
            {
                await PersistCurrentReadingPositionAsync();
                cancellationToken.ThrowIfCancellationRequested();

                activeDocument_ = null;
                OpenLocalHtmlDocument(
                    fullPath);
                generatedDocumentOpen_ = false;
                UpdateNavigationPanel(null);
            }
            else
            {
                var phaseStopwatch = Stopwatch.StartNew();
                var document =
                    await ReadDocumentWithPasswordPromptAsync(
                        fullPath,
                        cancellationToken);
                ParserTrace.Write(
                    "open",
                    $"document-read elapsed-ms={phaseStopwatch.ElapsedMilliseconds} blocks={document?.Blocks.Count ?? 0}");

                if (document == null)
                {
                    SetDocumentLoading(false);
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();

                phaseStopwatch.Restart();
                UpdateNavigationPanel(
                    document,
                    fullPath);
                ParserTrace.Write(
                    "open",
                    $"navigation-panel elapsed-ms={phaseStopwatch.ElapsedMilliseconds}");

                var renderTheme =
                    ThemeService.CreateDocumentRenderTheme(
                        settings_.Theme);
                var readingTypography =
                    settings_.ReadingTypography;
                var initialFixedPageBlocks =
                    document.Blocks.Count > InitialFixedPageRenderCount &&
                    document.Blocks.All(
                        block => block is DocumentFixedPage)
                        ? document.Blocks
                            .Take(InitialFixedPageRenderCount)
                            .ToArray()
                        : null;
                var remainingFixedPageBlocks =
                    initialFixedPageBlocks == null
                        ? null
                        : document.Blocks
                            .Skip(InitialFixedPageRenderCount)
                            .ToArray();

                phaseStopwatch.Restart();
                var html = await Task.Run(
                    () => initialFixedPageBlocks == null
                        ? DocumentHtmlRenderer.Render(
                            document,
                            renderTheme,
                            readingTypography)
                        : string.Concat(
                            DocumentHtmlRenderer.RenderDocumentStart(
                                document,
                                renderTheme,
                                readingTypography),
                            DocumentHtmlRenderer.RenderBlocks(
                                initialFixedPageBlocks)),
                    cancellationToken);
                ParserTrace.Write(
                    "open",
                    $"html-render elapsed-ms={phaseStopwatch.ElapsedMilliseconds} chars={html.Length} initial-pages={initialFixedPageBlocks?.Length ?? document.Blocks.Count} pending-pages={remainingFixedPageBlocks?.Length ?? 0}");

                cancellationToken.ThrowIfCancellationRequested();
                await PersistCurrentReadingPositionAsync();
                cancellationToken.ThrowIfCancellationRequested();
                ClearLocalHtmlMapping();

                var htmlPath = GetReaderHtmlPath();
                phaseStopwatch.Restart();
                await File.WriteAllTextAsync(
                    htmlPath,
                    html,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    cancellationToken);
                ParserTrace.Write(
                    "open",
                    $"html-write elapsed-ms={phaseStopwatch.ElapsedMilliseconds} bytes={new FileInfo(htmlPath).Length}");

                cancellationToken.ThrowIfCancellationRequested();

                var documentUri =
                    new Uri(
                        htmlPath,
                        UriKind.Absolute);
                var core =
                    Reader.CoreWebView2
                    ?? throw new InvalidOperationException(
                        "WebView2 не удалось инициализировать.");

                var sessionToken = Guid.NewGuid().ToString("N");

                if (remainingFixedPageBlocks is { Length: > 0 })
                {
                    fixedPageRenderingCancellation_ =
                        new CancellationTokenSource();
                    pendingFixedPageBlocks_ =
                        remainingFixedPageBlocks;
                    pendingFixedPageSessionToken_ =
                        sessionToken;
                }
                else
                {
                    pendingFixedPageBlocks_ = null;
                    pendingFixedPageSessionToken_ = null;
                }

                if (HasDeferredFixedPageImages(document))
                {
                    PrepareFixedPageImageMapping(
                        core,
                        fullPath);
                }
                else
                {
                    ClearFixedPageImageMapping(
                        core);
                }

                cancellationToken.ThrowIfCancellationRequested();
                ActivateReadingDocument(
                    fullPath,
                    documentUri,
                    sessionToken);
                activeDocument_ = document;
                generatedDocumentOpen_ = true;
                documentNavigationStopwatch_ = Stopwatch.StartNew();
                core.Navigate(
                    documentUri.AbsoluteUri);
                ParserTrace.Write(
                    "open",
                    $"navigation-started total-elapsed-ms={openStopwatch.ElapsedMilliseconds}");
            }

            UpdateOpenedFileHeader(fullPath);

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                settings_.LastBookDirectory = directory;
            }

            AddRecentDocument(fullPath);
            settingsStore_.Save(settings_);

            Reader.Visibility = Visibility.Visible;
            EmptyStateTextBlock.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            SetDocumentLoading(false);
            ShowOpenError(error);
        }
        finally
        {
            if (semaphoreEntered)
            {
                documentOpenSemaphore_.Release();
            }

            if (ReferenceEquals(
                    documentOpenCancellation_,
                    cancellation))
            {
                documentOpenCancellation_ = null;
            }

            cancellation.Dispose();
        }
    }

    /// <summary>
    /// Отображает название книги и полный путь к исходному файлу в шапке окна.
    /// </summary>
    private void UpdateOpenedFileHeader(string fullPath)
    {
        var bookTitle = activeDocument_?.Title;
        TitleBar.FileNameText = string.IsNullOrWhiteSpace(bookTitle)
            ? Path.GetFileNameWithoutExtension(fullPath)
            : bookTitle;
        TitleBar.FilePathText = fullPath;
        TitleBar.ShowFileInfo = true;
    }

    /// <summary>
    /// Читает документ в фоновом потоке и, только для password-protected PDF,
    /// предлагает повторный ввод пароля до успешной аутентификации или отмены.
    /// Пароль не сохраняется в settings и не добавляется в recent metadata.
    /// </summary>
    private async Task<DocumentModel?> ReadDocumentWithPasswordPromptAsync(
        string fullPath,
        CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(
                () => string.Equals(
                    Path.GetExtension(fullPath),
                    ".pdf",
                    StringComparison.OrdinalIgnoreCase)
                    ? PdfDocumentReader.Read(
                        fullPath,
                        deferFixedPageImages: true)
                    : SupportedFormatRegistry.ReadDocument(
                        fullPath),
                cancellationToken);
        }
        catch (PdfPasswordException)
            when (string.Equals(
                Path.GetExtension(fullPath),
                ".pdf",
                StringComparison.OrdinalIgnoreCase))
        {
            // Empty password не подошёл; ниже запрашивается явный password.
        }

        var previousPasswordRejected = false;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var dialog =
                new PdfPasswordWindow(
                    this,
                    Path.GetFileName(fullPath),
                    previousPasswordRejected);

            if (dialog.ShowDialog() != true)
            {
                return null;
            }

            var password =
                dialog.Password;

            try
            {
                return await Task.Run(
                    () => PdfDocumentReader.Read(
                        fullPath,
                        password,
                        deferFixedPageImages: true),
                    cancellationToken);
            }
            catch (PdfPasswordException)
            {
                previousPasswordRejected = true;
            }
        }
    }

    /// <summary>
    /// Возвращает путь локальной HTML-страницы,
    /// которую WebView2 использует для отображения преобразованного документа.
    /// </summary>
    private static string GetReaderHtmlPath()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MYBOOK",
            "Reader");

        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "book.html");
    }

    /// <summary>
    /// Показывает ошибку открытия документа в локализованном диалоге.
    /// </summary>
    private void ShowOpenError(Exception error)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        MessageBox.Show(
            this,
            error.Message,
            LocalizationService.Text("open_error"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        settings_.Language = LocalizationService.SelectedLanguage;
        settingsStore_.Save(settings_);
        ApplyLocalization();
    }

    /// <summary>
    /// Открывает меню выбора языка относительно кнопки панели инструментов.
    /// </summary>
    private void LanguageButton_OnClick(object sender, RoutedEventArgs e)
    {
        NeoContextMenu.Show(
            WpfLanguageMenuService.CreateLanguageMenu(),
            LanguageToolButton);
    }

    /// <summary>
    /// Переключает светлую и тёмную палитру NeoUI,
    /// сохраняет выбранную тему и обновляет цвета сгенерированной HTML-страницы.
    /// Исходный пользовательский HTML отображается без вмешательства в его стили.
    /// </summary>
    private async void ThemeButton_OnClick(object sender, RoutedEventArgs e)
    {
        settings_.Theme = NeoThemePalettes.IsDarkTheme(settings_.Theme)
            ? NeoThemePalettes.LightTheme
            : NeoThemePalettes.DarkTheme;

        ThemeService.Apply(Application.Current, settings_.Theme);
        settingsStore_.Save(settings_);
        UpdateToolBarButtons();

        if (generatedDocumentOpen_ && readerInitialized_ && Reader.CoreWebView2 != null)
        {
            await Reader.CoreWebView2.ExecuteScriptAsync(
                DocumentHtmlRenderer.CreateThemeScript(
                    ThemeService.CreateDocumentRenderTheme(settings_.Theme),
                    settings_.ReadingTypography));
        }
    }

    /// <summary>
    /// Перестраивает боковую панель навигации для текущего документа:
    /// оглавление и виртуализированную плёнку фиксированных и потоковых DOCX-страниц.
    /// </summary>
    private void UpdateNavigationPanel(
        DocumentModel? document,
        string? documentPath = null)
    {
        CancelPagePreviewRequests(
            clearImages: true);
        OutlineTree.Items.Clear();
        PagePreviewList.ItemsSource = null;

        if (document?.Outlines.Count > 0)
        {
            AddOutlineItems(
                OutlineTree,
                document.Outlines,
                depth: 0);
        }

        var fixedPages = document?.Blocks
            .OfType<DocumentFixedPage>()
            .Select(page => new PagePreviewItem(
                page,
                GetPagePreviewCachePath(
                    documentPath
                    ?? throw new InvalidOperationException(
                        "Fixed-page preview cache requires a document path."),
                    page)))
            .ToArray()
            ?? Array.Empty<PagePreviewItem>();
        flowPageLayouts_ = fixedPages.Length == 0 &&
                           document != null &&
                           string.Equals(
                               Path.GetExtension(documentPath),
                               ".docx",
                               StringComparison.OrdinalIgnoreCase)
            ? DocumentFlowPagination.CreatePages(document)
            : Array.Empty<DocumentFlowPageLayout>();

        var previewItems = fixedPages.Length > 0
            ? fixedPages
            : flowPageLayouts_
                .Select(page => new PagePreviewItem(
                    page,
                    GetPagePreviewCachePath(
                        documentPath
                        ?? throw new InvalidOperationException(
                            "Flow-page preview cache requires a document path."),
                        page)))
                .ToArray();

        if (previewItems.Length > 0)
        {
            PagePreviewList.ItemsSource = previewItems;
            PageNumberTextBox.Text = "1";
            PageCountTextBlock.Text =
                "/ " +
                previewItems.Length.ToString(
                    CultureInfo.InvariantCulture);
        }
        else
        {
            PageNumberTextBox.Text = string.Empty;
            PageCountTextBlock.Text = "/ 0";
        }

        var hasContents = OutlineTree.Items.Count > 0;
        var hasPages = previewItems.Length > 0;
        var hasFixedPages = fixedPages.Length > 0;
        UpdatePageRotationControls(hasFixedPages);
        var savedReadingPosition =
            documentPath == null
                ? null
                : ReadingPositionService.GetReadingPosition(
                    settings_,
                    documentPath);

        UpdateReadingViewModeControls(
            hasFixedPages,
            savedReadingPosition?.ViewMode ?? "scroll");

        GoToPageButton.IsEnabled = hasPages;
        PageNumberTextBox.IsEnabled = hasPages;

        ContentsModeButton.Visibility = hasContents
            ? Visibility.Visible
            : Visibility.Collapsed;

        PagesModeButton.Visibility = hasPages
            ? Visibility.Visible
            : Visibility.Collapsed;
        BookmarksModeButton.Visibility = documentPath != null
            ? Visibility.Visible
            : Visibility.Collapsed;

        NavigationButton.IsEnabled =
            hasContents || hasPages || documentPath != null;

        if (!NavigationButton.IsEnabled)
        {
            SetNavigationPanelVisibility(false);
            return;
        }

        if (navigationMode_ == NavigationMode.Contents &&
            !hasContents)
        {
            navigationMode_ = NavigationMode.Pages;
        }
        else if (navigationMode_ == NavigationMode.Pages &&
                 !hasPages)
        {
            navigationMode_ = NavigationMode.Contents;
        }

        SetNavigationMode(navigationMode_);
        SetNavigationPanelVisibility(
            navigationPanelOpen_);
    }

    /// <summary>
    /// Добавляет иерархические элементы оглавления в WPF TreeView.
    /// </summary>
    private static void AddOutlineItems(
        ItemsControl parent,
        IReadOnlyList<DocumentOutlineItem> items,
        int depth)
    {
        foreach (var outline in items)
        {
            var item = new TreeViewItem
            {
                Header = outline.Title,
                Tag = outline,
                IsExpanded = depth == 0
            };

            parent.Items.Add(item);

            if (outline.Children.Count > 0)
            {
                AddOutlineItems(
                    item,
                    outline.Children,
                    depth + 1);
            }
        }
    }

    /// <summary>
    /// Показывает или скрывает общую боковую панель навигации.
    /// </summary>
    private void SetNavigationPanelVisibility(bool visible)
    {
        navigationPanelOpen_ =
            visible &&
            NavigationButton.IsEnabled;

        var visibility = navigationPanelOpen_
            ? Visibility.Visible
            : Visibility.Collapsed;

        NavigationPanel.Visibility = visibility;
        NavigationSplitter.Visibility = visibility;

        if (navigationPanelOpen_ &&
            navigationMode_ == NavigationMode.Pages)
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(RefreshPagePreviewViewport));
        }
    }

    /// <summary>
    /// Переключает видимость общей боковой панели навигации.
    /// </summary>
    private void NavigationButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetNavigationPanelVisibility(
            !navigationPanelOpen_);
    }

    /// <summary>
    /// Переключает боковую панель между оглавлением, миниатюрами страниц
    /// и закладками активного документа.
    /// </summary>
    private void SetNavigationMode(NavigationMode mode)
    {
        navigationMode_ = mode;

        OutlineTree.Visibility =
            mode == NavigationMode.Contents
                ? Visibility.Visible
                : Visibility.Collapsed;

        PagesPanel.Visibility =
            mode == NavigationMode.Pages
                ? Visibility.Visible
                : Visibility.Collapsed;

        BookmarksPanel.Visibility =
            mode == NavigationMode.Bookmarks
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (mode != NavigationMode.Pages)
        {
            CancelPagePreviewRequests(
                clearImages: true);
        }
        else
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(RefreshPagePreviewViewport));
        }

        ContentsModeButtonText.FontWeight =
            mode == NavigationMode.Contents
                ? FontWeights.SemiBold
                : FontWeights.Normal;

        PagesModeButtonText.FontWeight =
            mode == NavigationMode.Pages
                ? FontWeights.SemiBold
                : FontWeights.Normal;

        BookmarksModeButtonText.FontWeight =
            mode == NavigationMode.Bookmarks
                ? FontWeights.SemiBold
                : FontWeights.Normal;
    }

    /// <summary>
    /// Показывает режим оглавления боковой панели.
    /// </summary>
    private void ContentsModeButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetNavigationMode(
            NavigationMode.Contents);
    }

    /// <summary>
    /// Показывает режим виртуализированных превью страниц.
    /// </summary>
    private void PagesModeButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetNavigationMode(
            NavigationMode.Pages);
    }

    /// <summary>
    /// Показывает список закладок активного документа.
    /// </summary>
    private void BookmarksModeButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        RefreshBookmarks();
        SetNavigationMode(
            NavigationMode.Bookmarks);
    }

    /// <summary>
    /// Выполняет прямой переход к номеру фиксированной страницы из боковой панели.
    /// </summary>
    private async void GoToPageButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await GoToPageFromInputAsync();
    }

    /// <summary>
    /// Выполняет переход к странице по Enter в поле номера.
    /// </summary>
    private async void PageNumberTextBox_OnKeyDown(
        object sender,
        System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await GoToPageFromInputAsync();
    }

    /// <summary>
    /// Проверяет введённый номер страницы, синхронизирует выбранную миниатюру
    /// и прокручивает WebView2 к соответствующей рассчитанной странице.
    /// </summary>
    private async Task GoToPageFromInputAsync()
    {
        var pageCount = PagePreviewList.Items.Count;

        if (pageCount <= 0)
        {
            return;
        }

        if (!int.TryParse(
                PageNumberTextBox.Text,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var pageNumber) ||
            pageNumber < 1 ||
            pageNumber > pageCount)
        {
            MessageBox.Show(
                this,
                string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationService.Text("page_number_error"),
                    pageCount),
                LocalizationService.Text("navigation"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            PageNumberTextBox.Focus();
            PageNumberTextBox.SelectAll();
            return;
        }

        if (PagePreviewList.Items[pageNumber - 1] is PagePreviewItem item)
        {
            synchronizingPageSelection_ = true;

            try
            {
                PagePreviewList.SelectedItem = item;
                PagePreviewList.ScrollIntoView(item);
            }
            finally
            {
                synchronizingPageSelection_ = false;
            }
        }

        await ScrollToPageAsync(
            pageNumber);
    }

    /// <summary>
    /// Переходит к странице, выбранной в плёнке миниатюр.
    /// </summary>
    private async void PagePreviewList_OnSelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (PagePreviewList.SelectedItem is not PagePreviewItem item)
        {
            return;
        }

        PageNumberTextBox.Text =
            item.PageNumber.ToString(
                CultureInfo.InvariantCulture);

        if (synchronizingPageSelection_)
        {
            return;
        }

        try
        {
            await ScrollToPageAsync(
                item.PageNumber);
        }
        catch (Exception error)
        {
            ShowOpenError(error);
        }
    }

    /// <summary>
    /// Переходит к выбранному пункту оглавления:
    /// внутренние PDF destinations прокручивают WebView2 до страницы,
    /// разрешённые внешние URI открываются стандартным приложением Windows.
    /// </summary>
    private async void OutlineTree_OnSelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem treeItem ||
            treeItem.Tag is not DocumentOutlineItem outline)
        {
            return;
        }

        try
        {
            if (outline.TargetPageNumber is { } pageNumber)
            {
                await ScrollToPageAsync(pageNumber);
                return;
            }

            if (!string.IsNullOrWhiteSpace(
                    outline.TargetAnchorId))
            {
                await ScrollToAnchorAsync(
                    outline.TargetAnchorId);

                return;
            }

            if (!string.IsNullOrWhiteSpace(outline.Uri))
            {
                OpenOutlineUri(outline.Uri);
            }
        }
        catch (Exception error)
        {
            ShowOpenError(error);
        }
    }

    /// <summary>
    /// Прокручивает сгенерированный потоковый документ к внутреннему DOM anchor.
    /// </summary>
    private async Task ScrollToAnchorAsync(string anchorId)
    {
        if (string.IsNullOrWhiteSpace(anchorId) ||
            !generatedDocumentOpen_ ||
            !readerInitialized_ ||
            Reader.CoreWebView2 == null)
        {
            return;
        }

        var jsonId = JsonSerializer.Serialize(
            anchorId);

        await Reader.CoreWebView2.ExecuteScriptAsync(
            $"document.getElementById({jsonId})?.scrollIntoView({{behavior:'smooth',block:'start'}});");
    }

    /// <summary>
    /// Прокручивает сгенерированный документ к фиксированной или рассчитанной потоковой странице.
    /// </summary>
    private async Task ScrollToPageAsync(int pageNumber)
    {
        if (pageNumber <= 0 ||
            !generatedDocumentOpen_ ||
            !readerInitialized_ ||
            Reader.CoreWebView2 == null)
        {
            return;
        }

        await Reader.CoreWebView2.ExecuteScriptAsync(
            $$"""
            (() => {
                const reader = window.__mybookReadingPosition;
                if (typeof reader?.goToPage === "function") {
                    return reader.goToPage({{pageNumber}});
                }

                document.getElementById("page-{{pageNumber}}")?.scrollIntoView({
                    behavior: "smooth",
                    block: "start"
                });
                return true;
            })();
            """);
    }

    /// <summary>
    /// Открывает безопасный внешний URI из outline через оболочку Windows.
    /// </summary>
    private static void OpenOutlineUri(string value)
    {
        if (!Uri.TryCreate(
                value,
                UriKind.Absolute,
                out var uri) ||
            uri.Scheme is not ("http" or "https" or "mailto"))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = uri.AbsoluteUri,
            UseShellExecute = true
        });
    }

    /// <summary>
    /// Закрывает главное окно приложения.
    /// </summary>
    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Открывает диалог выбора поддерживаемого документа.
    /// </summary>
    private async void OpenButton_OnClick(object sender, RoutedEventArgs e)
    {
        await ShowOpenDocumentDialogAsync();
    }

    /// <summary>
    /// Открывает меню последних успешно открытых документов.
    /// Недоступные файлы удаляются из сохранённой истории перед показом меню.
    /// </summary>
    private void RecentDocumentsButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        NeoContextMenu.Show(
            CreateRecentDocumentsMenu(),
            RecentDocumentsButton);
    }

    /// <summary>
    /// Создаёт меню последних документов в порядке от самого нового к старому.
    /// </summary>
    private ContextMenu CreateRecentDocumentsMenu()
    {
        settings_.RecentDocuments ??= new List<string>();

        var existingDocuments = settings_.RememberRecentDocuments
            ? settings_.RecentDocuments
                .Where(File.Exists)
                .Take(MaximumRecentDocuments)
                .ToList()
            : new List<string>();

        if (existingDocuments.Count != settings_.RecentDocuments.Count ||
            !existingDocuments.SequenceEqual(
                settings_.RecentDocuments,
                StringComparer.OrdinalIgnoreCase))
        {
            settings_.RecentDocuments = existingDocuments;
            settingsStore_.Save(settings_);
        }

        var menu = new ContextMenu();

        if (existingDocuments.Count == 0)
        {
            menu.Items.Add(new MenuItem
            {
                Header = LocalizationService.Text("recent_documents_empty"),
                IsEnabled = false
            });

            return menu;
        }

        foreach (var path in existingDocuments)
        {
            var item = new MenuItem
            {
                Header = Path.GetFileName(path),
                ToolTip = path,
                Tag = path
            };

            item.Click += async (_, _) =>
            {
                await OpenDocumentAsync(path);
            };

            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());

        var clearItem = new MenuItem
        {
            Header = LocalizationService.Text("clear_recent_documents")
        };

        clearItem.Click += (_, _) =>
        {
            settings_.RecentDocuments.Clear();
            settingsStore_.Save(settings_);
        };

        menu.Items.Add(clearItem);
        return menu;
    }

    /// <summary>
    /// Помещает успешно открытый документ в начало истории, если история включена,
    /// удаляет предыдущее вхождение того же пути и ограничивает историю десятью файлами.
    /// </summary>
    private void AddRecentDocument(string path)
    {
        if (!settings_.RememberRecentDocuments)
        {
            return;
        }

        settings_.RecentDocuments ??= new List<string>();

        settings_.RecentDocuments.RemoveAll(
            item => string.Equals(
                item,
                path,
                StringComparison.OrdinalIgnoreCase));

        settings_.RecentDocuments.Insert(
            0,
            path);

        if (settings_.RecentDocuments.Count > MaximumRecentDocuments)
        {
            settings_.RecentDocuments.RemoveRange(
                MaximumRecentDocuments,
                settings_.RecentDocuments.Count - MaximumRecentDocuments);
        }
    }

    private async void OpenCommand_OnExecuted(
        object sender,
        System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        await ShowOpenDocumentDialogAsync();
    }

    /// <summary>
    /// Принимает перетаскиваемый поддерживаемый документ и показывает
    /// эффект копирования, сохраняя исходный файл на месте.
    /// </summary>
    private void MainWindow_OnDragOver(
        object sender,
        DragEventArgs e)
    {
        e.Effects = TryGetDroppedDocumentPath(
            e.Data,
            out _)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Открывает единственный поддерживаемый документ, переданный в окно
    /// через Windows FileDrop, в текущем экземпляре MYBOOK.
    /// </summary>
    private async void MainWindow_OnDrop(
        object sender,
        DragEventArgs e)
    {
        if (!TryGetDroppedDocumentPath(
                e.Data,
                out var path))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Copy;
        e.Handled = true;

        await OpenDroppedDocumentAsync(path);
    }

    /// <summary>
    /// Отменяет файловую навигацию WebView2 для поддерживаемого документа
    /// и передаёт путь обработчику открытия книги в текущем окне.
    /// URI текущей внутренней навигации сохраняет активную модель документа.
    /// </summary>
    private void Reader_OnNavigationStarting(
        object? sender,
        CoreWebView2NavigationStartingEventArgs e)
    {
        if (readingDocumentUri_ != null &&
            DocumentReadingPositionScript.IsSameDocumentUri(
                readingDocumentUri_,
                e.Uri))
        {
            return;
        }

        if (!TryGetDroppedDocumentUri(
                e.Uri,
                out var path))
        {
            return;
        }

        e.Cancel = true;

        Dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(async () =>
                await OpenDroppedDocumentAsync(path)));
    }

    /// <summary>
    /// Открывает документ один раз, пока предыдущий запрос с тем же путём
    /// выполняется через окно или файловую навигацию WebView2.
    /// </summary>
    private async Task OpenDroppedDocumentAsync(
        string path)
    {
        if (!droppedDocumentsInProgress_.Add(path))
        {
            return;
        }

        try
        {
            await OpenDocumentAsync(path);
        }
        finally
        {
            droppedDocumentsInProgress_.Remove(path);
        }
    }

    /// <summary>
    /// Проверяет, содержит ли источник перетаскивания ровно один существующий
    /// файл с расширением из реестра поддерживаемых форматов MYBOOK.
    /// </summary>
    private static bool TryGetDroppedDocumentPath(
        IDataObject data,
        out string path)
    {
        path = string.Empty;

        if (!data.GetDataPresent(DataFormats.FileDrop) ||
            data.GetData(DataFormats.FileDrop) is not string[] files ||
            files.Length != 1 ||
            string.IsNullOrWhiteSpace(files[0]))
        {
            return false;
        }

        var fullPath = Path.GetFullPath(files[0]);
        if (!File.Exists(fullPath))
        {
            return false;
        }

        try
        {
            _ = SupportedFormatRegistry.GetByPath(fullPath);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        path = fullPath;
        return true;
    }

    /// <summary>
    /// Преобразует URI локального файла WebView2 в путь существующего
    /// документа, зарегистрированного среди поддерживаемых форматов MYBOOK.
    /// </summary>
    private static bool TryGetDroppedDocumentUri(
        string uriString,
        out string path)
    {
        path = string.Empty;

        if (!Uri.TryCreate(
                uriString,
                UriKind.Absolute,
                out var uri) ||
            !uri.IsFile)
        {
            return false;
        }

        var localPath = Path.GetFullPath(uri.LocalPath);
        if (!File.Exists(localPath))
        {
            return false;
        }

        try
        {
            _ = SupportedFormatRegistry.GetByPath(localPath);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        path = localPath;
        return true;
    }

    /// <summary>
    /// Повторно рендерит отображаемые фиксированные страницы по запросу F5
    /// от сфокусированного WebView2.
    /// </summary>
    private async void Reader_OnRefreshVisiblePagesRequested(
        object? sender,
        EventArgs e)
    {
        await RefreshVisiblePagesAsync();
    }

    /// <summary>
    /// Переключает полноэкранный режим чтения из панели инструментов.
    /// </summary>
    private void FullScreenButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetFullScreen(
            !fullScreen_);
    }

    /// <summary>
    /// Переключает полноэкранный режим по F11, plain F или Enter,
    /// завершает его по Escape, повторно рендерит отображаемые страницы по F5
    /// и передаёт клавиши прокрутки или
    /// перелистывания активному документу. Комбинации с Ctrl/Alt/Shift
    /// передаются WebView2.
    /// </summary>
    private void MainWindow_OnPreviewKeyDown(
        object sender,
        System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == System.Windows.Input.Key.System
            ? e.SystemKey
            : e.Key;
        var modifiers =
            System.Windows.Input.Keyboard.Modifiers;

        if (modifiers == System.Windows.Input.ModifierKeys.None &&
            key == System.Windows.Input.Key.F5 &&
            Reader.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            _ = RefreshVisiblePagesAsync();
            return;
        }

        if (fullScreen_ &&
            modifiers == System.Windows.Input.ModifierKeys.None &&
            key == System.Windows.Input.Key.Escape)
        {
            e.Handled = true;
            SetFullScreen(false);
            return;
        }

        var toggleFullScreen =
            key == System.Windows.Input.Key.F11 ||
            (modifiers ==
             System.Windows.Input.ModifierKeys.None &&
             (key == System.Windows.Input.Key.F ||
              key == System.Windows.Input.Key.Enter ||
              key == System.Windows.Input.Key.Return));

        if (toggleFullScreen)
        {
            e.Handled = true;
            SetFullScreen(
                !fullScreen_);
            return;
        }

        if (modifiers != System.Windows.Input.ModifierKeys.None ||
            e.OriginalSource is TextBox or PasswordBox or ComboBox ||
            !Reader.IsKeyboardFocusWithin &&
            System.Windows.Input.Keyboard.FocusedElement != this &&
            System.Windows.Input.Keyboard.FocusedElement != null ||
            Reader.Visibility != Visibility.Visible ||
            readingDocumentPath_ == null ||
            !readingPositionReady_)
        {
            return;
        }

        var readerKey = key switch
        {
            System.Windows.Input.Key.PageUp => "PageUp",
            System.Windows.Input.Key.PageDown => "PageDown",
            System.Windows.Input.Key.Up => "ArrowUp",
            System.Windows.Input.Key.Down => "ArrowDown",
            System.Windows.Input.Key.Left => "ArrowLeft",
            System.Windows.Input.Key.Right => "ArrowRight",
            System.Windows.Input.Key.Space => " ",
            _ => null
        };

        if (readerKey == null)
        {
            return;
        }

        e.Handled = true;
        _ = SendReaderKeyAsync(readerKey);
    }

    /// <summary>
    /// Передаёт клавишу навигации установленному обработчику активного
    /// WebView2 сеанса. Ошибки навигации фиксируются в диагностике и не
    /// прерывают чтение документа.
    /// </summary>
    private async Task SendReaderKeyAsync(
        string key)
    {
        var core = Reader.CoreWebView2;
        var token = readingDocumentToken_;
        var navigationId = readingNavigationId_;

        if (!readerInitialized_ ||
            !readingPositionReady_ ||
            core == null ||
            token == null ||
            navigationId == null)
        {
            return;
        }

        try
        {
            await core.ExecuteScriptAsync(
                "window.__mybookReadingPosition?.handleKey(" +
                JsonSerializer.Serialize(key) +
                ");");

            if (windowCloseStarted_ ||
                readingDocumentToken_ != token ||
                readingNavigationId_ != navigationId ||
                !ReferenceEquals(
                    Reader.CoreWebView2,
                    core))
            {
                return;
            }
        }
        catch (Exception error)
        {
            ParserTrace.Write(
                "reading-navigation",
                $"keyboard-command-failed navigation={navigationId.Value} key={key} error={error}");
        }
    }

    /// <summary>
    /// Переключает полноэкранный режим чтения по нажатию средней кнопки мыши.
    /// </summary>
    private void MainWindow_OnPreviewMouseDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != System.Windows.Input.MouseButton.Middle)
        {
            return;
        }

        e.Handled = true;
        SetFullScreen(
            !fullScreen_);
    }

    /// <summary>
    /// Включает или выключает полноэкранный режим чтения.
    /// Скрывает верхние панели и боковую навигацию, сохраняя нижнюю панель
    /// управления страницами; при выходе восстанавливает состояние окна и навигации.
    /// </summary>
    private void SetFullScreen(bool enabled)
    {
        if (fullScreen_ == enabled)
        {
            return;
        }

        fullScreen_ = enabled;

        if (enabled)
        {
            windowStateBeforeFullScreen_ = WindowState;
            navigationPanelOpenBeforeFullScreen_ = navigationPanelOpen_;

            SetNavigationPanelVisibility(false);
            TitleBar.Visibility = Visibility.Collapsed;
            ToolBarPanel.Visibility = Visibility.Collapsed;
            ReaderBottomPanel.Visibility =
                readingPositionReady_ || readingDocumentPath_ != null
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            WindowState = WindowState.Maximized;
            return;
        }

        TitleBar.Visibility = Visibility.Visible;
        ToolBarPanel.Visibility = Visibility.Visible;
        ReaderBottomPanel.Visibility =
            readingPositionReady_ || readingDocumentPath_ != null
                ? Visibility.Visible
                : Visibility.Collapsed;
        WindowState = windowStateBeforeFullScreen_;

        if (navigationPanelOpenBeforeFullScreen_)
        {
            SetNavigationPanelVisibility(true);
        }
    }

    /// <summary>
    /// Уменьшает масштаб документа на один шаг до минимального значения 50%.
    /// </summary>
    private void ZoomOutButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetZoomFactor(
            zoomFactor_ - ZoomStep);
    }

    /// <summary>
    /// Возвращает масштаб документа к 100%.
    /// </summary>
    private void ZoomResetButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetZoomFactor(1.0);
    }

    /// <summary>
    /// Увеличивает масштаб документа на один шаг до максимального значения 200%.
    /// </summary>
    private void ZoomInButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        SetZoomFactor(
            zoomFactor_ + ZoomStep);
    }

    /// <summary>
    /// Обрабатывает Ctrl+- и уменьшает масштаб документа.
    /// </summary>
    private void DecreaseZoomCommand_OnExecuted(
        object sender,
        System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        SetZoomFactor(
            zoomFactor_ - ZoomStep);
    }

    /// <summary>
    /// Обрабатывает Ctrl++ и увеличивает масштаб документа.
    /// </summary>
    private void IncreaseZoomCommand_OnExecuted(
        object sender,
        System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        SetZoomFactor(
            zoomFactor_ + ZoomStep);
    }

    /// <summary>
    /// Обрабатывает Ctrl+0 и возвращает масштаб документа к 100%.
    /// </summary>
    private void ResetZoomCommand_OnExecuted(
        object sender,
        System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        SetZoomFactor(1.0);
    }

    /// <summary>
    /// Синхронизирует масштаб потокового документа с WebView2. Фиксированные
    /// страницы сохраняют WebView2.ZoomFactor равным 100%, а пользовательский
    /// масштаб применяется к готовым страницам отдельным DOM-преобразованием.
    /// </summary>
    private async void Reader_OnZoomFactorChanged(
        object? sender,
        object e)
    {
        if (windowCloseStarted_ ||
            zoomAnimationUpdating_)
        {
            return;
        }

        if (HasFixedPages)
        {
            if (Math.Abs(Reader.ZoomFactor - 1.0) > 0.0001)
            {
                zoomAnimationUpdating_ = true;
                try
                {
                    Reader.ZoomFactor = 1.0;
                }
                finally
                {
                    zoomAnimationUpdating_ = false;
                }
            }

            requestedZoomFactor_ = null;
            StopZoomAnimation();

            try
            {
                await ApplyPageViewSettingsAsync();
            }
            catch (Exception error)
            {
                ShowReadingPositionError(error);
            }

            return;
        }

        zoomFactor_ = Math.Clamp(
            Reader.ZoomFactor,
            MinimumZoomFactor,
            MaximumZoomFactor);

        if (Reader.ZoomFactor != zoomFactor_)
        {
            zoomAnimationUpdating_ = true;
            try
            {
                Reader.ZoomFactor = zoomFactor_;
            }
            finally
            {
                zoomAnimationUpdating_ = false;
            }
        }

        UpdateZoomControls();

        requestedZoomFactor_ = null;
        StopZoomAnimation();

        try
        {
            await RefreshReadingNavigationAsync();
        }
        catch (Exception error)
        {
            ShowReadingPositionError(error);
        }
    }

    /// <summary>
    /// Сохраняет центральный якорь документа и анимирует WebView2
    /// к целевому масштабу в диапазоне 50–200%.
    /// </summary>
    private async void SetZoomFactor(double value)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        var target = Math.Clamp(
            Math.Round(value, 1, MidpointRounding.AwayFromZero),
            MinimumZoomFactor,
            MaximumZoomFactor);

        if (HasFixedPages)
        {
            var previousZoom = zoomFactor_;

            try
            {
                await PersistCurrentReadingPositionAsync();
                zoomFactor_ = target;
                requestedZoomFactor_ = null;
                UpdateZoomControls();
                await ApplyPageViewSettingsAsync();
                PersistCurrentViewSettings();
            }
            catch (Exception error)
            {
                zoomFactor_ = previousZoom;
                UpdateZoomControls();

                try
                {
                    await ApplyPageViewSettingsAsync();
                }
                catch (Exception restoreError)
                {
                    ShowReadingPositionError(
                        new AggregateException(
                            error,
                            restoreError));
                    return;
                }

                ShowReadingPositionError(error);
            }

            return;
        }

        if (readerInitialized_ &&
            Math.Abs(Reader.ZoomFactor - target) < 0.0001)
        {
            zoomFactor_ = target;
            requestedZoomFactor_ = null;
            UpdateZoomControls();
            return;
        }

        var requestId = ++zoomRequestId_;
        requestedZoomFactor_ = target;

        try
        {
            var anchor = await CaptureZoomAnchorAsync();

            if (windowCloseStarted_ ||
                requestId != zoomRequestId_)
            {
                return;
            }

            zoomAnimationAnchor_ = anchor;
            await ApplyZoomFactorAsync(
                target,
                requestId);
        }
        catch (Exception error)
        {
            if (requestId == zoomRequestId_)
            {
                requestedZoomFactor_ = null;
            }

            ShowReadingPositionError(error);
        }
    }

    /// <summary>
    /// Отображает текущий масштаб и блокирует кнопки на границах допустимого диапазона.
    /// </summary>
    private void UpdateZoomControls()
    {
        ZoomValueText.Text =
            Math.Round(
                zoomFactor_ * 100,
                MidpointRounding.AwayFromZero)
            .ToString(
                CultureInfo.InvariantCulture) +
            "%";

        ZoomOutButton.IsEnabled =
            zoomFactor_ > MinimumZoomFactor;

        ZoomInButton.IsEnabled =
            zoomFactor_ < MaximumZoomFactor;
    }

    /// <summary>
    /// Режим содержимого боковой панели навигации.
    /// </summary>
    private enum NavigationMode
    {
        Contents,
        Pages,
        Bookmarks
    }

    /// <summary>
    /// Хранит модель фиксированной или потоковой страницы, постоянный путь
    /// PNG-миниатюры и frozen BitmapSource активного элемента списка.
    /// </summary>
    private sealed class PagePreviewItem : System.ComponentModel.INotifyPropertyChanged
    {
        public PagePreviewItem(
            DocumentFixedPage page,
            string cachePath)
        {
            Page = page;
            CachePath = cachePath;
        }

        public PagePreviewItem(
            DocumentFlowPageLayout flowPage,
            string cachePath)
        {
            FlowPage = flowPage;
            CachePath = cachePath;
        }

        public DocumentFixedPage? Page { get; }

        public DocumentFlowPageLayout? FlowPage { get; }

        public string CachePath { get; }

        public int PageNumber => Page?.PageNumber ?? FlowPage!.PageNumber;

        public System.Windows.Media.ImageSource? PreviewImage { get; private set; }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public void SetPreviewImage(
            System.Windows.Media.ImageSource? image)
        {
            if (ReferenceEquals(
                    PreviewImage,
                    image))
            {
                return;
            }

            PreviewImage = image;
            PropertyChanged?.Invoke(
                this,
                new System.ComponentModel.PropertyChangedEventArgs(
                    nameof(PreviewImage)));
        }
    }

    /// <summary>
    /// Открывает модальное окно настроек и применяет сохранённую пользователем
    /// типографику к текущему сгенерированному HTML через CSS variables.
    /// Исходный локальный HTML и fixed-page изображения не модифицируются;
    /// повторный парсинг книги не требуется.
    /// </summary>
    private async void SettingsButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        var previousTypography =
            settings_.ReadingTypography;
        var window = new SettingsWindow(
            settingsStore_,
            settings_)
        {
            Owner = this
        };

        window.ShowDialog();

        if (settings_.ReadingTypography ==
                previousTypography ||
            !generatedDocumentOpen_ ||
            !readerInitialized_ ||
            Reader.CoreWebView2 == null)
        {
            return;
        }

        try
        {
            await Reader.CoreWebView2.ExecuteScriptAsync(
                DocumentHtmlRenderer.CreateTypographyScript(
                    settings_.ReadingTypography,
                    ThemeService.CreateDocumentRenderTheme(settings_.Theme)));
        }
        catch (Exception error)
        {
            MessageBox.Show(
                this,
                error.Message,
                LocalizationService.Text(
                    "reading_settings_error"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
