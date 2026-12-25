using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK;

/// <summary>
/// Управляет закладками активного документа: сохраняет текущий якорь чтения,
/// показывает закладки в панели навигации и восстанавливает выбранную позицию.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Загружает закладки активного документа и обновляет доступность
    /// команд создания, перехода и удаления.
    /// </summary>
    private void RefreshBookmarks()
    {
        var path =
            readingDocumentPath_;
        var bookmarks =
            path == null
                ? Array.Empty<DocumentBookmark>()
                : BookmarkService.GetForDocument(
                    settings_,
                    path);

        BookmarksList.ItemsSource =
            bookmarks;
        BookmarksEmptyTextBlock.Visibility =
            bookmarks.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        AddBookmarkButton.IsEnabled =
            path != null && readingPositionReady_;
        BookmarksModeButton.IsEnabled =
            path != null && readingPositionReady_;
        GoToBookmarkButton.IsEnabled = false;
        DeleteBookmarkButton.IsEnabled = false;
    }

    /// <summary>
    /// Сохраняет закладку текущей позиции документа вместе с режимом
    /// отображения, поворотом и масштабом, затем открывает список закладок.
    /// </summary>
    private async void AddBookmarkButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            var capture =
                await CaptureCurrentReadingPositionAsync();
            if (capture is not { } value ||
                !readingPositionReady_ ||
                readingDocumentPath_ != value.DocumentPath)
            {
                return;
            }

            var snapshot =
                value.Position;
            var position = new DocumentReadingPosition
            {
                DocumentPath = value.DocumentPath,
                ScrollTopPixels = snapshot.ScrollTopPixels,
                PageNumber = snapshot.PageNumber,
                PageOffsetRatio = snapshot.PageOffsetRatio,
                TextBlockIndex = snapshot.TextBlockIndex,
                TextOffset = snapshot.TextOffset,
                TextElementPath = snapshot.TextElementPath,
                TextElementOffsetX = snapshot.TextElementOffsetX,
                TextElementOffsetY = snapshot.TextElementOffsetY,
                ViewMode = snapshot.ViewMode,
                PageRotationDegrees = pageRotationDegrees_,
                ZoomFactor = zoomFactor_
            };
            var title = string.Format(
                CultureInfo.CurrentCulture,
                LocalizationService.Text("bookmark_title"),
                Path.GetFileNameWithoutExtension(value.DocumentPath),
                snapshot.CurrentPageNumber);

            var previousBookmarks =
                settings_.Bookmarks.ToList();

            try
            {
                BookmarkService.Add(
                    settings_,
                    title,
                    position);
                settingsStore_.Save(
                    settings_);
            }
            catch
            {
                settings_.Bookmarks =
                    previousBookmarks;
                throw;
            }

            RefreshBookmarks();
            SetNavigationMode(
                NavigationMode.Bookmarks);
            SetNavigationPanelVisibility(true);
        }
        catch (Exception error)
        {
            ShowBookmarkError(error);
        }
    }

    /// <summary>
    /// Обновляет доступность перехода и удаления при выборе закладки.
    /// </summary>
    private void BookmarksList_OnSelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        var selected =
            readingPositionReady_ &&
            BookmarksList.SelectedItem is DocumentBookmark;

        GoToBookmarkButton.IsEnabled =
            selected;
        DeleteBookmarkButton.IsEnabled =
            selected;
    }

    /// <summary>
    /// Переходит к сохранённой позиции выбранной закладки.
    /// </summary>
    private async void GoToBookmarkButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        if (BookmarksList.SelectedItem is not DocumentBookmark bookmark)
        {
            return;
        }

        await NavigateToBookmarkSafelyAsync(
            bookmark);
    }

    /// <summary>
    /// Удаляет выбранную закладку из настроек и сохраняет новый список.
    /// При ошибке записи возвращает исходный список в памяти.
    /// </summary>
    private void DeleteBookmarkButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        if (BookmarksList.SelectedItem is not DocumentBookmark bookmark)
        {
            return;
        }

        var previousBookmarks =
            settings_.Bookmarks.ToList();

        try
        {
            if (!BookmarkService.Remove(
                    settings_,
                    bookmark.Id))
            {
                return;
            }

            settingsStore_.Save(
                settings_);
            RefreshBookmarks();
        }
        catch (Exception error)
        {
            settings_.Bookmarks =
                previousBookmarks;
            ShowBookmarkError(error);
        }
    }

    /// <summary>
    /// Восстанавливает позицию закладки после применения сохранённых
    /// параметров страницы. Результат WebView2 принимается только для
    /// исходного документа, GUID сеанса и NavigationId.
    /// </summary>
    private async Task NavigateToBookmarkAsync(
        DocumentBookmark bookmark)
    {
        var path =
            readingDocumentPath_;
        var token =
            readingDocumentToken_;
        var navigationId =
            readingNavigationId_;
        var core =
            Reader.CoreWebView2;

        if (!readingPositionReady_ ||
            path == null ||
            token == null ||
            navigationId == null ||
            core == null)
        {
            return;
        }

        if (!string.Equals(
                path,
                bookmark.Position.DocumentPath,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Закладка относится к другому документу.");
        }

        await RestorePageViewSettingsAsync(
            bookmark.Position);

        if (!IsCurrentReadingNavigation(
                path,
                token,
                navigationId.Value,
                core))
        {
            return;
        }

        var snapshot = new DocumentReadingPositionSnapshot(
            bookmark.Position.ScrollTopPixels,
            bookmark.Position.PageNumber,
            bookmark.Position.PageOffsetRatio,
            bookmark.Position.TextBlockIndex,
            bookmark.Position.TextOffset,
            bookmark.Position.TextElementPath,
            bookmark.Position.TextElementOffsetX,
            bookmark.Position.TextElementOffsetY,
            bookmark.Position.ViewMode);
        var result = await core.ExecuteScriptAsync(
            DocumentReadingPositionScript.CreateRestorePositionScript(
                snapshot));

        if (!IsCurrentReadingNavigation(
                path,
                token,
                navigationId.Value,
                core))
        {
            return;
        }

        if (result != "true")
        {
            throw new InvalidOperationException(
                "WebView2 не смог восстановить позицию выбранной закладки.");
        }

        var capture =
            await CaptureCurrentReadingPositionAsync();

        if (capture is not { } value ||
            value.DocumentPath != path ||
            !IsCurrentReadingNavigation(
                path,
                token,
                navigationId.Value,
                core))
        {
            return;
        }

        var hasFixedPages =
            activeDocument_?.Blocks
                .OfType<DocumentFixedPage>()
                .Any() == true;

        UpdateReadingViewModeControls(
            hasFixedPages,
            value.Position.ViewMode);
        UpdateBottomReadingNavigation(
            value.Position.CurrentPageNumber,
            value.Position.TotalPageCount);
        StoreReadingPosition(
            path,
            value.Position);
    }

    /// <summary>
    /// Выполняет переход по закладке и показывает ошибку восстановления
    /// позиции в локализованном диалоге.
    /// </summary>
    private async Task NavigateToBookmarkSafelyAsync(
        DocumentBookmark bookmark)
    {
        try
        {
            await NavigateToBookmarkAsync(
                bookmark);
        }
        catch (Exception error)
        {
            ShowBookmarkError(error);
        }
    }

    /// <summary>
    /// Показывает локализованную ошибку создания, удаления или перехода
    /// по закладке активного документа.
    /// </summary>
    private void ShowBookmarkError(
        Exception error)
    {
        if (windowCloseStarted_)
        {
            return;
        }

        MessageBox.Show(
            this,
            error.Message,
            LocalizationService.Text("bookmark_error"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
