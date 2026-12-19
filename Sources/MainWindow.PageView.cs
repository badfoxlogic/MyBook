using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK;

/// <summary>
/// Управляет индивидуальными параметрами отображения книги.
/// Поворот и масштаб фиксированных страниц применяются к HTML-представлению,
/// параметры хранятся в записи позиции соответствующего документа.
/// </summary>
public partial class MainWindow
{
    private int pageRotationDegrees_;

    private bool HasFixedPages =>
        activeDocument_?.Blocks.Any(
            block => block is DocumentFixedPage) == true;

    /// <summary>
    /// Применяет локализованные подсказки к кнопкам поворота страниц.
    /// </summary>
    private void InitializePageViewControls()
    {
        var rotateCounterClockwiseHint =
            LocalizationService.Text("tooltip_rotate_counterclockwise");
        var rotateClockwiseHint =
            LocalizationService.Text("tooltip_rotate_clockwise");

        PageRotationCounterClockwiseButton.ToolTip =
            rotateCounterClockwiseHint;
        PageRotationClockwiseButton.ToolTip =
            rotateClockwiseHint;

        AutomationProperties.SetName(
            PageRotationCounterClockwiseButton,
            rotateCounterClockwiseHint);
        AutomationProperties.SetName(
            PageRotationClockwiseButton,
            rotateClockwiseHint);

        AutomationProperties.SetHelpText(
            PageRotationCounterClockwiseButton,
            rotateCounterClockwiseHint);
        AutomationProperties.SetHelpText(
            PageRotationClockwiseButton,
            rotateClockwiseHint);
    }

    /// <summary>
    /// Показывает команды поворота только для документов с фиксированными
    /// страницами, сохраняя общий набор инструментов для потоковых форматов.
    /// </summary>
    private void UpdatePageRotationControls(bool hasFixedPages)
    {
        var visibility = hasFixedPages
            ? Visibility.Visible
            : Visibility.Collapsed;

        PageRotationCounterClockwiseButton.Visibility = visibility;
        PageRotationClockwiseButton.Visibility = visibility;
        PageRotationSeparator.Visibility = visibility;
    }

    /// <summary>
    /// Применяет поворот страницы против часовой стрелки на 90 градусов.
    /// </summary>
    private async void PageRotationCounterClockwiseButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await RotatePagesAsync(-90);
    }

    /// <summary>
    /// Применяет поворот страницы по часовой стрелке на 90 градусов.
    /// </summary>
    private async void PageRotationClockwiseButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        await RotatePagesAsync(90);
    }

    /// <summary>
    /// Изменяет поворот всех фиксированных страниц документа и сохраняет
    /// значение в индивидуальных настройках открытой книги.
    /// </summary>
    private async Task RotatePagesAsync(int direction)
    {
        if (!HasFixedPages ||
            windowCloseStarted_ ||
            direction is not (-90 or 90))
        {
            return;
        }

        var previousRotation = pageRotationDegrees_;

        try
        {
            await PersistCurrentReadingPositionAsync();
            pageRotationDegrees_ =
                (pageRotationDegrees_ + direction + 360) % 360;
            await ApplyPageViewSettingsAsync();
            PersistCurrentViewSettings();
        }
        catch (Exception error)
        {
            pageRotationDegrees_ = previousRotation;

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
    }

    /// <summary>
    /// Применяет индивидуальный поворот и масштаб к загруженным фиксированным
    /// страницам без повторного декодирования исходных растров.
    /// </summary>
    private async Task ApplyPageViewSettingsAsync()
    {
        var core = Reader.CoreWebView2;
        if (core == null ||
            !readingPositionReady_ ||
            !HasFixedPages)
        {
            return;
        }

        var result = await core.ExecuteScriptAsync(
            DocumentPageViewScript.CreateSetViewSettingsScript(
                pageRotationDegrees_,
                zoomFactor_));

        if (result != "true")
        {
            throw new InvalidOperationException(
                "WebView2 did not confirm the page view settings.");
        }
    }

    /// <summary>
    /// Сохраняет поворот и масштаб активной книги, сохраняя остальные поля
    /// текущей позиции чтения. При ошибке возвращает предыдущую историю.
    /// </summary>
    private void PersistCurrentViewSettings()
    {
        var documentPath = readingDocumentPath_;
        if (documentPath == null)
        {
            return;
        }

        var previousPositions =
            settings_.ReadingPositions.ToList();

        if (!ReadingPositionService.RecordViewSettings(
                settings_,
                documentPath,
                pageRotationDegrees_,
                zoomFactor_))
        {
            return;
        }

        try
        {
            settingsStore_.Save(settings_);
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
    /// Применяет параметры книги после восстановления позиции чтения
    /// и установки JavaScript-обработчиков активного документа.
    /// </summary>
    private async Task RestorePageViewSettingsAsync(
        DocumentReadingPosition savedPosition)
    {
        pageRotationDegrees_ =
            savedPosition.PageRotationDegrees;
        zoomFactor_ =
            savedPosition.ZoomFactor;
        requestedZoomFactor_ = null;

        var targetWebViewZoom = HasFixedPages
            ? 1.0
            : zoomFactor_;

        if (readerInitialized_ &&
            Math.Abs(Reader.ZoomFactor - targetWebViewZoom) > 0.0001)
        {
            zoomAnimationUpdating_ = true;
            try
            {
                Reader.ZoomFactor = targetWebViewZoom;
            }
            finally
            {
                zoomAnimationUpdating_ = false;
            }
        }

        UpdateZoomControls();
        UpdatePageRotationControls(HasFixedPages);

        await ApplyPageViewSettingsAsync();
    }
}
