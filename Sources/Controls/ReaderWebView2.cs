using System;
using System.Reflection;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MYBOOK.Controls;

/// <summary>
/// Предоставляет WebView2 для чтения документов и передаёт владельцу окна
/// запрос повторного рендеринга видимых страниц по клавише F5.
/// </summary>
public sealed class ReaderWebView2 : WebView2
{
    private CoreWebView2Controller? coreWebView2Controller_;

    /// <summary>
    /// Возникает при нажатии F5 без модификаторов, пока WebView2 имеет фокус.
    /// </summary>
    public event EventHandler? RefreshVisiblePagesRequested;

    /// <summary>
    /// Создаёт контрол чтения и подключает обработчик инициализации WebView2.
    /// </summary>
    public ReaderWebView2()
    {
        CoreWebView2InitializationCompleted +=
            Reader_OnCoreWebView2InitializationCompleted;
    }

    /// <summary>
    /// Снимает обработчик F5 с контроллера WebView2 и освобождает ссылку
    /// на контроллер перед закрытием окна чтения.
    /// </summary>
    public void UnregisterAcceleratorKeyHandler()
    {
        CoreWebView2InitializationCompleted -=
            Reader_OnCoreWebView2InitializationCompleted;

        if (coreWebView2Controller_ == null)
        {
            return;
        }

        coreWebView2Controller_.AcceleratorKeyPressed -=
            Reader_OnAcceleratorKeyPressed;
        coreWebView2Controller_ = null;
    }

    /// <summary>
    /// Получает контроллер, созданный WPF WebView2, и подключает обработчик
    /// аппаратных клавиатурных сочетаний, поступающих из окна браузера.
    /// </summary>
    private void Reader_OnCoreWebView2InitializationCompleted(
        object? sender,
        CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            return;
        }

        var webView2BaseField = typeof(WebView2).GetField(
            "m_webview2Base",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "WebView2 WPF base control field is unavailable.");

        var webView2Base = webView2BaseField.GetValue(this)
            ?? throw new InvalidOperationException(
                "WebView2 WPF base control is unavailable.");

        var controllerProperty = webView2Base.GetType().GetProperty(
            "CoreWebView2Controller",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "WebView2 WPF controller property is unavailable.");

        coreWebView2Controller_ =
            controllerProperty.GetValue(webView2Base) as CoreWebView2Controller
            ?? throw new InvalidOperationException(
                "WebView2 WPF controller is unavailable.");

        coreWebView2Controller_.AcceleratorKeyPressed +=
            Reader_OnAcceleratorKeyPressed;
    }

    /// <summary>
    /// Перехватывает F5 до браузерной перезагрузки и передаёт владельцу окна
    /// запрос повторного рендеринга видимых фиксированных страниц.
    /// </summary>
    private void Reader_OnAcceleratorKeyPressed(
        object? sender,
        CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown ||
            e.VirtualKey != (uint)KeyInterop.VirtualKeyFromKey(Key.F5) ||
            Keyboard.Modifiers != ModifierKeys.None ||
            (e.KeyEventLParam & 0x40000000) != 0)
        {
            return;
        }

        e.Handled = true;

        Dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(() =>
                RefreshVisiblePagesRequested?.Invoke(
                    this,
                    EventArgs.Empty)));
    }
}
