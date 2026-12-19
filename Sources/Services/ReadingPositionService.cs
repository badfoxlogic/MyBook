using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MYBOOK.Services;

/// <summary>
/// Хранит позицию конкретного документа: абсолютную координату прокрутки,
/// номер страницы и относительное смещение для фиксированных страниц либо
/// текстовый символ или визуальный DOM-элемент с точкой внутри него.
/// </summary>
internal sealed record DocumentReadingPosition
{
    public required string DocumentPath { get; init; }
    public required int ScrollTopPixels { get; init; }
    public int? PageNumber { get; init; }
    public double PageOffsetRatio { get; init; }
    public int? TextBlockIndex { get; init; }
    public int? TextOffset { get; init; }
    public string? TextElementPath { get; init; }
    public double? TextElementOffsetX { get; init; }
    public double? TextElementOffsetY { get; init; }
    public string ViewMode { get; init; } = "scroll";
    public int PageRotationDegrees { get; init; }
    public double ZoomFactor { get; init; } = 1.0;
}

/// <summary>
/// Управляет ограниченной историей позиций чтения по полному пути файла.
/// Сравнение путей выполняется по Windows case-insensitive semantics.
/// Фиксированные документы сохраняют страницу и точку внутри неё;
/// потоковые документы сохраняют символ или DOM-элемент в центре viewport.
/// </summary>
internal static class ReadingPositionService
{
    public const int MaximumPositions = 200;

    /// <summary>
    /// Возвращает полную позицию документа по нормализованному пути.
    /// Отсутствующая запись означает начало документа в режиме прокрутки.
    /// </summary>
    public static DocumentReadingPosition GetReadingPosition(
        AppSettings settings,
        string documentPath)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var path =
            ValidateDocumentPath(documentPath);
        var positions = settings.ReadingPositions
            ?? throw new InvalidDataException(
                "Список позиций чтения отсутствует.");

        return positions.FirstOrDefault(
                   position => string.Equals(
                       position.DocumentPath,
                       path,
                       StringComparison.OrdinalIgnoreCase))
               ?? new DocumentReadingPosition
               {
                   DocumentPath = path,
                   ScrollTopPixels = 0
               };
    }

    /// <summary>
    /// Возвращает сохранённую абсолютную координату прокрутки документа.
    /// Отсутствующая запись означает начало документа (0 CSS pixels).
    /// </summary>
    public static int GetPosition(
        AppSettings settings,
        string documentPath)
    {
        return GetReadingPosition(
            settings,
            documentPath).ScrollTopPixels;
    }

    /// <summary>
    /// Сохраняет центральный якорь фиксированной страницы либо потокового
    /// содержимого: текстовый символ или путь к визуальному элементу с точкой
    /// внутри него. Обновлённая запись перемещается в начало истории документов.
    /// </summary>
    public static bool RecordPosition(
        AppSettings settings,
        string documentPath,
        int scrollTopPixels,
        int? pageNumber,
        double pageOffsetRatio,
        string viewMode,
        int? textBlockIndex = null,
        int? textOffset = null,
        string? textElementPath = null,
        double? textElementOffsetX = null,
        double? textElementOffsetY = null,
        int pageRotationDegrees = 0,
        double zoomFactor = 1.0)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var path =
            ValidateDocumentPath(documentPath);
        ValidateViewSettings(
            pageRotationDegrees,
            zoomFactor);
        ValidatePosition(
            scrollTopPixels,
            pageNumber,
            pageOffsetRatio,
            viewMode,
            textBlockIndex,
            textOffset,
            textElementPath,
            textElementOffsetX,
            textElementOffsetY);

        var positions = settings.ReadingPositions
            ?? throw new InvalidDataException(
                "Список позиций чтения отсутствует.");

        var existingIndex = positions.FindIndex(
            position => string.Equals(
                position.DocumentPath,
                path,
                StringComparison.OrdinalIgnoreCase));

        if (existingIndex >= 0)
        {
            var existing = positions[existingIndex];
            if (existing.ScrollTopPixels == scrollTopPixels &&
                existing.PageNumber == pageNumber &&
                existing.PageOffsetRatio == pageOffsetRatio &&
                existing.TextBlockIndex == textBlockIndex &&
                existing.TextOffset == textOffset &&
                existing.TextElementPath == textElementPath &&
                existing.TextElementOffsetX == textElementOffsetX &&
                existing.TextElementOffsetY == textElementOffsetY &&
                existing.ViewMode == viewMode &&
                existing.PageRotationDegrees == pageRotationDegrees &&
                existing.ZoomFactor == zoomFactor)
            {
                return false;
            }
        }
        else if (scrollTopPixels == 0 &&
                 pageNumber == null &&
                 pageOffsetRatio == 0 &&
                 textBlockIndex == null &&
                 textOffset == null &&
                 textElementPath == null &&
                 textElementOffsetX == null &&
                 textElementOffsetY == null &&
                 viewMode == "scroll" &&
                 pageRotationDegrees == 0 &&
                 zoomFactor == 1.0)
        {
            return false;
        }

        if (existingIndex >= 0)
        {
            positions.RemoveAt(existingIndex);
        }

        positions.Insert(
            0,
            new DocumentReadingPosition
            {
                DocumentPath = path,
                ScrollTopPixels = scrollTopPixels,
                PageNumber = pageNumber,
                PageOffsetRatio = pageOffsetRatio,
                TextBlockIndex = textBlockIndex,
                TextOffset = textOffset,
                TextElementPath = textElementPath,
                TextElementOffsetX = textElementOffsetX,
                TextElementOffsetY = textElementOffsetY,
                ViewMode = viewMode,
                PageRotationDegrees = pageRotationDegrees,
                ZoomFactor = zoomFactor
            });

        if (positions.Count > MaximumPositions)
        {
            positions.RemoveRange(
                MaximumPositions,
                positions.Count - MaximumPositions);
        }

        return true;
    }

    /// <summary>
    /// Сохраняет абсолютную координату прокрутки для совместимых callers,
    /// оставляя позицию в обычном режиме вертикальной прокрутки.
    /// </summary>
    public static bool RecordPosition(
        AppSettings settings,
        string documentPath,
        int scrollTopPixels)
    {
        return RecordPosition(
            settings,
            documentPath,
            scrollTopPixels,
            pageNumber: null,
            pageOffsetRatio: 0,
            viewMode: "scroll");
    }

    /// <summary>
    /// Сохраняет поворот и масштаб книги, не затрагивая последнюю позицию
    /// чтения, режим отображения и текстовый якорь.
    /// </summary>
    public static bool RecordViewSettings(
        AppSettings settings,
        string documentPath,
        int pageRotationDegrees,
        double zoomFactor)
    {
        var existing = GetReadingPosition(
            settings,
            documentPath);

        return RecordPosition(
            settings,
            documentPath,
            existing.ScrollTopPixels,
            existing.PageNumber,
            existing.PageOffsetRatio,
            existing.ViewMode,
            existing.TextBlockIndex,
            existing.TextOffset,
            existing.TextElementPath,
            existing.TextElementOffsetX,
            existing.TextElementOffsetY,
            pageRotationDegrees,
            zoomFactor);
    }

    /// <summary>
    /// Проверяет сохранённую историю: максимум 200 записей, нормализованные
    /// абсолютные пути, уникальность пути, координаты, страничный или текстовый
    /// якорь, режим отображения, поворот страницы и масштаб книги.
    /// </summary>
    public static void Validate(
        IReadOnlyList<DocumentReadingPosition>? positions)
    {
        if (positions == null ||
            positions.Count > MaximumPositions)
        {
            throw new InvalidDataException(
                "Список позиций чтения отсутствует или превышает 200 записей.");
        }

        var paths =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        foreach (var entry in positions)
        {
            if (entry == null)
            {
                throw new InvalidDataException(
                    "Список позиций чтения содержит null.");
            }

            var path =
                ValidateDocumentPath(
                    entry.DocumentPath);

            if (!string.Equals(
                path,
                entry.DocumentPath,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    "Путь позиции чтения не нормализован.");
            }

            ValidatePosition(
                entry.ScrollTopPixels,
                entry.PageNumber,
                entry.PageOffsetRatio,
                entry.ViewMode,
                entry.TextBlockIndex,
                entry.TextOffset,
                entry.TextElementPath,
                entry.TextElementOffsetX,
                entry.TextElementOffsetY);
            ValidateViewSettings(
                entry.PageRotationDegrees,
                entry.ZoomFactor);

            if (!paths.Add(path))
            {
                throw new InvalidDataException(
                    "Список позиций чтения содержит повторяющийся путь.");
            }
        }
    }

    /// <summary>
    /// Нормализует историю чтения после загрузки settings.json.
    /// Некорректные якоря сбрасываются с сохранением допустимого scroll offset;
    /// записи с недопустимым путём и повторные пути пропускаются.
    /// </summary>
    public static List<DocumentReadingPosition> Normalize(
        IReadOnlyList<DocumentReadingPosition>? positions,
        out bool changed)
    {
        var result = new List<DocumentReadingPosition>();
        var paths = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        changed = positions == null;

        if (positions == null)
        {
            return result;
        }

        foreach (var entry in positions)
        {
            if (entry == null)
            {
                changed = true;
                continue;
            }

            string path;
            try
            {
                path = ValidateDocumentPath(
                    entry.DocumentPath);
            }
            catch (InvalidDataException)
            {
                changed = true;
                continue;
            }

            if (!paths.Add(path))
            {
                changed = true;
                continue;
            }

            var scrollTopPixels =
                Math.Max(0, entry.ScrollTopPixels);
            var viewMode =
                entry.ViewMode is "scroll" or "page" or "book"
                    ? entry.ViewMode
                    : "scroll";

            var pageNumber =
                entry.PageNumber > 0 &&
                double.IsFinite(entry.PageOffsetRatio) &&
                entry.PageOffsetRatio is >= 0 and <= 1
                    ? entry.PageNumber
                    : null;
            var pageOffsetRatio =
                pageNumber == null
                    ? 0
                    : entry.PageOffsetRatio;
            var pageRotationDegrees =
                entry.PageRotationDegrees is 0 or 90 or 180 or 270
                    ? entry.PageRotationDegrees
                    : 0;
            var zoomFactor =
                double.IsFinite(entry.ZoomFactor) &&
                entry.ZoomFactor is >= 0.5 and <= 2.0
                    ? entry.ZoomFactor
                    : 1.0;

            var hasValidTextAnchor =
                entry.TextBlockIndex >= 0 &&
                entry.TextOffset >= 0 &&
                entry.TextElementPath == null &&
                entry.TextElementOffsetX == null &&
                entry.TextElementOffsetY == null;
            var hasValidVisualAnchor =
                entry.TextBlockIndex >= 0 &&
                entry.TextOffset == null &&
                IsValidTextElementPath(
                    entry.TextElementPath) &&
                double.IsFinite(entry.TextElementOffsetX ?? double.NaN) &&
                double.IsFinite(entry.TextElementOffsetY ?? double.NaN) &&
                entry.TextElementOffsetX is >= 0 and <= 1 &&
                entry.TextElementOffsetY is >= 0 and <= 1;

            if (pageNumber != null)
            {
                hasValidTextAnchor = false;
                hasValidVisualAnchor = false;
            }

            var textBlockIndex =
                hasValidTextAnchor || hasValidVisualAnchor
                    ? entry.TextBlockIndex
                    : null;
            var textOffset =
                hasValidTextAnchor
                    ? entry.TextOffset
                    : null;
            var textElementPath =
                hasValidVisualAnchor
                    ? entry.TextElementPath
                    : null;
            var textElementOffsetX =
                hasValidVisualAnchor
                    ? entry.TextElementOffsetX
                    : null;
            var textElementOffsetY =
                hasValidVisualAnchor
                    ? entry.TextElementOffsetY
                    : null;

            var normalized = new DocumentReadingPosition
            {
                DocumentPath = path,
                ScrollTopPixels = scrollTopPixels,
                PageNumber = pageNumber,
                PageOffsetRatio = pageOffsetRatio,
                TextBlockIndex = textBlockIndex,
                TextOffset = textOffset,
                TextElementPath = textElementPath,
                TextElementOffsetX = textElementOffsetX,
                TextElementOffsetY = textElementOffsetY,
                ViewMode = viewMode,
                PageRotationDegrees = pageRotationDegrees,
                ZoomFactor = zoomFactor
            };

            if (entry != normalized)
            {
                changed = true;
            }

            result.Add(normalized);

            if (result.Count == MaximumPositions)
            {
                changed |= positions.Count > result.Count;
                break;
            }
        }

        changed |= result.Count != positions.Count;
        return result;
    }

    /// <summary>
    /// Проверяет кратность поворота 90 градусам и допустимый масштаб книги 50–200%.
    /// </summary>
    private static void ValidateViewSettings(
        int pageRotationDegrees,
        double zoomFactor)
    {
        if (pageRotationDegrees is not (0 or 90 or 180 or 270))
        {
            throw new InvalidDataException(
                "Поворот страницы должен быть кратен 90 градусам.");
        }

        if (!double.IsFinite(zoomFactor) ||
            zoomFactor is < 0.5 or > 2.0)
        {
            throw new InvalidDataException(
                "Масштаб книги должен находиться в диапазоне 50–200%.");
        }
    }

    /// <summary>
    /// Проверяет путь к визуальному DOM-элементу, состоящий из индексов
    /// дочерних узлов. Точка обозначает сам верхний блок документа.
    /// </summary>
    private static bool IsValidTextElementPath(
        string? elementPath)
    {
        if (string.IsNullOrWhiteSpace(elementPath) ||
            elementPath.Length > 512)
        {
            return false;
        }

        if (elementPath == ".")
        {
            return true;
        }

        var segments = elementPath.Split('/');
        if (segments.Length > 64)
        {
            return false;
        }

        return segments.All(segment =>
            int.TryParse(
                segment,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var childIndex) &&
            childIndex >= 0);
    }

    /// <summary>
    /// Проверяет абсолютный путь локального файла и возвращает полный путь,
    /// нормализованный стандартными Windows filesystem rules.
    /// Относительные и пустые пути не принимаются.
    /// </summary>
    private static string ValidateDocumentPath(
        string? documentPath)
    {
        if (string.IsNullOrWhiteSpace(documentPath) ||
            documentPath.Length > 32767)
        {
            throw new InvalidDataException(
                "Путь документа для позиции чтения должен быть абсолютным.");
        }

        try
        {
            if (!Path.IsPathFullyQualified(documentPath))
            {
                throw new InvalidDataException(
                    "Путь документа для позиции чтения должен быть абсолютным.");
            }

            return Path.GetFullPath(
                documentPath);
        }
        catch (Exception error)
            when (error is ArgumentException or
                 NotSupportedException or
                 PathTooLongException)
        {
            throw new InvalidDataException(
                "Путь документа для позиции чтения некорректен.",
                error);
        }
    }

    /// <summary>
    /// Проверяет координаты, страницу либо текстовый/визуальный якорь,
    /// относительные координаты элемента и идентификатор режима чтения.
    /// </summary>
    private static void ValidatePosition(
        int scrollTopPixels,
        int? pageNumber,
        double pageOffsetRatio,
        string? viewMode,
        int? textBlockIndex,
        int? textOffset,
        string? textElementPath,
        double? textElementOffsetX,
        double? textElementOffsetY)
    {
        if (scrollTopPixels < 0)
        {
            throw new InvalidDataException(
                "Позиция чтения должна быть неотрицательной координатой CSS pixels.");
        }

        if (pageNumber is <= 0)
        {
            throw new InvalidDataException(
                "Номер страницы позиции чтения должен быть положительным.");
        }

        if (!double.IsFinite(pageOffsetRatio) ||
            pageOffsetRatio is < 0 or > 1)
        {
            throw new InvalidDataException(
                "Смещение страницы должно находиться в диапазоне 0..1.");
        }

        var hasTextElementPath =
            !string.IsNullOrWhiteSpace(textElementPath);
        var hasTextElementOffset =
            textElementOffsetX != null ||
            textElementOffsetY != null;

        if (textBlockIndex is < 0 ||
            textOffset is < 0 ||
            textElementPath?.Length > 512 ||
            textBlockIndex == null &&
                (textOffset != null ||
                 textElementPath != null ||
                 hasTextElementOffset) ||
            textBlockIndex != null &&
                (hasTextElementPath == (textOffset != null)) ||
            textElementPath != null && !hasTextElementPath ||
            hasTextElementPath &&
                (!double.IsFinite(textElementOffsetX ?? double.NaN) ||
                 !double.IsFinite(textElementOffsetY ?? double.NaN) ||
                 textElementOffsetX is < 0 or > 1 ||
                 textElementOffsetY is < 0 or > 1) ||
            !hasTextElementPath && hasTextElementOffset)
        {
            throw new InvalidDataException(
                "Потоковая закладка должна содержать текстовый offset либо путь к DOM-элементу с координатами 0..1.");
        }

        if (hasTextElementPath &&
            textElementPath != "." &&
            !textElementPath!.Split('/').All(segment =>
                int.TryParse(
                    segment,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var childIndex) &&
                childIndex >= 0))
        {
            throw new InvalidDataException(
                "Путь к DOM-элементу содержит некорректный индекс дочернего узла.");
        }

        if (pageNumber != null && textBlockIndex != null)
        {
            throw new InvalidDataException(
                "Позиция чтения не может одновременно содержать страницу и текстовую закладку.");
        }

        if (viewMode is not ("scroll" or "page" or "book"))
        {
            throw new InvalidDataException(
                "Режим чтения должен быть scroll, page или book.");
        }
    }
}
