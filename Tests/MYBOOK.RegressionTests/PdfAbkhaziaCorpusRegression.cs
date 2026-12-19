using System;
using System.IO;
using System.Linq;
using System.Threading;
using Book.Documents;
using Book.Formats.Pdf;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет чтение 408 страниц PDF в режиме отложенного декодирования
    /// JBIG2-изображений, используемом главным окном MYBOOK.
    /// </summary>
    private static void TestPdfAbkhaziaCorpus(string repositoryRoot)
    {
        var path = Path.Combine(
            repositoryRoot,
            "Books",
            "Археология",
            "Абхазия и в ней Ново-Афонский Симоно-Кананитский монастырь. Васильев 1898.pdf");

        var document = PdfDocumentReader.Read(
            path,
            deferFixedPageImages: true);
        var pages = document.Blocks
            .OfType<DocumentFixedPage>()
            .ToArray();

        Assert(
            pages.Length == 408,
            $"PDF corpus должен содержать 408 страниц; получено {pages.Length}.");

        Assert(
            pages[0].PageNumber == 1 &&
            pages[^1].PageNumber == 408,
            "PDF corpus должен сохранять последовательность номеров страниц.");

        var deferredImages = pages
            .SelectMany(page => page.ImageRuns)
            .Count(image => image.DeferredDataProvider != null);

        Assert(
            deferredImages >= 407,
            $"PDF corpus должен откладывать декодирование 407 JBIG2-сканов; отложено {deferredImages}.");

        var deferredRun = pages
            .SelectMany(page => page.ImageRuns)
            .First(image => image.DeferredDataProvider != null);

        Assert(
            deferredRun.Data.Length == 0,
            "PDF JBIG2 raster должен оставаться недекодированным в модели документа.");

        var decoded = deferredRun.DeferredDataProvider!(
            CancellationToken.None);

        Assert(
            decoded.Length >= 8 &&
            decoded[0] == 0x89 &&
            decoded[1] == 0x50 &&
            decoded[2] == 0x4E &&
            decoded[3] == 0x47 &&
            decoded[4] == 0x0D &&
            decoded[5] == 0x0A &&
            decoded[6] == 0x1A &&
            decoded[7] == 0x0A,
            "PDF JBIG2 deferred provider должен возвращать PNG при запросе viewer.");
    }
}
