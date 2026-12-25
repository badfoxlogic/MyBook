using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Book.Rendering;
using MYBOOK.Services;
using MYBOOK.UI;

namespace MYBOOK;

/// <summary>
/// Отображает настройки MYBOOK: пользовательские Windows file associations,
/// потоковую типографику, визуальные коррекции чтения и поведение истории
/// недавних документов и восстановления последнего документа при запуске.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppSettingsStore settingsStore_;
    private readonly AppSettings settings_;
    private bool loading_ = true;

    /// <summary>
    /// Инициализирует окно настроек из текущего AppSettings, создаёт
    /// переключатели форматов и типографики, загружает поведенческие параметры
    /// и отображает сохранённые значения без изменения открытых документов.
    /// </summary>
    internal SettingsWindow(
        AppSettingsStore settingsStore,
        AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(settings);

        settingsStore_ = settingsStore;
        settings_ = settings;
        settings_.ReadingTypography.Validate();

        InitializeComponent();

        Icon = AppIconService.Load();
        TitleBar.IconSource = Icon;

        var version =
            typeof(SettingsWindow).Assembly.GetName().Version
            ?? throw new InvalidOperationException(
                "MYBOOK assembly version is unavailable.");
        TitleBar.VersionText =
            $"{version.Major}.{version.Minor}.{version.Build}";

        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
        Activated += SettingsWindow_OnActivated;

        ApplyLocalization();
        ApplyBehaviorLocalization();
        BuildFileFormatControls();
        BuildReadingFontControls();
        LoadAssociations();
        LoadReadingTypography(
            settings_.ReadingTypography);
        LoadApplicationBehaviorSettings();
    }

    /// <summary>
    /// Обновляет отображение зарегистрированных форматов после возврата
    /// из системного окна приложений по умолчанию.
    /// </summary>
    private void SettingsWindow_OnActivated(
        object? sender,
        EventArgs e)
    {
        if (!loading_)
        {
            LoadAssociations();
        }
    }

    /// <summary>
    /// Отписывает окно настроек от событий изменения языка приложения.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        Activated -= SettingsWindow_OnActivated;
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
        base.OnClosed(e);
    }

    /// <summary>
    /// Обновляет локализованные подписи вкладок форматов и чтения,
    /// предварительного просмотра и кнопок без изменения выбранных значений.
    /// </summary>
    private void ApplyLocalization()
    {
        Title = LocalizationService.Text("settings");
        TitleBar.TitleText = LocalizationService.Text("settings");
        TitleBar.SubtitleText = LocalizationService.Text("app_name");
        TitleBar.CloseToolTip = LocalizationService.Text("tooltip_close");

        FileFormatsTab.Header = LocalizationService.Text("file_formats");
        FileFormatsDescriptionText.Text = LocalizationService.Text("file_formats_description");
        WindowsDefaultsButton.Content = LocalizationService.Text("windows_default_apps");

        ReadingTab.Header = LocalizationService.Text("reading_typography");
        ReadingDescriptionText.Text = LocalizationService.Text("reading_typography_description");
        ReadingFontLabelText.Text = LocalizationService.Text("reading_font_family");
        ReadingOverrideSourceFontFamilyCheckBox.Content =
            LocalizationService.Text("reading_override_source_font_family");
        ReadingFontSizeLabelText.Text = LocalizationService.Text("reading_font_size");
        ReadingOverrideSourceFontSizeCheckBox.Content =
            LocalizationService.Text("reading_override_source_font_size");
        ReadingOverrideSourceBoldCheckBox.Content =
            LocalizationService.Text("reading_override_source_bold");
        ReadingOverrideSourceItalicCheckBox.Content =
            LocalizationService.Text("reading_override_source_italic");
        ReadingTextColorLabelText.Text =
            LocalizationService.Text("reading_override_source_text_color");
        ReadingBackgroundColorLabelText.Text =
            LocalizationService.Text("reading_override_source_background_color");
        ReadingVisualAdjustmentsLabelText.Text =
            LocalizationService.Text("reading_visual_adjustments");
        ReadingTextAdjustmentsLabelText.Text =
            LocalizationService.Text("reading_text_adjustments");
        ReadingBackgroundAdjustmentsLabelText.Text =
            LocalizationService.Text("reading_background_adjustments");
        ReadingImageAdjustmentsLabelText.Text =
            LocalizationService.Text("reading_image_adjustments");
        ReadingTextBrightnessLabelText.Text =
            LocalizationService.Text("reading_adjustment_brightness");
        ReadingTextContrastLabelText.Text =
            LocalizationService.Text("reading_adjustment_contrast");
        ReadingTextSaturationLabelText.Text =
            LocalizationService.Text("reading_adjustment_saturation");
        ReadingBackgroundBrightnessLabelText.Text =
            LocalizationService.Text("reading_adjustment_brightness");
        ReadingBackgroundContrastLabelText.Text =
            LocalizationService.Text("reading_adjustment_contrast");
        ReadingBackgroundSaturationLabelText.Text =
            LocalizationService.Text("reading_adjustment_saturation");
        ReadingImageBrightnessLabelText.Text =
            LocalizationService.Text("reading_adjustment_brightness");
        ReadingImageContrastLabelText.Text =
            LocalizationService.Text("reading_adjustment_contrast");
        ReadingImageSaturationLabelText.Text =
            LocalizationService.Text("reading_adjustment_saturation");
        ReadingTargetsLabelText.Text =
            LocalizationService.Text("reading_typography_targets");
        ReadingApplyOverridesToBodyTextCheckBox.Content =
            LocalizationService.Text("reading_target_body_text");
        ReadingApplyOverridesToHeadingsCheckBox.Content =
            LocalizationService.Text("reading_target_headings");
        ReadingApplyOverridesToNotesAndCaptionsCheckBox.Content =
            LocalizationService.Text("reading_target_notes_captions");
        ReadingWidthLabelText.Text = LocalizationService.Text("reading_content_width");
        ReadingLineHeightLabelText.Text = LocalizationService.Text("reading_line_height");
        ReadingPreviewText.Text = LocalizationService.Text("reading_preview");
        ReadingResetButton.Content = LocalizationService.Text("reading_reset");
        ReadingApplyButton.Content = LocalizationService.Text("reading_apply");
    }

    /// <summary>
    /// Создаёт переключатели файловых ассоциаций из общего реестра форматов.
    /// </summary>
    private void BuildFileFormatControls()
    {
        FileFormatsPanel.Children.Clear();

        foreach (var format in SupportedFormatRegistry.All)
        {
            var checkBox = new CheckBox
            {
                Tag = format.Extension,
                Margin = new Thickness(0, 0, 0, 12),
                FontSize = 14,
                Content = $"{format.Extension} — {format.DisplayName}"
            };

            checkBox.Checked += AssociationCheckBox_OnChanged;
            checkBox.Unchecked += AssociationCheckBox_OnChanged;

            FileFormatsPanel.Children.Add(checkBox);
        }
    }

    /// <summary>
    /// Заполняет ComboBox только допустимыми системными семействами шрифтов
    /// из модели типографики. Каждый элемент хранит точное значение enum.
    /// </summary>
    private void BuildReadingFontControls()
    {
        ReadingFontComboBox.Items.Clear();

        foreach (var font in
                 Enum.GetValues<DocumentReadingFontFamily>())
        {
            ReadingFontComboBox.Items.Add(
                new ComboBoxItem
                {
                    Content = new DocumentReadingTypography
                    {
                        FontFamily = font
                    }.GetFontFamilyName(),
                    Tag = font
                });
        }
    }

    /// <summary>
    /// Считывает из реестра Windows регистрации форматов MYBOOK
    /// и отражает их в переключателях независимо от выбранного UserChoice.
    /// </summary>
    private void LoadAssociations()
    {
        loading_ = true;

        try
        {
            foreach (var child in FileFormatsPanel.Children)
            {
                if (child is not CheckBox checkBox ||
                    checkBox.Tag is not string extension)
                {
                    continue;
                }

                checkBox.IsChecked =
                    FileAssociationService.IsRegistered(
                        extension);
            }

            AssociationStatusText.Text =
                LocalizationService.Text(
                    "file_formats_status");
        }
        finally
        {
            loading_ = false;
        }
    }

    /// <summary>
    /// Отображает сохранённую или стандартную типографику в селекторе,
    /// переключателях overrides/target groups, color fields и layout sliders без сохранения изменений.
    /// </summary>
    private void LoadReadingTypography(
        DocumentReadingTypography typography)
    {
        ArgumentNullException.ThrowIfNull(typography);
        typography.Validate();

        loading_ = true;

        try
        {
            ComboBoxItem? selectedFont = null;

            foreach (var item in
                     ReadingFontComboBox.Items)
            {
                if (item is ComboBoxItem
                    {
                        Tag: DocumentReadingFontFamily family
                    } candidate &&
                    family == typography.FontFamily)
                {
                    selectedFont = candidate;
                    break;
                }
            }

            ReadingFontComboBox.SelectedItem =
                selectedFont
                ?? throw new InvalidOperationException(
                    "Reading font selection is not available.");

            ReadingFontSizeSlider.Value =
                typography.FontSizePixels;
            ReadingOverrideSourceFontFamilyCheckBox.IsChecked =
                typography.OverrideSourceFontFamily;
            ReadingOverrideSourceFontSizeCheckBox.IsChecked =
                typography.OverrideSourceFontSize;
            ReadingOverrideSourceBoldCheckBox.IsChecked =
                typography.OverrideSourceBold;
            ReadingOverrideSourceItalicCheckBox.IsChecked =
                typography.OverrideSourceItalic;
            ReadingTextColorTextBox.Text =
                typography.OverrideSourceTextColor ?? string.Empty;
            ReadingBackgroundColorTextBox.Text =
                typography.OverrideSourceBackgroundColor ?? string.Empty;
            ReadingApplyOverridesToBodyTextCheckBox.IsChecked =
                typography.ApplyOverridesToBodyText;
            ReadingApplyOverridesToHeadingsCheckBox.IsChecked =
                typography.ApplyOverridesToHeadings;
            ReadingApplyOverridesToNotesAndCaptionsCheckBox.IsChecked =
                typography.ApplyOverridesToNotesAndCaptions;
            ReadingWidthSlider.Value =
                typography.ContentWidthPixels;
            ReadingLineHeightSlider.Value =
                typography.LineHeightPercent;
            ReadingTextBrightnessSlider.Value =
                typography.TextBrightnessPercent;
            ReadingTextContrastSlider.Value =
                typography.TextContrastPercent;
            ReadingTextSaturationSlider.Value =
                typography.TextSaturationPercent;
            ReadingBackgroundBrightnessSlider.Value =
                typography.BackgroundBrightnessPercent;
            ReadingBackgroundContrastSlider.Value =
                typography.BackgroundContrastPercent;
            ReadingBackgroundSaturationSlider.Value =
                typography.BackgroundSaturationPercent;
            ReadingImageBrightnessSlider.Value =
                typography.ImageBrightnessPercent;
            ReadingImageContrastSlider.Value =
                typography.ImageContrastPercent;
            ReadingImageSaturationSlider.Value =
                typography.ImageSaturationPercent;
        }
        finally
        {
            loading_ = false;
        }

        UpdateReadingTypographyPreview();
    }

    /// <summary>
    /// Возвращает точные значения пользовательских элементов типографики
    /// и независимых source overrides, целевых групп и девяти визуальных
    /// коррекций без округления, ограничивающего fallback или подстановок.
    /// </summary>
    private DocumentReadingTypography ReadReadingTypography()
    {
        if (ReadingFontComboBox.SelectedItem is not ComboBoxItem
            {
                Tag: DocumentReadingFontFamily font
            })
        {
            throw new InvalidOperationException(
                "Reading font selection is invalid.");
        }

        var typography = new DocumentReadingTypography
        {
            FontFamily = font,
            FontSizePixels =
                checked((int)ReadingFontSizeSlider.Value),
            ContentWidthPixels =
                checked((int)ReadingWidthSlider.Value),
            LineHeightPercent =
                checked((int)ReadingLineHeightSlider.Value),
            OverrideSourceFontFamily =
                ReadingOverrideSourceFontFamilyCheckBox.IsChecked == true,
            OverrideSourceFontSize =
                ReadingOverrideSourceFontSizeCheckBox.IsChecked == true,
            OverrideSourceBold =
                ReadingOverrideSourceBoldCheckBox.IsChecked == true,
            OverrideSourceItalic =
                ReadingOverrideSourceItalicCheckBox.IsChecked == true,
            OverrideSourceTextColor =
                ReadingTextColorTextBox.Text.Length == 0
                    ? null
                    : ReadingTextColorTextBox.Text,
            OverrideSourceBackgroundColor =
                ReadingBackgroundColorTextBox.Text.Length == 0
                    ? null
                    : ReadingBackgroundColorTextBox.Text,
            ApplyOverridesToBodyText =
                ReadingApplyOverridesToBodyTextCheckBox.IsChecked == true,
            ApplyOverridesToHeadings =
                ReadingApplyOverridesToHeadingsCheckBox.IsChecked == true,
            ApplyOverridesToNotesAndCaptions =
                ReadingApplyOverridesToNotesAndCaptionsCheckBox.IsChecked == true,
            TextBrightnessPercent =
                checked((int)ReadingTextBrightnessSlider.Value),
            TextContrastPercent =
                checked((int)ReadingTextContrastSlider.Value),
            TextSaturationPercent =
                checked((int)ReadingTextSaturationSlider.Value),
            BackgroundBrightnessPercent =
                checked((int)ReadingBackgroundBrightnessSlider.Value),
            BackgroundContrastPercent =
                checked((int)ReadingBackgroundContrastSlider.Value),
            BackgroundSaturationPercent =
                checked((int)ReadingBackgroundSaturationSlider.Value),
            ImageBrightnessPercent =
                checked((int)ReadingImageBrightnessSlider.Value),
            ImageContrastPercent =
                checked((int)ReadingImageContrastSlider.Value),
            ImageSaturationPercent =
                checked((int)ReadingImageSaturationSlider.Value)
        };

        typography.Validate();
        return typography;
    }

    /// <summary>
    /// Отображает выбранную типографику, вычисленные цвета и девять значений
    /// визуальной коррекции в WPF preview без изменения открытого документа.
    /// </summary>
    private void UpdateReadingTypographyPreview()
    {
        if (loading_)
        {
            return;
        }

        DocumentReadingTypography typography;
        try
        {
            typography =
                ReadReadingTypography();
        }
        catch (InvalidDataException error)
        {
            ReadingStatusText.Text = error.Message;
            return;
        }

        ReadingFontSizeValueText.Text =
            $"{typography.FontSizePixels} px";
        ReadingWidthValueText.Text =
            $"{typography.ContentWidthPixels} px";
        ReadingLineHeightValueText.Text =
            $"{typography.LineHeightPercent}%";
        ReadingTextBrightnessValueText.Text =
            $"{typography.TextBrightnessPercent}%";
        ReadingTextContrastValueText.Text =
            $"{typography.TextContrastPercent}%";
        ReadingTextSaturationValueText.Text =
            $"{typography.TextSaturationPercent}%";
        ReadingBackgroundBrightnessValueText.Text =
            $"{typography.BackgroundBrightnessPercent}%";
        ReadingBackgroundContrastValueText.Text =
            $"{typography.BackgroundContrastPercent}%";
        ReadingBackgroundSaturationValueText.Text =
            $"{typography.BackgroundSaturationPercent}%";
        ReadingImageBrightnessValueText.Text =
            $"{typography.ImageBrightnessPercent}%";
        ReadingImageContrastValueText.Text =
            $"{typography.ImageContrastPercent}%";
        ReadingImageSaturationValueText.Text =
            $"{typography.ImageSaturationPercent}%";

        ReadingPreviewText.FontFamily =
            new FontFamily(
                typography.GetFontFamilyName());
        ReadingPreviewText.FontSize =
            typography.FontSizePixels;
        ReadingPreviewText.FontWeight =
            typography.OverrideSourceBold
                ? FontWeights.Bold
                : FontWeights.Normal;
        ReadingPreviewText.FontStyle =
            typography.OverrideSourceItalic
                ? FontStyles.Italic
                : FontStyles.Normal;
        var palette =
            ThemeService.CreateDocumentRenderTheme(settings_.Theme);
        ReadingPreviewText.Foreground =
            new SolidColorBrush(
                ParseHexColor(
                    typography.AdjustTextColor(
                        typography.OverrideSourceTextColor ?? palette.Text)));
        ReadingPreviewBorder.Background =
            new SolidColorBrush(
                ParseHexColor(
                    typography.AdjustBackgroundColor(
                        typography.OverrideSourceBackgroundColor ?? palette.Background)));
        ReadingPreviewText.LineHeight =
            typography.FontSizePixels *
            typography.LineHeightPercent / 100.0;

        ReadingStatusText.Text = string.Empty;
    }

    /// <summary>
    /// Преобразует проверенный RGB HEX цвет в WPF Color.
    /// </summary>
    private static Color ParseHexColor(string value)
    {
        return Color.FromRgb(
            Convert.ToByte(value.Substring(1, 2), 16),
            Convert.ToByte(value.Substring(3, 2), 16),
            Convert.ToByte(value.Substring(5, 2), 16));
    }

    /// <summary>
    /// Обновляет preview после ввода цвета и показывает validation error,
    /// пока значение не соответствует точному RGB HEX формату.
    /// </summary>
    private void ReadingTypography_OnColorLostFocus(
        object sender,
        RoutedEventArgs e)
    {
        if (loading_)
        {
            return;
        }

        try
        {
            UpdateReadingTypographyPreview();
        }
        catch (InvalidDataException error)
        {
            ReadingStatusText.Text = error.Message;
        }
    }

    /// <summary>
    /// Обновляет preview при выборе другого допустимого семейства шрифтов.
    /// </summary>
    private void ReadingTypography_OnSelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!loading_)
        {
            UpdateReadingTypographyPreview();
        }
    }

    /// <summary>
    /// Обновляет preview при изменении размера, ширины и межстрочного интервала.
    /// </summary>
    private void ReadingTypography_OnValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (!loading_)
        {
            UpdateReadingTypographyPreview();
        }
    }

    /// <summary>
    /// Обновляет preview при переключении принудительного применения
    /// выбранного семейства шрифта или размера ко всему тексту документа.
    /// </summary>
    private void ReadingTypography_OnChecked(
        object sender,
        RoutedEventArgs e)
    {
        if (!loading_)
        {
            UpdateReadingTypographyPreview();
        }
    }

    /// <summary>
    /// Показывает стандартные параметры чтения в форме и preview.
    /// Сохранённые настройки остаются неизменными до применения.
    /// </summary>
    private void ReadingResetButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        LoadReadingTypography(
            new DocumentReadingTypography());
        ReadingStatusText.Text =
            LocalizationService.Text(
                "reading_reset_preview");
    }

    /// <summary>
    /// Сохраняет validated reading typography в AppSettings и settings.json.
    /// При ошибке записи предыдущие настройки в памяти сохраняются;
    /// ошибка отображается пользователю в отдельном диалоге.
    /// </summary>
    private void ReadingApplyButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            var typography =
                ReadReadingTypography();
            var previous =
                settings_.ReadingTypography;

            settings_.ReadingTypography =
                typography;

            try
            {
                settingsStore_.Save(
                    settings_);
            }
            catch
            {
                settings_.ReadingTypography =
                    previous;
                throw;
            }

            ReadingStatusText.Text =
                LocalizationService.Text(
                    "reading_saved");
        }
        catch (Exception error)
        {
            MessageBox.Show(
                this,
                error.Message,
                LocalizationService.Text(
                    "reading_settings_error"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Регистрирует выбранный формат в MYBOOK или удаляет его регистрацию.
    /// При регистрации открывает Windows Default Apps, если для формата
    /// требуется выбрать MYBOOK приложением по умолчанию.
    /// </summary>
    private void AssociationCheckBox_OnChanged(
        object sender,
        RoutedEventArgs e)
    {
        if (loading_ ||
            sender is not CheckBox checkBox ||
            checkBox.Tag is not string extension)
        {
            return;
        }

        var requestedAssociation =
            checkBox.IsChecked == true;

        try
        {
            FileAssociationService.SetAssociated(
                extension,
                requestedAssociation);

            var requiresDefaultSelection =
                requestedAssociation &&
                !FileAssociationService.IsAssociated(
                    extension);

            LoadAssociations();

            AssociationStatusText.Text =
                LocalizationService.Text(
                    requiresDefaultSelection
                        ? "file_formats_enable_confirmation"
                        : !requestedAssociation
                            ? "file_formats_disable_confirmation"
                            : "file_formats_status");
        }
        catch (Exception error)
        {
            MessageBox.Show(
                this,
                error.Message,
                LocalizationService.Text(
                    "association_error"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            LoadAssociations();
        }
    }

    /// <summary>
    /// Переводит подписи всех вкладок настроек при смене языка интерфейса.
    /// </summary>
    private void LocalizationService_LanguageChanged(
        object? sender,
        EventArgs e)
    {
        ApplyLocalization();
        ApplyBehaviorLocalization();
    }

    /// <summary>
    /// Устанавливает локализованные подписи вкладки поведения приложения.
    /// </summary>
    private void ApplyBehaviorLocalization()
    {
        BehaviorTab.Header =
            LocalizationService.Text("application_behavior");
        BehaviorDescriptionText.Text =
            LocalizationService.Text("application_behavior_description");
        BehaviorRememberRecentDocumentsCheckBox.Content =
            LocalizationService.Text("behavior_remember_recent_documents");
        BehaviorOpenLastDocumentOnStartupCheckBox.Content =
            LocalizationService.Text("behavior_open_last_document_on_startup");
        BehaviorResetButton.Content =
            LocalizationService.Text("behavior_reset");
        BehaviorApplyButton.Content =
            LocalizationService.Text("behavior_apply");
    }

    /// <summary>
    /// Загружает настройки истории документов и восстановления запуска
    /// в элементы управления без сохранения или изменения AppSettings.
    /// </summary>
    private void LoadApplicationBehaviorSettings()
    {
        loading_ = true;
        try
        {
            BehaviorRememberRecentDocumentsCheckBox.IsChecked =
                settings_.RememberRecentDocuments;
            BehaviorOpenLastDocumentOnStartupCheckBox.IsChecked =
                settings_.OpenLastDocumentOnStartup;
        }
        finally
        {
            loading_ = false;
        }

        UpdateApplicationBehaviorControls();
        BehaviorStatusText.Text = string.Empty;
    }

    /// <summary>
    /// Согласует доступность восстановления запуска с сохранением истории.
    /// При отключённой истории восстановление запуска также снимается.
    /// </summary>
    private void UpdateApplicationBehaviorControls()
    {
        var rememberRecentDocuments =
            BehaviorRememberRecentDocumentsCheckBox.IsChecked == true;

        BehaviorOpenLastDocumentOnStartupCheckBox.IsEnabled =
            rememberRecentDocuments;

        if (!rememberRecentDocuments)
        {
            BehaviorOpenLastDocumentOnStartupCheckBox.IsChecked = false;
        }
    }

    /// <summary>
    /// Обновляет доступность настройки восстановления последнего документа
    /// при переключении сохранения истории недавних документов.
    /// </summary>
    private void BehaviorRememberRecentDocuments_OnChanged(
        object sender,
        RoutedEventArgs e)
    {
        if (!loading_)
        {
            UpdateApplicationBehaviorControls();
        }
    }

    /// <summary>
    /// Выбирает стандартное поведение приложения: история включена,
    /// автоматическое открытие документа при запуске выключено.
    /// Значения сохраняются только после нажатия Apply.
    /// </summary>
    private void BehaviorResetButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        BehaviorRememberRecentDocumentsCheckBox.IsChecked = true;
        BehaviorOpenLastDocumentOnStartupCheckBox.IsChecked = false;
        UpdateApplicationBehaviorControls();
        BehaviorStatusText.Text =
            LocalizationService.Text("behavior_reset_preview");
    }

    /// <summary>
    /// Сохраняет настройки истории и восстановления запуска атомарно через
    /// AppSettingsStore. Отключение истории очищает сохранённые пути; при
    /// ошибке записи предыдущие параметры и список документов восстанавливаются.
    /// </summary>
    private void BehaviorApplyButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        var rememberRecentDocuments =
            BehaviorRememberRecentDocumentsCheckBox.IsChecked == true;
        var openLastDocumentOnStartup =
            rememberRecentDocuments &&
            BehaviorOpenLastDocumentOnStartupCheckBox.IsChecked == true;

        var previousRememberRecentDocuments =
            settings_.RememberRecentDocuments;
        var previousOpenLastDocumentOnStartup =
            settings_.OpenLastDocumentOnStartup;
        var previousRecentDocuments =
            settings_.RecentDocuments;

        settings_.RememberRecentDocuments =
            rememberRecentDocuments;
        settings_.OpenLastDocumentOnStartup =
            openLastDocumentOnStartup;

        if (!rememberRecentDocuments)
        {
            settings_.RecentDocuments = new();
        }

        try
        {
            settingsStore_.Save(
                settings_);

            BehaviorStatusText.Text =
                LocalizationService.Text("behavior_saved");
        }
        catch (Exception error)
        {
            settings_.RememberRecentDocuments =
                previousRememberRecentDocuments;
            settings_.OpenLastDocumentOnStartup =
                previousOpenLastDocumentOnStartup;
            settings_.RecentDocuments =
                previousRecentDocuments;

            MessageBox.Show(
                this,
                error.Message,
                LocalizationService.Text("behavior_settings_error"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Открывает системную страницу Windows для защищённых ассоциаций UserChoice.
    /// </summary>
    private void WindowsDefaultsButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        FileAssociationService.OpenDefaultAppsSettings();
    }

    /// <summary>
    /// Закрывает окно настроек MYBOOK.
    /// </summary>
    private void CloseButton_OnClick(
        object sender,
        RoutedEventArgs e)
    {
        Close();
    }
}
