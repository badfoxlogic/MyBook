using System;
using System.IO;
using System.Linq;
using Book.Documents;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет извлечение кириллического текста и однобайтных цифр
    /// из третьей страницы PDF с простым TrueType ToUnicode CMap.
    /// </summary>
    private static void TestPdfToUnicodeGlyphCorpus(string repositoryRoot)
    {
        var path = Path.Combine(
            repositoryRoot,
            "Books",
            "Археология",
            "Свод объектов подводного культурного наследия России. Часть 1. Чёрное и Азовское моря. Окороков 2016.pdf");

        var document = SupportedFormatRegistry.ReadDocument(path);
        var page = document.Blocks
            .OfType<DocumentFixedPage>()
            .ElementAt(2);

        Assert(
            page.Text.Contains(
                "МОСКВА",
                StringComparison.OrdinalIgnoreCase) &&
            page.Text.Contains(
                "2016",
                StringComparison.Ordinal),
            "PDF page 3 must decode Cyrillic text and the four one-byte digits from its embedded TrueType ToUnicode CMap.");
    }
}
