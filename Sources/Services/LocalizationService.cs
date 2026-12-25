using System;
using System.Collections.Generic;
using System.Globalization;

namespace MYBOOK.Services;

/// <summary>
/// Предоставляет русские и английские строки интерфейса
/// и поддерживает автоматический выбор языка по системной культуре.
/// </summary>
internal static class LocalizationService
{
    public const string AutomaticLanguage = "auto";
    public const string EnglishLanguage = "en";
    public const string RussianLanguage = "ru";

    private static readonly Dictionary<string, string> EnglishTexts = new()
    {
        { "app_name", "MYBOOK" },
        { "app_subtitle", "Document Reader" },
        { "open", "Open" },
        { "recent_documents", "Recent" },
        { "recent_documents_empty", "No recent documents" },
        { "clear_recent_documents", "Clear recent documents" },
        { "navigation", "Navigation" },
        { "reading_mode_page", "Page" },
        { "reading_mode_book", "Book" },
        { "reading_mode_scroll", "Scroll" },
        { "tooltip_reading_mode_page", "Show one page at a time" },
        { "tooltip_reading_mode_book", "Show two-page spreads" },
        { "tooltip_reading_mode_scroll", "Show all pages in continuous vertical scroll" },
        { "contents", "Contents" },
        { "pages", "Pages" },
        { "bookmarks", "Bookmarks" },
        { "add_bookmark", "Add bookmark" },
        { "tooltip_add_bookmark", "Save the current reading position as a bookmark" },
        { "bookmark_go", "Go to" },
        { "bookmark_remove", "Delete" },
        { "bookmarks_empty", "This document has no bookmarks." },
        { "bookmark_title", "{0} — page {1}" },
        { "bookmark_error", "Unable to manage bookmark" },
        { "webview2_runtime_missing", "MYBOOK requires the Microsoft Edge WebView2 Runtime. Install the Evergreen Runtime from https://developer.microsoft.com/microsoft-edge/webview2/ and restart MYBOOK." },
        { "page", "Page" },
        { "go", "Go" },
        { "page_number_error", "Page number must be between 1 and {0}." },
        { "tooltip_navigation", "Show / hide navigation" },
        { "tooltip_fullscreen", "Full screen reading mode (F11, F, Ctrl+F, Enter or middle click)" },
        { "tooltip_zoom_out", "Zoom out (Ctrl+- or Ctrl+mouse wheel)" },
        { "tooltip_zoom_reset", "Reset zoom to 100% (Ctrl+0)" },
        { "tooltip_zoom_in", "Zoom in (Ctrl++ or Ctrl+mouse wheel)" },
        { "tooltip_rotate_counterclockwise", "Rotate all pages 90° counter-clockwise" },
        { "tooltip_rotate_clockwise", "Rotate all pages 90° clockwise" },
        { "settings", "Settings" },
        { "file_formats", "File formats" },
        { "file_formats_description", "Choose the formats MYBOOK is registered to open. A check mark means MYBOOK is available for the file type, not necessarily selected as the Windows default. To change the default app, open Windows Default Apps and choose it for the file type." },
        { "file_formats_status", "The check marks show formats registered with MYBOOK. The default application is selected separately in Windows." },
        { "file_formats_enable_confirmation", "MYBOOK is registered. In Windows Default apps, open Choose default apps by file type, find this extension, and select MYBOOK." },
        { "file_formats_disable_confirmation", "MYBOOK registration has been removed for this format. Windows may retain its protected default-app choice; use Windows Default Apps to choose another application." },
        { "windows_default_apps", "Open Windows Default Apps" },
        { "reading_typography", "Reading" },
        { "reading_typography_description", "Choose base typography, source style overrides, and independent brightness, contrast and saturation for text, backgrounds and images. Visual adjustment values range from 0% to 200%; 100% is neutral. PDF/DjVu page geometry and source document data remain unchanged. Changes apply to the open book after closing Settings." },
        { "reading_font_family", "Base font" },
        { "reading_override_source_font_family", "Force the selected font across document text" },
        { "reading_font_size", "Font size" },
        { "reading_override_source_font_size", "Force the selected size across document text" },
        { "reading_override_source_bold", "Force bold text across the document" },
        { "reading_override_source_italic", "Force italic text across the document" },
        { "reading_override_source_text_color", "Text color override (#RRGGBB; empty keeps source colors)" },
        { "reading_override_source_background_color", "Background color override (#RRGGBB; empty keeps source colors)" },
        { "reading_typography_targets", "Apply all enabled overrides to:" },
        { "reading_target_body_text", "Body text and tables" },
        { "reading_target_headings", "Headings" },
        { "reading_target_notes_captions", "Notes, captions and supplementary blocks" },
        { "reading_visual_adjustments", "Brightness, contrast and saturation" },
        { "reading_text_adjustments", "Text" },
        { "reading_background_adjustments", "Background" },
        { "reading_image_adjustments", "Images" },
        { "reading_adjustment_brightness", "Brightness" },
        { "reading_adjustment_contrast", "Contrast" },
        { "reading_adjustment_saturation", "Saturation" },
        { "reading_content_width", "Reading column width" },
        { "reading_line_height", "Line spacing" },
        { "reading_preview", "The quick brown fox jumps over the lazy dog. Adjust the typography to make long passages comfortable to read." },
        { "reading_reset", "Defaults" },
        { "reading_apply", "Apply" },
        { "reading_saved", "Reading settings saved. Close Settings to apply them to the open book." },
        { "reading_reset_preview", "Defaults selected. Click Apply to save them." },
        { "reading_settings_error", "Unable to save reading settings" },
        { "application_behavior", "Behavior" },
        { "application_behavior_description", "Choose how MYBOOK handles recent documents and what it opens when started without a file argument. Disabling recent-document history clears the saved list." },
        { "behavior_remember_recent_documents", "Remember recently opened documents" },
        { "behavior_open_last_document_on_startup", "Reopen the most recently opened existing document when MYBOOK starts without a file argument" },
        { "behavior_reset", "Defaults" },
        { "behavior_apply", "Apply" },
        { "behavior_saved", "Application behavior settings saved." },
        { "behavior_reset_preview", "Defaults selected. Click Apply to save them." },
        { "behavior_settings_error", "Unable to save application behavior settings" },
        { "reading_position_error", "Unable to save reading position" },
        { "reading_position_close_without_save", "The latest reading position could not be saved. Close MYBOOK without saving it?" },
        { "book_not_selected", "Open a supported document to start reading." },
        { "system_language", "System language - {0}" },
        { "tooltip_language", "Interface language" },
        { "tooltip_theme", "Switch theme" },
        { "tooltip_close", "Close" },
        { "tooltip_minimize", "Minimize" },
        { "tooltip_maximize", "Maximize / restore" },
        { "open_error", "Unable to open document" },
        { "pdf_password_title", "PDF password" },
        { "pdf_password_prompt", "Enter the password for “{0}”." },
        { "pdf_password_wrong", "The password is incorrect. Try again or cancel." },
        { "cancel", "Cancel" },
        { "association_error", "Unable to change file association" },
        { "supported_documents", "Supported documents" }
    };

    private static readonly Dictionary<string, string> RussianTexts = new()
    {
        { "app_name", "MYBOOK" },
        { "app_subtitle", "Читалка документов" },
        { "open", "Открыть" },
        { "recent_documents", "Недавние" },
        { "recent_documents_empty", "Нет недавних документов" },
        { "clear_recent_documents", "Очистить недавние документы" },
        { "navigation", "Навигация" },
        { "reading_mode_page", "Страница" },
        { "reading_mode_book", "Книга" },
        { "reading_mode_scroll", "Прокрутка" },
        { "tooltip_reading_mode_page", "Показывать по одной странице" },
        { "tooltip_reading_mode_book", "Показывать разворот из двух страниц" },
        { "tooltip_reading_mode_scroll", "Показывать все страницы с непрерывной прокруткой" },
        { "contents", "Оглавление" },
        { "pages", "Страницы" },
        { "bookmarks", "Закладки" },
        { "add_bookmark", "Добавить закладку" },
        { "tooltip_add_bookmark", "Сохранить текущую позицию чтения как закладку" },
        { "bookmark_go", "Перейти" },
        { "bookmark_remove", "Удалить" },
        { "bookmarks_empty", "В этом документе пока нет закладок." },
        { "bookmark_title", "{0} — страница {1}" },
        { "bookmark_error", "Не удалось выполнить действие с закладкой" },
        { "webview2_runtime_missing", "Для работы MYBOOK необходим Microsoft Edge WebView2 Runtime. Установите Evergreen Runtime со страницы https://developer.microsoft.com/microsoft-edge/webview2/ и перезапустите MYBOOK." },
        { "page", "Страница" },
        { "go", "Перейти" },
        { "page_number_error", "Номер страницы должен быть от 1 до {0}." },
        { "tooltip_navigation", "Показать / скрыть навигацию" },
        { "tooltip_fullscreen", "Полноэкранный режим чтения (F11, F, Ctrl+F, Enter или средняя кнопка мыши)" },
        { "tooltip_zoom_out", "Уменьшить масштаб (Ctrl+- или Ctrl+колесо мыши)" },
        { "tooltip_zoom_reset", "Вернуть масштаб 100% (Ctrl+0)" },
        { "tooltip_zoom_in", "Увеличить масштаб (Ctrl++ или Ctrl+колесо мыши)" },
        { "tooltip_rotate_counterclockwise", "Повернуть все страницы на 90° против часовой стрелки" },
        { "tooltip_rotate_clockwise", "Повернуть все страницы на 90° по часовой стрелке" },
        { "settings", "Настройки" },
        { "file_formats", "Форматы файлов" },
        { "file_formats_description", "Выберите форматы, для которых MYBOOK будет зарегистрирован как приложение для открытия. Галочка означает, что MYBOOK доступен для этого типа файла, но не обязательно выбран в Windows по умолчанию. Для выбора приложения по умолчанию откройте настройки Windows и назначьте программу для нужного типа файла." },
        { "file_formats_status", "Галочки показывают форматы, зарегистрированные в MYBOOK. Приложение по умолчанию выбирается отдельно в настройках Windows." },
        { "file_formats_enable_confirmation", "MYBOOK зарегистрирован. В приложениях Windows по умолчанию откройте «Выбор стандартных приложений для типов файлов», найдите это расширение и выберите MYBOOK." },
        { "file_formats_disable_confirmation", "Регистрация MYBOOK для этого формата удалена. Windows может сохранить защищённый выбор приложения по умолчанию; при необходимости выберите другую программу через настройки приложений Windows по умолчанию." },
        { "windows_default_apps", "Открыть приложения по умолчанию Windows" },
        { "reading_typography", "Чтение" },
        { "reading_typography_description", "Настройте основную типографику и выборочные переопределения исходного оформления, а также независимые яркость, контраст и насыщенность текста, фона и изображений. Диапазон коррекции — от 0% до 200%, значение 100% нейтральное. Геометрия страниц PDF/DjVu и исходные данные документа сохраняются. Изменения применяются к открытой книге после закрытия настроек." },
        { "reading_font_family", "Основной шрифт" },
        { "reading_override_source_font_family", "Принудительно применять выбранный шрифт ко всему тексту документа" },
        { "reading_font_size", "Размер шрифта" },
        { "reading_override_source_font_size", "Принудительно применять выбранный размер ко всему тексту документа" },
        { "reading_override_source_bold", "Принудительно сделать весь текст полужирным" },
        { "reading_override_source_italic", "Принудительно сделать весь текст курсивным" },
        { "reading_override_source_text_color", "Цвет текста (#RRGGBB; пустое поле сохраняет исходные цвета)" },
        { "reading_override_source_background_color", "Цвет фона (#RRGGBB; пустое поле сохраняет исходные цвета)" },
        { "reading_typography_targets", "Применять все включённые переопределения к:" },
        { "reading_target_body_text", "Основной текст и таблицы" },
        { "reading_target_headings", "Заголовки" },
        { "reading_target_notes_captions", "Примечания, подписи и дополнительные блоки" },
        { "reading_visual_adjustments", "Яркость, контраст и насыщенность" },
        { "reading_text_adjustments", "Текст" },
        { "reading_background_adjustments", "Фон" },
        { "reading_image_adjustments", "Изображения" },
        { "reading_adjustment_brightness", "Яркость" },
        { "reading_adjustment_contrast", "Контраст" },
        { "reading_adjustment_saturation", "Насыщенность" },
        { "reading_content_width", "Ширина текстовой колонки" },
        { "reading_line_height", "Межстрочный интервал" },
        { "reading_preview", "Съешь ещё этих мягких французских булок, да выпей чаю. Удобная типографика помогает читать большие тексты." },
        { "reading_reset", "По умолчанию" },
        { "reading_apply", "Применить" },
        { "reading_saved", "Настройки чтения сохранены. Закройте окно, чтобы применить их к открытой книге." },
        { "reading_reset_preview", "Выбраны значения по умолчанию. Нажмите «Применить», чтобы сохранить их." },
        { "reading_settings_error", "Не удалось сохранить настройки чтения" },
        { "application_behavior", "Поведение" },
        { "application_behavior_description", "Настройте работу с недавними документами и открытие книги при запуске MYBOOK без пути к файлу. Отключение истории удаляет сохранённый список документов." },
        { "behavior_remember_recent_documents", "Сохранять список недавно открытых документов" },
        { "behavior_open_last_document_on_startup", "Открывать последний существующий документ при запуске MYBOOK без пути к файлу" },
        { "behavior_reset", "По умолчанию" },
        { "behavior_apply", "Применить" },
        { "behavior_saved", "Настройки поведения приложения сохранены." },
        { "behavior_reset_preview", "Выбраны значения по умолчанию. Нажмите «Применить», чтобы сохранить их." },
        { "behavior_settings_error", "Не удалось сохранить настройки поведения приложения" },
        { "reading_position_error", "Не удалось сохранить позицию чтения" },
        { "reading_position_close_without_save", "Не удалось сохранить последнюю позицию чтения. Закрыть MYBOOK без сохранения этой позиции?" },
        { "book_not_selected", "Откройте поддерживаемый документ, чтобы начать чтение." },
        { "system_language", "Системный язык - {0}" },
        { "tooltip_language", "Язык интерфейса" },
        { "tooltip_theme", "Сменить тему" },
        { "tooltip_close", "Закрыть" },
        { "tooltip_minimize", "Свернуть" },
        { "tooltip_maximize", "Развернуть / восстановить" },
        { "open_error", "Не удалось открыть документ" },
        { "pdf_password_title", "Пароль PDF" },
        { "pdf_password_prompt", "Введите пароль для «{0}»." },
        { "pdf_password_wrong", "Пароль неверен. Повторите ввод или отмените открытие." },
        { "cancel", "Отмена" },
        { "association_error", "Не удалось изменить привязку формата" },
        { "supported_documents", "Поддерживаемые документы" }
    };

    private static string selectedLanguage_ = AutomaticLanguage;

    public static event EventHandler? LanguageChanged;

    public static string SelectedLanguage => NormalizeLanguage(selectedLanguage_);
    public static string CurrentLanguage => ResolveLanguage(SelectedLanguage);
    public static string DetectedLanguage => GetSystemLanguage();
    public static bool IsAutomaticLanguageSelection =>
        string.Equals(SelectedLanguage, AutomaticLanguage, StringComparison.Ordinal);

    public static void Initialize(string language)
    {
        selectedLanguage_ = NormalizeLanguage(language);
    }

    public static void SelectLanguage(string language)
    {
        var normalized = NormalizeLanguage(language);
        if (string.Equals(selectedLanguage_, normalized, StringComparison.Ordinal))
        {
            return;
        }

        selectedLanguage_ = normalized;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string NormalizeLanguage(string language)
    {
        if (string.IsNullOrWhiteSpace(language) ||
            string.Equals(language, AutomaticLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return AutomaticLanguage;
        }

        if (string.Equals(language, RussianLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return RussianLanguage;
        }

        if (string.Equals(language, EnglishLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return EnglishLanguage;
        }

        return AutomaticLanguage;
    }

    public static string ResolveLanguage(string language)
    {
        var normalized = NormalizeLanguage(language);
        return string.Equals(normalized, AutomaticLanguage, StringComparison.Ordinal)
            ? GetSystemLanguage()
            : normalized;
    }

    public static bool IsRussianLanguage(string language)
    {
        return string.Equals(ResolveLanguage(language), RussianLanguage, StringComparison.Ordinal);
    }

    public static string Text(string key)
    {
        var dictionary = IsRussianLanguage(CurrentLanguage) ? RussianTexts : EnglishTexts;
        return dictionary.TryGetValue(key, out var value) ? value : key;
    }

    public static string LanguageDisplayName(string language)
    {
        return IsRussianLanguage(language) ? "Русский" : "English";
    }

    public static string SystemLanguageDisplayText()
    {
        return string.Format(Text("system_language"), LanguageDisplayName(DetectedLanguage));
    }

    private static string GetSystemLanguage()
    {
        return string.Equals(
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            RussianLanguage,
            StringComparison.OrdinalIgnoreCase)
            ? RussianLanguage
            : EnglishLanguage;
    }
}
