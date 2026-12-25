using System.IO;
using System.Text.Json;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет значения по умолчанию, совместимость старых settings.json
/// и сохранение настроек истории недавних документов и запуска приложения.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Проверяет значения поведения приложения, JSON round-trip и файловое
    /// сохранение включённой и отключённой истории недавних документов.
    /// </summary>
    private static void TestApplicationBehaviorSettings(
        string temporaryDirectory)
    {
        var defaults = new AppSettings();
        Assert(defaults.RememberRecentDocuments &&
            !defaults.OpenLastDocumentOnStartup,
            "Application behavior defaults must preserve recent history and keep startup restoration disabled.");

        var settings = new AppSettings
        {
            RememberRecentDocuments = true,
            OpenLastDocumentOnStartup = true,
            RecentDocuments = new()
            {
                Path.Combine(temporaryDirectory, "last-document.docx")
            }
        };

        var json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(json);
        Assert(restored != null &&
            restored.RememberRecentDocuments &&
            restored.OpenLastDocumentOnStartup &&
            restored.RecentDocuments.SequenceEqual(
                settings.RecentDocuments,
                StringComparer.OrdinalIgnoreCase),
            "Application behavior settings must preserve startup restoration and recent document paths through JSON.");

        var rejectedLegacySettings = false;
        try
        {
            JsonSerializer.Deserialize<AppSettings>(
                """
                {"Theme":"Light","Language":"auto","RecentDocuments":[]}
                """);
        }
        catch (JsonException)
        {
            rejectedLegacySettings = true;
        }

        Assert(rejectedLegacySettings,
            "Settings JSON without required application behavior fields must be rejected.");

        var settingsPath = Path.Combine(
            temporaryDirectory,
            "application-behavior",
            "settings.json");
        var store = new AppSettingsStore(settingsPath);
        store.Save(settings);

        var loaded = store.Load();
        Assert(loaded.RememberRecentDocuments &&
            loaded.OpenLastDocumentOnStartup &&
            loaded.RecentDocuments.SequenceEqual(
                settings.RecentDocuments,
                StringComparer.OrdinalIgnoreCase),
            "Application behavior settings must persist through AppSettingsStore.");

        settings.RememberRecentDocuments = false;
        settings.OpenLastDocumentOnStartup = false;
        settings.RecentDocuments = new();
        store.Save(settings);

        loaded = store.Load();
        Assert(!loaded.RememberRecentDocuments &&
            !loaded.OpenLastDocumentOnStartup &&
            loaded.RecentDocuments.Count == 0,
            "Disabling recent history must persist with startup restoration disabled and no retained document paths.");
    }
}
