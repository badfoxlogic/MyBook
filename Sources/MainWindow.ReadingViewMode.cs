using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Book.Rendering;

namespace MYBOOK;

/// <summary>
/// Управляет переключением между постраничным, книжным и непрерывным
/// режимами отображения документов с фиксированными страницами.
/// </summary>
public partial class MainWindow
{
    private bool readingViewModeAvailable_;
    private string readingViewMode_ = "scroll";

    /// <summary>
    /// Обновляет доступность кнопок режимов чтения и визуально выделяет
    /// режим, сохранённый для текущего документа.
    /// </summary>
    private void UpdateReadingViewModeControls(
        bool available,
        string viewMode)
    {
        if (viewMode is not ("scroll" or "page" or "book"))
        {
            throw new InvalidOperationException(
                "Unknown document reading view mode.");
        }

        readingViewModeAvailable_ = available;
        readingViewMode_ = viewMode;

        PageReadingModeButton.Visibility = Visibility.Visible;
        BookReadingModeButton.Visibility = Visibility.Visible;
        ScrollReadingModeButton.Visibility = Visibility.Visible;

        PageReadingModeButton.IsEnabled =
            readingPositionReady_ && available;
        BookReadingModeButton.IsEnabled =
            readingPositionReady_ && available;
        ScrollReadingModeButton.IsEnabled = readingPositionReady_;

        PageReadingModeButton.FontWeight =
            viewMode == "page"
                ? FontWeights.SemiBold
                : FontWeights.Normal;
        BookReadingModeButton.FontWeight =
            viewMode == "book"
                ? FontWeights.SemiBold
                : FontWeights.Normal;
        ScrollReadingModeButton.FontWeight =
            viewMode == "scroll"
                ? FontWeights.SemiBold
                : FontWeights.Normal;
    }

    /// <summary>
    /// Переключает HTML-документ в указанный режим, сохраняя якорь текущей
    /// страницы и её относительное смещение. Новый режим сохраняется в
    /// индивидуальной позиции исходной книги.
    /// </summary>
    private async Task SetReadingViewModeAsync(
        string viewMode)
    {
        if ((!readingViewModeAvailable_ && viewMode != "scroll") ||
            viewMode is not ("scroll" or "page" or "book") ||
            viewMode == readingViewMode_ ||
            !readingPositionReady_ ||
            Reader.CoreWebView2 is not { } core)
        {
            return;
        }

        await PersistCurrentReadingPositionAsync();

        var jsonMode =
            JsonSerializer.Serialize(viewMode);
        var result = await core.ExecuteScriptAsync(
            $"window.__mybookReadingPosition?.setViewMode({jsonMode}) === true");

        if (result != "true")
        {
            throw new InvalidOperationException(
                "WebView2 не подтвердил переключение режима чтения.");
        }

        readingViewMode_ = viewMode;
        UpdateReadingViewModeControls(
            readingViewModeAvailable_,
            readingViewMode_);

        var captured = await core.ExecuteScriptAsync(
            DocumentReadingPositionScript.CaptureScript);
        var position =
            DocumentReadingPositionScript.ParseCapturedReadingPosition(
                captured);

        UpdateBottomReadingNavigation(
            position.CurrentPageNumber,
            position.TotalPageCount);

        if (readingDocumentPath_ is { } path)
        {
            StoreReadingPosition(
                path,
                position);
        }
    }

    /// <summary>
    /// Включает отображение одной фиксированной страницы и сохраняет
    /// текущую страницу с её относительным вертикальным смещением.
    /// </summary>
    private async void PageReadingModeButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await SetReadingViewModeAsync("page");
        }
        catch (Exception error)
        {
            ShowReadingPositionError(error);
        }
    }

    /// <summary>
    /// Включает отображение книжного разворота и сохраняет текущий
    /// разворот с относительным смещением активной страницы.
    /// </summary>
    private async void BookReadingModeButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await SetReadingViewModeAsync("book");
        }
        catch (Exception error)
        {
            ShowReadingPositionError(error);
        }
    }

    /// <summary>
    /// Включает непрерывную вертикальную прокрутку фиксированных страниц
    /// и сохраняет текущую страницу с её относительным смещением.
    /// </summary>
    private async void ScrollReadingModeButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await SetReadingViewModeAsync("scroll");
        }
        catch (Exception error)
        {
            ShowReadingPositionError(error);
        }
    }
}
