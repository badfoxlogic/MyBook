using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MYBOOK.Services;

/// <summary>
/// Представляет именованную закладку документа с датой создания
/// и полной позицией чтения, включая режим отображения, масштаб и якорь.
/// </summary>
internal sealed record DocumentBookmark
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
    public required DocumentReadingPosition Position { get; init; }
}

/// <summary>
/// Управляет ограниченным списком закладок документов, проверяет их идентификаторы,
/// заголовки и сохранённые позиции и обеспечивает выборку по полному пути файла.
/// </summary>
internal static class BookmarkService
{
    public const int MaximumBookmarks = 500;
    public const int MaximumTitleLength = 200;

    /// <summary>
    /// Создаёт закладку из полной позиции чтения и помещает её в начало списка.
    /// Путь позиции приводится к Windows full-path form; существующие закладки
    /// и их порядок сохраняются.
    /// </summary>
    public static DocumentBookmark Add(
        AppSettings settings,
        string title,
        DocumentReadingPosition position)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(position);

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidDataException(
                "Название закладки не может быть пустым.");
        }

        var normalizedTitle = title.Trim();
        if (normalizedTitle.Length > MaximumTitleLength)
        {
            throw new InvalidDataException(
                $"Название закладки не может превышать {MaximumTitleLength} символов.");
        }

        var normalizedPath = ReadingPositionService.GetReadingPosition(
            settings,
            position.DocumentPath).DocumentPath;
        var normalizedPosition = position with
        {
            DocumentPath = normalizedPath
        };

        ReadingPositionService.Validate(
            new[] { normalizedPosition });
        Validate(settings.Bookmarks);

        if (settings.Bookmarks.Count >= MaximumBookmarks)
        {
            throw new InvalidOperationException(
                $"Количество закладок не может превышать {MaximumBookmarks}.");
        }

        var bookmark = new DocumentBookmark
        {
            Id = Guid.NewGuid(),
            Title = normalizedTitle,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            Position = normalizedPosition
        };

        settings.Bookmarks.Insert(
            0,
            bookmark);

        return bookmark;
    }

    /// <summary>
    /// Возвращает закладки только указанного документа в порядке
    /// от последней созданной к самой ранней.
    /// </summary>
    public static IReadOnlyList<DocumentBookmark> GetForDocument(
        AppSettings settings,
        string documentPath)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalizedPath = ReadingPositionService.GetReadingPosition(
            settings,
            documentPath).DocumentPath;
        var bookmarks = settings.Bookmarks
            ?? throw new InvalidDataException(
                "Список закладок отсутствует.");

        return bookmarks
            .Where(bookmark => string.Equals(
                bookmark.Position.DocumentPath,
                normalizedPath,
                StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(bookmark => bookmark.CreatedAtUtc)
            .ToArray();
    }

    /// <summary>
    /// Удаляет закладку по стабильному GUID и сообщает, была ли найдена запись.
    /// </summary>
    public static bool Remove(
        AppSettings settings,
        Guid bookmarkId)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (bookmarkId == Guid.Empty)
        {
            throw new ArgumentException(
                "Идентификатор закладки не может быть пустым.",
                nameof(bookmarkId));
        }

        var bookmarks = settings.Bookmarks
            ?? throw new InvalidDataException(
                "Список закладок отсутствует.");

        return bookmarks.RemoveAll(
            bookmark => bookmark.Id == bookmarkId) > 0;
    }

    /// <summary>
    /// Проверяет предел количества закладок, уникальность GUID, заголовки,
    /// даты создания и полную структуру сохранённых позиций чтения.
    /// </summary>
    public static void Validate(
        IReadOnlyList<DocumentBookmark>? bookmarks)
    {
        if (bookmarks == null ||
            bookmarks.Count > MaximumBookmarks)
        {
            throw new InvalidDataException(
                $"Список закладок отсутствует или превышает {MaximumBookmarks} записей.");
        }

        var identifiers = new HashSet<Guid>();

        foreach (var bookmark in bookmarks)
        {
            if (bookmark == null)
            {
                throw new InvalidDataException(
                    "Список закладок содержит null.");
            }

            if (bookmark.Id == Guid.Empty ||
                !identifiers.Add(bookmark.Id))
            {
                throw new InvalidDataException(
                    "Список закладок содержит пустой или повторяющийся GUID.");
            }

            if (string.IsNullOrWhiteSpace(bookmark.Title) ||
                bookmark.Title.Length > MaximumTitleLength ||
                !string.Equals(
                    bookmark.Title,
                    bookmark.Title.Trim(),
                    StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    "Заголовок закладки пуст или имеет недопустимую длину.");
            }

            if (bookmark.CreatedAtUtc == default)
            {
                throw new InvalidDataException(
                    "Дата создания закладки не задана.");
            }

            if (bookmark.Position == null)
            {
                throw new InvalidDataException(
                    "Закладка не содержит позицию чтения.");
            }

            ReadingPositionService.Validate(
                new[] { bookmark.Position });
        }
    }
}
