using System.Windows;
using System.Windows.Media.Imaging;
using MYBOOK.UI;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет выбор и загрузку кадра максимального разрешения
/// из встроенного ICO-ресурса приложения.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Проверяет, что сервис возвращает замороженный BitmapSource
    /// с разрешением 256×256 из встроенного ресурса MYBOOK.
    /// </summary>
    private static void TestApplicationIcon()
    {
        if (Application.Current == null)
        {
            _ = new Application();
        }

        var icon = AppIconService.Load();

        Assert(icon is BitmapSource frame &&
            frame.PixelWidth == 256 &&
            frame.PixelHeight == 256 &&
            frame.IsFrozen,
            "Application icon service must return the frozen 256x256 ICO frame.");
    }
}
