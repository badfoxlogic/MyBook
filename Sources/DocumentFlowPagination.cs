using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Book.Documents;

namespace MYBOOK;

/// <summary>
/// Формирует постраничную модель потокового DOCX по метрикам текста WPF,
/// геометрии секций, изображениям, строкам таблиц и управляющим разрывам.
/// </summary>
internal static class DocumentFlowPagination
{
    private const double DefaultPageWidthPoints = 612;
    private const double DefaultPageHeightPoints = 792;
    private const double DefaultMarginPoints = 72;
    private const double DefaultFontSizePoints = 11;
    private const double DefaultLineHeightFactor = 1.2;
    private const double PointsPerDip = 72.0 / 96.0;

    /// <summary>
    /// Хранит размеры листа и доступные поля секции в typographic points.
    /// </summary>
    private sealed record PageConfiguration(
        double WidthPoints,
        double HeightPoints,
        double MarginLeftPoints,
        double MarginTopPoints,
        double MarginRightPoints,
        double MarginBottomPoints);

    /// <summary>
    /// Хранит текст, ширину, высоту и вертикальную позицию измеренной строки.
    /// </summary>
    private sealed record TextLine(
        string Text,
        double WidthPoints,
        double HeightPoints,
        double TopPoints);

    /// <summary>
    /// Собирает геометрию элементов одной страницы и рассчитывает оставшуюся высоту.
    /// </summary>
    private sealed class PageBuilder
    {
        public PageBuilder(
            int pageNumber,
            int firstBlockIndex,
            double firstBlockOffsetPoints,
            PageConfiguration configuration)
        {
            PageNumber = pageNumber;
            FirstBlockIndex = firstBlockIndex;
            FirstBlockOffsetPoints = firstBlockOffsetPoints;
            Configuration = configuration;
            CursorYPoints = configuration.MarginTopPoints;
        }

        public int PageNumber { get; }
        public int FirstBlockIndex { get; private set; }
        public double FirstBlockOffsetPoints { get; private set; }
        public PageConfiguration Configuration { get; private set; }

        /// <summary>
        /// Применяет параметры непрерывной секции к геометрии текущей страницы.
        /// </summary>
        public void ApplyConfiguration(
            PageConfiguration configuration)
        {
            CursorYPoints +=
                configuration.MarginTopPoints -
                Configuration.MarginTopPoints;
            Configuration = configuration;
        }
        public double CursorYPoints { get; set; }
        public List<DocumentFlowPageElement> Elements { get; } = [];

        public bool HasContent => Elements.Count > 0;

        public double ContentWidthPoints =>
            Math.Max(
                1,
                Configuration.WidthPoints -
                Configuration.MarginLeftPoints -
                Configuration.MarginRightPoints);

        public double ContentBottomPoints =>
            Configuration.HeightPoints -
            Configuration.MarginBottomPoints;

        public double RemainingHeightPoints =>
            Math.Max(
                0,
                ContentBottomPoints - CursorYPoints);

        /// <summary>
        /// Добавляет элемент страницы и перемещает вертикальный курсор к его нижней границе.
        /// </summary>
        public void Add(
            DocumentFlowPageElement element)
        {
            Elements.Add(element);
            CursorYPoints = Math.Max(
                CursorYPoints,
                element.YPoints + element.HeightPoints);
        }
    }

    /// <summary>
    /// Рассчитывает последовательность страниц потокового документа с учётом
    /// секционных размеров и полей, переносов строк, разрывов и правил удержания.
    /// </summary>
    public static IReadOnlyList<DocumentFlowPageLayout> CreatePages(
        DocumentModel document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var pages = new List<PageBuilder>();
        var configuration = new PageConfiguration(
            DefaultPageWidthPoints,
            DefaultPageHeightPoints,
            DefaultMarginPoints,
            DefaultMarginPoints,
            DefaultMarginPoints,
            DefaultMarginPoints);
        PageBuilder? currentPage = null;

        PageBuilder EnsurePage(
            int blockIndex,
            double blockOffsetPoints = 0)
        {
            if (currentPage == null)
            {
                currentPage = new PageBuilder(
                    pages.Count + 1,
                    blockIndex,
                    blockOffsetPoints,
                    configuration);
                pages.Add(currentPage);
            }

            return currentPage;
        }

        void StartPage(
            int blockIndex,
            double blockOffsetPoints = 0)
        {
            currentPage = new PageBuilder(
                pages.Count + 1,
                blockIndex,
                blockOffsetPoints,
                configuration);
            pages.Add(currentPage);
        }

        for (var blockIndex = 0;
             blockIndex < document.Blocks.Count;
             blockIndex++)
        {
            var block = document.Blocks[blockIndex];

            if (block is DocumentSectionProperties section)
            {
                if (section.BreakKind is
                    DocumentSectionBreakKind.NewPage or
                    DocumentSectionBreakKind.EvenPage or
                    DocumentSectionBreakKind.OddPage or
                    DocumentSectionBreakKind.NewColumn &&
                    currentPage?.HasContent == true)
                {
                    StartPage(blockIndex);
                }

                configuration = CreateConfiguration(
                    section,
                    configuration);

                if (currentPage != null)
                {
                    if (currentPage.HasContent)
                    {
                        currentPage.ApplyConfiguration(
                            configuration);
                    }
                    else
                    {
                        currentPage = null;
                        pages.RemoveAt(pages.Count - 1);
                    }
                }

                continue;
            }

            if (block is DocumentFlowBreak flowBreak)
            {
                var startsNewPage = flowBreak.Kind is
                    DocumentFlowBreakKind.Page or
                    DocumentFlowBreakKind.Column;

                if (flowBreak.Kind == DocumentFlowBreakKind.Section)
                {
                    var nextSection = document.Blocks
                        .Skip(blockIndex + 1)
                        .OfType<DocumentSectionProperties>()
                        .FirstOrDefault();

                    startsNewPage = nextSection?.BreakKind is
                        DocumentSectionBreakKind.NewPage or
                        DocumentSectionBreakKind.EvenPage or
                        DocumentSectionBreakKind.OddPage or
                        DocumentSectionBreakKind.NewColumn;
                }

                if (startsNewPage && currentPage?.HasContent == true)
                {
                    currentPage = null;
                }

                continue;
            }

            if (block is DocumentParagraph paragraph)
            {
                if (paragraph.PageBreakBefore &&
                    currentPage?.HasContent == true)
                {
                    currentPage = null;
                }

                var lines = MeasureParagraph(
                    paragraph,
                    configuration,
                    currentPage?.ContentWidthPoints ??
                    GetContentWidth(configuration));
                var spacingBefore = Math.Max(
                    0,
                    paragraph.SpaceBeforePoints ?? 0);
                var spacingAfter = Math.Max(
                    0,
                    paragraph.SpaceAfterPoints ?? 0);
                var totalHeight = spacingBefore +
                    lines.Sum(line => line.HeightPoints) +
                    spacingAfter;
                var keepGroupHeight = paragraph.KeepWithNext
                    ? MeasureKeepWithNextGroup(
                        document.Blocks,
                        blockIndex,
                        configuration)
                    : totalHeight;

                var page = EnsurePage(blockIndex);
                if (page.HasContent &&
                    keepGroupHeight <= GetContentHeight(configuration) &&
                    keepGroupHeight > page.RemainingHeightPoints)
                {
                    StartPage(blockIndex);
                    page = currentPage!;
                }
                else if (paragraph.KeepTogether &&
                         totalHeight <= GetContentHeight(configuration) &&
                         totalHeight > page.RemainingHeightPoints)
                {
                    StartPage(blockIndex);
                    page = currentPage!;
                }

                if (spacingBefore > 0)
                {
                    page.CursorYPoints += spacingBefore;
                }

                var lineIndex = 0;
                while (lineIndex < lines.Count)
                {
                    page = EnsurePage(
                        blockIndex,
                        lines[lineIndex].TopPoints);

                    var availableHeight = page.RemainingHeightPoints;
                    var fitCount = CountLinesThatFit(
                        lines,
                        lineIndex,
                        availableHeight);

                    if (fitCount == 0)
                    {
                        if (page.HasContent)
                        {
                            StartPage(
                                blockIndex,
                                lines[lineIndex].TopPoints);
                            continue;
                        }

                        fitCount = 1;
                    }

                    var remainingLineCount = lines.Count - lineIndex;
                    if (paragraph.WidowControl &&
                        fitCount < remainingLineCount &&
                        remainingLineCount - fitCount == 1)
                    {
                        fitCount--;
                    }

                    if (paragraph.WidowControl &&
                        fitCount == 1 &&
                        lineIndex == 0 &&
                        remainingLineCount > 1)
                    {
                        if (page.HasContent)
                        {
                            StartPage(
                                blockIndex,
                                lines[lineIndex].TopPoints);
                            continue;
                        }

                        fitCount = Math.Min(
                            2,
                            remainingLineCount);
                    }

                    if (fitCount <= 0)
                    {
                        StartPage(
                            blockIndex,
                            lines[lineIndex].TopPoints);
                        continue;
                    }

                    var fragment = lines
                        .Skip(lineIndex)
                        .Take(fitCount)
                        .ToArray();
                    var fragmentHeight = fragment.Sum(
                        line => line.HeightPoints);
                    page.Add(new DocumentFlowPageElement(
                        configuration.MarginLeftPoints +
                        Math.Max(0, paragraph.LeftIndentPoints ?? 0),
                        page.CursorYPoints,
                        Math.Max(
                            1,
                            page.ContentWidthPoints -
                            Math.Max(0, paragraph.LeftIndentPoints ?? 0) -
                            Math.Max(0, paragraph.RightIndentPoints ?? 0)),
                        fragmentHeight,
                        fragment.Select(line => line.Text).ToArray(),
                        fragment.Select(line => line.WidthPoints).ToArray(),
                        fragment.Select(line => line.HeightPoints).ToArray(),
                        IsImage: false,
                        IsTableRow: false,
                        Alignment: paragraph.Alignment));

                    lineIndex += fitCount;

                    if (lineIndex < lines.Count)
                    {
                        StartPage(
                            blockIndex,
                            lines[lineIndex].TopPoints);
                    }
                }

                if (spacingAfter > 0)
                {
                    page = EnsurePage(blockIndex);
                    page.CursorYPoints += spacingAfter;
                }

                continue;
            }

            if (block is DocumentImageBlock imageBlock)
            {
                var size = GetImageSize(
                    imageBlock.Image,
                    configuration);
                var page = EnsurePage(blockIndex);
                if (page.HasContent &&
                    size.Height > page.RemainingHeightPoints)
                {
                    StartPage(blockIndex);
                    page = currentPage!;
                }

                page.Add(new DocumentFlowPageElement(
                    configuration.MarginLeftPoints +
                    (page.ContentWidthPoints - size.Width) / 2,
                    page.CursorYPoints,
                    size.Width,
                    size.Height,
                    Array.Empty<string>(),
                    Array.Empty<double>(),
                    Array.Empty<double>(),
                    IsImage: true,
                    IsTableRow: false));
                continue;
            }

            if (block is DocumentTable table)
            {
                var rows = MeasureTableRows(
                    table,
                    configuration);
                foreach (var row in rows)
                {
                    var page = EnsurePage(blockIndex);
                    if (row.PreventPageSplit &&
                        page.HasContent &&
                        row.HeightPoints <= GetContentHeight(configuration) &&
                        row.HeightPoints > page.RemainingHeightPoints)
                    {
                        StartPage(blockIndex);
                        page = currentPage!;
                    }
                    else if (row.HeightPoints > page.RemainingHeightPoints &&
                             page.HasContent)
                    {
                        StartPage(blockIndex);
                        page = currentPage!;
                    }

                    page.Add(new DocumentFlowPageElement(
                        configuration.MarginLeftPoints,
                        page.CursorYPoints,
                        page.ContentWidthPoints,
                        row.HeightPoints,
                        row.Lines,
                        row.LineWidths,
                        row.LineHeights,
                        IsImage: false,
                        IsTableRow: true));
                }

                continue;
            }

            if (block is DocumentFlowRegion region)
            {
                var regionHeight = MeasureRegion(
                    region,
                    configuration);
                var page = EnsurePage(blockIndex);
                if (page.HasContent &&
                    regionHeight > page.RemainingHeightPoints)
                {
                    StartPage(blockIndex);
                    page = currentPage!;
                }

                page.Add(new DocumentFlowPageElement(
                    configuration.MarginLeftPoints,
                    page.CursorYPoints,
                    page.ContentWidthPoints,
                    regionHeight,
                    Array.Empty<string>(),
                    Array.Empty<double>(),
                    Array.Empty<double>(),
                    IsImage: false,
                    IsTableRow: false));
                continue;
            }

            if (block is DocumentEmbeddedObjectBlock)
            {
                const double embeddedObjectHeight = 36;
                var page = EnsurePage(blockIndex);
                if (page.HasContent &&
                    embeddedObjectHeight > page.RemainingHeightPoints)
                {
                    StartPage(blockIndex);
                    page = currentPage!;
                }

                page.Add(new DocumentFlowPageElement(
                    configuration.MarginLeftPoints,
                    page.CursorYPoints,
                    page.ContentWidthPoints,
                    embeddedObjectHeight,
                    Array.Empty<string>(),
                    Array.Empty<double>(),
                    Array.Empty<double>(),
                    IsImage: false,
                    IsTableRow: false));
            }
        }

        if (pages.Count == 0)
        {
            pages.Add(new PageBuilder(
                1,
                0,
                0,
                configuration));
        }

        return pages
            .Where(page => page.HasContent || pages.Count == 1)
            .Select(page => new DocumentFlowPageLayout(
                page.PageNumber,
                page.FirstBlockIndex,
                page.FirstBlockOffsetPoints,
                page.Configuration.WidthPoints,
                page.Configuration.HeightPoints,
                page.Configuration.MarginLeftPoints,
                page.Configuration.MarginTopPoints,
                page.Elements.ToArray(),
                CreateFingerprint(page)))
            .ToArray();
    }

    /// <summary>
    /// Рассчитывает эффективные размеры страницы и поля по параметрам секции.
    /// </summary>
    private static PageConfiguration CreateConfiguration(
        DocumentSectionProperties section,
        PageConfiguration previous)
    {
        var width = section.PageWidthPoints ?? previous.WidthPoints;
        var height = section.PageHeightPoints ?? previous.HeightPoints;

        if (section.Orientation == DocumentPageOrientation.Landscape &&
            width < height)
        {
            (width, height) = (height, width);
        }
        else if (section.Orientation == DocumentPageOrientation.Portrait &&
                 width > height)
        {
            (width, height) = (height, width);
        }

        return new PageConfiguration(
            Math.Max(72, width),
            Math.Max(72, height),
            Math.Clamp(
                section.MarginLeftPoints ?? previous.MarginLeftPoints,
                0,
                Math.Max(0, width - 1)),
            Math.Clamp(
                section.MarginTopPoints ?? previous.MarginTopPoints,
                0,
                Math.Max(0, height - 1)),
            Math.Clamp(
                section.MarginRightPoints ?? previous.MarginRightPoints,
                0,
                Math.Max(0, width - 1)),
            Math.Clamp(
                section.MarginBottomPoints ?? previous.MarginBottomPoints,
                0,
                Math.Max(0, height - 1)));
    }

    /// <summary>
    /// Измеряет абзац по реальным line bounds WPF с настройками шрифтов и шириной.
    /// </summary>
    private static IReadOnlyList<TextLine> MeasureParagraph(
        DocumentParagraph paragraph,
        PageConfiguration configuration,
        double contentWidthPoints)
    {
        var text = new StringBuilder();
        var ranges = new List<(int Start, int Length, DocumentInline Inline)>();

        foreach (var inline in paragraph.Inlines)
        {
            var value = inline.SoftLineBreak
                ? inline.Text + Environment.NewLine
                : inline.Text;
            if (value.Length == 0)
            {
                if (inline.Image != null)
                {
                    value = "\uFFFC";
                }
                else
                {
                    continue;
                }
            }

            ranges.Add((
                text.Length,
                value.Length,
                inline));
            text.Append(value);
        }

        if (text.Length == 0)
        {
            var emptyLineHeight = DefaultFontSizePoints *
                DefaultLineHeightFactor;
            return
            [
                new TextLine(
                    string.Empty,
                    0,
                    emptyLineHeight,
                    0)
            ];
        }

        var leftIndent = Math.Max(
            0,
            paragraph.LeftIndentPoints ?? 0);
        var rightIndent = Math.Max(
            0,
            paragraph.RightIndentPoints ?? 0);
        var firstLineIndent = paragraph.FirstLineIndentPoints ?? 0;
        var availableWidth = Math.Max(
            1,
            contentWidthPoints - leftIndent - rightIndent -
            Math.Max(0, firstLineIndent));

        var firstInline = paragraph.Inlines.FirstOrDefault();
        var defaultFontSize = Math.Max(
            1,
            firstInline?.FontSizePoints ?? DefaultFontSizePoints);
        var defaultFontFamily = firstInline?.FontFamily;
        var typeface = new Typeface(
            string.IsNullOrWhiteSpace(defaultFontFamily)
                ? new FontFamily("Times New Roman")
                : new FontFamily(defaultFontFamily),
            firstInline?.Italic == true
                ? FontStyles.Italic
                : FontStyles.Normal,
            firstInline?.Bold == true
                ? FontWeights.Bold
                : FontWeights.Normal,
            FontStretches.Normal);
        var fontSizeDip = defaultFontSize / PointsPerDip;
        var formattedText = new FormattedText(
            text.ToString(),
            CultureInfo.CurrentCulture,
            paragraph.RightToLeft
                ? FlowDirection.RightToLeft
                : FlowDirection.LeftToRight,
            typeface,
            fontSizeDip,
            Brushes.Black,
            1.0)
        {
            MaxTextWidth = Math.Max(
                1,
                availableWidth / PointsPerDip),
            Trimming = TextTrimming.None,
            TextAlignment = paragraph.Alignment switch
            {
                DocumentParagraphAlignment.Center => TextAlignment.Center,
                DocumentParagraphAlignment.Right => TextAlignment.Right,
                DocumentParagraphAlignment.Justify => TextAlignment.Justify,
                _ => TextAlignment.Left
            }
        };

        var maximumFontSizePoints = ranges
            .Select(range =>
                range.Inline.FontSizePoints is > 0
                    ? range.Inline.FontSizePoints.Value
                    : defaultFontSize)
            .DefaultIfEmpty(defaultFontSize)
            .Max();
        var lineHeightPoints = paragraph.LineSpacingPoints is > 0
            ? paragraph.LineSpacingPoints.Value
            : maximumFontSizePoints *
              (paragraph.LineSpacingMultiple is > 0
                  ? paragraph.LineSpacingMultiple.Value
                  : DefaultLineHeightFactor);
        if (lineHeightPoints <= 0)
        {
            lineHeightPoints =
                maximumFontSizePoints * DefaultLineHeightFactor;
        }

        formattedText.LineHeight =
            lineHeightPoints / PointsPerDip;

        foreach (var range in ranges)
        {
            if (range.Length == 0)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(range.Inline.FontFamily))
            {
                formattedText.SetFontFamily(
                    new FontFamily(range.Inline.FontFamily),
                    range.Start,
                    range.Length);
            }

            if (range.Inline.FontSizePoints is { } fontSize &&
                fontSize > 0)
            {
                formattedText.SetFontSize(
                    fontSize / PointsPerDip,
                    range.Start,
                    range.Length);
            }

            if (range.Inline.Bold)
            {
                formattedText.SetFontWeight(
                    FontWeights.Bold,
                    range.Start,
                    range.Length);
            }

            if (range.Inline.Italic)
            {
                formattedText.SetFontStyle(
                    FontStyles.Italic,
                    range.Start,
                    range.Length);
            }
        }

        var characterBounds = new List<(Rect Bounds, int Start, int End)>();
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] is '\r' or '\n')
            {
                continue;
            }

            var length = char.IsHighSurrogate(text[index]) &&
                         index + 1 < text.Length &&
                         char.IsLowSurrogate(text[index + 1])
                ? 2
                : 1;
            var geometry = formattedText.BuildHighlightGeometry(
                new Point(0, 0),
                index,
                length);
            var bounds = geometry?.Bounds ?? Rect.Empty;
            if (!bounds.IsEmpty &&
                bounds.Width > 0 &&
                bounds.Height > 0)
            {
                characterBounds.Add((
                    bounds,
                    index,
                    index + length));
            }

            index += length - 1;
        }

        var measuredLines =
            new List<(Rect Bounds, int Start, int End)>();
        foreach (var character in characterBounds.OrderBy(
                     item => item.Bounds.Top))
        {
            var lineIndex = measuredLines.FindIndex(
                line => character.Bounds.Top <= line.Bounds.Bottom + 1 &&
                        character.Bounds.Bottom >= line.Bounds.Top - 1);
            if (lineIndex < 0)
            {
                measuredLines.Add(character);
                continue;
            }

            var line = measuredLines[lineIndex];
            line.Bounds.Union(character.Bounds);
            measuredLines[lineIndex] = (
                line.Bounds,
                Math.Min(line.Start, character.Start),
                Math.Max(line.End, character.End));
        }

        var lineCountFromLayout = Math.Max(
            1,
            (int)Math.Round(
                formattedText.Height / formattedText.LineHeight));
        var lineCount = Math.Max(
            measuredLines.Count,
            lineCountFromLayout);
        var lineGroups = Enumerable.Range(0, lineCount)
            .Select(index =>
            {
                var line = index < measuredLines.Count
                    ? measuredLines[index]
                    : default;
                var width = index < measuredLines.Count
                    ? line.Bounds.Width * PointsPerDip
                    : 0;
                var lineText = index < measuredLines.Count
                    ? text.ToString(
                        line.Start,
                        line.End - line.Start)
                        .Trim('\r', '\n')
                        .Replace("\uFFFC", string.Empty, StringComparison.Ordinal)
                    : string.Empty;

                return new TextLine(
                    lineText,
                    Math.Min(
                        availableWidth,
                        Math.Max(0, width)),
                    lineHeightPoints,
                    index * lineHeightPoints);
            })
            .ToArray();

        if (paragraph.Inlines.Any(inline => inline.Image != null))
        {
            var imageHeight = paragraph.Inlines
                .Where(inline => inline.Image != null)
                .Select(inline => GetImageSize(
                    inline.Image!,
                    configuration).Height)
                .DefaultIfEmpty(0)
                .Max();
            if (imageHeight > 0 && lineGroups.Length > 0)
            {
                var first = lineGroups[0];
                lineGroups[0] = first with
                {
                    HeightPoints = Math.Max(
                        first.HeightPoints,
                        imageHeight)
                };
            }
        }

        return lineGroups;
    }

    /// <summary>
    /// Измеряет высоту последовательности абзацев, связанных KeepWithNext.
    /// </summary>
    private static double MeasureKeepWithNextGroup(
        IReadOnlyList<DocumentBlock> blocks,
        int startIndex,
        PageConfiguration configuration)
    {
        var height = 0.0;
        for (var index = startIndex;
             index < blocks.Count;
             index++)
        {
            if (blocks[index] is not DocumentParagraph paragraph)
            {
                break;
            }

            var lines = MeasureParagraph(
                paragraph,
                configuration,
                GetContentWidth(configuration));
            height += Math.Max(
                0,
                paragraph.SpaceBeforePoints ?? 0);
            height += lines.Sum(line => line.HeightPoints);
            height += Math.Max(
                0,
                paragraph.SpaceAfterPoints ?? 0);

            if (!paragraph.KeepWithNext)
            {
                break;
            }
        }

        return height;
    }

    /// <summary>
    /// Возвращает количество последовательных строк, помещающихся в остаток страницы.
    /// </summary>
    private static int CountLinesThatFit(
        IReadOnlyList<TextLine> lines,
        int startIndex,
        double availableHeight)
    {
        var count = 0;
        var usedHeight = 0.0;

        for (var index = startIndex;
             index < lines.Count;
             index++)
        {
            var lineHeight = lines[index].HeightPoints;
            if (count > 0 &&
                usedHeight + lineHeight > availableHeight)
            {
                break;
            }

            if (count == 0 &&
                lineHeight > availableHeight)
            {
                return 0;
            }

            usedHeight += lineHeight;
            count++;
        }

        return count;
    }

    /// <summary>
    /// Измеряет высоту строк таблицы с учётом ширины и внутренних полей ячеек.
    /// </summary>
    private static IReadOnlyList<(double HeightPoints, string[] Lines, double[] LineWidths, double[] LineHeights, bool PreventPageSplit)>
        MeasureTableRows(
            DocumentTable table,
            PageConfiguration configuration)
    {
        var contentWidth = GetContentWidth(configuration);
        var rowLayouts = new List<(
            double HeightPoints,
            string[] Lines,
            double[] LineWidths,
            double[] LineHeights,
            bool PreventPageSplit)>();

        foreach (var row in table.Rows)
        {
            var fallbackCellWidth = Math.Max(
                1,
                contentWidth / Math.Max(1, row.Cells.Count));
            var rowHeight = Math.Max(
                12,
                row.HeightPoints ?? 0);
            var lineTexts = new List<string>();
            var lineWidths = new List<double>();
            var lineHeights = new List<double>();

            foreach (var cell in row.Cells)
            {
                var cellWidth = Math.Clamp(
                    cell.WidthPoints ?? fallbackCellWidth,
                    1,
                    contentWidth);
                var horizontalPadding =
                    Math.Max(0, cell.PaddingLeftPoints ?? 0) +
                    Math.Max(0, cell.PaddingRightPoints ?? 0);
                var verticalPadding =
                    Math.Max(0, cell.PaddingTopPoints ?? 0) +
                    Math.Max(0, cell.PaddingBottomPoints ?? 0);
                var cellParagraph = new DocumentParagraph
                {
                    Inlines = cell.Inlines,
                    RightToLeft =
                        cell.TextFlow is
                            DocumentTableCellTextFlow.TopToBottomRightToLeft or
                            DocumentTableCellTextFlow.TopToBottomRightToLeftVertical,
                    Preformatted = cell.NoWrap
                };
                var lines = MeasureParagraph(
                    cellParagraph,
                    configuration,
                    Math.Max(
                        1,
                        cellWidth - horizontalPadding));
                var cellHeight = lines.Sum(line => line.HeightPoints) +
                    verticalPadding;
                rowHeight = Math.Max(
                    rowHeight,
                    cellHeight);
                lineTexts.AddRange(
                    lines.Select(line => line.Text));
                lineWidths.AddRange(
                    lines.Select(line => line.WidthPoints));
                lineHeights.AddRange(
                    lines.Select(line => line.HeightPoints));
            }

            if (row.HeightExact &&
                row.HeightPoints is { } exactHeight)
            {
                rowHeight = Math.Max(
                    1,
                    exactHeight);
            }

            rowLayouts.Add((
                rowHeight,
                lineTexts.ToArray(),
                lineWidths.ToArray(),
                lineHeights.ToArray(),
                row.PreventPageSplit));
        }

        return rowLayouts;
    }

    /// <summary>
    /// Рассчитывает размеры встроенного изображения и сохраняет исходные пропорции.
    /// </summary>
    private static Size GetImageSize(
        DocumentImage image,
        PageConfiguration configuration)
    {
        var contentWidth = GetContentWidth(configuration);
        var width = image.WidthPoints ?? 0;
        var height = image.HeightPoints ?? 0;

        if (width <= 0 && image.PixelWidth is > 0)
        {
            width = image.PixelWidth.Value * 72.0 / 96.0;
        }

        if (height <= 0 && image.PixelHeight is > 0)
        {
            height = image.PixelHeight.Value * 72.0 / 96.0;
        }

        if (width <= 0 && height > 0 &&
            image.PixelWidth is > 0 &&
            image.PixelHeight is > 0)
        {
            width = height * image.PixelWidth.Value /
                image.PixelHeight.Value;
        }

        if (height <= 0 && width > 0 &&
            image.PixelWidth is > 0 &&
            image.PixelHeight is > 0)
        {
            height = width * image.PixelHeight.Value /
                image.PixelWidth.Value;
        }

        width = width > 0
            ? width
            : contentWidth;
        height = height > 0
            ? height
            : width * 0.75;

        if (width > contentWidth)
        {
            var scale = contentWidth / width;
            width = contentWidth;
            height *= scale;
        }

        return new Size(
            Math.Max(1, width),
            Math.Max(1, height));
    }

    /// <summary>
    /// Рассчитывает высоту дополнительной секционной области из её абзацев.
    /// </summary>
    private static double MeasureRegion(
        DocumentFlowRegion region,
        PageConfiguration configuration)
    {
        var height = 0.0;
        foreach (var paragraph in region.Blocks.OfType<DocumentParagraph>())
        {
            height += Math.Max(
                0,
                paragraph.SpaceBeforePoints ?? 0);
            height += MeasureParagraph(
                paragraph,
                configuration,
                GetContentWidth(configuration))
                .Sum(line => line.HeightPoints);
            height += Math.Max(
                0,
                paragraph.SpaceAfterPoints ?? 0);
        }

        return Math.Max(
            18,
            height);
    }

    /// <summary>
    /// Возвращает доступную ширину текстовой области секции.
    /// </summary>
    private static double GetContentWidth(
        PageConfiguration configuration)
    {
        return Math.Max(
            1,
            configuration.WidthPoints -
            configuration.MarginLeftPoints -
            configuration.MarginRightPoints);
    }

    /// <summary>
    /// Возвращает доступную высоту текстовой области секции.
    /// </summary>
    private static double GetContentHeight(
        PageConfiguration configuration)
    {
        return Math.Max(
            1,
            configuration.HeightPoints -
            configuration.MarginTopPoints -
            configuration.MarginBottomPoints);
    }

    /// <summary>
    /// Создаёт стабильную fingerprint-строку геометрии страницы и её элементов.
    /// </summary>
    private static string CreateFingerprint(
        PageBuilder page)
    {
        var value = new StringBuilder();
        value.Append(page.Configuration.WidthPoints.ToString(
                "R",
                CultureInfo.InvariantCulture))
            .Append('|')
            .Append(page.Configuration.HeightPoints.ToString(
                "R",
                CultureInfo.InvariantCulture))
            .Append('|')
            .Append(page.Configuration.MarginLeftPoints.ToString(
                "R",
                CultureInfo.InvariantCulture))
            .Append('|')
            .Append(page.Configuration.MarginTopPoints.ToString(
                "R",
                CultureInfo.InvariantCulture))
            .Append('|')
            .Append(page.Configuration.MarginRightPoints.ToString(
                "R",
                CultureInfo.InvariantCulture))
            .Append('|')
            .Append(page.Configuration.MarginBottomPoints.ToString(
                "R",
                CultureInfo.InvariantCulture))
            .Append('|')
            .Append(page.FirstBlockIndex)
            .Append('|')
            .Append(page.FirstBlockOffsetPoints.ToString(
                "R",
                CultureInfo.InvariantCulture));

        foreach (var element in page.Elements)
        {
            value.Append('|')
                .Append(element.XPoints.ToString(
                    "R",
                    CultureInfo.InvariantCulture))
                .Append(',')
                .Append(element.YPoints.ToString(
                    "R",
                    CultureInfo.InvariantCulture))
                .Append(',')
                .Append(element.WidthPoints.ToString(
                    "R",
                    CultureInfo.InvariantCulture))
                .Append(',')
                .Append(element.HeightPoints.ToString(
                    "R",
                    CultureInfo.InvariantCulture))
                .Append(',')
                .Append(element.IsImage ? 'I' : 'T')
                .Append(element.IsTableRow ? 'R' : 'B')
                .Append((int)element.Alignment);

            foreach (var line in element.Lines)
            {
                value.Append(',')
                    .Append(line.Length.ToString(
                        CultureInfo.InvariantCulture))
                    .Append(':')
                    .Append(line);
            }

            foreach (var lineWidth in element.LineWidths)
            {
                value.Append(',')
                    .Append(lineWidth.ToString(
                        "R",
                        CultureInfo.InvariantCulture));
            }

            foreach (var lineHeight in element.LineHeights)
            {
                value.Append(',')
                    .Append(lineHeight.ToString(
                        "R",
                        CultureInfo.InvariantCulture));
            }
        }

        return Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                Encoding.UTF8.GetBytes(value.ToString())));
    }
}

/// <summary>
/// Содержит геометрию одной страницы потокового документа в typographic points.
/// </summary>
internal sealed record DocumentFlowPageLayout(
    int PageNumber,
    int FirstBlockIndex,
    double FirstBlockOffsetPoints,
    double WidthPoints,
    double HeightPoints,
    double MarginLeftPoints,
    double MarginTopPoints,
    IReadOnlyList<DocumentFlowPageElement> Elements,
    string Fingerprint);

/// <summary>
/// Содержит геометрию абзацного фрагмента, табличной строки или изображения страницы.
/// </summary>
internal sealed record DocumentFlowPageElement(
    double XPoints,
    double YPoints,
    double WidthPoints,
    double HeightPoints,
    IReadOnlyList<string> Lines,
    IReadOnlyList<double> LineWidths,
    IReadOnlyList<double> LineHeights,
    bool IsImage,
    bool IsTableRow,
    DocumentParagraphAlignment Alignment = DocumentParagraphAlignment.Left);
