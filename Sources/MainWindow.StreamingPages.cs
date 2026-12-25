using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Book.Diagnostics;
using Book.Documents;
using Book.Rendering;
using Microsoft.Web.WebView2.Core;

namespace MYBOOK;

/// <summary>
/// Передаёт fixed-page блоки в WebView2 последовательными порциями после
/// отображения первой страницы. Каждая порция дополняет существующий main,
/// обновляет список страниц для отложенных растров и расширяет содержимое,
/// доступное встроенному поиску WebView2.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Добавляет оставшиеся страницы активного документа в WebView2 порциями.
    /// HTML формируется в фоновом потоке, вставка выполняется в текущем
    /// WebView2-сеансе после проверки URI, GUID и NavigationId.
    /// </summary>
    private async Task AppendPendingFixedPageBlocksAsync(
        string documentPath,
        string sessionToken,
        ulong navigationId,
        CoreWebView2 core)
    {
        var blocks = pendingFixedPageBlocks_;
        var cancellation = fixedPageRenderingCancellation_;

        if (blocks == null ||
            blocks.Count == 0 ||
            cancellation == null ||
            pendingFixedPageSessionToken_ != sessionToken)
        {
            return;
        }

        pendingFixedPageBlocks_ = null;
        pendingFixedPageSessionToken_ = null;

        using var streamTrace = ParserTrace.BeginDocument(
            documentPath,
            "html-stream");
        var cancellationToken = cancellation.Token;
        var streamStopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            for (var offset = 0;
                 offset < blocks.Count;
                 offset += FixedPageRenderBatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!IsCurrentReadingNavigation(
                        documentPath,
                        sessionToken,
                        navigationId,
                        core))
                {
                    return;
                }

                var batch = blocks
                    .Skip(offset)
                    .Take(FixedPageRenderBatchSize)
                    .ToArray();
                var renderStopwatch = System.Diagnostics.Stopwatch.StartNew();
                var html = await Task.Run(
                    () => DocumentHtmlRenderer.RenderBlocks(
                        batch,
                        settings_.ReadingTypography),
                    cancellationToken);
                renderStopwatch.Stop();

                cancellationToken.ThrowIfCancellationRequested();

                if (!IsCurrentReadingNavigation(
                        documentPath,
                        sessionToken,
                        navigationId,
                        core))
                {
                    return;
                }

                await File.AppendAllTextAsync(
                    GetReaderHtmlPath(),
                    html,
                    new UTF8Encoding(
                        encoderShouldEmitUTF8Identifier: false),
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var script =
                    "(() => {" +
                    "const main = document.querySelector('main');" +
                    "if (main === null) return false;" +
                    "main.insertAdjacentHTML('beforeend'," +
                    JsonSerializer.Serialize(html) +
                    ");" +
                    "if (window.__mybookReadingPosition?.updatePages?.() !== true) return false;" +
                    "window.__mybookFixedPageImages?.update?.();" +
                    "return true;" +
                    "})();";

                var insertStopwatch = System.Diagnostics.Stopwatch.StartNew();
                var result = await core.ExecuteScriptAsync(script);
                insertStopwatch.Stop();

                if (!IsCurrentReadingNavigation(
                        documentPath,
                        sessionToken,
                        navigationId,
                        core))
                {
                    return;
                }

                if (result != "true")
                {
                    throw new InvalidOperationException(
                        "WebView2 не подтвердил добавление следующей порции страниц.");
                }

                ParserTrace.Write(
                    "open",
                    $"html-page-batch start={offset + InitialFixedPageRenderCount + 1} count={batch.Length} html-chars={html.Length} render-ms={renderStopwatch.Elapsed.TotalMilliseconds:0.###} insert-ms={insertStopwatch.Elapsed.TotalMilliseconds:0.###} total-ms={streamStopwatch.Elapsed.TotalMilliseconds:0.###}");

                await Dispatcher.Yield(
                    DispatcherPriority.Background);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (!IsCurrentReadingNavigation(
                    documentPath,
                    sessionToken,
                    navigationId,
                    core))
            {
                return;
            }

            await File.AppendAllTextAsync(
                GetReaderHtmlPath(),
                DocumentHtmlRenderer.RenderDocumentEnd(
                    settings_.ReadingTypography),
                new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false),
                cancellationToken);

            ParserTrace.Write(
                "open",
                $"html-page-stream-completed appended={blocks.Count} elapsed-ms={streamStopwatch.ElapsedMilliseconds}");
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            ParserTrace.Write(
                "open",
                $"html-page-stream-cancelled appended-before-cancel={streamStopwatch.ElapsedMilliseconds}");
        }
        catch (Exception error)
        {
            ParserTrace.Write(
                "open",
                $"html-page-stream-failed error={error}");

            if (IsCurrentReadingNavigation(
                    documentPath,
                    sessionToken,
                    navigationId,
                    core))
            {
                ShowOpenError(error);
            }
        }
        finally
        {
            if (ReferenceEquals(
                    fixedPageRenderingCancellation_,
                    cancellation))
            {
                fixedPageRenderingCancellation_ = null;
                fixedPageRenderingTask_ = null;
            }

            cancellation.Dispose();
        }
    }
}
