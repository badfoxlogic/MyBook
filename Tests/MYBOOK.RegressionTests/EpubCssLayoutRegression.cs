using System.IO;
using System.IO.Compression;
using System.Linq;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет сохранение безопасных CSS flexbox и spacing declarations
    /// при чтении EPUB stylesheet и включении XHTML-главы в HTML reader.
    /// Проверка использует временный EPUB ZIP с несколькими flex items.
    /// </summary>
    private static void TestEpubCssLayout(string directory)
    {
        var path = Path.Combine(
            directory,
            "epub-css-layout.epub");

        using (var archive = ZipFile.Open(
                   path,
                   ZipArchiveMode.Create))
        {
            WriteZipEntry(
                archive,
                "mimetype",
                "application/epub+zip",
                CompressionLevel.NoCompression);

            WriteZipEntry(
                archive,
                "META-INF/container.xml",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <container version="1.0"
                           xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                  <rootfiles>
                    <rootfile full-path="OPS/content.opf"
                              media-type="application/oebps-package+xml"/>
                  </rootfiles>
                </container>
                """);

            WriteZipEntry(
                archive,
                "OPS/content.opf",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <package version="3.0"
                         xmlns="http://www.idpf.org/2007/opf">
                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                    <dc:title>EPUB CSS layout</dc:title>
                  </metadata>
                  <manifest>
                    <item id="chapter"
                          href="chapter.xhtml"
                          media-type="application/xhtml+xml"/>
                    <item id="styles"
                          href="toc.css"
                          media-type="text/css"/>
                  </manifest>
                  <spine>
                    <itemref idref="chapter"/>
                  </spine>
                </package>
                """);

            WriteZipEntry(
                archive,
                "OPS/chapter.xhtml",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml">
                  <head>
                    <title>EPUB CSS layout</title>
                    <link rel="stylesheet" href="toc.css"/>
                  </head>
                  <body>
                    <div class="toc-row">
                      <span class="toc-label">Chapter title</span>
                      <span class="toc-dots"></span>
                      <span class="toc-page">123</span>
                    </div>
                  </body>
                </html>
                """);

            WriteZipEntry(
                archive,
                "OPS/toc.css",
                """
                .toc-row {
                    display: flex;
                    width: 100%;
                    gap: 0.35em;
                }
                .toc-label {
                    flex: 0 1 auto;
                    min-width: 0;
                }
                .toc-dots {
                    flex: 1 1 auto;
                    min-width: 1em;
                }
                .toc-page {
                    flex: 0 0 2.4em;
                    min-width: 2.4em;
                    text-align: right;
                    font-variant-numeric: tabular-nums;
                }
                """);
        }

        var model = SupportedFormatRegistry.ReadDocument(path);
        var chapterHtml = string.Join(
            "\n",
            model.Blocks
                .OfType<DocumentHtmlBlock>()
                .Select(block => block.Html));

        AssertContains(
            chapterHtml,
            "#epub-chapter-1 .toc-row{display:flex;width:100%;gap:0.35em}",
            "EPUB должен сохранять display, width и gap для flex layout.");

        AssertContains(
            chapterHtml,
            "#epub-chapter-1 .toc-label{flex:0 1 auto;min-width:0}",
            "EPUB должен сохранять flex basis и shrink для длинных подписей.");

        AssertContains(
            chapterHtml,
            "#epub-chapter-1 .toc-dots{flex:1 1 auto;min-width:1em}",
            "EPUB должен сохранять рост элемента-лидера между подписью и номером.");

        AssertContains(
            chapterHtml,
            "#epub-chapter-1 .toc-page{flex:0 0 2.4em;min-width:2.4em;text-align:right;font-variant-numeric:tabular-nums}",
            "EPUB должен сохранять фиксированную ширину и правое выравнивание номера страницы.");

        var rendered = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            rendered,
            "#epub-chapter-1 .toc-dots{flex:1 1 auto;min-width:1em}",
            "HTML renderer должен передавать flex layout EPUB без потери CSS declarations.");
    }
}
