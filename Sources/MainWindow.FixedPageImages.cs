using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Book.Documents;
using Book.Diagnostics;
using Book.Rendering;
using Microsoft.Web.WebView2.Core;

namespace MYBOOK;

/// <summary>
/// Управляет отложенным рендерингом страниц видимой области и двух соседних
/// страниц выше и ниже. Каждый запрос имеет собственный CancellationTokenSource;
/// готовые PNG и JPEG сохраняются в кеше процесса и повторно используются
/// при повторном входе страницы в область предварительной загрузки.
/// </summary>
public partial class MainWindow
{
    private static readonly byte[] FixedPagePngSignature =
        [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] FixedPageJpegSignature =
        [255, 216, 255];

    private readonly SemaphoreSlim fixedPageImageRenderGate_ = new(1, 1);
    private readonly Dictionary<(string Token, int PageNumber, int ImageIndex), CancellationTokenSource> pendingFixedPageImageRequests_ = [];
    private CancellationTokenSource? activeFixedPageImageRequest_;
    private DocumentModel? activeDocument_;
    private string? fixedPageImageCacheRootDirectory_;
    private string? fixedPageImageCacheDirectory_;

    /// <summary>
    /// Проверяет, содержит ли модель фиксированные страницы с отложенными
    /// растровыми изображениями, которые загружаются при просмотре страницы.
    /// </summary>
    private static bool HasDeferredFixedPageImages(
        DocumentModel document)
    {
        return document.Blocks
            .OfType<DocumentFixedPage>()
            .Any(page => page.ImageRuns.Any(
                image =>
                    image.DeferredDataProvider != null ||
                    image.DeferredResourceProvider != null));
    }

    /// <summary>
    /// Возвращает расширение файла для поддерживаемого MIME type растров страницы.
    /// </summary>
    private static string GetFixedPageImageExtension(
        string contentType)
    {
        return contentType switch
        {
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            _ => throw new InvalidDataException(
                $"Fixed-page image content type '{contentType}' is not supported.")
        };
    }

    /// <summary>
    /// Проверяет сигнатуру PNG или JPEG-файла, сохранённого в кеше растров страниц.
    /// </summary>
    private static bool IsValidFixedPageRasterFile(
        string path,
        string contentType)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var signature = contentType switch
        {
            "image/png" => FixedPagePngSignature,
            "image/jpeg" => FixedPageJpegSignature,
            _ => throw new InvalidDataException(
                $"Fixed-page image content type '{contentType}' is not supported.")
        };

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);

        if (stream.Length <= signature.Length)
        {
            return false;
        }

        var actualSignature = new byte[signature.Length];
        stream.ReadExactly(actualSignature);
        return actualSignature.AsSpan().SequenceEqual(
            signature);
    }

    /// <summary>
    /// Проверяет сигнатуру raster-данных, полученных от deferred image provider,
    /// в соответствии с MIME type ресурса.
    /// </summary>
    private static void ValidateFixedPageRaster(
        byte[] raster,
        string contentType,
        string context)
    {
        var signature = contentType switch
        {
            "image/png" => FixedPagePngSignature,
            "image/jpeg" => FixedPageJpegSignature,
            _ => throw new InvalidDataException(
                $"{context} renderer returned unsupported content type '{contentType}'.")
        };

        if (raster.Length <= signature.Length ||
            !raster.AsSpan(0, signature.Length).SequenceEqual(
                signature))
        {
            throw new InvalidDataException(
                $"{context} renderer returned an invalid {contentType} image.");
        }
    }

    /// <summary>
    /// Сохраняет PNG или JPEG в кеш страницы через временный файл
    /// и атомарное перемещение.
    /// </summary>
    private static async Task WriteFixedPageRasterAsync(
        string path,
        byte[] raster,
        CancellationToken cancellationToken)
    {
        var temporaryPath = path + "." +
            Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            await File.WriteAllBytesAsync(
                temporaryPath,
                raster,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            File.Move(
                temporaryPath,
                path,
                overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>
    /// Создаёт каталог кеша книги в хранилище текущего процесса и подключает
    /// его к WebView2 через отдельный virtual host с запрещённым cross-origin access.
    /// </summary>
    private void PrepareFixedPageImageMapping(
        CoreWebView2 core,
        string documentPath)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);

        ClearFixedPageImageMapping(core);

        if (fixedPageImageCacheRootDirectory_ == null)
        {
            var cacheParent = Path.Combine(
                Path.GetTempPath(),
                "MYBOOK",
                "PageImages");

            Directory.CreateDirectory(cacheParent);

            fixedPageImageCacheRootDirectory_ = Path.Combine(
                cacheParent,
                $"{Environment.ProcessId}-{Guid.NewGuid():N}");

            Directory.CreateDirectory(
                fixedPageImageCacheRootDirectory_);
        }

        var documentCacheKey = GetFixedPageImageCacheKey(
            documentPath);
        var directory = Path.Combine(
            fixedPageImageCacheRootDirectory_,
            documentCacheKey);

        Directory.CreateDirectory(directory);

        core.SetVirtualHostNameToFolderMapping(
            DocumentFixedPageImageScript.HostName,
            directory,
            CoreWebView2HostResourceAccessKind.DenyCors);

        fixedPageImageCacheDirectory_ = directory;
    }

    /// <summary>
    /// Отменяет незавершённые запросы текущей книги и отключает её virtual host,
    /// сохраняя готовые PNG и JPEG для повторного открытия книги в этом процессе.
    /// </summary>
    private void ClearFixedPageImageMapping(
        CoreWebView2? core)
    {
        foreach (var request in pendingFixedPageImageRequests_.Values)
        {
            request.Cancel();
        }

        core?.ClearVirtualHostNameToFolderMapping(
            DocumentFixedPageImageScript.HostName);

        fixedPageImageCacheDirectory_ = null;
    }

    /// <summary>
    /// Удаляет кеши завершившихся процессов перед началом чтения книг.
    /// </summary>
    private static void InitializeFixedPageImageCache()
    {
        var cacheParent = Path.Combine(
            Path.GetTempPath(),
            "MYBOOK",
            "PageImages");

        Directory.CreateDirectory(cacheParent);
        ClearStaleFixedPageImageCaches(cacheParent);
    }

    /// <summary>
    /// Освобождает кеши всех книг текущего процесса при закрытии приложения.
    /// </summary>
    private void DisposeFixedPageImageCache(
        CoreWebView2? core)
    {
        ClearFixedPageImageMapping(core);

        var directory = fixedPageImageCacheRootDirectory_;
        fixedPageImageCacheRootDirectory_ = null;

        if (directory != null)
        {
            TryDeleteFixedPageImageCacheDirectory(directory);
        }
    }

    /// <summary>
    /// Создаёт идентификатор кеша на основе полного пути, размера и времени изменения книги.
    /// </summary>
    private static string GetFixedPageImageCacheKey(
        string documentPath)
    {
        var fullPath = Path.GetFullPath(documentPath);
        var file = new FileInfo(fullPath);
        var identity = string.Join(
            "\n",
            fullPath,
            file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            file.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));

        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(identity)));
    }

    /// <summary>
    /// Удаляет каталог кеша, если файловая система разрешает удалить все его файлы.
    /// </summary>
    private static void TryDeleteFixedPageImageCacheDirectory(
        string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(
                    directory,
                    recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Удаляет кеши завершившихся процессов MYBOOK и каталоги предыдущего формата кеша.
    /// </summary>
    private static void ClearStaleFixedPageImageCaches(
        string cacheParent)
    {
        foreach (var directory in Directory.EnumerateDirectories(cacheParent))
        {
            var directoryName = Path.GetFileName(directory);
            var separatorIndex = directoryName.IndexOf('-');

            if (separatorIndex <= 0)
            {
                if (Guid.TryParseExact(
                        directoryName,
                        "N",
                        out _))
                {
                    TryDeleteFixedPageImageCacheDirectory(directory);
                }

                continue;
            }

            if (!int.TryParse(
                    directoryName.AsSpan(0, separatorIndex),
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var processId))
            {
                continue;
            }

            try
            {
                using var process = Process.GetProcessById(processId);
                if (!process.HasExited)
                {
                    continue;
                }
            }
            catch (ArgumentException)
            {
            }
            catch (InvalidOperationException)
            {
            }

            TryDeleteFixedPageImageCacheDirectory(directory);
        }
    }

    /// <summary>
    /// Отменяет незавершённый image run после выхода страницы за окно
    /// видимой области и двух страниц предварительной загрузки с каждой стороны;
    /// готовый PNG или JPEG остаётся в кеше текущего процесса.
    /// </summary>
    private void ReleaseFixedPageImage(
        int pageNumber,
        int imageIndex,
        string sessionToken)
    {
        if (sessionToken != readingDocumentToken_ ||
            fixedPageImageCacheDirectory_ == null)
        {
            return;
        }

        CancelFixedPageImage(
            pageNumber,
            imageIndex,
            sessionToken);
    }

    /// <summary>
    /// Отменяет ожидающий или выполняющийся запрос одного изображения страницы
    /// и освобождает ключ запроса для следующего входа страницы в активное окно.
    /// </summary>
    private void CancelFixedPageImage(
        int pageNumber,
        int imageIndex,
        string sessionToken)
    {
        var requestKey = (
            Token: sessionToken,
            PageNumber: pageNumber,
            ImageIndex: imageIndex);

        if (pendingFixedPageImageRequests_.TryGetValue(
                requestKey,
                out var request) &&
            pendingFixedPageImageRequests_.Remove(requestKey))
        {
            request.Cancel();
        }
    }

    /// <summary>
    /// Отменяет запрос, ожидающий последовательной обработки, чтобы поставить
    /// изображение в очередь согласно новому приоритету видимой области.
    /// Уже выполняющийся запрос продолжает работу.
    /// </summary>
    private void RequeueFixedPageImage(
        int pageNumber,
        int imageIndex,
        string sessionToken)
    {
        if (sessionToken != readingDocumentToken_)
        {
            return;
        }

        var requestKey = (
            Token: sessionToken,
            PageNumber: pageNumber,
            ImageIndex: imageIndex);

        if (!pendingFixedPageImageRequests_.TryGetValue(
                requestKey,
                out var request) ||
            ReferenceEquals(
                request,
                activeFixedPageImageRequest_))
        {
            return;
        }

        if (pendingFixedPageImageRequests_.Remove(requestKey))
        {
            request.Cancel();
        }
    }

    /// <summary>
    /// Использует готовый PNG или JPEG из кеша либо получает отложенный растровый
    /// ресурс, сохраняет его с исходным MIME type и назначает SVG image URL файла.
    /// </summary>
    private async Task LoadFixedPageImageAsync(
        int pageNumber,
        int imageIndex,
        string sessionToken)
    {
        var requestKey = (
            Token: sessionToken,
            PageNumber: pageNumber,
            ImageIndex: imageIndex);

        if (pendingFixedPageImageRequests_.ContainsKey(requestKey))
        {
            return;
        }

        using var traceSession = readingDocumentPath_ is { } documentPath
            ? ParserTrace.BeginDocument(
                documentPath,
                $"page-image-{pageNumber}-{imageIndex}")
            : null;
        var renderStopwatch = Stopwatch.StartNew();

        var requestCancellation = new CancellationTokenSource();
        pendingFixedPageImageRequests_.Add(
            requestKey,
            requestCancellation);

        var cancellationToken =
            requestCancellation.Token;
        var gateAcquired = false;
        string? imagePath = null;

        try
        {
            await fixedPageImageRenderGate_.WaitAsync(
                cancellationToken);
            gateAcquired = true;
            activeFixedPageImageRequest_ = requestCancellation;
            ParserTrace.Write(
                "page-image",
                $"page={pageNumber} image={imageIndex} queue-wait-ms={renderStopwatch.ElapsedMilliseconds}");

            cancellationToken.ThrowIfCancellationRequested();

            var sessionMatches =
                sessionToken == readingDocumentToken_;
            var document =
                activeDocument_;
            var directory =
                fixedPageImageCacheDirectory_;

            ParserTrace.Write(
                "page-image",
                $"request-state token-match={sessionMatches} active-document={document != null} cache-directory={directory != null}");

            if (!sessionMatches ||
                document == null ||
                directory == null)
            {
                return;
            }

            var pngPath = Path.Combine(
                directory,
                $"page-{pageNumber}-{imageIndex}.png");
            var jpegPath = Path.Combine(
                directory,
                $"page-{pageNumber}-{imageIndex}.jpg");
            var maskPath = Path.Combine(
                directory,
                $"page-{pageNumber}-{imageIndex}-mask.png");

            var page = document.Blocks
                .OfType<DocumentFixedPage>()
                .FirstOrDefault(
                    item => item.PageNumber == pageNumber)
                ?? throw new InvalidDataException(
                    $"Fixed page {pageNumber} does not exist in the active document.");

            if (imageIndex < 0 ||
                imageIndex >= page.ImageRuns.Count)
            {
                throw new InvalidDataException(
                    $"Fixed page {pageNumber} image index {imageIndex} is outside the page image range.");
            }

            var image = page.ImageRuns[imageIndex];
            var imageProvider = image.DeferredDataProvider;
            var resourceProvider = image.DeferredResourceProvider;

            if (imageProvider == null &&
                resourceProvider == null)
            {
                throw new InvalidDataException(
                    $"Fixed page {pageNumber} image {imageIndex} does not provide a deferred raster.");
            }

            var hasDeferredMask = image.HasDeferredIntrinsicMask;
            var jpegCacheHit = IsValidFixedPageRasterFile(
                jpegPath,
                "image/jpeg");
            var pngCacheHit = IsValidFixedPageRasterFile(
                pngPath,
                "image/png");
            var cacheHit =
                (jpegCacheHit || pngCacheHit) &&
                (!hasDeferredMask ||
                 IsValidFixedPageRasterFile(
                     maskPath,
                     "image/png"));
            var imageContentType = jpegCacheHit
                ? "image/jpeg"
                : "image/png";

            if (cacheHit)
            {
                imagePath = jpegCacheHit
                    ? jpegPath
                    : pngPath;
            }
            else
            {
                if (File.Exists(pngPath))
                {
                    File.Delete(pngPath);
                }

                if (File.Exists(jpegPath))
                {
                    File.Delete(jpegPath);
                }

                if (File.Exists(maskPath))
                {
                    File.Delete(maskPath);
                }

                var decodeStopwatch = Stopwatch.StartNew();
                byte[] raster;
                byte[]? maskRaster = null;

                if (resourceProvider != null)
                {
                    var resource = await Task.Run(
                        () => resourceProvider(cancellationToken),
                        cancellationToken);
                    raster = resource.Data;
                    maskRaster = resource.IntrinsicMaskData;
                    imageContentType = resource.ContentType;
                }
                else
                {
                    raster = await Task.Run(
                        () => imageProvider!(cancellationToken),
                        cancellationToken);
                    imageContentType = image.ContentType;
                }

                cancellationToken.ThrowIfCancellationRequested();
                ValidateFixedPageRaster(
                    raster,
                    imageContentType,
                    $"Fixed page {pageNumber} image {imageIndex}");

                var imageExtension = GetFixedPageImageExtension(
                    imageContentType);
                imagePath = Path.Combine(
                    directory,
                    $"page-{pageNumber}-{imageIndex}{imageExtension}");

                if (hasDeferredMask)
                {
                    if (maskRaster == null)
                    {
                        throw new InvalidDataException(
                            $"Fixed page {pageNumber} image {imageIndex} did not return its intrinsic mask.");
                    }

                    ValidateFixedPageRaster(
                        maskRaster,
                        "image/png",
                        $"Fixed page {pageNumber} image {imageIndex} mask");
                }

                ParserTrace.Write(
                    "page-image",
                    $"page={pageNumber} image={imageIndex} decode-ms={decodeStopwatch.ElapsedMilliseconds} content-type={imageContentType} raster-bytes={raster.Length} mask-bytes={maskRaster?.Length ?? 0}");

                await WriteFixedPageRasterAsync(
                    imagePath,
                    raster,
                    cancellationToken);

                if (maskRaster != null)
                {
                    await WriteFixedPageRasterAsync(
                        maskPath,
                        maskRaster,
                        cancellationToken);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (sessionToken != readingDocumentToken_ ||
                Reader.CoreWebView2 is not { } core ||
                readingDocumentUri_ == null ||
                !DocumentReadingPositionScript.IsSameDocumentUri(
                    readingDocumentUri_,
                    core.Source))
            {
                return;
            }

            var maskUri = hasDeferredMask
                ? DocumentFixedPageImageScript.GetPageImageMaskUri(
                    pageNumber,
                    imageIndex)
                : null;
            var result = await core.ExecuteScriptAsync(
                DocumentFixedPageImageScript.CreateSetImageScript(
                    pageNumber,
                    imageIndex,
                    maskUri,
                    imageContentType));

            if (result == "true" &&
                !cancellationToken.IsCancellationRequested)
            {
                ParserTrace.Write(
                    "page-image",
                    $"page={pageNumber} image={imageIndex} accepted elapsed-ms={renderStopwatch.ElapsedMilliseconds}");
            }
            else if (pendingFixedPageImageRequests_.TryGetValue(
                         requestKey,
                         out var currentRequest) &&
                     ReferenceEquals(
                         currentRequest,
                         requestCancellation))
            {
                await core.ExecuteScriptAsync(
                    DocumentFixedPageImageScript.CreateResetRequestScript(
                        pageNumber,
                        imageIndex));
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            if (sessionToken == readingDocumentToken_ &&
                pendingFixedPageImageRequests_.TryGetValue(
                    requestKey,
                    out var currentRequest) &&
                ReferenceEquals(
                    currentRequest,
                    requestCancellation) &&
                Reader.CoreWebView2 is { } core)
            {
                try
                {
                    await core.ExecuteScriptAsync(
                        DocumentFixedPageImageScript.CreateResetRequestScript(
                            pageNumber,
                            imageIndex));
                }
                catch
                {
                }
            }
        }
        catch (Exception error)
        {
            if (sessionToken == readingDocumentToken_ &&
                pendingFixedPageImageRequests_.TryGetValue(
                    requestKey,
                    out var currentRequest) &&
                ReferenceEquals(
                    currentRequest,
                    requestCancellation) &&
                Reader.CoreWebView2 is { } core)
            {
                try
                {
                    await core.ExecuteScriptAsync(
                        DocumentFixedPageImageScript.CreateResetRequestScript(
                            pageNumber,
                            imageIndex));
                }
                catch
                {
                }

                ShowOpenError(error);
            }
        }
        finally
        {
            ParserTrace.Write(
                "page-image",
                $"page={pageNumber} image={imageIndex} finished elapsed-ms={renderStopwatch.ElapsedMilliseconds}");

            if (gateAcquired)
            {
                if (ReferenceEquals(
                        activeFixedPageImageRequest_,
                        requestCancellation))
                {
                    activeFixedPageImageRequest_ = null;
                }

                fixedPageImageRenderGate_.Release();
            }

            if (pendingFixedPageImageRequests_.TryGetValue(
                    requestKey,
                    out var currentRequest) &&
                ReferenceEquals(
                    currentRequest,
                    requestCancellation))
            {
                pendingFixedPageImageRequests_.Remove(
                    requestKey);
            }

            requestCancellation.Dispose();
        }
    }
}
