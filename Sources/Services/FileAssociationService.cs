using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace MYBOOK.Services;

/// <summary>
/// Регистрирует поддерживаемые форматы MYBOOK в системном каталоге приложений
/// Windows, определяет эффективный обработчик расширения и открывает системный
/// интерфейс для подтверждения защищённых ассоциаций UserChoice.
/// </summary>
internal static class FileAssociationService
{
    internal const string MachineAssociationPathRepairArgument =
        "--repair-machine-association-paths";
    internal const string UserAssociationPathRepairArgument =
        "--repair-user-association-paths";

    private const string RegisteredApplicationName = "MYBOOK";
    private const string CapabilitiesPath = @"Software\MYBOOK\Capabilities";
    private const uint AssociationFlagsIgnoreUnknown = 0x00000400;
    private const uint AssociationStringProgId = 20;

    /// <summary>
    /// Синхронизирует команды открытия и пути иконок зарегистрированных
    /// форматов MYBOOK с расположением запущенного исполняемого файла.
    /// Пользовательский реестр обновляется напрямую, машинный — с повышением UAC.
    /// </summary>
    public static void RepairRegisteredPaths()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        var changed = false;

        using (var user = RegistryKey.OpenBaseKey(
                   RegistryHive.CurrentUser,
                   RegistryView.Default))
        {
            changed |= RepairRegisteredPathsInHive(
                user,
                executablePath);
        }

        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        using (var machine = RegistryKey.OpenBaseKey(
                   RegistryHive.LocalMachine,
                   registryView))
        {
            if (RegisteredPathsNeedRepair(
                    machine,
                    executablePath))
            {
                try
                {
                    changed |= RepairRegisteredPathsInHive(
                        machine,
                        executablePath);
                }
                catch (UnauthorizedAccessException)
                {
                    RunElevatedMachineAssociationPathRepair();
                }
                catch (SecurityException)
                {
                    RunElevatedMachineAssociationPathRepair();
                }
            }
        }

        if (changed)
        {
            NotifyShellAssociationChanged();
        }
    }

    /// <summary>
    /// Создаёт пользовательские команды открытия и иконки для каждого формата,
    /// зарегистрированного в HKCU или HKLM, используя путь текущего MYBOOK.exe.
    /// UserChoice и машинные записи реестра остаются без изменений.
    /// </summary>
    public static void RepairUserRegisteredPaths()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var user = RegistryKey.OpenBaseKey(
            RegistryHive.CurrentUser,
            RegistryView.Default);
        using var machine = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            registryView);

        var changed = false;

        foreach (var format in SupportedFormatRegistry.All)
        {
            if (!IsAssociationRegisteredInHive(user, format) &&
                !IsAssociationRegisteredInHive(machine, format))
            {
                continue;
            }

            changed |= RepairRegisteredProgIdPaths(
                user,
                format,
                executablePath);
        }

        if (changed)
        {
            NotifyShellAssociationChanged();
        }
    }

    /// <summary>
    /// Обновляет пути команд открытия документов и иконок MYBOOK
    /// в машинных ProgID из отдельного процесса с правами администратора.
    /// </summary>
    public static void ApplyMachineAssociationPathRepair()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var machine = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            registryView);

        RepairRegisteredPathsInHive(
            machine,
            executablePath);

        NotifyShellAssociationChanged();
    }

    /// <summary>
    /// Проверяет зарегистрированные форматы и определяет, содержат ли
    /// их ProgID команды или иконки, указывающие на другое расположение MYBOOK.
    /// </summary>
    private static bool RegisteredPathsNeedRepair(
        RegistryKey hive,
        string executablePath)
    {
        var expectedIcon = Quote(executablePath) + ",0";
        var expectedCommand = Quote(executablePath) + " \"%1\"";

        foreach (var format in SupportedFormatRegistry.All)
        {
            if (!IsAssociationRegisteredInHive(
                    hive,
                    format))
            {
                continue;
            }

            using var progId = hive.OpenSubKey(
                @"Software\Classes\" +
                format.ProgId);
            using var icon = progId?.OpenSubKey(
                "DefaultIcon");
            using var command = progId?.OpenSubKey(
                @"shell\open\command");

            var currentIcon = icon?.GetValue(
                string.Empty) as string;
            var currentCommand = command?.GetValue(
                string.Empty) as string;

            if (!string.Equals(
                    currentIcon,
                    expectedIcon,
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(
                    currentCommand,
                    expectedCommand,
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Записывает актуальный путь MYBOOK.exe в DefaultIcon и
    /// shell\open\command только для зарегистрированных ProgID MYBOOK.
    /// </summary>
    private static bool RepairRegisteredPathsInHive(
        RegistryKey hive,
        string executablePath)
    {
        var changed = false;

        foreach (var format in SupportedFormatRegistry.All)
        {
            if (!IsAssociationRegisteredInHive(
                    hive,
                    format))
            {
                continue;
            }

            changed |= RepairRegisteredProgIdPaths(
                hive,
                format,
                executablePath);
        }

        return changed;
    }

    /// <summary>
    /// Записывает путь исполняемого файла в DefaultIcon и shell\open\command
    /// одного ProgID MYBOOK и сообщает, изменились ли значения реестра.
    /// </summary>
    private static bool RepairRegisteredProgIdPaths(
        RegistryKey hive,
        SupportedDocumentFormat format,
        string executablePath)
    {
        var expectedIcon =
            Quote(executablePath) + ",0";
        var expectedCommand =
            Quote(executablePath) + " \"%1\"";
        var progIdPath =
            @"Software\Classes\" +
            format.ProgId;

        using (var existingProgId = hive.OpenSubKey(
                   progIdPath))
        {
            using var icon = existingProgId?.OpenSubKey(
                "DefaultIcon");
            using var command = existingProgId?.OpenSubKey(
                @"shell\open\command");

            var currentIcon = icon?.GetValue(
                string.Empty) as string;
            var currentCommand = command?.GetValue(
                string.Empty) as string;

            if (string.Equals(
                    currentIcon,
                    expectedIcon,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    currentCommand,
                    expectedCommand,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        using var progId = hive.CreateSubKey(
            progIdPath)
            ?? throw new InvalidOperationException(
                $"Не удалось открыть ProgID {format.ProgId} для обновления пути.");

        progId.SetValue(
            string.Empty,
            format.DisplayName);

        using var iconKey = progId.CreateSubKey(
            "DefaultIcon")
            ?? throw new InvalidOperationException(
                $"Не удалось обновить иконку {format.Extension}.");

        iconKey.SetValue(
            string.Empty,
            expectedIcon);

        using var commandKey = progId.CreateSubKey(
            @"shell\open\command")
            ?? throw new InvalidOperationException(
                $"Не удалось обновить команду открытия {format.Extension}.");

        commandKey.SetValue(
            string.Empty,
            expectedCommand);

        return true;
    }

    /// <summary>
    /// Запускает обновление машинных ProgID из MYBOOK.exe с повышением UAC.
    /// Отмена запроса оставляет пользовательские пути синхронизированными.
    /// </summary>
    private static void RunElevatedMachineAssociationPathRepair()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };

        startInfo.ArgumentList.Add(
            MachineAssociationPathRepairArgument);

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException(
                    "Не удалось запустить обновление машинных ассоциаций MYBOOK с повышением прав.");

            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Обновление машинных путей MYBOOK завершилось с кодом {process.ExitCode}.");
            }
        }
        catch (Win32Exception error)
            when (error.NativeErrorCode == 1223)
        {
            return;
        }
    }

    /// <summary>
    /// Возвращает true, если Shell Windows разрешает расширение в ProgID MYBOOK.
    /// Проверка учитывает системный UserChoice и эффективные правила ассоциаций.
    /// </summary>
    public static bool IsAssociated(string extension)
    {
        var format = SupportedFormatRegistry.GetByExtension(
            extension);

        var currentProgId = GetEffectiveProgId(
            format.Extension);

        return string.Equals(
            currentProgId,
            format.ProgId,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Возвращает true, если ProgID и запись формата MYBOOK присутствуют
    /// в пользовательском или машинном реестре Windows независимо от UserChoice.
    /// </summary>
    public static bool IsRegistered(string extension)
    {
        var format = SupportedFormatRegistry.GetByExtension(
            extension);
        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var user = RegistryKey.OpenBaseKey(
            RegistryHive.CurrentUser,
            RegistryView.Default);
        using var machine = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            registryView);

        return IsAssociationRegisteredInHive(
                   user,
                   format) ||
               IsAssociationRegisteredInHive(
                   machine,
                   format);
    }

    /// <summary>
    /// Проверяет наличие ProgID, OpenWithProgids или FileAssociations
    /// для одного формата в указанном разделе реестра.
    /// </summary>
    private static bool IsAssociationRegisteredInHive(
        RegistryKey hive,
        SupportedDocumentFormat format)
    {
        using var progId = hive.OpenSubKey(
            @"Software\Classes\" +
            format.ProgId);
        using var extension = hive.OpenSubKey(
            @"Software\Classes\" +
            format.Extension +
            @"\OpenWithProgids");
        using var associations = hive.OpenSubKey(
            CapabilitiesPath +
            @"\FileAssociations");

        return progId != null ||
               extension?.GetValueNames().Contains(
                   format.ProgId,
                   StringComparer.OrdinalIgnoreCase) == true ||
               string.Equals(
                   associations?.GetValue(format.Extension) as string,
                   format.ProgId,
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Регистрирует MYBOOK как обработчик выбранного расширения в HKCU и HKLM.
    /// При регистрации открывает Default Apps, если MYBOOK ещё не выбран
    /// приложением по умолчанию. Снятие регистрации удаляет записи формата
    /// из обоих разделов реестра независимо от текущего UserChoice.
    /// </summary>
    public static void SetAssociated(
        string extension,
        bool associated)
    {
        var format = SupportedFormatRegistry.GetByExtension(
            extension);

        if (associated)
        {
            Register(format);

            try
            {
                SetMachineAssociation(
                    format.Extension,
                    associated: true);
            }
            catch
            {
                Unregister(format);
                throw;
            }

            NotifyShellAssociationChanged();

            if (!IsAssociated(format.Extension))
            {
                OpenDefaultAppsSettings();
            }

            return;
        }

        SetMachineAssociation(
            format.Extension,
            associated: false);
        Unregister(format);
        NotifyShellAssociationChanged();
    }

    /// <summary>
    /// Записывает машинную регистрацию формата в HKLM. При отсутствии прав
    /// запускает отдельный экземпляр MYBOOK с повышением UAC и ожидает
    /// завершения операции регистрации.
    /// </summary>
    private static void SetMachineAssociation(
        string extension,
        bool associated)
    {
        var format = SupportedFormatRegistry.GetByExtension(
            extension);
        var hasLegacyUserCapabilities =
            HasLegacyUserCapabilities();
        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var machine = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            registryView);

        var hasMachineRegistration =
            IsAssociationRegisteredInHive(
                machine,
                format);
        var canSkipMachineUpdate = associated
            ? IsMachineAssociationRegistered(format)
            : !hasMachineRegistration;

        if (canSkipMachineUpdate &&
            !hasLegacyUserCapabilities)
        {
            return;
        }

        try
        {
            ApplyMachineAssociation(
                format.Extension,
                associated);
        }
        catch (UnauthorizedAccessException)
        {
            RunElevatedMachineAssociation(
                format.Extension,
                associated);
        }
        catch (SecurityException)
        {
            RunElevatedMachineAssociation(
                format.Extension,
                associated);
        }
    }

    /// <summary>
    /// Применяет машинную регистрацию ProgID, OpenWithProgids, Capabilities
    /// и RegisteredApplications для одного формата.
    /// </summary>
    public static void ApplyMachineAssociation(
        string extension,
        bool associated)
    {
        var format = SupportedFormatRegistry.GetByExtension(
            extension);
        var formatsToRegister =
            ReadLegacyUserFormats();
        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        if (associated &&
            !formatsToRegister.Any(item =>
                string.Equals(
                    item.Extension,
                    format.Extension,
                    StringComparison.OrdinalIgnoreCase)))
        {
            formatsToRegister.Add(format);
        }

        using var machine = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            registryView);

        foreach (var formatToRegister in formatsToRegister)
        {
            RegisterMachineProgId(
                machine,
                formatToRegister);

            RegisterMachineExtension(
                machine,
                formatToRegister);

            RegisterMachineCapabilities(
                machine,
                formatToRegister);
        }

        if (!associated)
        {
            UnregisterMachineAssociation(
                machine,
                format);
        }

        RemoveLegacyUserCapabilities(
            formatsToRegister);
    }

    /// <summary>
    /// Возвращает true, если расширение опубликовано в HKLM OpenWithProgids
    /// и в машинном списке FileAssociations приложения MYBOOK.
    /// </summary>
    private static bool IsMachineAssociationRegistered(
        SupportedDocumentFormat format)
    {
        var registryView = Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Default;

        using var machine = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            registryView);
        using var progId = machine.OpenSubKey(
            @"Software\Classes\" +
            format.ProgId);
        using var extension = machine.OpenSubKey(
            @"Software\Classes\" +
            format.Extension +
            @"\OpenWithProgids");
        using var associations = machine.OpenSubKey(
            CapabilitiesPath +
            @"\FileAssociations");
        using var registeredApplications = machine.OpenSubKey(
            @"Software\RegisteredApplications");

        return progId != null &&
               extension?.GetValueNames().Contains(
                   format.ProgId,
                   StringComparer.OrdinalIgnoreCase) == true &&
               string.Equals(
                   associations?.GetValue(format.Extension) as string,
                   format.ProgId,
                   StringComparison.OrdinalIgnoreCase) &&
               string.Equals(
                   registeredApplications?.GetValue(
                       RegisteredApplicationName) as string,
                   CapabilitiesPath,
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Создаёт машинный ProgID с иконкой MYBOOK и командой открытия документа.
    /// </summary>
    private static void RegisterMachineProgId(
        RegistryKey machine,
        SupportedDocumentFormat format)
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        using var progId = machine.CreateSubKey(
            @"Software\Classes\" + format.ProgId)
            ?? throw new InvalidOperationException(
                "Не удалось создать машинный ProgID MYBOOK.");

        progId.SetValue(
            string.Empty,
            format.DisplayName);

        using var icon = machine.CreateSubKey(
            @"Software\Classes\" +
            format.ProgId +
            @"\DefaultIcon")
            ?? throw new InvalidOperationException(
                "Не удалось создать иконку машинного ProgID MYBOOK.");

        icon.SetValue(
            string.Empty,
            Quote(executablePath) + ",0");

        using var command = machine.CreateSubKey(
            @"Software\Classes\" +
            format.ProgId +
            @"\shell\open\command")
            ?? throw new InvalidOperationException(
                "Не удалось создать команду открытия машинного ProgID MYBOOK.");

        command.SetValue(
            string.Empty,
            Quote(executablePath) + " \"%1\"");
    }

    /// <summary>
    /// Публикует ProgID в машинном OpenWithProgids без изменения
    /// пользовательского обработчика по умолчанию.
    /// </summary>
    private static void RegisterMachineExtension(
        RegistryKey machine,
        SupportedDocumentFormat format)
    {
        using var extension = machine.CreateSubKey(
            @"Software\Classes\" +
            format.Extension)
            ?? throw new InvalidOperationException(
                "Не удалось создать машинное расширение файла.");
        using var openWithProgIds = extension.CreateSubKey(
            "OpenWithProgids")
            ?? throw new InvalidOperationException(
                "Не удалось создать машинный OpenWithProgids.");

        openWithProgIds.SetValue(
            format.ProgId,
            Array.Empty<byte>(),
            RegistryValueKind.None);
    }

    /// <summary>
    /// Публикует описание приложения, FileAssociations и путь Capabilities
    /// в машинном каталоге RegisteredApplications Windows.
    /// </summary>
    private static void RegisterMachineCapabilities(
        RegistryKey machine,
        SupportedDocumentFormat format)
    {
        using var capabilities = machine.CreateSubKey(
            CapabilitiesPath)
            ?? throw new InvalidOperationException(
                "Не удалось создать машинные Application Capabilities.");

        capabilities.SetValue(
            "ApplicationName",
            RegisteredApplicationName);

        capabilities.SetValue(
            "ApplicationDescription",
            "Document reader");

        using var associations = capabilities.CreateSubKey(
            "FileAssociations")
            ?? throw new InvalidOperationException(
                "Не удалось создать машинные FileAssociations.");

        associations.SetValue(
            format.Extension,
            format.ProgId);

        using var registeredApplications = machine.CreateSubKey(
            @"Software\RegisteredApplications")
            ?? throw new InvalidOperationException(
                "Не удалось открыть машинный RegisteredApplications.");

        registeredApplications.SetValue(
            RegisteredApplicationName,
            CapabilitiesPath);
    }

    /// <summary>
    /// Удаляет формат из машинного OpenWithProgids и FileAssociations,
    /// удаляет его ProgID и освобождает регистрацию MYBOOK, когда форматов
    /// в машинном каталоге больше не остаётся.
    /// </summary>
    private static void UnregisterMachineAssociation(
        RegistryKey machine,
        SupportedDocumentFormat format)
    {
        using (var extension = machine.OpenSubKey(
                   @"Software\Classes\" +
                   format.Extension +
                   @"\OpenWithProgids",
                   writable: true))
        {
            extension?.DeleteValue(
                format.ProgId,
                throwOnMissingValue: false);
        }

        var removeCapabilities = false;

        using (var associations = machine.OpenSubKey(
                   CapabilitiesPath +
                   @"\FileAssociations",
                   writable: true))
        {
            associations?.DeleteValue(
                format.Extension,
                throwOnMissingValue: false);

            removeCapabilities =
                associations != null &&
                associations.ValueCount == 0;
        }

        if (removeCapabilities)
        {
            using (var registeredApplications = machine.OpenSubKey(
                       @"Software\RegisteredApplications",
                       writable: true))
            {
                registeredApplications?.DeleteValue(
                    RegisteredApplicationName,
                    throwOnMissingValue: false);
            }

            machine.DeleteSubKeyTree(
                CapabilitiesPath,
                throwOnMissingSubKey: false);
        }

        machine.DeleteSubKeyTree(
            @"Software\Classes\" +
            format.ProgId,
            throwOnMissingSubKey: false);
    }

    /// <summary>
    /// Запускает изолированный экземпляр MYBOOK с правами администратора
    /// для записи машинных ассоциаций и возвращает результат операции.
    /// </summary>
    private static void RunElevatedMachineAssociation(
        string extension,
        bool associated)
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };

        startInfo.ArgumentList.Add(
            "--register-machine-association");
        startInfo.ArgumentList.Add(extension);
        startInfo.ArgumentList.Add(
            associated
                ? "enable"
                : "disable");

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException(
                    "Не удалось запустить регистрацию ассоциаций MYBOOK с повышением прав.");

            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Регистрация машинной ассоциации {extension} завершилась с кодом {process.ExitCode}.");
            }
        }
        catch (Win32Exception error)
            when (error.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException(
                "Регистрация формата отменена пользователем в запросе UAC.",
                error);
        }
    }

    /// <summary>
    /// Открывает системную страницу Windows для выбора MYBOOK
    /// в списке приложений по умолчанию.
    /// </summary>
    public static void OpenDefaultAppsSettings()
    {
        var settingsUri =
            OperatingSystem.IsWindowsVersionAtLeast(
                10,
                0,
                22000)
                ? "ms-settings:defaultapps?registeredAppMachine=" +
                  Uri.EscapeDataString(RegisteredApplicationName)
                : "ms-settings:defaultapps";

        Process.Start(new ProcessStartInfo
        {
            FileName = settingsUri,
            UseShellExecute = true
        });
    }

    /// <summary>
    /// Возвращает эффективный ProgID, который Shell Windows использует
    /// для открытия указанного расширения с учётом пользовательского UserChoice.
    /// </summary>
    private static string? GetEffectiveProgId(
        string extension)
    {
        var value = new StringBuilder(512);
        uint valueLength = (uint)value.Capacity;

        var result = AssocQueryString(
            AssociationFlagsIgnoreUnknown,
            AssociationStringProgId,
            extension,
            null,
            value,
            ref valueLength);

        return result == 0
            ? value.ToString()
            : null;
    }

    /// <summary>
    /// Регистрирует пользовательский ProgID и публикует расширение
    /// в OpenWithProgids без изменения обработчика по умолчанию.
    /// Машинная регистрация выполняется отдельно с запросом UAC.
    /// </summary>
    private static void Register(
        SupportedDocumentFormat format)
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !File.Exists(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить путь к MYBOOK.exe.");
        }

        RegisterProgId(
            format,
            executablePath);

        RegisterExtension(format);
    }

    /// <summary>
    /// Создаёт ProgID с именем формата, иконкой MYBOOK и командой
    /// запуска текущего исполняемого файла с путём выбранного документа.
    /// </summary>
    private static void RegisterProgId(
        SupportedDocumentFormat format,
        string executablePath)
    {
        using var progId = Registry.CurrentUser.CreateSubKey(
            @"Software\Classes\" + format.ProgId);

        progId?.SetValue(
            string.Empty,
            format.DisplayName);

        using var icon = Registry.CurrentUser.CreateSubKey(
            @"Software\Classes\" +
            format.ProgId +
            @"\DefaultIcon");

        icon?.SetValue(
            string.Empty,
            Quote(executablePath) + ",0");

        using var command = Registry.CurrentUser.CreateSubKey(
            @"Software\Classes\" +
            format.ProgId +
            @"\shell\open\command");

        command?.SetValue(
            string.Empty,
            Quote(executablePath) + " \"%1\"");
    }

    /// <summary>
    /// Добавляет расширение в OpenWithProgids и публикует MYBOOK ProgID
    /// как доступный обработчик формата для пользовательского профиля Windows.
    /// </summary>
    private static void RegisterExtension(
        SupportedDocumentFormat format)
    {
        using var extension = Registry.CurrentUser.CreateSubKey(
            @"Software\Classes\" +
            format.Extension);

        var currentProgId = extension?.GetValue(
            string.Empty) as string;

        if (string.Equals(
                currentProgId,
                format.ProgId,
                StringComparison.OrdinalIgnoreCase))
        {
            extension?.DeleteValue(
                string.Empty,
                throwOnMissingValue: false);
        }

        using var openWithProgIds = extension?.CreateSubKey(
            "OpenWithProgids");

        openWithProgIds?.SetValue(
            format.ProgId,
            Array.Empty<byte>(),
            RegistryValueKind.None);
    }

    /// <summary>
    /// Проверяет наличие пользовательской регистрации форматов MYBOOK,
    /// созданной предыдущей версией FileAssociationService.
    /// </summary>
    private static bool HasLegacyUserCapabilities()
    {
        using var associations = Registry.CurrentUser.OpenSubKey(
            CapabilitiesPath +
            @"\FileAssociations");

        return associations?.ValueCount > 0;
    }

    /// <summary>
    /// Читает пользовательские FileAssociations, сопоставляет расширения
    /// с поддерживаемыми форматами и сохраняет только точные ProgID MYBOOK.
    /// </summary>
    private static List<SupportedDocumentFormat> ReadLegacyUserFormats()
    {
        var formats = new List<SupportedDocumentFormat>();

        using var associations = Registry.CurrentUser.OpenSubKey(
            CapabilitiesPath +
            @"\FileAssociations");

        if (associations == null)
        {
            return formats;
        }

        foreach (var extension in associations.GetValueNames())
        {
            var progId = associations.GetValue(
                extension) as string;

            if (string.IsNullOrWhiteSpace(progId))
            {
                continue;
            }

            SupportedDocumentFormat format;

            try
            {
                format = SupportedFormatRegistry.GetByExtension(
                    extension);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            if (string.Equals(
                    progId,
                    format.ProgId,
                    StringComparison.OrdinalIgnoreCase))
            {
                formats.Add(format);
            }
        }

        return formats;
    }

    /// <summary>
    /// Удаляет мигрированные пользовательские ProgID, OpenWithProgids,
    /// ассоциации по умолчанию и прежний каталог Application Capabilities.
    /// </summary>
    private static void RemoveLegacyUserCapabilities(
        IReadOnlyCollection<SupportedDocumentFormat> formats)
    {
        foreach (var format in formats)
        {
            using (var extension = Registry.CurrentUser.OpenSubKey(
                       @"Software\Classes\" +
                       format.Extension,
                       writable: true))
            {
                var currentProgId = extension?.GetValue(
                    string.Empty) as string;

                if (string.Equals(
                        currentProgId,
                        format.ProgId,
                        StringComparison.OrdinalIgnoreCase))
                {
                    extension?.DeleteValue(
                        string.Empty,
                        throwOnMissingValue: false);
                }

                using var openWithProgIds = extension?.OpenSubKey(
                    "OpenWithProgids",
                    writable: true);

                openWithProgIds?.DeleteValue(
                    format.ProgId,
                    throwOnMissingValue: false);
            }

            Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Classes\" +
                format.ProgId,
                throwOnMissingSubKey: false);
        }

        using (var registeredApplications = Registry.CurrentUser.OpenSubKey(
                   @"Software\RegisteredApplications",
                   writable: true))
        {
            registeredApplications?.DeleteValue(
                RegisteredApplicationName,
                throwOnMissingValue: false);
        }

        Registry.CurrentUser.DeleteSubKeyTree(
            CapabilitiesPath,
            throwOnMissingSubKey: false);
    }

    /// <summary>
    /// Удаляет расширение из списка OpenWith и Application Capabilities
    /// вместе с ProgID, если MYBOOK не является эффективным обработчиком.
    /// </summary>
    private static void Unregister(
        SupportedDocumentFormat format)
    {
        using (var extension = Registry.CurrentUser.OpenSubKey(
                   @"Software\Classes\" +
                   format.Extension,
                   writable: true))
        {
            var currentProgId = extension?.GetValue(
                string.Empty) as string;

            if (string.Equals(
                    currentProgId,
                    format.ProgId,
                    StringComparison.OrdinalIgnoreCase))
            {
                extension?.DeleteValue(
                    string.Empty,
                    throwOnMissingValue: false);
            }

            using var openWithProgIds = extension?.OpenSubKey(
                "OpenWithProgids",
                writable: true);

            openWithProgIds?.DeleteValue(
                format.ProgId,
                throwOnMissingValue: false);
        }

        using (var associations = Registry.CurrentUser.OpenSubKey(
                   CapabilitiesPath +
                   @"\FileAssociations",
                   writable: true))
        {
            associations?.DeleteValue(
                format.Extension,
                throwOnMissingValue: false);
        }

        Registry.CurrentUser.DeleteSubKeyTree(
            @"Software\Classes\" +
            format.ProgId,
            throwOnMissingSubKey: false);
    }

    /// <summary>
    /// Возвращает путь в кавычках для командной строки ShellExecute.
    /// </summary>
    private static string Quote(string value)
    {
        return "\"" + value + "\"";
    }

    /// <summary>
    /// Уведомляет Windows Shell об изменении пользовательских ассоциаций.
    /// </summary>
    private static void NotifyShellAssociationChanged()
    {
        SHChangeNotify(
            SHCNE_ASSOCCHANGED,
            SHCNF_IDLIST,
            IntPtr.Zero,
            IntPtr.Zero);
    }

    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    [DllImport("Shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int AssocQueryString(
        uint flags,
        uint association,
        string associationName,
        string? extra,
        StringBuilder output,
        ref uint outputLength);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(
        uint wEventId,
        uint uFlags,
        IntPtr dwItem1,
        IntPtr dwItem2);
}
