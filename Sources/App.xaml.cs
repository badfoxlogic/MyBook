using System;
using System.IO;
using System.Windows;
using Book.Diagnostics;
using MYBOOK.Services;
using MYBOOK.UI;

namespace MYBOOK;

/// <summary>
/// Представляет приложение MYBOOK, синхронизирует пути зарегистрированных
/// файловых ассоциаций с расположением исполняемого файла, загружает настройки,
/// включает opt-in parser trace и создаёт главное окно с выбранными языком и темой.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Синхронизирует пути файловых ассоциаций с текущим MYBOOK.exe,
    /// обрабатывает служебные команды регистрации, загружает настройки,
    /// применяет локализацию и тему и открывает переданный документ.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length == 3 &&
            string.Equals(
                e.Args[0],
                "--register-machine-association",
                StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var associated =
                    string.Equals(
                        e.Args[2],
                        "enable",
                        StringComparison.OrdinalIgnoreCase);

                if (!associated &&
                    !string.Equals(
                        e.Args[2],
                        "disable",
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        "Machine association command expects enable or disable.");
                }

                FileAssociationService.ApplyMachineAssociation(
                    e.Args[1],
                    associated);

                Shutdown(0);
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    error.Message,
                    "MYBOOK",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                Shutdown(1);
            }

            return;
        }

        if (e.Args.Length == 1 &&
            string.Equals(
                e.Args[0],
                FileAssociationService.MachineAssociationPathRepairArgument,
                StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                FileAssociationService.ApplyMachineAssociationPathRepair();
                Shutdown(0);
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    error.Message,
                    "MYBOOK",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                Shutdown(1);
            }

            return;
        }

        try
        {
            FileAssociationService.RepairRegisteredPaths();

            var settingsStore = new AppSettingsStore();
            var settings = settingsStore.Load();

            LocalizationService.Initialize(settings.Language);
            ThemeService.Apply(this, settings.Theme);

            var parserTraceEnabled = e.Args.Any(argument =>
                string.Equals(
                    argument,
                    "--parser-trace",
                    StringComparison.OrdinalIgnoreCase));

            ParserTrace.Configure(
                parserTraceEnabled,
                "MYBOOK");

            var documentArgument = e.Args.FirstOrDefault(argument =>
                !string.Equals(
                    argument,
                    "--parser-trace",
                    StringComparison.OrdinalIgnoreCase));

            var bookPath = string.IsNullOrWhiteSpace(documentArgument)
                ? null
                : Path.GetFullPath(documentArgument);

            var window = new MainWindow(
                settingsStore,
                settings,
                bookPath);

            MainWindow = window;
            window.Show();
        }
        catch (Exception error)
        {
            MessageBox.Show(
                error.Message,
                "MYBOOK",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(1);
        }
    }
}
