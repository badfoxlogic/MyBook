using System;
using System.Threading.Tasks;

namespace MYBOOK;

/// <summary>
/// Управляет нативным масштабом WebView2 и сохраняет центральный якорь
/// документа при изменении масштаба. Изменение ZoomFactor применяется одним
/// обновлением Chromium, после которого восстанавливается позиция чтения.
/// </summary>
public partial class MainWindow
{
    private bool zoomAnimationUpdating_;
    private string? zoomAnimationAnchor_;
    private long zoomRequestId_;

    /// <summary>
    /// Сохраняет центральную позицию текста, визуального элемента или фиксированной страницы.
    /// </summary>
    private async Task<string?> CaptureZoomAnchorAsync()
    {
        if (windowCloseStarted_ ||
            !readerInitialized_ ||
            Reader.CoreWebView2 is not { } core)
        {
            return null;
        }

        var anchor = await core.ExecuteScriptAsync(
            """
            (() => {
                const reader = window.__mybookReadingPosition;
                if (typeof reader?.captureZoomAnchor === "function") {
                    const anchor = reader.captureZoomAnchor();
                    if (anchor !== null) {
                        return anchor;
                    }
                }

                const root = document.scrollingElement;
                if (root === null) {
                    return null;
                }

                return {
                    kind: "scroll",
                    x: root.scrollLeft + root.clientWidth / 2,
                    y: root.scrollTop + root.clientHeight / 2
                };
            })();
            """);

        return anchor == "null"
            ? null
            : anchor;
    }

    /// <summary>
    /// Возвращает сохранённую позицию документа в центр видимой области после изменения масштаба.
    /// </summary>
    private async Task RestoreZoomAnchorAsync()
    {
        if (windowCloseStarted_ ||
            zoomAnimationAnchor_ is not { } anchor ||
            Reader.CoreWebView2 is not { } core)
        {
            return;
        }

        await core.ExecuteScriptAsync(
            $$"""
            (() => {
                const anchor = {{anchor}};
                const reader = window.__mybookReadingPosition;
                if (typeof reader?.restoreZoomAnchor === "function") {
                    return reader.restoreZoomAnchor(anchor);
                }

                const root = document.scrollingElement;
                if (root === null ||
                    anchor.kind !== "scroll" ||
                    !Number.isFinite(anchor.x) ||
                    !Number.isFinite(anchor.y)) {
                    return false;
                }

                const maximumScrollTop = Math.max(
                    0,
                    root.scrollHeight - root.clientHeight);
                const maximumScrollLeft = Math.max(
                    0,
                    root.scrollWidth - root.clientWidth);

                root.scrollTop = Math.max(
                    0,
                    Math.min(
                        maximumScrollTop,
                        anchor.y - root.clientHeight / 2));
                root.scrollLeft = Math.max(
                    0,
                    Math.min(
                        maximumScrollLeft,
                        anchor.x - root.clientWidth / 2));
                return true;
            })();
            """);
    }

    /// <summary>
    /// Применяет целевой масштаб одним обновлением Chromium, восстанавливает
    /// центральный якорь документа и синхронизирует сведения о страницах.
    /// </summary>
    private async Task ApplyZoomFactorAsync(
        double target,
        long requestId)
    {
        target = Math.Clamp(
            target,
            MinimumZoomFactor,
            MaximumZoomFactor);

        if (windowCloseStarted_)
        {
            return;
        }

        if (!readerInitialized_ ||
            Reader.CoreWebView2 == null)
        {
            zoomFactor_ = target;
            requestedZoomFactor_ = null;
            UpdateZoomControls();
            return;
        }

        if (Math.Abs(Reader.ZoomFactor - target) < 0.0001)
        {
            zoomAnimationAnchor_ = null;
            zoomFactor_ = target;
            requestedZoomFactor_ = null;
            UpdateZoomControls();
            return;
        }

        zoomAnimationUpdating_ = true;
        try
        {
            Reader.ZoomFactor = target;
        }
        finally
        {
            zoomAnimationUpdating_ = false;
        }

        await RestoreZoomAnchorAsync();

        if (windowCloseStarted_ ||
            requestId != zoomRequestId_)
        {
            return;
        }

        zoomAnimationAnchor_ = null;
        zoomFactor_ = Reader.ZoomFactor;
        requestedZoomFactor_ = null;
        UpdateZoomControls();

        await RefreshReadingNavigationAsync();
    }

    /// <summary>
    /// Сбрасывает ожидающее изменение масштаба и освобождает сохранённый якорь.
    /// </summary>
    private void StopZoomAnimation()
    {
        zoomRequestId_++;
        zoomAnimationAnchor_ = null;
        requestedZoomFactor_ = null;
    }
}
