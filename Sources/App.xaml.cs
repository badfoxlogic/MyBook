using System;
using System.IO;
using System.Windows;
using Book.Diagnostics;
using MYBOOK.Services;
using MYBOOK.UI;

namespace MYBOOK;

/// <summary>
/// Представляет приложение MYBOOK, обрабатывает служебные команды файловых
/// ассоциаций, синхронизирует пути зарегистрированных форматов в Release,
/// загружает настройки и открывает документ из аргументов запуска либо истории.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Обрабатывает служебные команды ассоциаций, синхронизирует пути ProgID
    /// в Release, загружает настройки и открывает документ из аргументов запуска либо истории.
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

        if (e.Args.Length == 1 &&
            string.Equals(
                e.Args[0],
                FileAssociationService.UserAssociationPathRepairArgument,
                StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                FileAssociationService.RepairUserRegisteredPaths();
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
#if !DEBUG
            FileAssociationService.RepairRegisteredPaths();
#endif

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

            var bookPath = !string.IsNullOrWhiteSpace(documentArgument)
                ? Path.GetFullPath(documentArgument)
                : settings.OpenLastDocumentOnStartup &&
                  settings.RememberRecentDocuments
                    ? settings.RecentDocuments?.FirstOrDefault(File.Exists)
                    : null;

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
