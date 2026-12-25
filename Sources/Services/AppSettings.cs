using System.Collections.Generic;
using System.Text.Json.Serialization;
using Book.Rendering;

namespace MYBOOK.Services;

/// <summary>
/// Хранит пользовательские настройки интерфейса, поведения приложения и потоковой типографики,
/// каталог последней книги, историю открытия, позиции чтения и закладки документов.
/// </summary>
internal sealed class AppSettings
{
    public string Theme { get; set; } = "Light";
    public string Language { get; set; } = "auto";
    [JsonRequired]
    public bool RememberRecentDocuments { get; set; } = true;
    [JsonRequired]
    public bool OpenLastDocumentOnStartup { get; set; }
    public DocumentReadingTypography ReadingTypography { get; set; } =
        new();
    public string LastBookDirectory { get; set; } = string.Empty;
    public List<string> RecentDocuments { get; set; } = new();
    public List<DocumentReadingPosition> ReadingPositions { get; set; } =
        new();
    public List<DocumentBookmark> Bookmarks { get; set; } =
        new();
}
