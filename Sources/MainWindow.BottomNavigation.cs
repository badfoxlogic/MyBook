using System;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using MYBOOK.Services;

namespace MYBOOK;

/// <summary>
/// Управляет нижней панелью навигации, виртуальной пагинацией потоковых документов
/// и переходами между страницами фиксированной и непрерывной вёрстки.
/// </summary>
public partial class MainWindow
{
    private int currentReadingPageNumber_ = 1;
    private int totalReadingPageCount_;

    /// <summary>
    /// Отображает текущую страницу и общее количество страниц, синхронизирует
    /// поле номера, боковую миниатюру и доступность кнопок перехода.
    /// </summary>
    private void UpdateBottomReadingNavigation(
        int currentPageNumber,
        int totalPageCount)
    {
        if (currentPageNumber < 1 || totalPageCount < 1 ||
            currentPageNumber > totalPageCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(currentPageNumber),
                "Reading navigation page numbers must fit the document page range.");
        }

        var pageChanged =
            currentReadingPageNumber_ != currentPageNumber ||
            totalReadingPageCount_ != totalPageCount;

        currentReadingPageNumber_ = currentPageNumber;
        totalReadingPageCount_ = totalPageCount;

        ReaderBottomPanel.Visibility = Visibility.Visible;

        if (!BottomPageNumberTextBox.IsKeyboardFocusWithin)
        {
            BottomPageNumberTextBox.Text =
                currentPageNumber.ToString(CultureInfo.InvariantCulture);
        }

        BottomPageCountTextBlock.Text =
            "/ " + totalPageCount.ToString(CultureInfo.InvariantCulture);

        FirstPageButton.IsEnabled =
            readingPositionReady_ && currentPageNumber > 1;
        PreviousPageButton.IsEnabled =
            readingPositionReady_ && currentPageNumber > 1;
        NextPageButton.IsEnabled =
            readingPositionReady_ && currentPageNumber < totalPageCount;
        LastPageButton.IsEnabled =
            readingPositionReady_ && currentPageNumber < totalPageCount;

        if (!PageNumberTextBox.IsKeyboardFocusWithin)
        {
            PageNumberTextBox.Text =
                currentPageNumber.ToString(CultureInfo.InvariantCulture);
        }

        if (pageChanged &&
            PagePreviewList.Items.Count == totalPageCount &&
            currentPageNumber <= PagePreviewList.Items.Count &&
            PagePreviewList.SelectedIndex != currentPageNumber - 1 &&
            PagePreviewList.Items[currentPageNumber - 1] is PagePreviewItem item)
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
    }

    /// <summary>
    /// Переходит к указанной странице через контроллер чтения WebView2.
    /// Для потоковых документов номер страницы соответствует экранной области
    /// текущей высоты viewport.
    /// </summary>
    private async Task NavigateToReadingPageAsync(
        int pageNumber)
    {
        if (!readingPositionReady_ ||
            Reader.CoreWebView2 is not { } core ||
            pageNumber < 1 ||
            pageNumber > totalReadingPageCount_)
        {
            return;
        }

        await PersistCurrentReadingPositionAsync();

        var jsonPageNumber = JsonSerializer.Serialize(pageNumber);
        var result = await core.ExecuteScriptAsync(
            $"window.__mybookReadingPosition?.goToPage({jsonPageNumber}) === true");

        if (result != "true")
        {
            throw new InvalidOperationException(
                $"WebView2 did not navigate to reading page {pageNumber}.");
        }
    }

    /// <summary>
    /// Выполняет переход по кнопкам панели и отображает ошибку навигации.
    /// </summary>
    private async Task NavigateBottomPageSafelyAsync(
        int pageNumber)
    {
        try
        {
            await NavigateToReadingPageAsync(pageNumber);
        }
        catch (Exception error)
        {
            ShowReadingPositionError(error);
        }
    }

    /// <summary>
    /// Проверяет введённый номер страницы и выполняет переход из нижней панели.
    /// </summary>
    private async Task GoToBottomPageFromInputAsync()
    {
        if (!int.TryParse(
                BottomPageNumberTextBox.Text,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var pageNumber) ||
            pageNumber < 1 ||
            pageNumber > totalReadingPageCount_)
        {
            MessageBox.Show(
                this,
                string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationService.Text("page_number_error"),
                    totalReadingPageCount_),
                LocalizationService.Text("navigation"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            BottomPageNumberTextBox.Focus();
            BottomPageNumberTextBox.SelectAll();
            return;
        }

        await NavigateBottomPageSafelyAsync(pageNumber);
    }

    /// <summary>
    /// Обновляет сведения о виртуальных и фиксированных страницах после изменения
    /// масштаба или размеров WebView2.
    /// </summary>
    private async Task RefreshReadingNavigationAsync()
    {
        if (!readingPositionReady_ ||
            Reader.CoreWebView2 is not { } core)
        {
            return;
        }

        var result = await core.ExecuteScriptAsync(
            "window.__mybookReadingPosition?.refresh?.() === true");

        if (result != "true")
        {
            throw new InvalidOperationException(
                "WebView2 did not refresh the reading navigation state.");
        }
    }

    /// <summary>
    /// Переводит чтение к первой странице документа.
    /// </summary>
    private async void FirstPageButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await NavigateBottomPageSafelyAsync(1);
    }

    /// <summary>
    /// Переводит чтение на одну страницу назад.
    /// </summary>
    private async void PreviousPageButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await NavigateBottomPageSafelyAsync(
            currentReadingPageNumber_ - 1);
    }

    /// <summary>
    /// Переводит чтение на одну страницу вперёд.
    /// </summary>
    private async void NextPageButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await NavigateBottomPageSafelyAsync(
            currentReadingPageNumber_ + 1);
    }

    /// <summary>
    /// Переводит чтение к последней странице документа.
    /// </summary>
    private async void LastPageButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await NavigateBottomPageSafelyAsync(
            totalReadingPageCount_);
    }

    /// <summary>
    /// Обрабатывает Enter в поле номера страницы нижней панели.
    /// </summary>
    private async void BottomPageNumberTextBox_OnKeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await GoToBottomPageFromInputAsync();
    }
}
