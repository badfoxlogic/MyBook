using System.Collections.Generic;
using System.Linq;
using Book.Documents;
using Book.Formats.Doc;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет zero-terminated LVLF.rgbxchNums, позиции placeholder в xst
    /// и определение исходного уровня по 16-bit значению placeholder.
    /// </summary>
    private static void TestDocListPlaceholderTerminator()
    {
        const int listId = 9821;
        var list = new DocDocumentReader.DocListDefinition(
            listId,
            false,
            [
                new DocDocumentReader.DocListLevelDefinition(
                    1,
                    0x00,
                    1,
                    "\0.",
                    [1, 0, 2, 3, 4, 5, 6, 7, 8],
                    false,
                    false,
                    0),
                new DocDocumentReader.DocListLevelDefinition(
                    1,
                    0x00,
                    1,
                    "\u0001)",
                    [1, 0, 2, 3, 4, 5, 6, 7, 8],
                    false,
                    false,
                    0),
                new DocDocumentReader.DocListLevelDefinition(
                    1,
                    0x00,
                    1,
                    "\0.\u0002)",
                    [1, 3, 0, 4, 5, 6, 7, 8, 9],
                    false,
                    false,
                    0)
            ]);
        var tables = new DocDocumentReader.DocListTables(
            new Dictionary<int, DocDocumentReader.DocListDefinition>
            {
                [listId] = list
            },
            [
                new DocDocumentReader.DocListOverrideDefinition(
                    listId,
                    new Dictionary<int, DocDocumentReader.DocListLevelOverride>())
            ]);
        var blocks = DocDocumentReader.BuildParagraphs(
            "First\rSecond\rThird\r",
            [
                new DocDocumentReader.DocParagraphFormattingSpan(
                    0,
                    6,
                    new DocDocumentReader.DocParagraphFormatting
                    {
                        ListFormatOverrideRaw = 1,
                        ListLevelRaw = 0
                    }),
                new DocDocumentReader.DocParagraphFormattingSpan(
                    6,
                    13,
                    new DocDocumentReader.DocParagraphFormatting
                    {
                        ListFormatOverrideRaw = 1,
                        ListLevelRaw = 1
                    }),
                new DocDocumentReader.DocParagraphFormattingSpan(
                    13,
                    19,
                    new DocDocumentReader.DocParagraphFormatting
                    {
                        ListFormatOverrideRaw = 1,
                        ListLevelRaw = 2
                    })
            ],
            tables);

        Assert(
            blocks.Cast<DocumentParagraph>()
                .Select(paragraph => paragraph.ListMarkerText)
                .SequenceEqual(["1. ", "1) ", "1.1) "]),
            "DOC LVLF.rgbxchNums должен содержать позиции xst; номер исходного уровня задаёт 16-bit placeholder, а байты после первого нулевого terminator игнорируются.");
    }
}
