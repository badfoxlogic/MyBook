using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Book.Diagnostics;
using Book.Documents;
using Book.Rendering;
using Microsoft.Web.WebView2.Core;
using MYBOOK.Services;

namespace MYBOOK;

/// <summary>
/// Управляет позицией чтения активного документа MYBOOK, устанавливает
/// обработчики геометрического выделения текста фиксированных SVG-страниц,
/// перезагрузку HTML документа с восстановлением позиции чтения и проверяет
/// сообщения WebView2 по URI исходного файла и GUID сеанса.
/// HTML не управляет путями или настройками приложения.
/// </summary>
public partial class MainWindow
{
    private string? readingDocumentPath_;
    private Uri? readingDocumentUri_;
    private string? readingDocumentToken_;
    private ulong? readingNavigationId_;
    private bool readingPositionReady_;
    private bool readingPositionRefreshInProgress_;
    private bool readingDocumentReloadInProgress_;
    private bool readingPositionCloseInProgress_;
    private bool readingPositionCloseApproved_;
    private bool readingPositionErrorShown_;
    private readonly SemaphoreSlim readingPositionCaptureSemaphore_ = new(1, 1);
    private readonly DispatcherTimer readingPositionSaveTimer_ = new(
        DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromSeconds(1)
    };

    /// <summary>
    /// Привязывает новое открытие файла к абсолютному URI основного
    /// WebView2 frame и GUID сеанса, отделяя поздние сообщения прежней книги.
    /// Переданный GUID используется для согласования сообщений raster loader.
    /// </summary>
    private void ActivateReadingDocument(
        string documentPath,
        Uri documentUri,
        string? sessionToken = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        ArgumentNullException.ThrowIfNull(documentUri);

        if (!documentUri.IsAbsoluteUri)
        {
            throw new InvalidDataException(
                "Reading position document URI must be absolute.");
        }

        readingPositionSaveTimer_.Stop();
        readingDocumentPath_ =
            Path.GetFullPath(documentPath);
        readingDocumentUri_ =
            documentUri;
        readingDocumentToken_ =
            sessionToken ?? Guid.NewGuid().ToString("N");

        if (!Guid.TryParseExact(
                readingDocumentToken_,
                "N",
                out var parsedToken) ||
            !string.Equals(
                readingDocumentToken_,
                parsedToken.ToString("N"),
                StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "Reading document session token must be a lowercase GUID in N format.");
        }
        readingNavigationId_ = null;
        readingPositionReady_ = false;
        readingDocumentReloadInProgress_ = false;
        readingPositionErrorShown_ = false;
        RefreshBookmarks();
    }

    /// <summary>
    /// Связывает WebView2 scroll reports и navigation lifecycle с
    /// текущим MainWindow. Для локальных HTML-документов используется
    /// тот же протокол без записи или преобразования исходного файла.
    /// </summary>
    private void RegisterReadingPositionEvents(
        CoreWebView2 core)
    {
        ArgumentNullException.ThrowIfNull(core);

        core.NavigationStarting +=
            Reader_OnReadingNavigationStarting;
        core.NavigationCompleted +=
            Reader_OnReadingNavigationCompleted;
        core.WebMessageReceived +=
            Reader_OnReadingWebMessageReceived;
        core.Settings.IsWebMessageEnabled = true;
    }

    /// <summary>
    /// Отписывает MainWindow от scroll и navigation событий перед
    /// освобождением WebView2.
    /// </summary>
    private void UnregisterReadingPositionEvents(
        CoreWebView2 core)
    {
        ArgumentNullException.ThrowIfNull(core);

        core.NavigationStarting -=
            Reader_OnReadingNavigationStarting;
        core.NavigationCompleted -=
            Reader_OnReadingNavigationCompleted;
        core.WebMessageReceived -=
            Reader_OnReadingWebMessageReceived;
    }

    /// <summary>
    /// Запоминает NavigationId только для исходного URI активного файла,
    /// допуская внутренние #anchor transitions. Внешняя навигация не
    /// получает доступ к позициям книги.
    /// </summary>
    private void Reader_OnReadingNavigationStarting(
        object? sender,
        CoreWebView2NavigationStartingEventArgs e)
    {
        readingNavigationId_ =
            readingDocumentUri_ != null &&
            DocumentReadingPositionScript.IsSameDocumentUri(
                readingDocumentUri_,
                e.Uri)
                ? e.NavigationId
                : null;
        readingPositionReady_ = false;
        RefreshBookmarks();
    }

    /// <summary>
    /// После успешной навигации основного frame устанавливает listener
    /// с GUID сеанса, восстанавливает сохранённую позицию и подключает
    /// геометрическое выделение текста фиксированных SVG-страниц. Также включает
    /// отложенную загрузку изображений и скрывает индикатор подготовки документа.
    /// </summary>
    private async void Reader_OnReadingNavigationCompleted(
        object? sender,
        CoreWebView2NavigationCompletedEventArgs e)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        var core =
            Reader.CoreWebView2;
        var path =
            readingDocumentPath_;
        var uri =
            readingDocumentUri_;
        var token =
            readingDocumentToken_;

        if (core == null ||
            path == null ||
            uri == null ||
            token == null ||
            readingNavigationId_ != e.NavigationId ||
            !DocumentReadingPositionScript.IsSameDocumentUri(
                uri,
                core.Source))
        {
            return;
        }

        if (!e.IsSuccess)
        {
            documentNavigationStopwatch_ = null;
            readingDocumentReloadInProgress_ = false;
            SetDocumentLoading(false);
            return;
        }

        using var navigationTrace = ParserTrace.BeginDocument(
            path,
            "webview");
        ParserTrace.Write(
            "webview",
            $"navigation-completed elapsed-ms={documentNavigationStopwatch_?.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) ?? "unknown"}");
        documentNavigationStopwatch_ = null;

        try
        {
            var restorePosition =
                ReadingPositionService.GetReadingPosition(
                    settings_,
                    path);
            var fixedPageNumbers =
                activeDocument_?.Blocks
                    .OfType<DocumentFixedPage>()
                    .Select(page => page.PageNumber)
                    .ToArray() ?? Array.Empty<int>();
            var fixedPageCount =
                fixedPageNumbers.Length == 0
                    ? 0
                    : fixedPageNumbers.Max();
            var restoredPageNumber =
                fixedPageCount == 0 ||
                restorePosition.PageNumber == null
                    ? (int?)null
                    : Math.Clamp(
                        restorePosition.PageNumber.Value,
                        1,
                        fixedPageCount);
            await RestorePageViewSettingsAsync(
                restorePosition);

            var flowPageMapScript = flowPageLayouts_.Count > 0
                ? DocumentReadingPositionScript.CreateSetFlowPageMapScript(
                    flowPageLayouts_
                        .Select(page => (
                            page.FirstBlockIndex,
                            page.FirstBlockOffsetPoints))
                        .ToArray())
                : string.Empty;
            var result =
                await core.ExecuteScriptAsync(
                    DocumentPageViewScript.CreateInstallScript(
                        pageRotationDegrees_,
                        zoomFactor_) +
                    DocumentFixedTextSelectionScript.CreateInstallScript() +
                    DocumentReadingPositionScript.CreateInstallScript(
                        restorePosition.ScrollTopPixels,
                        restoredPageNumber,
                        restorePosition.PageOffsetRatio,
                        restorePosition.ViewMode,
                        token,
                        restorePosition.TextBlockIndex,
                        restorePosition.TextOffset,
                        restorePosition.TextElementPath,
                        restorePosition.TextElementOffsetX,
                        restorePosition.TextElementOffsetY) +
                    flowPageMapScript);

            if (!IsCurrentReadingNavigation(
                    path,
                    token,
                    e.NavigationId,
                    core))
            {
                return;
            }

            if (result != "true")
            {
                readingPositionReady_ = false;
                readingDocumentReloadInProgress_ = false;
                readingPositionSaveTimer_.Stop();
                ParserTrace.Write(
                    "reading-position",
                    $"position-listener-not-confirmed navigation={e.NavigationId} result={result}");
                SetDocumentLoading(false);
                return;
            }

            if (IsCurrentReadingNavigation(
                    path,
                    token,
                    e.NavigationId,
                    core))
            {
                readingPositionReady_ = true;
                readingDocumentReloadInProgress_ = false;
                readingPositionSaveTimer_.Start();
                RefreshBookmarks();

                UpdateReadingViewModeControls(
                    fixedPageCount > 0,
                    restorePosition.ViewMode);

                var initialReadingPosition =
                    DocumentReadingPositionScript.ParseCapturedReadingPosition(
                        await core.ExecuteScriptAsync(
                            DocumentReadingPositionScript.CaptureScript));
                UpdateBottomReadingNavigation(
                    initialReadingPosition.CurrentPageNumber,
                    initialReadingPosition.TotalPageCount);

                var hasDeferredImages =
                    activeDocument_ != null &&
                    HasDeferredFixedPageImages(activeDocument_);

                ParserTrace.Write(
                    "webview",
                    $"image-loader-state active-document={activeDocument_ != null} deferred-images={hasDeferredImages} cache-directory={fixedPageImageCacheDirectory_ != null} token-match={token == readingDocumentToken_}");

                if (activeDocument_ != null &&
                    hasDeferredImages)
                {
                    try
                    {
                        var imageScriptResult =
                            await core.ExecuteScriptAsync(
                                DocumentFixedPageImageScript.CreateInstallScript(
                                    token));

                        if (!IsCurrentReadingNavigation(
                                path,
                                token,
                                e.NavigationId,
                                core))
                        {
                            return;
                        }

                        if (imageScriptResult != "true")
                        {
                            throw new InvalidDataException(
                                "WebView2 не подтвердил установку загрузки изображений фиксированных страниц.");
                        }
                    }
                    catch (Exception error)
                    {
                        if (!IsCurrentReadingNavigation(
                                path,
                                token,
                                e.NavigationId,
                                core))
                        {
                            return;
                        }

                        SetDocumentLoading(false);
                        ShowOpenError(error);
                    }
                }
            }

            if (IsCurrentReadingNavigation(
                    path,
                    token,
                    e.NavigationId,
                    core))
            {
                if (pendingFixedPageBlocks_ is { Count: > 0 } &&
                    pendingFixedPageSessionToken_ == token)
                {
                    fixedPageRenderingTask_ =
                        AppendPendingFixedPageBlocksAsync(
                            path,
                            token,
                            e.NavigationId,
                            core);
                }

                await RefreshReadingNavigationAsync();

                if (IsCurrentReadingNavigation(
                        path,
                        token,
                        e.NavigationId,
                        core))
                {
                    SetDocumentLoading(false);
                }
            }
        }
        catch (Exception error)
        {
            if (!IsCurrentReadingNavigation(
                    path,
                    token,
                    e.NavigationId,
                    core))
            {
                return;
            }

            readingPositionReady_ = false;
            readingDocumentReloadInProgress_ = false;
            readingPositionSaveTimer_.Stop();
            ParserTrace.Write(
                "reading-position",
                $"position-listener-install-failed navigation={e.NavigationId} error={error}");
            SetDocumentLoading(false);
        }
    }

    /// <summary>
    /// Проверяет соответствие асинхронной операции чтения активному URI,
    /// GUID сеанса и NavigationId, исключая применение результатов предыдущего F5.
    /// </summary>
    private bool IsCurrentReadingNavigation(
        string documentPath,
        string sessionToken,
        ulong navigationId,
        CoreWebView2 core)
    {
        return !windowCloseStarted_ &&
               ReferenceEquals(
                   Reader.CoreWebView2,
                   core) &&
               readingDocumentPath_ == documentPath &&
               readingDocumentToken_ == sessionToken &&
               readingNavigationId_ == navigationId &&
               readingDocumentUri_ is { } documentUri &&
               DocumentReadingPositionScript.IsSameDocumentUri(
                   documentUri,
                   core.Source);
    }

    /// <summary>
    /// Принимает сообщения сохранения позиции чтения и запросы raster-изображений
    /// активного документа. Каждый запрос проверяется по URI основного frame
    /// и GUID текущей навигации; сообщения прежних книг игнорируются.
    /// </summary>
    private async void Reader_OnReadingWebMessageReceived(
        object? sender,
        CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        var path =
            readingDocumentPath_;
        var uri =
            readingDocumentUri_;
        var token =
            readingDocumentToken_;

        if (path == null ||
            uri == null ||
            token == null ||
            !DocumentReadingPositionScript.IsSameDocumentUri(
                uri,
                e.Source))
        {
            return;
        }

        if (DocumentReadingPositionScript.TryParseRefreshVisiblePagesMessage(
                e.WebMessageAsJson,
                token))
        {
            await RefreshVisiblePagesAsync();
            return;
        }

        if (DocumentReadingPositionScript.TryParseExitFullScreenMessage(
                e.WebMessageAsJson,
                token))
        {
            SetFullScreen(false);
            return;
        }

        if (DocumentReadingPositionScript.TryParseZoomMessage(
                e.WebMessageAsJson,
                token,
                out var zoomDirection))
        {
            SetZoomFactor(
                (requestedZoomFactor_ ?? zoomFactor_) +
                zoomDirection * ZoomStep);
            return;
        }

        if (DocumentFixedPageImageScript.TryParseMessage(
                e.WebMessageAsJson,
                token,
                out var pageNumber,
                out var imageIndex,
                out var action))
        {
            try
            {
                switch (action)
                {
                    case "load":
                        await LoadFixedPageImageAsync(
                            pageNumber,
                            imageIndex,
                            token);
                        break;

                    case "cancel":
                        CancelFixedPageImage(
                            pageNumber,
                            imageIndex,
                            token);
                        break;

                    case "requeue":
                        RequeueFixedPageImage(
                            pageNumber,
                            imageIndex,
                            token);
                        break;

                    case "release":
                        ReleaseFixedPageImage(
                            pageNumber,
                            imageIndex,
                            token);
                        break;
                }
            }
            catch (Exception error)
            {
                ShowOpenError(error);
            }

            return;
        }

        if (!DocumentReadingPositionScript.TryParseMessage(
                e.WebMessageAsJson,
                token,
                out DocumentReadingPositionSnapshot position))
        {
            return;
        }

        try
        {
            UpdateBottomReadingNavigation(
                position.CurrentPageNumber,
                position.TotalPageCount);
            StoreReadingPosition(
                path,
                position);
        }
        catch (Exception error)
        {
            ShowReadingPositionError(
                error);
        }
    }

    /// <summary>
    /// Считывает актуальную позицию чтения через WebView2 и сохраняет её
    /// для активного документа. Результат применяется только к исходным
    /// URI, GUID сеанса и NavigationId.
    /// </summary>
    private async Task PersistCurrentReadingPositionAsync()
    {
        var capture =
            await CaptureCurrentReadingPositionAsync();

        if (capture is { } value)
        {
            StoreReadingPosition(
                value.DocumentPath,
                value.Position);
        }
    }

    /// <summary>
    /// Считывает полный снимок позиции чтения активного документа,
    /// сериализуя обращения к WebView2 и проверяя навигацию до и после
    /// выполнения JavaScript. Возвращает путь вместе со снимком.
    /// </summary>
    private async Task<(string DocumentPath, DocumentReadingPositionSnapshot Position)?> CaptureCurrentReadingPositionAsync()
    {
        await readingPositionCaptureSemaphore_.WaitAsync();

        try
        {
            var core =
                Reader.CoreWebView2;
            var path =
                readingDocumentPath_;
            var uri =
                readingDocumentUri_;
            var token =
                readingDocumentToken_;
            var navigationId =
                readingNavigationId_;

            if (!readerInitialized_ ||
                !readingPositionReady_ ||
                core == null ||
                path == null ||
                uri == null ||
                token == null ||
                navigationId == null ||
                !IsCurrentReadingCapture(
                    path,
                    uri,
                    token,
                    navigationId.Value,
                    core))
            {
                return null;
            }

            var result =
                await core.ExecuteScriptAsync(
                    DocumentReadingPositionScript.CaptureScript);

            if (!IsCurrentReadingCapture(
                    path,
                    uri,
                    token,
                    navigationId.Value,
                    core) ||
                string.Equals(
                    result,
                    "null",
                    StringComparison.Ordinal))
            {
                return null;
            }

            var position =
                DocumentReadingPositionScript.ParseCapturedReadingPosition(
                    result);

            return (
                path,
                position);
        }
        finally
        {
            readingPositionCaptureSemaphore_.Release();
        }
    }

    /// <summary>
    /// Проверяет, что запрос сохранения позиции относится к текущему
    /// экземпляру WebView2, URI, GUID документа и NavigationId. Проверка
    /// допускает финальное сохранение позиции при закрытии окна.
    /// </summary>
    private bool IsCurrentReadingCapture(
        string documentPath,
        Uri documentUri,
        string sessionToken,
        ulong navigationId,
        CoreWebView2 core)
    {
        return ReferenceEquals(
                   Reader.CoreWebView2,
                   core) &&
               readingDocumentPath_ == documentPath &&
               readingDocumentUri_ == documentUri &&
               readingDocumentToken_ == sessionToken &&
               readingNavigationId_ == navigationId &&
               DocumentReadingPositionScript.IsSameDocumentUri(
                   documentUri,
                   core.Source);
    }

    /// <summary>
    /// Сохраняет текущую позицию чтения и перезагружает HTML документа
    /// в WebView2 с последующим восстановлением сохранённой страницы или
    /// текстового якоря. Одновременные запросы объединяются в одну навигацию.
    /// </summary>
    private async Task ReloadReadingDocumentAsync()
    {
        if (readingDocumentReloadInProgress_ ||
            windowCloseStarted_ ||
            !readerInitialized_ ||
            !readingPositionReady_)
        {
            return;
        }

        var core =
            Reader.CoreWebView2;
        var path =
            readingDocumentPath_;
        var uri =
            readingDocumentUri_;
        var token =
            readingDocumentToken_;
        var navigationId =
            readingNavigationId_;

        if (core == null ||
            path == null ||
            uri == null ||
            token == null ||
            navigationId == null ||
            !IsCurrentReadingCapture(
                path,
                uri,
                token,
                navigationId.Value,
                core))
        {
            return;
        }

        readingDocumentReloadInProgress_ = true;

        try
        {
            await PersistCurrentReadingPositionAsync();

            if (!IsCurrentReadingNavigation(
                    path,
                    token,
                    navigationId.Value,
                    core))
            {
                readingDocumentReloadInProgress_ = false;
                return;
            }

            readingPositionSaveTimer_.Stop();
            SetDocumentLoading(true);
            ParserTrace.Write(
                "webview",
                $"document-reload-requested navigation={navigationId.Value}");

            core.Reload();
        }
        catch (Exception error)
        {
            readingDocumentReloadInProgress_ = false;

            if (IsCurrentReadingNavigation(
                    path,
                    token,
                    navigationId.Value,
                    core))
            {
                SetDocumentLoading(false);
                ParserTrace.Write(
                    "webview",
                    $"document-reload-failed navigation={navigationId.Value} error={error}");
                ShowOpenError(error);
            }
        }
    }

    /// <summary>
    /// Повторно рендерит только фиксированные страницы, пересекающие viewport
    /// текущей навигации. HTML каждой страницы формируется из активной модели,
    /// а DOM остальных страниц и текущая навигация WebView2 сохраняются.
    /// </summary>
    private async Task RefreshVisiblePagesAsync()
    {
        if (readingPositionRefreshInProgress_ ||
            windowCloseStarted_ ||
            !readingPositionReady_)
        {
            return;
        }

        var core =
            Reader.CoreWebView2;
        var path =
            readingDocumentPath_;
        var token =
            readingDocumentToken_;
        var navigationId =
            readingNavigationId_;
        var document =
            activeDocument_;

        if (core == null ||
            path == null ||
            token == null ||
            navigationId == null ||
            document == null ||
            !IsCurrentReadingNavigation(
                path,
                token,
                navigationId.Value,
                core))
        {
            return;
        }

        readingPositionRefreshInProgress_ = true;

        try
        {
            var visiblePageNumbersJson = await core.ExecuteScriptAsync(
                "window.__mybookReadingPosition?.getVisiblePageNumbers?.() ?? []");

            if (!IsCurrentReadingNavigation(
                    path,
                    token,
                    navigationId.Value,
                    core) ||
                !ReferenceEquals(
                    activeDocument_,
                    document))
            {
                return;
            }

            var visiblePageNumbers =
                JsonSerializer.Deserialize<int[]>(
                    visiblePageNumbersJson)
                ?? throw new InvalidDataException(
                    "WebView2 did not return the visible fixed-page numbers.");

            if (visiblePageNumbers.Length == 0)
            {
                return;
            }

            if (visiblePageNumbers.Any(pageNumber => pageNumber < 1) ||
                visiblePageNumbers.Distinct().Count() !=
                visiblePageNumbers.Length)
            {
                throw new InvalidDataException(
                    "WebView2 returned an invalid visible fixed-page range.");
            }

            var pagesByNumber = document.Blocks
                .OfType<DocumentFixedPage>()
                .ToDictionary(page => page.PageNumber);
            var visiblePages = visiblePageNumbers
                .Select(pageNumber =>
                    pagesByNumber.TryGetValue(
                        pageNumber,
                        out var page)
                        ? page
                        : throw new InvalidDataException(
                            $"Visible fixed page {pageNumber} does not exist in the active document."))
                .ToArray();

            var renderedPages = await Task.Run(
                () => visiblePages
                    .Select(page => new
                    {
                        pageNumber = page.PageNumber,
                        html = DocumentHtmlRenderer.RenderBlocks(
                            new DocumentBlock[] { page })
                    })
                    .ToArray());

            if (!IsCurrentReadingNavigation(
                    path,
                    token,
                    navigationId.Value,
                    core) ||
                !ReferenceEquals(
                    activeDocument_,
                    document))
            {
                return;
            }

            var replaceResult = await core.ExecuteScriptAsync(
                CreateReplaceVisibleFixedPagesScript(
                    JsonSerializer.Serialize(renderedPages)));

            if (!IsCurrentReadingNavigation(
                    path,
                    token,
                    navigationId.Value,
                    core) ||
                !ReferenceEquals(
                    activeDocument_,
                    document))
            {
                return;
            }

            if (replaceResult != "true")
            {
                throw new InvalidOperationException(
                    "WebView2 did not replace the visible fixed pages.");
            }

            ParserTrace.Write(
                "webview",
                $"visible-pages-refreshed navigation={navigationId.Value} count={visiblePageNumbers.Length} pages={string.Join(",", visiblePageNumbers)}");
        }
        catch (Exception error)
        {
            ParserTrace.Write(
                "reading-position",
                $"visible-page-refresh-failed navigation={navigationId.Value} error={error}");

            if (IsCurrentReadingNavigation(
                    path,
                    token,
                    navigationId.Value,
                    core))
            {
                ShowReadingPositionError(error);
            }
        }
        finally
        {
            readingPositionRefreshInProgress_ = false;
        }
    }

    /// <summary>
    /// Формирует скрипт, который проверяет HTML выбранных фиксированных страниц
    /// и атомарно заменяет только соответствующие корневые DOM-элементы.
    /// </summary>
    private static string CreateReplaceVisibleFixedPagesScript(
        string renderedPagesJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(renderedPagesJson);

        return $$"""
            (() => {
                const main = document.querySelector("main");
                if (main === null) {
                    return false;
                }

                const pages = {{renderedPagesJson}};
                if (!Array.isArray(pages) ||
                    pages.length === 0) {
                    return false;
                }

                const replacements = [];
                const targets = new Set();
                const pageNumbers = new Set();

                for (const item of pages) {
                    if (!Number.isSafeInteger(item?.pageNumber) ||
                        item.pageNumber < 1 ||
                        typeof item.html !== "string" ||
                        pageNumbers.has(item.pageNumber)) {
                        return false;
                    }

                    const template = document.createElement("template");
                    template.innerHTML = item.html;

                    if (template.content.childElementCount !== 1) {
                        return false;
                    }

                    const replacementRoot =
                        template.content.firstElementChild;
                    if (replacementRoot === null ||
                        (!replacementRoot.matches("section.fixed-page") &&
                         !replacementRoot.matches(".fixed-page-viewport"))) {
                        return false;
                    }

                    const replacementPage =
                        replacementRoot.matches("section.fixed-page")
                            ? replacementRoot
                            : replacementRoot.querySelector(
                                "section.fixed-page");

                    if (replacementPage === null ||
                        replacementPage.id !== "page-" + item.pageNumber ||
                        replacementRoot.matches(".fixed-page-viewport") &&
                            (replacementRoot.childElementCount !== 1 ||
                             replacementRoot.firstElementChild !== replacementPage) ||
                        replacementRoot !== replacementPage &&
                            replacementPage.parentElement !== replacementRoot) {
                        return false;
                    }

                    const currentPage = document.getElementById(
                        "page-" + item.pageNumber);
                    if (currentPage === null ||
                        !main.contains(currentPage)) {
                        return false;
                    }

                    const currentRoot =
                        currentPage.closest(".fixed-page-viewport") ||
                        currentPage;
                    const currentHasViewport =
                        currentRoot !== currentPage;
                    const replacementHasViewport =
                        replacementRoot.matches(".fixed-page-viewport");

                    if (currentHasViewport !== replacementHasViewport ||
                        targets.has(currentRoot)) {
                        return false;
                    }

                    targets.add(currentRoot);
                    pageNumbers.add(item.pageNumber);
                    replacements.push({
                        currentRoot: currentRoot,
                        replacementRoot: replacementRoot
                    });
                }

                for (const replacement of replacements) {
                    if (!replacement.currentRoot.isConnected ||
                        !main.contains(replacement.currentRoot)) {
                        return false;
                    }
                }

                for (const replacement of replacements) {
                    replacement.currentRoot.replaceWith(
                        replacement.replacementRoot);
                }

                if (window.__mybookReadingPosition?.updatePages?.() !== true) {
                    return false;
                }

                const refreshImagesResult =
                    window.__mybookFixedPageImages?.refreshPages?.(
                        Array.from(pageNumbers)) ?? true;
                if (refreshImagesResult !== true) {
                    return false;
                }

                return true;
            })();
            """;
    }

    /// <summary>
    /// Периодически считывает текущий текстовый или страничный якорь WebView2.
    /// Запись настроек выполняется только при изменении позиции; ошибки
    /// передаются в общий обработчик сохранения позиции чтения.
    /// </summary>
    private async void ReadingPositionSaveTimer_OnTick(
        object? sender,
        EventArgs e)
    {
        if (readingPositionCloseInProgress_ ||
            !readingPositionReady_)
        {
            return;
        }

        try
        {
            await PersistCurrentReadingPositionAsync();
        }
        catch (Exception error)
        {
            ShowReadingPositionError(
                error);
        }
    }

    /// <summary>
    /// Обновляет ограниченную per-document историю в AppSettings.
    /// Фиксированные документы сохраняют страницу и точку внутри неё;
    /// потоковые документы — текстовый символ либо визуальный DOM-элемент
    /// с относительными координатами; scroll offset остаётся резервной координатой.
    /// При ошибке записи предыдущая история остаётся без изменений.
    /// </summary>
    private void StoreReadingPosition(
        string documentPath,
        DocumentReadingPositionSnapshot position)
    {
        var previousPositions =
            settings_.ReadingPositions.ToList();

        if (!ReadingPositionService.RecordPosition(
            settings_,
            documentPath,
            position.ScrollTopPixels,
            position.PageNumber,
            position.PageOffsetRatio,
            position.ViewMode,
            position.TextBlockIndex,
            position.TextOffset,
            position.TextElementPath,
            position.TextElementOffsetX,
            position.TextElementOffsetY,
            pageRotationDegrees_,
            zoomFactor_))
        {
            return;
        }

        try
        {
            settingsStore_.Save(
                settings_);
            readingPositionErrorShown_ = false;
        }
        catch
        {
            settings_.ReadingPositions =
                previousPositions;
            throw;
        }
    }

    /// <summary>
    /// Показывает одну локализованную ошибку сохранения позиции за
    /// последовательность неудачных WebView2 сообщений; успешная запись
    /// разрешает показ следующей независимой ошибки.
    /// </summary>
    private void ShowReadingPositionError(
        Exception error)
    {
        if (windowCloseStarted_ ||
            readingPositionErrorShown_)
        {
            return;
        }

        readingPositionErrorShown_ = true;
        MessageBox.Show(
            this,
            error.Message,
            LocalizationService.Text(
                "reading_position_error"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    /// <summary>
    /// Перед закрытием окна выполняет финальное асинхронное чтение
    /// scrollTop через WebView2 и запись settings. Ошибка сохранения
    /// предлагает явный выбор: остаться или закрыть без последней позиции.
    /// </summary>
    protected override async void OnClosing(
        CancelEventArgs e)
    {
        if (readingPositionCloseApproved_)
        {
            base.OnClosing(e);
            return;
        }

        windowCloseStarted_ = true;
        documentOpenCancellation_?.Cancel();

        if (readingPositionCloseInProgress_)
        {
            e.Cancel = true;
            base.OnClosing(e);
            return;
        }

        if (!readerInitialized_ ||
            !readingPositionReady_ ||
            readingDocumentPath_ == null ||
            Reader.CoreWebView2 == null)
        {
            readingPositionCloseApproved_ = true;
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        base.OnClosing(e);

        readingPositionCloseInProgress_ = true;

        try
        {
            await PersistCurrentReadingPositionAsync();
        }
        catch (Exception error)
        {
            ParserTrace.Write(
                "close",
                $"reading-position-save-failed type={error.GetType().FullName} message={error.Message}");
        }
        finally
        {
            readingPositionCloseInProgress_ = false;
            readingPositionCloseApproved_ = true;
            Close();
        }
    }
}
