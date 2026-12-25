using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет создание, выборку, удаление и JSON-персистентность
/// закладок с полными позициями чтения документов.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Проверяет независимость закладок документов, восстановление
    /// текстовых и страничных якорей, ограничения данных и миграцию
    /// settings.json без поля Bookmarks.
    /// </summary>
    private static void TestBookmarks(
        string directory)
    {
        static void AssertInvalid(
            Action action,
            string message)
        {
            var rejected = false;
            try
            {
                action();
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }

            Assert(rejected, message);
        }

        var pathA = Path.GetFullPath(
            Path.Combine(directory, "bookmarks-A.epub"));
        var pathB = Path.GetFullPath(
            Path.Combine(directory, "bookmarks-B.pdf"));
        var settings = new AppSettings();

        var flowBookmark = BookmarkService.Add(
            settings,
            "Chapter A — paragraph",
            new DocumentReadingPosition
            {
                DocumentPath = pathA,
                ScrollTopPixels = 620,
                TextBlockIndex = 4,
                TextOffset = 31
            });
        var visualBookmark = BookmarkService.Add(
            settings,
            "Chapter A — illustration",
            new DocumentReadingPosition
            {
                DocumentPath = pathA,
                ScrollTopPixels = 920,
                TextBlockIndex = 7,
                TextElementPath = "0/2/1",
                TextElementOffsetX = 0.25,
                TextElementOffsetY = 0.75
            });
        var pageBookmark = BookmarkService.Add(
            settings,
            "PDF — page 12",
            new DocumentReadingPosition
            {
                DocumentPath = pathB,
                ScrollTopPixels = 1840,
                PageNumber = 12,
                PageOffsetRatio = 0.375,
                ViewMode = "book",
                PageRotationDegrees = 90,
                ZoomFactor = 1.25
            });

        Assert(
            settings.Bookmarks.Count == 3 &&
            BookmarkService.GetForDocument(
                settings,
                pathA).Count == 2 &&
            BookmarkService.GetForDocument(
                settings,
                pathB).Single().Id == pageBookmark.Id,
            "Bookmarks must remain isolated by normalized document path.");

        Assert(
            flowBookmark.Position.TextBlockIndex == 4 &&
            flowBookmark.Position.TextOffset == 31 &&
            visualBookmark.Position.TextElementPath == "0/2/1" &&
            visualBookmark.Position.TextElementOffsetX == 0.25 &&
            pageBookmark.Position.PageNumber == 12 &&
            pageBookmark.Position.PageOffsetRatio == 0.375 &&
            pageBookmark.Position.ViewMode == "book" &&
            pageBookmark.Position.PageRotationDegrees == 90 &&
            pageBookmark.Position.ZoomFactor == 1.25,
            "Bookmarks must retain text, visual and fixed-page anchors with view settings.");

        var restoreSnapshot = new DocumentReadingPositionSnapshot(
            pageBookmark.Position.ScrollTopPixels,
            pageBookmark.Position.PageNumber,
            pageBookmark.Position.PageOffsetRatio,
            pageBookmark.Position.TextBlockIndex,
            pageBookmark.Position.TextOffset,
            pageBookmark.Position.TextElementPath,
            pageBookmark.Position.TextElementOffsetX,
            pageBookmark.Position.TextElementOffsetY,
            pageBookmark.Position.ViewMode);
        var restoreScript =
            DocumentReadingPositionScript.CreateRestorePositionScript(
                restoreSnapshot);
        var installScript =
            DocumentReadingPositionScript.CreateInstallScript(
                0,
                12,
                0.375,
                "book",
                Guid.NewGuid().ToString("N"));

        Assert(
            restoreScript.Contains(
                "restorePosition",
                StringComparison.Ordinal) &&
            installScript.Contains(
                "restorePosition:",
                StringComparison.Ordinal),
            "The WebView2 protocol must expose an explicit bookmark position restore operation.");

        var settingsPath = Path.Combine(
            directory,
            "bookmark-settings",
            "settings.json");
        var store = new AppSettingsStore(
            settingsPath);
        store.Save(settings);

        var restored = store.Load();
        Assert(
            restored.Bookmarks.Count == 3 &&
            BookmarkService.GetForDocument(
                restored,
                pathA).Count == 2 &&
            BookmarkService.GetForDocument(
                restored,
                pathB).Single().Position.PageNumber == 12,
            "Atomic settings persistence must preserve document bookmarks and their anchors.");

        Assert(
            BookmarkService.Remove(
                restored,
                visualBookmark.Id) &&
            !BookmarkService.Remove(
                restored,
                visualBookmark.Id) &&
            BookmarkService.GetForDocument(
                restored,
                pathA).Count == 1,
            "Bookmark removal must be keyed by stable GUID and report missing entries.");

        AssertInvalid(
            () => BookmarkService.Add(
                restored,
                " ",
                flowBookmark.Position),
            "Empty bookmark titles must be rejected.");
        AssertInvalid(
            () => BookmarkService.Validate(
                new[]
                {
                    flowBookmark,
                    flowBookmark with
                    {
                        Id = Guid.Empty
                    }
                }),
            "Empty bookmark identifiers must be rejected.");

        var legacySettings =
            JsonNode.Parse(
                JsonSerializer.Serialize(new AppSettings()))?.AsObject()
            ?? throw new InvalidDataException(
                "Legacy settings JSON did not produce an object.");
        legacySettings.Remove(
            nameof(AppSettings.Bookmarks));
        var legacyPath = Path.Combine(
            directory,
            "legacy-bookmark-settings.json");
        File.WriteAllText(
            legacyPath,
            legacySettings.ToJsonString());

        var legacy = new AppSettingsStore(
            legacyPath).Load();
        Assert(
            legacy.Bookmarks.Count == 0,
            "Settings created before bookmark support must load with an empty bookmark collection.");
    }
}
