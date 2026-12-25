using System;
using System.Linq;
using Book.Documents;
using Book.Rendering;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет постраничную геометрию потокового DOCX: переносы строк,
    /// продолжение абзацев, явные разрывы страниц и размеры новой секции.
    /// </summary>
    private static void TestDocumentFlowPagination()
    {
        var longText = string.Join(
            " ",
            Enumerable.Repeat(
                "Measured text line wraps through the available page width.",
                80));
        var document = new DocumentModel
        {
            Title = "Measured DOCX pages",
            Blocks =
            [
                new DocumentSectionProperties
                {
                    SectionIndex = 0,
                    PageWidthPoints = 216,
                    PageHeightPoints = 180,
                    MarginLeftPoints = 24,
                    MarginRightPoints = 24,
                    MarginTopPoints = 24,
                    MarginBottomPoints = 24
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = longText,
                            FontSizePoints = 12
                        }
                    ],
                    WidowControl = true,
                    Alignment = DocumentParagraphAlignment.Center
                },
                new DocumentFlowBreak
                {
                    Kind = DocumentFlowBreakKind.Page
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "A new explicit page begins here.",
                            FontSizePoints = 12
                        }
                    ]
                },
                new DocumentFlowBreak
                {
                    Kind = DocumentFlowBreakKind.Section
                },
                new DocumentSectionProperties
                {
                    SectionIndex = 1,
                    BreakKind = DocumentSectionBreakKind.NewPage,
                    Orientation = DocumentPageOrientation.Landscape,
                    PageWidthPoints = 612,
                    PageHeightPoints = 792,
                    MarginLeftPoints = 36,
                    MarginRightPoints = 36,
                    MarginTopPoints = 36,
                    MarginBottomPoints = 36
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Landscape section content.",
                            FontSizePoints = 12
                        }
                    ]
                }
            ]
        };

        var pages = DocumentFlowPagination.CreatePages(document);

        Assert(
            pages.Count >= 3,
            "Measured DOCX text must span multiple pages.");

        AssertEqual(
            216.0,
            pages[0].WidthPoints,
            "DOCX first section page width");
        AssertEqual(
            180.0,
            pages[0].HeightPoints,
            "DOCX first section page height");

        Assert(
            pages[0].Elements.Any(element =>
                element.LineWidths.Count > 1),
            "Measured paragraph must retain multiple visual lines.");
        AssertEqual(
            DocumentParagraphAlignment.Center,
            pages[0].Elements[0].Alignment,
            "Measured paragraph alignment");
        AssertContains(
            string.Join(
                " ",
                pages[0].Elements.SelectMany(element => element.Lines)),
            "Measured text line wraps",
            "Measured paragraph line text");
        Assert(
            pages[0].Fingerprint.Length == 64,
            "Page cache fingerprint must be a SHA-256 value.");

        Assert(
            pages.Skip(1)
                .Any(page =>
                    page.FirstBlockIndex == 1 &&
                    page.FirstBlockOffsetPoints > 0),
            "A continued paragraph page must retain its source block and line offset.");

        var sectionPage = pages[^1];
        AssertEqual(
            792.0,
            sectionPage.WidthPoints,
            "DOCX landscape section page width");
        AssertEqual(
            612.0,
            sectionPage.HeightPoints,
            "DOCX landscape section page height");
        AssertEqual(
            6,
            sectionPage.FirstBlockIndex,
            "DOCX landscape section first body block");

        var paginationRulesDocument = new DocumentModel
        {
            Title = "DOCX paragraph retention",
            Blocks =
            [
                new DocumentSectionProperties
                {
                    SectionIndex = 0,
                    PageWidthPoints = 280,
                    PageHeightPoints = 180,
                    MarginLeftPoints = 20,
                    MarginRightPoints = 20,
                    MarginTopPoints = 20,
                    MarginBottomPoints = 20
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Filler one",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Filler two",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Filler three",
                            FontSizePoints = 12
                        }
                    ],
                    LineSpacingPoints = 20
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Heading one",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Heading two",
                            FontSizePoints = 12
                        }
                    ],
                    LineSpacingPoints = 20,
                    KeepWithNext = true
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Body one",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Body two",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Body three",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Body four",
                            FontSizePoints = 12
                        }
                    ],
                    LineSpacingPoints = 20
                },
                new DocumentParagraph
                {
                    Inlines =
                    [
                        new DocumentInline
                        {
                            Text = "Keep together one",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Keep together two",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Keep together three",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Keep together four",
                            FontSizePoints = 12,
                            SoftLineBreak = true
                        },
                        new DocumentInline
                        {
                            Text = "Keep together five",
                            FontSizePoints = 12
                        }
                    ],
                    LineSpacingPoints = 20,
                    KeepTogether = true
                },
                new DocumentTable
                {
                    Rows =
                    [
                        new DocumentTableRow
                        {
                            HeightPoints = 80,
                            PreventPageSplit = true,
                            Cells =
                            [
                                new DocumentTableCell
                                {
                                    Inlines =
                                    [
                                        new DocumentInline
                                        {
                                            Text = "Table row content",
                                            FontSizePoints = 12
                                        }
                                    ]
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var paginationRulePages =
            DocumentFlowPagination.CreatePages(
                paginationRulesDocument);
        Assert(
            paginationRulePages.Count >= 4,
            "Paragraph retention and table rows must produce the expected page boundaries.");
        AssertEqual(
            1,
            paginationRulePages[0].Elements.Count,
            "KeepWithNext must move a heading and its following paragraph together.");
        AssertEqual(
            2,
            paginationRulePages[1].Elements.Count,
            "KeepWithNext group elements must share one page.");
        AssertEqual(
            1,
            paginationRulePages[2].Elements.Count,
            "KeepTogether paragraph must remain one page element.");
        AssertEqual(
            5,
            paginationRulePages[2].Elements[0].LineWidths.Count,
            "KeepTogether paragraph line count");
        Assert(
            paginationRulePages.Skip(3).First().Elements.Any(
                element => element.IsTableRow),
            "Table row geometry must be represented on a page.");

        var renderedHtml = DocumentHtmlRenderer.Render(
            document,
            new DocumentRenderTheme
            {
                Background = "#FFFFFF",
                Surface = "#FFFFFF",
                Text = "#000000",
                MutedText = "#666666",
                Border = "#CCCCCC",
                Primary = "#3367D6"
            });
        AssertContains(
            renderedHtml,
            "<!--mybook-flow-block:0-->",
            "DOCX first block DOM anchor");
        AssertContains(
            renderedHtml,
            "<!--mybook-flow-block:1-->",
            "DOCX paragraph DOM anchor");

        var pageMapEntries = pages
            .Select(page => (
                page.FirstBlockIndex,
                page.FirstBlockOffsetPoints))
            .ToArray();
        var pageMapScript =
            DocumentReadingPositionScript.CreateSetFlowPageMapScript(
                pageMapEntries);

        static bool RejectsInvalidFlowPageMap(
            (int FirstBlockIndex, double FirstBlockOffsetPoints)[] entries)
        {
            try
            {
                DocumentReadingPositionScript.CreateSetFlowPageMapScript(
                    entries);
            }
            catch (System.IO.InvalidDataException)
            {
                return true;
            }

            return false;
        }
        AssertContains(
            pageMapScript,
            "setFlowPageMap",
            "DOCX flow page map script");
        AssertContains(
            pageMapScript,
            "\"blockIndex\"",
            "DOCX flow page map must preserve source block indices.");
        AssertContains(
            pageMapScript,
            "\"offsetPoints\"",
            "DOCX flow page map must preserve the source offset inside the block.");
        AssertContains(
            pageMapScript,
            "\"pageNumber\":1",
            "DOCX flow page map must assign one-based page numbers.");
        Assert(
            RejectsInvalidFlowPageMap(
                Array.Empty<(int FirstBlockIndex, double FirstBlockOffsetPoints)>()) &&
            RejectsInvalidFlowPageMap(
            [
                (2, 0.0),
                (1, 0.0)
            ]) &&
            RejectsInvalidFlowPageMap(
            [
                (0, double.NaN)
            ]),
            "DOCX flow page map must reject empty, unordered and non-finite entries.");
        AssertContains(
            DocumentReadingPositionScript.CreateInstallScript(
                0,
                "00000000000000000000000000000001"),
            "flowPageElements",
            "DOCX reading position controller flow page mapping");
    }
}
