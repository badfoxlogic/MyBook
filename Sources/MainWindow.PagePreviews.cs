using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Book.Documents;

namespace MYBOOK;

/// <summary>
/// Планирует миниатюры фиксированных страниц и рассчитанных DOCX-страниц в панели навигации.
/// Сохраняет PNG-кэш, загружает кэш для видимых страниц и двух соседних элементов,
/// а новые миниатюры создаёт после 500 мс непрерывной видимости страницы.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<PagePreviewItem, CancellationTokenSource> pendingPagePreviewRenders_ = [];
    private readonly HashSet<PagePreviewItem> desiredPagePreviews_ = [];
    private readonly Dictionary<PagePreviewItem, DispatcherTimer> pagePreviewVisibilityTimers_ = [];
    private IReadOnlyList<DocumentFlowPageLayout> flowPageLayouts_ =
        Array.Empty<DocumentFlowPageLayout>();
    private ScrollViewer? pagePreviewScrollViewer_;
    private bool pagePreviewScrollChangedHandlerAttached_;

    /// <summary>
    /// Подключает обработчик виртуализированного списка и отслеживает время
    /// непрерывной видимости каждой страницы для отложенного рендеринга.
    /// </summary>
    private void PagePreviewList_OnLoaded(
        object sender,
        RoutedEventArgs e)
    {
        if (!pagePreviewScrollChangedHandlerAttached_)
        {
            PagePreviewList.AddHandler(
                ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler(PagePreviewList_OnScrollChanged));

            pagePreviewScrollChangedHandlerAttached_ = true;
        }

        pagePreviewScrollViewer_ ??=
            FindVisualChild<ScrollViewer>(PagePreviewList);

        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(RefreshPagePreviewViewport));
    }

    /// <summary>
    /// Обновляет набор страниц в viewport и запускает 500-миллисекундные
    /// интервалы видимости для новых страниц без готовой миниатюры.
    /// </summary>
    private void PagePreviewList_OnScrollChanged(
        object sender,
        ScrollChangedEventArgs e)
    {
        RefreshPagePreviewViewport();
    }

    /// <summary>
    /// Пересчитывает видимые страницы после изменения размеров списка.
    /// </summary>
    private void PagePreviewList_OnSizeChanged(
        object sender,
        SizeChangedEventArgs e)
    {
        RefreshPagePreviewViewport();
    }

    /// <summary>
    /// Определяет фактически видимые контейнеры ListBox, удерживает в памяти
    /// видимые страницы и два соседних элемента с каждой стороны, загружает
    /// дисковый кэш и отсчитывает время непрерывной видимости новых страниц.
    /// </summary>
    private void RefreshPagePreviewViewport()
    {
        if (PagesPanel.Visibility != Visibility.Visible ||
            !navigationPanelOpen_ ||
            PagePreviewList.Items.Count == 0)
        {
            CancelPagePreviewRequests(
                clearImages: true);
            return;
        }

        pagePreviewScrollViewer_ ??=
            FindVisualChild<ScrollViewer>(PagePreviewList);

        if (pagePreviewScrollViewer_ == null ||
            pagePreviewScrollViewer_.ViewportHeight <= 0)
        {
            CancelPagePreviewVisibilityTimers();
            return;
        }

        var firstVisibleIndex = int.MaxValue;
        var lastVisibleIndex = -1;
        var nextVisible = new HashSet<PagePreviewItem>();

        foreach (var container in FindVisualChildren<ListBoxItem>(
                     PagePreviewList))
        {
            var index =
                PagePreviewList.ItemContainerGenerator.IndexFromContainer(
                    container);

            if (index < 0)
            {
                continue;
            }

            var position = container.TranslatePoint(
                new Point(0, 0),
                pagePreviewScrollViewer_);

            var bounds = new Rect(
                position.X,
                position.Y,
                container.ActualWidth,
                container.ActualHeight);

            if (bounds.Bottom <= 0 ||
                bounds.Top >= pagePreviewScrollViewer_.ActualHeight)
            {
                continue;
            }

            firstVisibleIndex = Math.Min(
                firstVisibleIndex,
                index);
            lastVisibleIndex = Math.Max(
                lastVisibleIndex,
                index);

            if (PagePreviewList.Items[index] is PagePreviewItem item)
            {
                nextVisible.Add(item);
            }
        }

        foreach (var previous in pagePreviewVisibilityTimers_.Keys.ToArray())
        {
            if (!nextVisible.Contains(previous))
            {
                RemovePagePreviewVisibilityTimer(previous);
            }
        }

        if (lastVisibleIndex < 0)
        {
            return;
        }

        var firstDesiredIndex = Math.Max(
            0,
            firstVisibleIndex - 2);
        var lastDesiredIndex = Math.Min(
            PagePreviewList.Items.Count - 1,
            lastVisibleIndex + 2);
        var nextDesired = new HashSet<PagePreviewItem>();

        for (var index = firstDesiredIndex;
             index <= lastDesiredIndex;
             index++)
        {
            if (PagePreviewList.Items[index] is PagePreviewItem item)
            {
                nextDesired.Add(item);
            }
        }

        foreach (var previous in desiredPagePreviews_)
        {
            if (nextDesired.Contains(previous))
            {
                continue;
            }

            RemovePagePreviewVisibilityTimer(previous);
            CancelPagePreviewRender(previous);
            previous.SetPreviewImage(null);
        }

        desiredPagePreviews_.Clear();
        foreach (var item in nextDesired)
        {
            desiredPagePreviews_.Add(item);

            if (item.PreviewImage != null ||
                pendingPagePreviewRenders_.ContainsKey(item))
            {
                RemovePagePreviewVisibilityTimer(item);
                continue;
            }

            if (TryLoadPagePreviewCache(item))
            {
                RemovePagePreviewVisibilityTimer(item);
                continue;
            }

            if (!nextVisible.Contains(item) ||
                pagePreviewVisibilityTimers_.ContainsKey(item))
            {
                continue;
            }

            var timer = new DispatcherTimer(
                DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            timer.Tick += (_, _) =>
                PagePreviewVisibilityTimer_OnTick(
                    item,
                    timer);

            pagePreviewVisibilityTimers_.Add(
                item,
                timer);
            timer.Start();
        }
    }

    /// <summary>
    /// Запускает рендер миниатюры после 500 мс непрерывной видимости страницы
    /// и проверяет актуальность viewport перед созданием фоновой задачи.
    /// </summary>
    private void PagePreviewVisibilityTimer_OnTick(
        PagePreviewItem item,
        DispatcherTimer timer)
    {
        timer.Stop();

        if (!pagePreviewVisibilityTimers_.TryGetValue(
                item,
                out var current) ||
            !ReferenceEquals(current, timer))
        {
            return;
        }

        pagePreviewVisibilityTimers_.Remove(item);

        if (!IsLoaded ||
            !desiredPagePreviews_.Contains(item) ||
            item.PreviewImage != null ||
            pendingPagePreviewRenders_.ContainsKey(item) ||
            !IsPagePreviewVisible(item))
        {
            return;
        }

        StartPagePreviewRender(item);
    }

    /// <summary>
    /// Проверяет пересечение контейнера страницы с фактическим viewport списка.
    /// </summary>
    private bool IsPagePreviewVisible(
        PagePreviewItem item)
    {
        if (pagePreviewScrollViewer_ == null ||
            pagePreviewScrollViewer_.ActualHeight <= 0 ||
            PagePreviewList.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem container)
        {
            return false;
        }

        var position = container.TranslatePoint(
            new Point(0, 0),
            pagePreviewScrollViewer_);

        var bounds = new Rect(
            position.X,
            position.Y,
            container.ActualWidth,
            container.ActualHeight);

        return bounds.Bottom > 0 &&
               bounds.Top < pagePreviewScrollViewer_.ActualHeight;
    }

    /// <summary>
    /// Останавливает и удаляет таймер непрерывной видимости страницы.
    /// </summary>
    private void RemovePagePreviewVisibilityTimer(
        PagePreviewItem item)
    {
        if (!pagePreviewVisibilityTimers_.TryGetValue(
                item,
                out var timer))
        {
            return;
        }

        timer.Stop();
        pagePreviewVisibilityTimers_.Remove(item);
    }

    /// <summary>
    /// Останавливает все интервалы видимости при скрытии панели или закрытии окна.
    /// </summary>
    private void CancelPagePreviewVisibilityTimers()
    {
        foreach (var timer in pagePreviewVisibilityTimers_.Values)
        {
            timer.Stop();
        }

        pagePreviewVisibilityTimers_.Clear();
    }

    /// <summary>
    /// Загружает сохранённую PNG-миниатюру страницы в frozen BitmapImage.
    /// Повреждённый файл удаляется и создаётся повторно из модели документа.
    /// </summary>
    private static bool TryLoadPagePreviewCache(
        PagePreviewItem item)
    {
        if (!File.Exists(item.CachePath))
        {
            return false;
        }

        try
        {
            using var stream = new FileStream(
                item.CachePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 150;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            item.SetPreviewImage(image);
            return true;
        }
        catch (Exception error) when (
            error is IOException or
            FormatException or
            InvalidOperationException or
            NotSupportedException or
            System.Windows.Markup.XamlParseException)
        {
            File.Delete(item.CachePath);
            return false;
        }
    }

    /// <summary>
    /// Создаёт одну фоновую задачу генерации миниатюры и связывает её
    /// с CancellationTokenSource для немедленной отмены при изменении viewport.
    /// </summary>
    private void StartPagePreviewRender(
        PagePreviewItem item)
    {
        if (pendingPagePreviewRenders_.ContainsKey(item))
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        pendingPagePreviewRenders_.Add(
            item,
            cancellation);

        _ = RenderPagePreviewAsync(
            item,
            cancellation);
    }

    /// <summary>
    /// Создаёт WPF-миниатюру на UI dispatcher, кодирует PNG в фоновом потоке
    /// и атомарно сохраняет её в постоянный кэш. Отменённые запросы не публикуют
    /// результат и удаляют временные файлы.
    /// </summary>
    private async Task RenderPagePreviewAsync(
        PagePreviewItem item,
        CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        string? temporaryPath = null;

        try
        {
            var bitmap = await Dispatcher.InvokeAsync(
                () => item.Page != null
                    ? RenderPagePreview(
                        item.Page,
                        token)
                    : RenderFlowPagePreview(
                        item.FlowPage
                        ?? throw new InvalidOperationException(
                            "Flow-page preview has no layout model."),
                        token),
                DispatcherPriority.Background,
                token);

            token.ThrowIfCancellationRequested();

            var png = await Task.Run(
                () => EncodePagePreview(bitmap),
                token);

            token.ThrowIfCancellationRequested();

            var directory = Path.GetDirectoryName(
                item.CachePath)
                ?? throw new InvalidOperationException(
                    "Page preview cache directory is unavailable.");

            Directory.CreateDirectory(directory);

            temporaryPath = item.CachePath + "." +
                Guid.NewGuid().ToString("N") + ".tmp";

            await File.WriteAllBytesAsync(
                temporaryPath,
                png,
                token);

            token.ThrowIfCancellationRequested();

            File.Move(
                temporaryPath,
                item.CachePath,
                overwrite: true);
            temporaryPath = null;

            if (desiredPagePreviews_.Contains(item) &&
                !token.IsCancellationRequested)
            {
                item.SetPreviewImage(bitmap);
            }
        }
        catch (OperationCanceledException)
            when (token.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            if (IsLoaded &&
                desiredPagePreviews_.Contains(item))
            {
                ShowOpenError(error);
            }
        }
        finally
        {
            if (temporaryPath != null &&
                File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            if (pendingPagePreviewRenders_.TryGetValue(
                    item,
                    out var current) &&
                ReferenceEquals(current, cancellation))
            {
                pendingPagePreviewRenders_.Remove(item);
            }

            cancellation.Dispose();

            if (token.IsCancellationRequested &&
                desiredPagePreviews_.Contains(item) &&
                IsLoaded)
            {
                _ = Dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(RefreshPagePreviewViewport));
            }
        }
    }

    /// <summary>
    /// Рисует уменьшенную структурную миниатюру фиксированной страницы:
    /// геометрию изображений и строки текста без selectable overlays.
    /// </summary>
    private static BitmapSource RenderPagePreview(
        DocumentFixedPage page,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        const int targetWidth = 150;
        const int maximumHeight = 210;
        const double pagePadding = 1;

        var pageWidth = Math.Max(1, page.WidthPoints);
        var pageHeight = Math.Max(1, page.HeightPoints);
        var targetHeight = Math.Clamp(
            (int)Math.Round(
                targetWidth * pageHeight / pageWidth),
            1,
            maximumHeight);
        var scale = Math.Min(
            (targetWidth - pagePadding * 2) / pageWidth,
            (targetHeight - pagePadding * 2) / pageHeight);
        var offsetX = (targetWidth - pageWidth * scale) / 2;
        var offsetY = (targetHeight - pageHeight * scale) / 2;

        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(
                Brushes.White,
                new Pen(Brushes.LightGray, 1),
                new Rect(0, 0, targetWidth, targetHeight));

            drawing.PushTransform(
                new MatrixTransform(
                    scale,
                    0,
                    0,
                    scale,
                    offsetX,
                    offsetY));

            foreach (var image in page.ImageRuns.Take(8))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var points = new[]
                {
                    TransformPagePreviewPoint(image, 0, 0),
                    TransformPagePreviewPoint(image, 1, 0),
                    TransformPagePreviewPoint(image, 0, 1),
                    TransformPagePreviewPoint(image, 1, 1)
                };

                var left = points.Min(point => point.X);
                var top = points.Min(point => point.Y);
                var right = points.Max(point => point.X);
                var bottom = points.Max(point => point.Y);

                drawing.DrawRectangle(
                    Brushes.Gainsboro,
                    new Pen(Brushes.DarkGray, 0.8 / scale),
                    new Rect(
                        left,
                        top,
                        Math.Max(1, right - left),
                        Math.Max(1, bottom - top)));
            }

            foreach (var run in page.TextRuns
                         .Where(run => !run.SelectableOverlay)
                         .Take(96))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(run.Text))
                {
                    continue;
                }

                var availableWidth = Math.Max(
                    1,
                    page.WidthPoints - run.XPoints);
                var width = Math.Min(
                    availableWidth,
                    Math.Max(
                        3,
                        run.Text.Length *
                        run.FontSizePoints *
                        0.30));
                var height = Math.Clamp(
                    run.FontSizePoints * 0.16,
                    0.8,
                    4);

                drawing.DrawRectangle(
                    new SolidColorBrush(
                        Color.FromArgb(122, 64, 64, 64)),
                    null,
                    new Rect(
                        Math.Max(0, run.XPoints),
                        Math.Max(
                            0,
                            run.YPoints -
                            run.FontSizePoints * 0.72),
                        width,
                        height));
            }

            drawing.Pop();
        }

        cancellationToken.ThrowIfCancellationRequested();

        var bitmap = new RenderTargetBitmap(
            targetWidth,
            targetHeight,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        return bitmap;
    }

    /// <summary>
    /// Рисует миниатюру потоковой страницы по рассчитанной геометрии элементов,
    /// сохраняя расположение строк текста, табличных строк и изображений.
    /// </summary>
    private static BitmapSource RenderFlowPagePreview(
        DocumentFlowPageLayout page,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        const int targetWidth = 150;
        const int maximumHeight = 210;
        const double pagePadding = 1;

        var pageWidth = Math.Max(1, page.WidthPoints);
        var pageHeight = Math.Max(1, page.HeightPoints);
        var targetHeight = Math.Clamp(
            (int)Math.Round(
                targetWidth * pageHeight / pageWidth),
            1,
            maximumHeight);
        var scale = Math.Min(
            (targetWidth - pagePadding * 2) / pageWidth,
            (targetHeight - pagePadding * 2) / pageHeight);
        var offsetX = (targetWidth - pageWidth * scale) / 2;
        var offsetY = (targetHeight - pageHeight * scale) / 2;

        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(
                Brushes.White,
                new Pen(Brushes.LightGray, 1),
                new Rect(0, 0, targetWidth, targetHeight));

            drawing.PushTransform(
                new MatrixTransform(
                    scale,
                    0,
                    0,
                    scale,
                    offsetX,
                    offsetY));

            foreach (var element in page.Elements)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var bounds = new Rect(
                    element.XPoints,
                    element.YPoints,
                    Math.Max(0.5, element.WidthPoints),
                    Math.Max(0.5, element.HeightPoints));

                if (element.IsImage)
                {
                    drawing.DrawRectangle(
                        Brushes.Gainsboro,
                        new Pen(Brushes.DarkGray, 0.8 / scale),
                        bounds);
                    continue;
                }

                if (element.IsTableRow)
                {
                    drawing.DrawRectangle(
                        null,
                        new Pen(Brushes.DarkGray, 0.65 / scale),
                        bounds);
                }

                var lineY = element.YPoints;
                for (var index = 0;
                     index < element.LineWidths.Count;
                     index++)
                {
                    var lineHeight = index < element.LineHeights.Count
                        ? element.LineHeights[index]
                        : 4;
                    var lineWidth = Math.Min(
                        element.WidthPoints,
                        Math.Max(
                            1,
                            element.LineWidths[index]));
                    var lineText = index < element.Lines.Count
                        ? element.Lines[index]
                        : string.Empty;
                    var lineX = element.XPoints +
                        (element.IsTableRow ? 3 : 0);
                    if (!element.IsTableRow)
                    {
                        lineX += element.Alignment switch
                        {
                            DocumentParagraphAlignment.Center =>
                                Math.Max(0, (element.WidthPoints - lineWidth) / 2),
                            DocumentParagraphAlignment.Right =>
                                Math.Max(0, element.WidthPoints - lineWidth),
                            _ => 0
                        };
                    }

                    if (lineText.Length > 0)
                    {
                        var formattedLine = new FormattedText(
                            lineText,
                            CultureInfo.CurrentCulture,
                            FlowDirection.LeftToRight,
                            new Typeface(
                                new FontFamily("Times New Roman"),
                                FontStyles.Normal,
                                FontWeights.Normal,
                                FontStretches.Normal),
                            12 / (72.0 / 96.0),
                            Brushes.DimGray,
                            1.0)
                        {
                            MaxTextWidth = Math.Max(
                                1,
                                lineWidth / (72.0 / 96.0)),
                            Trimming = TextTrimming.CharacterEllipsis
                        };

                        drawing.DrawText(
                            formattedLine,
                            new Point(
                                lineX,
                                lineY));
                    }
                    else
                    {
                        drawing.DrawRectangle(
                            new SolidColorBrush(
                                Color.FromArgb(150, 64, 64, 64)),
                            null,
                            new Rect(
                                element.XPoints + (element.IsTableRow ? 3 : 0),
                                lineY + Math.Max(0.5, lineHeight * 0.25),
                                Math.Max(1, lineWidth - (element.IsTableRow ? 6 : 0)),
                                Math.Max(0.7, Math.Min(2.2, lineHeight * 0.16))));
                    }

                    lineY += lineHeight;
                }
            }

            drawing.Pop();
        }

        cancellationToken.ThrowIfCancellationRequested();

        var bitmap = new RenderTargetBitmap(
            targetWidth,
            targetHeight,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        return bitmap;
    }

    private static Point TransformPagePreviewPoint(
        DocumentFixedImageRun image,
        double x,
        double y)
    {
        return new Point(
            image.TransformA * x +
            image.TransformC * y +
            image.TransformE,
            image.TransformB * x +
            image.TransformD * y +
            image.TransformF);
    }

    /// <summary>
    /// Кодирует frozen bitmap миниатюры в PNG для постоянного кэша.
    /// </summary>
    private static byte[] EncodePagePreview(
        BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(
            BitmapFrame.Create(bitmap));

        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Отменяет все ожидающие миниатюры либо запросы, страницы которых
    /// покинули актуальный диапазон видимости; при необходимости освобождает
    /// все BitmapSource, удерживаемые моделями элементов списка.
    /// </summary>
    private void CancelPagePreviewRequests(
        bool clearImages)
    {
        CancelPagePreviewVisibilityTimers();

        foreach (var cancellation in pendingPagePreviewRenders_.Values)
        {
            cancellation.Cancel();
        }

        if (clearImages)
        {
            foreach (var item in desiredPagePreviews_)
            {
                item.SetPreviewImage(null);
            }

            desiredPagePreviews_.Clear();
        }
    }

    /// <summary>
    /// Отменяет отдельную миниатюру и освобождает её изображение из памяти.
    /// Постоянный PNG-кэш на диске сохраняется.
    /// </summary>
    private void CancelPagePreviewRender(
        PagePreviewItem item)
    {
        RemovePagePreviewVisibilityTimer(item);

        if (pendingPagePreviewRenders_.TryGetValue(
                item,
                out var cancellation))
        {
            cancellation.Cancel();
        }
    }

    /// <summary>
    /// Останавливает планировщик миниатюр и отменяет все задачи
    /// при закрытии главного окна.
    /// </summary>
    private void MainWindow_OnClosed(
        object? sender,
        EventArgs e)
    {
        CancelPagePreviewRequests(
            clearImages: true);
    }

    private static T? FindVisualChild<T>(
        DependencyObject parent)
        where T : DependencyObject
    {
        for (var index = 0;
             index < VisualTreeHelper.GetChildrenCount(parent);
             index++)
        {
            var child = VisualTreeHelper.GetChild(
                parent,
                index);

            if (child is T target)
            {
                return target;
            }

            var nested = FindVisualChild<T>(child);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    private static IEnumerable<T> FindVisualChildren<T>(
        DependencyObject parent)
        where T : DependencyObject
    {
        for (var index = 0;
             index < VisualTreeHelper.GetChildrenCount(parent);
             index++)
        {
            var child = VisualTreeHelper.GetChild(
                parent,
                index);

            if (child is T target)
            {
                yield return target;
            }

            foreach (var nested in FindVisualChildren<T>(child))
            {
                yield return nested;
            }
        }
    }

    /// <summary>
    /// Создаёт версионированный путь постоянного PNG-кэша на основе
    /// абсолютного пути, размера и времени изменения документа, номера
    /// страницы и геометрии фиксированной страницы.
    /// </summary>
    private static string GetPagePreviewCachePath(
        string documentPath,
        DocumentFixedPage page)
    {
        var fullPath = Path.GetFullPath(documentPath);
        var documentInfo = new FileInfo(fullPath);
        var identity = string.Join(
            "|",
            "preview-v2",
            fullPath,
            documentInfo.Length,
            documentInfo.LastWriteTimeUtc.Ticks,
            page.PageNumber,
            page.WidthPoints.ToString("R", CultureInfo.InvariantCulture),
            page.HeightPoints.ToString("R", CultureInfo.InvariantCulture),
            page.ImageRuns.Count,
            page.TextRuns.Count);

        var hash = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(identity)));

        return Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "MYBOOK",
            "PagePreviews",
            hash + ".png");
    }

    /// <summary>
    /// Создаёт путь PNG-кэша потоковой страницы с идентификатором исходного
    /// DOCX и fingerprint рассчитанной постраничной геометрии.
    /// </summary>
    private static string GetPagePreviewCachePath(
        string documentPath,
        DocumentFlowPageLayout page)
    {
        var fullPath = Path.GetFullPath(documentPath);
        var documentInfo = new FileInfo(fullPath);
        var identity = string.Join(
            "|",
            "flow-preview-v1",
            fullPath,
            documentInfo.Length,
            documentInfo.LastWriteTimeUtc.Ticks,
            page.PageNumber,
            page.Fingerprint);

        var hash = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(identity)));

        return Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "MYBOOK",
            "PagePreviews",
            hash + ".png");
    }
}
