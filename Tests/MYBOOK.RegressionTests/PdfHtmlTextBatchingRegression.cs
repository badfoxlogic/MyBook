using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using Book.Diagnostics;
using Book.Documents;
using Book.Formats.Pdf;
using Book.Rendering;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет белый фон HTML-изображений и SVG-подложку для PDF-растров
    /// с alpha channel, opacity или soft masks в независимости от темы страницы.
    /// </summary>
    private static void TestPdfTransparentImageWhiteBackground()
    {
        var transparentPage = new DocumentFixedPage
        {
            PageNumber = 98,
            WidthPoints = 100,
            HeightPoints = 100,
            ImageRuns =
            [
                new DocumentFixedImageRun
                {
                    PaintOrder = 1,
                    Data = [137, 80, 78, 71],
                    ContentType = "image/png",
                    HasAlpha = true,
                    TransformA = 100,
                    TransformB = 0,
                    TransformC = 0,
                    TransformD = 100,
                    TransformE = 0,
                    TransformF = 0
                },
                new DocumentFixedImageRun
                {
                    PaintOrder = 2,
                    Data = [137, 80, 78, 71],
                    ContentType = "image/png",
                    Opacity = 0.5,
                    TransformA = 50,
                    TransformB = 0,
                    TransformC = 0,
                    TransformD = 50,
                    TransformE = 10,
                    TransformF = 10
                }
            ]
        };
        var html = DocumentHtmlRenderer.Render(
            new DocumentModel
            {
                Title = "Transparent image background",
                Blocks = [transparentPage]
            },
            CreateRenderTheme());

        AssertContains(
            html,
            "img { max-width: 100%; height: auto; background-color: #fff !important; }",
            "HTML image elements must render transparent pixels over a white background in every theme.");

        var firstImagePosition = html.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\" preserveAspectRatio",
            StringComparison.Ordinal);
        var alphaBackgroundPosition = html.IndexOf(
            "<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#fff\" transform=\"matrix(100 0 0 100 0 0)\" />",
            StringComparison.Ordinal);
        var secondImagePosition = html.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\" preserveAspectRatio",
            firstImagePosition + 1,
            StringComparison.Ordinal);
        var opacityBackgroundPosition = html.IndexOf(
            "<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#fff\" transform=\"matrix(50 0 0 50 10 10)\" />",
            StringComparison.Ordinal);

        Assert(
            alphaBackgroundPosition >= 0 &&
            alphaBackgroundPosition < firstImagePosition,
            "A PDF image with an alpha channel must have a white SVG rectangle painted before the image.");
        Assert(
            opacityBackgroundPosition >= 0 &&
            opacityBackgroundPosition < secondImagePosition,
            "A PDF image with reduced opacity must composite over an opaque white SVG rectangle.");
    }

    /// <summary>
    /// Проверяет перекрытие общих границ соседних непрозрачных растровых полос
    /// и сохранение исходной геометрии для несмежных paint items.
    /// </summary>
    private static void TestPdfFixedImageSeamOverlap()
    {
        static DocumentFixedImageRun CreateImage(
            int paintOrder,
            double top)
        {
            return new DocumentFixedImageRun
            {
                PaintOrder = paintOrder,
                Data = [0],
                ContentType = "image/jpeg",
                TransformA = 100,
                TransformB = 0,
                TransformC = 0,
                TransformD = 50,
                TransformE = 0,
                TransformF = top
            };
        }

        static string GetImageTag(
            string html,
            int imageIndex)
        {
            var searchPosition = 0;

            for (var index = 0; index <= imageIndex; index++)
            {
                var start = html.IndexOf(
                    "<image ",
                    searchPosition,
                    StringComparison.Ordinal);
                if (start < 0)
                {
                    throw new InvalidOperationException(
                        $"Fixed-page image {imageIndex} was not rendered.");
                }

                var end = html.IndexOf(
                    "/>",
                    start,
                    StringComparison.Ordinal);
                if (end < 0)
                {
                    throw new InvalidOperationException(
                        $"Fixed-page image {imageIndex} is not closed.");
                }

                if (index == imageIndex)
                {
                    return html.Substring(
                        start,
                        end + 2 - start);
                }

                searchPosition = end + 2;
            }

            throw new InvalidOperationException(
                $"Fixed-page image {imageIndex} was not rendered.");
        }

        var adjacentPage = new DocumentFixedPage
        {
            PageNumber = 100,
            WidthPoints = 100,
            HeightPoints = 100,
            ImageRuns =
            [
                CreateImage(1, 0),
                CreateImage(2, 50)
            ]
        };
        var adjacentHtml = DocumentHtmlRenderer.RenderBlocks(
            new DocumentBlock[] { adjacentPage });
        var firstAdjacentImage = GetImageTag(
            adjacentHtml,
            0);
        var secondAdjacentImage = GetImageTag(
            adjacentHtml,
            1);

        Assert(
            firstAdjacentImage.Contains(
                "height=\"1.01\" preserveAspectRatio",
                StringComparison.Ordinal),
            "An opaque image strip must extend by 0.5 points when the next paint item begins at its bottom edge.");
        Assert(
            secondAdjacentImage.Contains(
                "height=\"1\" preserveAspectRatio",
                StringComparison.Ordinal),
            "The final image strip must retain its original dimensions.");

        var interleavedPage = new DocumentFixedPage
        {
            PageNumber = 101,
            WidthPoints = 100,
            HeightPoints = 100,
            ImageRuns =
            [
                CreateImage(1, 0),
                CreateImage(3, 50)
            ],
            TextRuns =
            [
                new DocumentFixedTextRun
                {
                    PaintOrder = 2,
                    Text = "Overlay",
                    XPoints = 5,
                    YPoints = 10,
                    FontSizePoints = 8
                }
            ]
        };
        var interleavedHtml = DocumentHtmlRenderer.RenderBlocks(
            new DocumentBlock[] { interleavedPage });

        Assert(
            !GetImageTag(interleavedHtml, 0).Contains(
                "height=\"1.01\"",
                StringComparison.Ordinal) &&
            GetImageTag(interleavedHtml, 1).Contains(
                "height=\"1\" preserveAspectRatio",
                StringComparison.Ordinal),
            "An image strip must retain its original geometry when another paint item separates the images.");
    }

    /// <summary>
    /// Проверяет группировку PDF text runs, восстановление геометрии ведущих пробелов,
    /// fallback некорректных ширин, геометрическое выделение текста, изоляцию CSS-классов,
    /// прокрутку и selectable overlays. MYBOOK_PDF_RENDER_SMOKE_PATH включает чтение
    /// и полный HTML-рендеринг указанного PDF-файла.
    /// </summary>
    private static void TestPdfHtmlTextBatching()
    {
        TestPdfTransparentImageWhiteBackground();
        TestPdfFixedImageSeamOverlap();

        var document = new DocumentModel
        {
            Title = "PDF text batching",
            Blocks =
            [
                new DocumentFixedPage
                {
                    PageNumber = 1,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "A",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 5
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 2,
                            Text = "B",
                            XPoints = 20,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 6
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 3,
                            Text = "C",
                            XPoints = 30,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 7,
                            FillColor = "#FF0000"
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 4,
                            Text = "D",
                            XPoints = 40,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 8,
                            FillColor = "#FF0000"
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 5,
                            Text = "E",
                            XPoints = 50,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 9
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 6,
                            Text = "F",
                            XPoints = 60,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 10
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 7,
                            Text = " 41",
                            XPoints = 70,
                            YPoints = 40,
                            FontSizePoints = 12,
                            WidthPoints = 300,
                            WordSpacingPoints = 285,
                            LeadingWordSpacingTextLength = 1,
                            LeadingWordSpacingAdvancePoints = 285
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 2,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = " italic",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 20,
                            WordSpacingPoints = 4,
                            LeadingWordSpacingTextLength = 1,
                            LeadingWordSpacingAdvancePoints = 4,
                            Italic = true,
                            SelectableOverlay = true
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 3,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "G",
                            XPoints = 10,
                            YPoints = 30,
                            FontSizePoints = 12,
                            WidthPoints = 5,
                            SelectableOverlay = true
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 2,
                            Text = "H",
                            XPoints = 20,
                            YPoints = 30,
                            FontSizePoints = 12,
                            WidthPoints = 6,
                            SelectableOverlay = true
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 4,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "   ",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 6,
                            LeadingWordSpacingTextLength = 3,
                            LeadingWordSpacingAdvancePoints = 6
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 5,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "  ",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 4,
                            LeadingWordSpacingTextLength = 2,
                            LeadingWordSpacingAdvancePoints = 4,
                            SelectableOverlay = true
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 6,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "  ",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 4,
                            LeadingWordSpacingTextLength = 2,
                            LeadingWordSpacingAdvancePoints = 4
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 2,
                            Text = "Z",
                            XPoints = 20,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 5
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 7,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "Fallback text",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 0,
                            LeadingWordSpacingTextLength = 100,
                            LeadingWordSpacingAdvancePoints = double.NaN
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 8,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = " X",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 3,
                            LeadingWordSpacingTextLength = 1,
                            LeadingWordSpacingAdvancePoints = 5
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 9,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "Covered by scan",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 80
                        }
                    ],
                    ImageRuns =
                    [
                        new DocumentFixedImageRun
                        {
                            PaintOrder = 2,
                            Data = [137, 80, 78, 71],
                            ContentType = "image/png",
                            TransformA = 200,
                            TransformB = 0,
                            TransformC = 0,
                            TransformD = 200,
                            TransformE = 0,
                            TransformF = 0
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 10,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 1,
                            Text = "Invisible before image",
                            XPoints = 10,
                            YPoints = 20,
                            FontSizePoints = 12,
                            WidthPoints = 100,
                            SelectableOverlay = true
                        },
                        new DocumentFixedTextRun
                        {
                            PaintOrder = 3,
                            Text = "Invisible after image",
                            XPoints = 10,
                            YPoints = 40,
                            FontSizePoints = 12,
                            WidthPoints = 100,
                            SelectableOverlay = true
                        }
                    ],
                    ImageRuns =
                    [
                        new DocumentFixedImageRun
                        {
                            PaintOrder = 2,
                            Data = [137, 80, 78, 71],
                            ContentType = "image/png",
                            TransformA = 200,
                            TransformB = 0,
                            TransformC = 0,
                            TransformD = 200,
                            TransformE = 0,
                            TransformF = 0
                        }
                    ]
                }
            ]
        };

        var html = DocumentHtmlRenderer.Render(
            document,
            CreateRenderTheme());

        var coveredPageStart = html.IndexOf(
            "id=\"page-9\"",
            StringComparison.Ordinal);
        var coveredPageEnd = html.IndexOf(
            "</svg>",
            coveredPageStart,
            StringComparison.Ordinal);
        var coveredPageHtml = html.Substring(
            coveredPageStart,
            coveredPageEnd + "</svg>".Length - coveredPageStart);
        var coveredTextPosition = coveredPageHtml.IndexOf(
            ">Covered by scan</text>",
            StringComparison.Ordinal);
        var coveredImagePosition = coveredPageHtml.IndexOf(
            "<image ",
            StringComparison.Ordinal);

        Assert(
            coveredTextPosition >= 0 &&
            coveredImagePosition > coveredTextPosition &&
            CountOccurrences(
                coveredPageHtml,
                "Covered by scan") == 1 &&
            !coveredPageHtml.Contains(
                "fixed-page-text-overlay",
                StringComparison.Ordinal),
            "Text covered by a later source image must remain once in its original paint order without a duplicate transparent glyph layer.");

        var orderedOverlayPageStart = html.IndexOf(
            "id=\"page-10\"",
            StringComparison.Ordinal);
        var orderedOverlayPageEnd = html.IndexOf(
            "</svg>",
            orderedOverlayPageStart,
            StringComparison.Ordinal);
        var orderedOverlayPageHtml = html.Substring(
            orderedOverlayPageStart,
            orderedOverlayPageEnd + "</svg>".Length - orderedOverlayPageStart);
        var firstSourceOverlay = orderedOverlayPageHtml.IndexOf(
            "<text class=\"fixed-page-text-overlay\">",
            StringComparison.Ordinal);
        var sourceImage = orderedOverlayPageHtml.IndexOf(
            "<image ",
            StringComparison.Ordinal);
        var secondSourceOverlay = orderedOverlayPageHtml.LastIndexOf(
            "<text class=\"fixed-page-text-overlay\">",
            StringComparison.Ordinal);

        Assert(
            firstSourceOverlay >= 0 &&
            firstSourceOverlay < sourceImage &&
            sourceImage < secondSourceOverlay &&
            CountOccurrences(
                orderedOverlayPageHtml,
                "Invisible before image") == 1 &&
            CountOccurrences(
                orderedOverlayPageHtml,
                "Invisible after image") == 1,
            "Invisible OCR text must retain its source PaintOrder relative to images.");

        var smokePath = Environment.GetEnvironmentVariable(
            "MYBOOK_PDF_RENDER_SMOKE_PATH");
        if (!string.IsNullOrWhiteSpace(smokePath))
        {
            ParserTrace.Configure(
                true,
                "MYBOOK");
            DocumentModel smokeDocument;
            var smokeReadTimer = Stopwatch.StartNew();

            try
            {
                using var trace = ParserTrace.BeginDocument(
                    smokePath,
                    ".pdf");
                smokeDocument = PdfDocumentReader.Read(
                    smokePath,
                    deferFixedPageImages: true);
            }
            finally
            {
                smokeReadTimer.Stop();
                ParserTrace.Configure(
                    false,
                    "MYBOOK");
            }
            var smokePages = smokeDocument.Blocks
                .OfType<DocumentFixedPage>()
                .ToArray();

            Assert(
                smokePages.Length > 0,
                "PDF smoke input must contain at least one fixed page.");

            var smokeImages = smokePages
                .SelectMany(page => page.ImageRuns)
                .ToArray();
            var smokeTextRuns = smokePages
                .SelectMany(page => page.TextRuns)
                .ToArray();
            var smokeTextCharacters = smokeTextRuns.Sum(run => run.Text.Length);
            var smokeSelectableTextRuns = smokeTextRuns.Count(
                run => run.SelectableOverlay);
            var smokeTextRunsWithClips = smokeTextRuns.Count(
                run => run.ClipPaths.Count != 0);
            var smokeZeroOpacityTextRuns = smokeTextRuns.Count(
                run => run.Opacity == 0);
            var smokeNonZeroOpacityTextRuns = smokeTextRuns.Count(
                run => run.Opacity != 0);
            var smokeTextFontCount = smokeTextRuns
                .Select(run => run.FontFamily)
                .Distinct()
                .Count();
            var smokeTextRunsBeforeLastImage = smokePages.Sum(page =>
            {
                if (page.ImageRuns.Count == 0)
                {
                    return 0;
                }

                var lastImagePaintOrder = page.ImageRuns.Max(
                    run => run.PaintOrder);
                return page.TextRuns.Count(
                    run => run.PaintOrder < lastImagePaintOrder);
            });
            var smokeTextRunsAfterLastImage = smokePages.Sum(page =>
            {
                if (page.ImageRuns.Count == 0)
                {
                    return page.TextRuns.Count;
                }

                var lastImagePaintOrder = page.ImageRuns.Max(
                    run => run.PaintOrder);
                return page.TextRuns.Count(
                    run => run.PaintOrder > lastImagePaintOrder);
            });

            var smokeDiagnosticPage = smokePages.FirstOrDefault(
                page => page.PageNumber == 10);
            if (smokeDiagnosticPage != null &&
                smokeDiagnosticPage.ImageRuns.Count > 0)
            {
                var imageDetails = string.Join(
                    "|",
                    smokeDiagnosticPage.ImageRuns.Select(image =>
                        $"{image.PaintOrder}:{image.TransformA},{image.TransformB},{image.TransformC},{image.TransformD},{image.TransformE},{image.TransformF}:alpha={image.HasAlpha}:opacity={image.Opacity}:mask={image.SoftMaskActive}:blend={image.BlendMode}:softmask-bytes={image.SoftMaskData?.Length ?? 0}:explicitmask-bytes={image.ExplicitMaskData?.Length ?? 0}"));
                var consecutiveTextPairs = 0;
                var sameStyleTextPairs = 0;
                var exactTextPositionPairs = 0;
                var nearTextPositionPairs = 0;
                var minimumAbsoluteTextGap = double.PositiveInfinity;
                var maximumAbsoluteTextGap = 0.0;

                for (var index = 1;
                     index < smokeDiagnosticPage.TextRuns.Count;
                     index++)
                {
                    var previous = smokeDiagnosticPage.TextRuns[index - 1];
                    var current = smokeDiagnosticPage.TextRuns[index];

                    if (previous.PaintOrder + 1 != current.PaintOrder)
                    {
                        continue;
                    }

                    consecutiveTextPairs++;

                    if (previous.FontSizePoints != current.FontSizePoints ||
                        previous.FontFamily != current.FontFamily ||
                        previous.Bold != current.Bold ||
                        previous.Italic != current.Italic ||
                        previous.FillColor != current.FillColor ||
                        previous.Opacity != current.Opacity ||
                        previous.BlendMode != current.BlendMode ||
                        previous.FillOverprint != current.FillOverprint ||
                        previous.OverprintMode != current.OverprintMode ||
                        previous.ClipPaths.Count != current.ClipPaths.Count ||
                        previous.SoftMask != current.SoftMask ||
                        previous.SoftMaskActive != current.SoftMaskActive ||
                        previous.TopAligned != current.TopAligned)
                    {
                        continue;
                    }

                    sameStyleTextPairs++;

                    if (previous.WidthPoints is not { } previousWidth)
                    {
                        continue;
                    }

                    var gapX =
                        current.XPoints -
                        (previous.XPoints + previousWidth);
                    var gapY = current.YPoints - previous.YPoints;
                    var absoluteGap = Math.Sqrt(
                        gapX * gapX +
                        gapY * gapY);

                    minimumAbsoluteTextGap = Math.Min(
                        minimumAbsoluteTextGap,
                        absoluteGap);
                    maximumAbsoluteTextGap = Math.Max(
                        maximumAbsoluteTextGap,
                        absoluteGap);

                    if (absoluteGap == 0)
                    {
                        exactTextPositionPairs++;
                    }

                    if (absoluteGap <= 0.000001)
                    {
                        nearTextPositionPairs++;
                    }
                }

                Console.WriteLine(
                    $"PDF page 10 images={imageDetails}, text-before={smokeDiagnosticPage.TextRuns.Count(run => run.PaintOrder < smokeDiagnosticPage.ImageRuns.Max(image => image.PaintOrder))}, text-after={smokeDiagnosticPage.TextRuns.Count(run => run.PaintOrder > smokeDiagnosticPage.ImageRuns.Max(image => image.PaintOrder))}, selectable={smokeDiagnosticPage.TextRuns.Count(run => run.SelectableOverlay)}, opacity-zero={smokeDiagnosticPage.TextRuns.Count(run => run.Opacity == 0)}, consecutive-text-pairs={consecutiveTextPairs}, same-style-pairs={sameStyleTextPairs}, exact-geometry-pairs={exactTextPositionPairs}, near-geometry-pairs={nearTextPositionPairs}, min-gap={minimumAbsoluteTextGap:0.########}, max-gap={maximumAbsoluteTextGap:0.########}, first-text={string.Join("|", smokeDiagnosticPage.TextRuns.Take(8).Select(run => run.PaintOrder.ToString() + ":" + run.Text))}");
            }

            Assert(
                smokeImages.Length > 0,
                "PDF smoke input must resolve Form XObjects into visible page images.");

            var firstPageImages = smokePages[0].ImageRuns;
            Assert(
                firstPageImages.Count > 0,
                "PDF smoke input must provide image placements on its first page.");

            for (var imageIndex = 0;
                 imageIndex < firstPageImages.Count;
                 imageIndex++)
            {
                var image = firstPageImages[imageIndex];
                byte[] raster;
                byte[]? maskRaster = null;
                var contentType = image.ContentType;

                try
                {
                    if (image.DeferredResourceProvider != null)
                    {
                        var resource =
                            image.DeferredResourceProvider(
                                CancellationToken.None);
                        raster = resource.Data;
                        maskRaster = resource.IntrinsicMaskData;
                        contentType = resource.ContentType;
                    }
                    else if (image.DeferredDataProvider != null)
                    {
                        raster = image.DeferredDataProvider(
                            CancellationToken.None);
                    }
                    else
                    {
                        raster = image.Data;
                    }
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException(
                        $"PDF smoke page 1 image {imageIndex} could not be decoded.",
                        error);
                }

                var bitmap = BitmapDecoder.Create(
                    new MemoryStream(raster),
                    BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad).Frames[0];

                Assert(
                    bitmap.PixelWidth > 1 &&
                    bitmap.PixelHeight > 1 &&
                    contentType is "image/png" or "image/jpeg",
                    $"PDF smoke page 1 image {imageIndex} must retain a supported raster MIME type and its original dimensions.");

                var imageDumpDirectory = Environment.GetEnvironmentVariable(
                    "MYBOOK_PDF_RENDER_SMOKE_DUMP_DIR");
                if (!string.IsNullOrWhiteSpace(imageDumpDirectory))
                {
                    Directory.CreateDirectory(imageDumpDirectory);
                    var extension = contentType switch
                    {
                        "image/png" => ".png",
                        "image/jpeg" => ".jpg",
                        _ => throw new InvalidOperationException(
                            $"Unsupported PDF smoke image type '{contentType}'.")
                    };
                    File.WriteAllBytes(
                        Path.Combine(
                            imageDumpDirectory,
                            $"page-1-image-{imageIndex}{extension}"),
                        raster);
                }

                var transform = string.Join(
                    ";",
                    new[]
                    {
                        image.TransformA,
                        image.TransformB,
                        image.TransformC,
                        image.TransformD,
                        image.TransformE,
                        image.TransformF
                    }.Select(value => value.ToString(
                        "R",
                        CultureInfo.InvariantCulture)));
                var bounds = string.Join(
                    ";",
                    new[]
                    {
                        image.TransformE,
                        image.TransformF,
                        image.TransformE + image.TransformA,
                        image.TransformF + image.TransformB,
                        image.TransformE + image.TransformC,
                        image.TransformF + image.TransformD,
                        image.TransformE + image.TransformA + image.TransformC,
                        image.TransformF + image.TransformB + image.TransformD
                    }.Select(value => value.ToString(
                        "R",
                        CultureInfo.InvariantCulture)));

                Console.WriteLine(
                    $"PDF page 1 image={imageIndex} paint-order={image.PaintOrder} raster={bitmap.PixelWidth}x{bitmap.PixelHeight} content-type={contentType} bytes={raster.Length} transform={transform} bounds={bounds} alpha={image.HasAlpha} soft-mask={image.SoftMaskActive} deferred-mask={image.HasDeferredIntrinsicMask} resource-provider={image.DeferredResourceProvider != null}");

                if (image.HasDeferredIntrinsicMask)
                {
                    Assert(
                        maskRaster is { Length: > 24 } &&
                        maskRaster.AsSpan(0, 8).SequenceEqual(
                            new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
                        $"PDF smoke page 1 image {imageIndex} must decode its intrinsic mask as PNG.");
                }
            }

            Console.WriteLine(
                $"PDF page 1 images decoded={firstPageImages.Count}");

            var smokeImage = smokeImages[0];
            byte[] smokeRaster;
            var smokeContentType = smokeImage.ContentType;

            if (smokeImage.DeferredResourceProvider != null)
            {
                var smokeResource = smokeImage.DeferredResourceProvider(
                    CancellationToken.None);
                smokeRaster = smokeResource.Data;
                smokeContentType = smokeResource.ContentType;
            }
            else if (smokeImage.DeferredDataProvider != null)
            {
                smokeRaster = smokeImage.DeferredDataProvider(
                    CancellationToken.None);
            }
            else
            {
                smokeRaster = smokeImage.Data;
            }

            var smokeBitmap = BitmapDecoder.Create(
                new MemoryStream(smokeRaster),
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad).Frames[0];

            Assert(
                smokeBitmap.PixelWidth > 1 &&
                smokeBitmap.PixelHeight > 1 &&
                smokeContentType is "image/png" or "image/jpeg",
                "PDF smoke input must produce its original Form XObject raster instead of a one-pixel fallback.");

            Console.WriteLine(
                $"PDF first Form XObject image={smokeBitmap.PixelWidth}x{smokeBitmap.PixelHeight} content-type={smokeContentType} bytes={smokeRaster.Length}");

            var smokeMaskedImage = smokeImages.FirstOrDefault(
                image => image.HasDeferredIntrinsicMask);

            if (smokeMaskedImage != null)
            {
                Assert(
                    smokeMaskedImage.DeferredResourceProvider != null,
                    "PDF smoke input must defer intrinsic image masks together with their source rasters.");

                var smokeMaskedResource =
                    smokeMaskedImage.DeferredResourceProvider!(
                        CancellationToken.None);

                Assert(
                    smokeMaskedResource.Data.Length > 24 &&
                    smokeMaskedResource.Data.AsSpan(0, 8).SequenceEqual(
                        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
                    smokeMaskedResource.IntrinsicMaskData is { Length: > 24 } smokeMask &&
                    smokeMask.AsSpan(0, 8).SequenceEqual(
                        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
                    "PDF smoke input must decode a masked Form XObject image and its mask as separate PNG rasters.");
            }

            var smokeRenderTimer = Stopwatch.StartNew();
            var smokeHtml = DocumentHtmlRenderer.Render(
                smokeDocument,
                CreateRenderTheme());
            smokeRenderTimer.Stop();

            var firstPageStart = smokeHtml.IndexOf(
                "id=\"page-1\"",
                StringComparison.Ordinal);
            var firstPageSectionStart = firstPageStart < 0
                ? -1
                : smokeHtml.LastIndexOf(
                    "<section",
                    firstPageStart,
                    StringComparison.Ordinal);
            var firstPageSectionEnd = firstPageSectionStart < 0
                ? -1
                : smokeHtml.IndexOf(
                    "</section>",
                    firstPageStart,
                    StringComparison.Ordinal);
            Assert(
                firstPageSectionStart >= 0 &&
                firstPageSectionEnd > firstPageStart,
                "PDF smoke input must render its first fixed page as a section.");
            var firstPageHtml = smokeHtml.Substring(
                firstPageSectionStart,
                firstPageSectionEnd + "</section>".Length -
                    firstPageSectionStart);
            var firstPageImageOverlapCount = 0;
            var overlapSearchPosition = 0;

            while ((overlapSearchPosition = firstPageHtml.IndexOf(
                        "height=\"1.007\"",
                        overlapSearchPosition,
                        StringComparison.Ordinal)) >= 0)
            {
                firstPageImageOverlapCount++;
                overlapSearchPosition += "height=\"1.007\"".Length;
            }

            var expectedFirstPageImageOverlapCount =
                firstPageImages.Count == 1
                    ? 0
                    : 8;
            Assert(
                firstPageImageOverlapCount == expectedFirstPageImageOverlapCount,
                $"PDF smoke first page image overlaps must match its source image layout; actual overlaps={firstPageImageOverlapCount}, expected={expectedFirstPageImageOverlapCount}.");

            AssertContains(
                smokeHtml,
                "<html",
                "PDF smoke input must produce a complete HTML document.");
            AssertContains(
                smokeHtml,
                "data-mybook-page-image",
                "PDF smoke input must emit deferred Form XObject images in its page HTML.");
            if (smokeImages.Any(image => image.HasDeferredIntrinsicMask))
            {
                AssertContains(
                    smokeHtml,
                    "data-mybook-page-image-mask-page",
                    "PDF smoke input must emit deferred intrinsic mask placeholders alongside their page images.");
            }

            Assert(
                smokeDocument.Blocks.Count == smokePages.Length,
                "PDF smoke input must contain only fixed-page blocks for incremental rendering.");

            var incrementalHtml = new StringBuilder(
                DocumentHtmlRenderer.RenderDocumentStart(
                    smokeDocument,
                    CreateRenderTheme()));

            for (var offset = 0;
                 offset < smokeDocument.Blocks.Count;
                 offset += 3)
            {
                var batch = smokeDocument.Blocks
                    .Skip(offset)
                    .Take(3)
                    .ToArray();

                incrementalHtml.Append(
                    DocumentHtmlRenderer.RenderBlocks(batch));
            }

            incrementalHtml.Append(
                DocumentHtmlRenderer.RenderDocumentEnd());

            Assert(
                string.Equals(
                    smokeHtml,
                    incrementalHtml.ToString(),
                    StringComparison.Ordinal),
                "Incremental fixed-page HTML batches must reproduce the complete document markup exactly.");

            var pageImageScript =
                DocumentFixedPageImageScript.CreateInstallScript(
                    "00000000000000000000000000000000");

            var visiblePagePriorityOffset = pageImageScript.IndexOf(
                "for (let index = firstVisibleIndex;",
                StringComparison.Ordinal);
            var lowerPrefetchPriorityOffset = pageImageScript.IndexOf(
                "for (let index = lastVisibleIndex + 1;",
                StringComparison.Ordinal);
            var upperPrefetchPriorityOffset = pageImageScript.IndexOf(
                "for (let index = firstVisibleIndex - 1;",
                StringComparison.Ordinal);

            Assert(
                visiblePagePriorityOffset >= 0 &&
                lowerPrefetchPriorityOffset > visiblePagePriorityOffset &&
                upperPrefetchPriorityOffset > lowerPrefetchPriorityOffset,
                "The deferred page-image loader must prioritize every visible page from top to bottom, then two pages below, then two pages above.");

            AssertContains(
                pageImageScript,
                "getVisiblePageRange",
                "The deferred page-image loader must determine the complete visible page range from viewport geometry.");
            AssertContains(
                pageImageScript,
                "bounds.bottom <= 0 ||",
                "The deferred page-image loader must exclude pages above the viewport.");
            AssertContains(
                pageImageScript,
                "bounds.top >= viewportHeight",
                "The deferred page-image loader must exclude pages below the viewport.");
            AssertContains(
                pageImageScript,
                "orderedPageNumbers,",
                "The deferred page-image loader must enqueue images in the current viewport priority order.");
            AssertContains(
                pageImageScript,
                "image.dataset.loaded === \"true\" ||",
                "The deferred page-image loader must skip images already loaded in the active DOM.");
            AssertContains(
                pageImageScript,
                "registerNewPages();",
                "The deferred page-image loader must register pages appended after WebView2 navigation.");
            AssertContains(
                pageImageScript,
                "refreshPages: pageNumbers => {",
                "The deferred page-image loader must rebind image references after a visible page is rendered again.");
            AssertContains(
                pageImageScript,
                "copyResourceState",
                "Visible-page rendering must preserve loaded image URLs and pending image requests.");

            var readingPositionScript =
                DocumentReadingPositionScript.CreateInstallScript(
                    0,
                    null,
                    0,
                    "scroll",
                    "00000000000000000000000000000000");

            AssertContains(
                readingPositionScript,
                "let pageElements = [];",
                "The reading-position script must retain a mutable page registry for incremental fixed-page rendering.");
            AssertContains(
                readingPositionScript,
                "refreshPageElements();",
                "The reading-position script must rebuild its fixed-page registry after new page blocks are inserted.");
            AssertContains(
                readingPositionScript,
                "updatePages: () => {",
                "The reading-position script must expose a page-registration update for the HTML stream.");
            AssertContains(
                readingPositionScript,
                "totalPageCount: totalPageCount",
                "The reading-position snapshot must report the dynamically registered fixed-page count.");

            Console.WriteLine(
                $"PDF smoke rendered {smokePages.Length} pages, images={smokeImages.Length}, seam-overlaps={firstPageImageOverlapCount}, text-runs={smokeTextRuns.Length}, clipped={smokeTextRunsWithClips}, selectable={smokeSelectableTextRuns}, opacity-zero={smokeZeroOpacityTextRuns}, opacity-nonzero={smokeNonZeroOpacityTextRuns}, fonts={smokeTextFontCount}, text-characters={smokeTextCharacters}, before-image={smokeTextRunsBeforeLastImage}, after-image={smokeTextRunsAfterLastImage}, first-image={smokeBitmap.PixelWidth}x{smokeBitmap.PixelHeight}, read={smokeReadTimer.Elapsed.TotalSeconds:0.000}s, html={smokeHtml.Length} characters, render={smokeRenderTimer.Elapsed.TotalSeconds:0.000}s.");
        }

        AssertContains(
            html,
            "<text x=\"16\" y=\"20\" font-size=\"12\"></text>",
            "A fixed text run containing only leading word spaces must not require a positive remaining text width.");
        AssertContains(
            html,
            "x=\"14\" y=\"20\"></tspan>",
            "Selectable fixed text overlays must preserve a whitespace-only run without a negative textLength.");
        AssertContains(
            html,
            "<tspan x=\"14\" y=\"20\"></tspan><tspan x=\"20\" y=\"20\" textLength=\"5\" lengthAdjust=\"spacing\">Z</tspan>",
            "Grouped fixed text runs must skip an empty leading-space width and continue rendering following glyphs.");
        AssertContains(
            html,
            "<text x=\"10\" y=\"20\" font-size=\"12\">Fallback text</text>",
            "Invalid leading word-space metadata and nonpositive source width must retain the original text without aborting the page.");
        AssertContains(
            html,
            "<text x=\"15\" y=\"20\" font-size=\"12\">X</text>",
            "A nonpositive width remaining after a valid leading prefix must omit textLength and preserve the visible glyph.");
        AssertContains(
            html,
            "scrollbar-width: auto;",
            "Generated documents must retain the native standard-width scrollbar.");
        AssertContains(
            html,
            "scrollbar-gutter: stable;",
            "Generated documents must reserve the native scrollbar gutter.");
        Assert(
            !html.Contains("scrollbar-width:none", StringComparison.Ordinal) &&
            !html.Contains("mybook-scrollbar-zone", StringComparison.Ordinal),
            "Generated documents must not hide the native scrollbar or create a custom scrollbar overlay.");
        var textSelectionScript =
            DocumentFixedTextSelectionScript.CreateInstallScript();
        AssertContains(
            textSelectionScript,
            "window.__mybookFixedTextSelectionInstalled",
            "The WebView2 selection handler must expose its installation state.");
        AssertContains(
            textSelectionScript,
            "getExtentOfChar(index)",
            "Fixed-page drag selection must resolve the nearest character from SVG glyph geometry.");
        AssertContains(
            textSelectionScript,
            "characters.length < characterCount",
            "Fixed-page drag selection must retain all SVG-addressable characters when trailing whitespace has no character geometry.");
        AssertContains(
            textSelectionScript,
            "unmappedCharacters.some(character =>",
            "Fixed-page drag selection must validate text characters that have no SVG character index.");
        AssertContains(
            textSelectionScript,
            "/^\\s+$/u.test(character.value)",
            "Fixed-page drag selection may omit only trailing whitespace that has no SVG character geometry.");
        AssertContains(
            textSelectionScript,
            "selection.setBaseAndExtent(",
            "Fixed-page drag selection must preserve its anchor and current focus positions.");
        AssertContains(
            textSelectionScript,
            "updateSelectionHighlight",
            "Fixed-page text selection must render a separate glyph highlight without duplicating text.");
        AssertContains(
            textSelectionScript,
            "range.comparePoint(",
            "Fixed-page selection highlighting must follow the selected source text nodes.");
        AssertContains(
            textSelectionScript,
            "document.elementFromPoint(",
            "Fixed-page selection highlighting must identify glyphs covered by a source image.");
        AssertContains(
            html,
            ".fixed-page-selection-highlight",
            "Selection highlighting for text under images must use separate SVG geometry.");
        AssertContains(
            textSelectionScript,
            "event.clientX",
            "Fixed-page drag selection must use the actual pointer position.");
        AssertContains(
            textSelectionScript,
            "\"pointerdown\"",
            "Fixed-page text selection must start from native pointer input.");
        AssertContains(
            textSelectionScript,
            "\"pointermove\"",
            "Fixed-page text selection must follow pointer movement.");
        AssertContains(
            html,
            "pointer-events: all;",
            "Transparent OCR glyphs must receive pointer hit testing over scanned page images.");
        AssertContains(
            html,
            "text.fixed-page-text-overlay::selection",
            "Selected OCR glyphs must render a visible selection highlight.");
        AssertContains(
            textSelectionScript,
            ".fixed-page-text-overlay",
            "Fixed-page drag selection must resolve transparent OCR text geometry.");
        AssertContains(
            textSelectionScript,
            "text:not(.fixed-page-text-overlay)",
            "Fixed-page drag selection must also resolve ordinary SVG text runs when the OCR overlay does not contain their geometry.");
        Assert(
            !textSelectionScript.Contains(
                ".fixed-page-maparea, .fixed-page-text-overlay",
                StringComparison.Ordinal),
            "Fixed-page drag selection must process mouse events targeted at transparent OCR text.");
        Assert(
            !html.Contains("<script>", StringComparison.Ordinal),
            "Generated document HTML must leave executable script injection to the WebView2 host.");
        var svgStart = html.IndexOf(
            "<svg class=\"fixed-page-svg\"",
            StringComparison.Ordinal);
        var firstTextStart = html.IndexOf(
            "<text class=\"fixed-text-1-0\">",
            svgStart,
            StringComparison.Ordinal);
        var firstTextEnd = html.IndexOf(
            "</text>",
            firstTextStart,
            StringComparison.Ordinal);

        Assert(
            firstTextStart >= 0 &&
            firstTextEnd > firstTextStart,
            "PDF renderer must emit an SVG text element with a reusable style class.");

        var firstText = html.Substring(
            firstTextStart,
            firstTextEnd + "</text>".Length - firstTextStart);

        Assert(
            CountOccurrences(
                firstText,
                "<tspan ") == 2 &&
            firstText.Contains(
                "<tspan x=\"10\" y=\"20\" textLength=\"5\" lengthAdjust=\"spacing\">A</tspan>",
                StringComparison.Ordinal) &&
            firstText.Contains(
                "<tspan x=\"20\" y=\"20\" textLength=\"6\" lengthAdjust=\"spacing\">B</tspan>",
                StringComparison.Ordinal),
            "Adjacent PDF text runs with the same style must share one SVG text element and retain their own positions and widths.");

        var secondTextStart = html.IndexOf(
            "<text class=\"fixed-text-1-1\">",
            firstTextEnd + "</text>".Length,
            StringComparison.Ordinal);
        var secondTextEnd = html.IndexOf(
            "</text>",
            secondTextStart,
            StringComparison.Ordinal);
        var secondText = html.Substring(
            secondTextStart,
            secondTextEnd + "</text>".Length - secondTextStart);

        Assert(
            secondText.Contains(
                "<tspan x=\"30\" y=\"20\" textLength=\"7\" lengthAdjust=\"spacing\">C</tspan>",
                StringComparison.Ordinal) &&
            secondText.Contains(
                "<tspan x=\"40\" y=\"20\" textLength=\"8\" lengthAdjust=\"spacing\">D</tspan>",
                StringComparison.Ordinal),
            "A different PDF text fill must create a separate reusable SVG text group.");

        var thirdTextStart = html.IndexOf(
            "<text class=\"fixed-text-1-0\">",
            secondTextEnd + "</text>".Length,
            StringComparison.Ordinal);
        var thirdTextEnd = html.IndexOf(
            "</text>",
            thirdTextStart,
            StringComparison.Ordinal);
        var thirdText = html.Substring(
            thirdTextStart,
            thirdTextEnd + "</text>".Length - thirdTextStart);

        Assert(
            thirdText.Contains(
                "<tspan x=\"50\" y=\"20\" textLength=\"9\" lengthAdjust=\"spacing\">E</tspan>",
                StringComparison.Ordinal) &&
            thirdText.Contains(
                "<tspan x=\"60\" y=\"20\" textLength=\"10\" lengthAdjust=\"spacing\">F</tspan>",
                StringComparison.Ordinal),
            "Returning to a previous PDF text style must reuse its class and preserve source paint order.");

        Assert(
            thirdText.Contains(
                "<tspan x=\"355\" y=\"40\" word-spacing=\"285px\" textLength=\"15\" lengthAdjust=\"spacing\">41</tspan>",
                StringComparison.Ordinal),
            "PDF word spacing must be represented separately while preserving the original text width and grouped SVG rendering.");

        AssertContains(
            html,
            ".fixed-text-1-0{font-size:12px;}",
            "PDF text style class must be scoped to its source page.");
        AssertContains(
            html,
            ".fixed-text-1-1{font-size:12px;fill:#FF0000;}",
            "PDF text fill differences must be represented by separate reusable CSS classes.");

        AssertContains(
            html,
            ".fixed-text-2-0{font-size:12px;font-style:italic;}",
            "PDF text classes with reused identifiers must retain their own page styles.");
        AssertContains(
            html,
            ".fixed-page-svg text.fixed-page-text-overlay tspan {",
            "Selectable overlay glyphs must inherit transparency from one shared CSS rule.");

        AssertContains(
            html,
            "<text class=\"fixed-page-text-overlay\"><tspan class=\"fixed-text-2-0\" x=\"14\" y=\"20\" word-spacing=\"4px\" textLength=\"16\" lengthAdjust=\"spacing\">italic</tspan></text>",
            "Leading PDF word spacing must shift the selectable SVG text fragment without stretching the remaining glyphs.");

        AssertContains(
            html,
            "<text class=\"fixed-page-text-overlay\"><tspan class=\"fixed-text-3-0\" x=\"10\" y=\"30\" textLength=\"5\" lengthAdjust=\"spacing\">G</tspan><tspan class=\"fixed-text-3-0\" x=\"20\" y=\"30\" textLength=\"6\" lengthAdjust=\"spacing\">H</tspan></text>",
            "Grouped PDF selectable overlays must remain transparent and retain each fragment's text geometry.");

        static DocumentFixedTextRun CreatePageText(
            int paintOrder,
            string text,
            double xPoints = 12,
            string fontFamily = "Arial")
        {
            return new DocumentFixedTextRun
            {
                PaintOrder = paintOrder,
                Text = text,
                XPoints = xPoints,
                YPoints = 24,
                FontSizePoints = 7.87,
                WidthPoints = 64,
                FontFamily = fontFamily
            };
        }

        static DocumentFixedImageRun CreatePageImage(
            int paintOrder,
            double width,
            bool masked,
            bool hasAlpha = false)
        {
            return new DocumentFixedImageRun
            {
                PaintOrder = paintOrder,
                Data = Array.Empty<byte>(),
                ContentType = "image/png",
                HasAlpha = hasAlpha,
                SoftMaskData = masked ? [0] : null,
                SoftMaskContentType = masked ? "image/png" : null,
                TransformA = width,
                TransformB = 0,
                TransformC = 0,
                TransformD = 200,
                TransformE = 0,
                TransformF = 0
            };
        }

        var scanBackedDocument = new DocumentModel
        {
            Title = "PDF scan text overlays",
            Blocks =
            [
                new DocumentFixedPage
                {
                    PageNumber = 1,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns =
                    [
                        CreatePageText(1, "recognized "),
                        CreatePageText(
                            2,
                            "text",
                            xPoints: 80,
                            fontFamily: "Times New Roman")
                    ],
                    ImageRuns = [CreatePageImage(3, 200, masked: false)]
                },
                new DocumentFixedPage
                {
                    PageNumber = 2,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns = [CreatePageText(1, "partial image text")],
                    ImageRuns = [CreatePageImage(2, 100, masked: false)]
                },
                new DocumentFixedPage
                {
                    PageNumber = 3,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns = [CreatePageText(1, "masked image text")],
                    ImageRuns = [CreatePageImage(2, 200, masked: true)]
                },
                new DocumentFixedPage
                {
                    PageNumber = 4,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns = [CreatePageText(1, "skewed image text")],
                    ImageRuns =
                    [
                        new DocumentFixedImageRun
                        {
                            PaintOrder = 2,
                            Data = Array.Empty<byte>(),
                            ContentType = "image/png",
                            TransformA = 200,
                            TransformB = 200,
                            TransformC = -200,
                            TransformD = 200,
                            TransformE = 0,
                            TransformF = 0
                        }
                    ]
                },
                new DocumentFixedPage
                {
                    PageNumber = 5,
                    WidthPoints = 200,
                    HeightPoints = 200,
                    TextRuns = [CreatePageText(1, "alpha channel image text")],
                    ImageRuns =
                    [
                        CreatePageImage(
                            2,
                            200,
                            masked: false,
                            hasAlpha: true)
                    ]
                }
            ]
        };
        var scanBackedHtml = DocumentHtmlRenderer.Render(
            scanBackedDocument,
            CreateRenderTheme());
        var fullPageImageIndex = scanBackedHtml.IndexOf(
            "id=\"page-1\"",
            StringComparison.Ordinal);
        var firstVisibleTextIndex = scanBackedHtml.IndexOf(
            "recognized ",
            fullPageImageIndex,
            StringComparison.Ordinal);
        var firstRasterIndex = scanBackedHtml.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\"",
            fullPageImageIndex,
            StringComparison.Ordinal);
        var fullPageEnd = scanBackedHtml.IndexOf(
            "</svg>",
            fullPageImageIndex,
            StringComparison.Ordinal);
        var fullPageHtml = scanBackedHtml.Substring(
            fullPageImageIndex,
            fullPageEnd + "</svg>".Length - fullPageImageIndex);

        Assert(
            fullPageImageIndex >= 0 &&
            firstVisibleTextIndex > fullPageImageIndex &&
            firstVisibleTextIndex < firstRasterIndex &&
            CountOccurrences(
                fullPageHtml,
                "recognized ") == 1 &&
            CountOccurrences(
                fullPageHtml,
                "text</text>") == 1 &&
            !fullPageHtml.Contains(
                "fixed-page-text-overlay",
                StringComparison.Ordinal),
            "Text covered by an opaque full-page scan must remain once at its source paint order without a duplicate transparent glyph layer.");

        AssertContains(
            scanBackedHtml,
            ".fixed-text-1-0{font-size:7.87px;font-family:\"Arial\";}",
            "The source PDF text must retain its first font style.");
        AssertContains(
            scanBackedHtml,
            ".fixed-text-1-1{font-size:7.87px;font-family:\"Times New Roman\";}",
            "The source PDF text must retain the font style of every fragment.");

        var partialPageStart = scanBackedHtml.IndexOf(
            "id=\"page-2\"",
            StringComparison.Ordinal);
        var partialImageIndex = scanBackedHtml.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\"",
            partialPageStart,
            StringComparison.Ordinal);
        var partialPageEnd = scanBackedHtml.IndexOf(
            "</svg>",
            partialPageStart,
            StringComparison.Ordinal);
        var partialPageHtml = scanBackedHtml.Substring(
            partialPageStart,
            partialPageEnd + "</svg>".Length - partialPageStart);
        var partialTextIndex = scanBackedHtml.IndexOf(
            "partial image text",
            partialPageStart,
            StringComparison.Ordinal);
        var maskedPageStart = scanBackedHtml.IndexOf(
            "id=\"page-3\"",
            StringComparison.Ordinal);
        var maskedImageIndex = scanBackedHtml.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\"",
            maskedPageStart,
            StringComparison.Ordinal);
        var maskedPageEnd = scanBackedHtml.IndexOf(
            "</svg>",
            maskedPageStart,
            StringComparison.Ordinal);
        var maskedPageHtml = scanBackedHtml.Substring(
            maskedPageStart,
            maskedPageEnd + "</svg>".Length - maskedPageStart);
        var maskedTextIndex = scanBackedHtml.IndexOf(
            "masked image text",
            maskedPageStart,
            StringComparison.Ordinal);

        var skewedPageStart = scanBackedHtml.IndexOf(
            "id=\"page-4\"",
            StringComparison.Ordinal);
        var skewedImageIndex = scanBackedHtml.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\"",
            skewedPageStart,
            StringComparison.Ordinal);
        var skewedTextIndex = scanBackedHtml.IndexOf(
            "skewed image text",
            skewedPageStart,
            StringComparison.Ordinal);
        var skewedPageEnd = scanBackedHtml.IndexOf(
            "</svg>",
            skewedPageStart,
            StringComparison.Ordinal);
        var skewedPageHtml = scanBackedHtml.Substring(
            skewedPageStart,
            skewedPageEnd + "</svg>".Length - skewedPageStart);
        var alphaPageStart = scanBackedHtml.IndexOf(
            "id=\"page-5\"",
            StringComparison.Ordinal);
        var alphaImageIndex = scanBackedHtml.IndexOf(
            "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\"",
            alphaPageStart,
            StringComparison.Ordinal);
        var alphaTextIndex = scanBackedHtml.IndexOf(
            "alpha channel image text",
            alphaPageStart,
            StringComparison.Ordinal);
        var alphaPageEnd = scanBackedHtml.IndexOf(
            "</svg>",
            alphaPageStart,
            StringComparison.Ordinal);
        var alphaPageHtml = scanBackedHtml.Substring(
            alphaPageStart,
            alphaPageEnd + "</svg>".Length - alphaPageStart);

        Assert(
            partialPageStart >= 0 &&
            partialTextIndex >= partialPageStart &&
            partialImageIndex > partialTextIndex &&
            maskedPageStart >= 0 &&
            maskedTextIndex >= maskedPageStart &&
            maskedImageIndex > maskedTextIndex &&
            skewedPageStart >= 0 &&
            skewedTextIndex >= skewedPageStart &&
            skewedImageIndex > skewedTextIndex &&
            !skewedPageHtml.Contains(
                "fixed-page-text-overlay",
                StringComparison.Ordinal) &&
            alphaPageStart >= 0 &&
            alphaTextIndex >= alphaPageStart &&
            alphaImageIndex > alphaTextIndex &&
            !alphaPageHtml.Contains(
                "fixed-page-text-overlay",
                StringComparison.Ordinal) &&
            !partialPageHtml.Contains(
                "fixed-page-text-overlay",
                StringComparison.Ordinal) &&
            !maskedPageHtml.Contains(
                "fixed-page-text-overlay",
                StringComparison.Ordinal),
            "Partial, masked, alpha-channel and skewed images must preserve source paint order without duplicated selectable text glyphs.");
    }

    /// <summary>
    /// Возвращает число вхождений указанной строки в исходном тексте.
    /// </summary>
    private static int CountOccurrences(
        string value,
        string token)
    {
        var count = 0;
        var offset = 0;

        while ((offset = value.IndexOf(
                    token,
                    offset,
                    StringComparison.Ordinal)) >= 0)
        {
            count++;
            offset += token.Length;
        }

        return count;
    }
}
