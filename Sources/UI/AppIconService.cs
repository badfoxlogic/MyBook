using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MYBOOK.UI;

/// <summary>
/// Загружает крупнейший доступный кадр Resources/app.ico
/// для отображения иконки приложения в окнах и панели NeoUI.
/// </summary>
internal static class AppIconService
{
    /// <summary>
    /// Возвращает замороженный BitmapFrame с максимальным разрешением
    /// из встроенного ICO-ресурса приложения.
    /// </summary>
    public static ImageSource Load()
    {
        var decoder = new IconBitmapDecoder(
            new Uri(
                "pack://application:,,,/MYBOOK;component/Resources/app.ico",
                UriKind.Absolute),
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        var frame = decoder.Frames
            .OrderByDescending(
                item => item.PixelWidth * item.PixelHeight)
            .FirstOrDefault()
            ?? throw new InvalidOperationException(
                "Application icon resource contains no image frames.");

        frame.Freeze();
        return frame;
    }
}
