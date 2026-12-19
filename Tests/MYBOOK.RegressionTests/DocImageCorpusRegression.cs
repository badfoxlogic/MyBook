using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Book.Documents;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет доступность геометрии изображений в плавающих и потоковых
    /// блоках русскоязычного DOC-документа из книжного корпуса.
    /// </summary>
    private static void TestDocImageCorpusGeometry(string repositoryRoot)
    {
        var path = Path.Combine(
            repositoryRoot,
            "Books",
            "Археология",
            "Под волнами Иссык-Куля. Зюков 1962.doc");

        var model = SupportedFormatRegistry.ReadDocument(path);
        var images = new List<(DocumentImage Image, DocumentFloatingPlacement? Placement)>();

        void CollectInlines(IReadOnlyList<DocumentInline> inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline.Image is { } image)
                {
                    images.Add((
                        image,
                        inline.FloatingPlacement));
                }
            }
        }

        void CollectBlocks(IReadOnlyList<DocumentBlock> blocks)
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case DocumentParagraph paragraph:
                        CollectInlines(paragraph.Inlines);
                        break;

                    case DocumentImageBlock imageBlock:
                        images.Add((
                            imageBlock.Image,
                            null));
                        break;

                    case DocumentTable table:
                        foreach (var row in table.Rows)
                        {
                            foreach (var cell in row.Cells)
                            {
                                CollectInlines(cell.Inlines);
                                CollectBlocks(cell.Blocks);
                            }
                        }
                        break;

                    case DocumentFlowRegion region:
                        CollectBlocks(region.Blocks);
                        break;
                }
            }
        }

        CollectBlocks(model.Blocks);

        Assert(
            images.Count == 25,
            "DOC image corpus должен сохранить все 25 встроенных изображений.");

        Assert(
            images.All(image =>
                image.Image.WidthPoints is > 0 &&
                image.Image.HeightPoints is > 0 &&
                image.Image.ScaleXPercent is > 0 &&
                image.Image.ScaleYPercent is > 0),
            "DOC inline pictures должны сохранять положительные target dimensions и mx/my scale factors из PICF.");
    }
}
