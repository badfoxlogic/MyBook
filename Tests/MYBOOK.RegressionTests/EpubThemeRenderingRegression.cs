using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Book.Documents;
using Book.Rendering;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет адаптацию фиксированных EPUB цветов ссылок, фонов заголовков
    /// и границ к палитре рендера на автономной XHTML/OPF фикстуре.
    /// </summary>
    private static void TestEpubThemeRendering(string temporaryDirectory)
    {
        var path = Path.Combine(
            temporaryDirectory,
            "epub-theme-regression.epub");

        using (var archive = ZipFile.Open(
                   path,
                   ZipArchiveMode.Create))
        {
            WriteEpubEntry(
                archive,
                "META-INF/container.xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <container xmlns="urn:oasis:names:tc:opendocument:xmlns:container" version="1.0">
                    <rootfiles>
                        <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>
                    </rootfiles>
                </container>
                """);

            WriteEpubEntry(
                archive,
                "OEBPS/content.opf",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="book-id">
                    <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                        <dc:identifier id="book-id">epub-theme-regression</dc:identifier>
                        <dc:title>EPUB Theme Regression</dc:title>
                    </metadata>
                    <manifest>
                        <item id="chapter" href="chapter.xhtml" media-type="application/xhtml+xml"/>
                    </manifest>
                    <spine>
                        <itemref idref="chapter"/>
                    </spine>
                </package>
                """);

            WriteEpubEntry(
                archive,
                "OEBPS/chapter.xhtml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml">
                    <head>
                        <title>Theme regression</title>
                        <style type="text/css">.calibre3 { color:blue; cursor:pointer; text-decoration:underline; }.calibre6 { background-color:#E7E7E7; border:1px solid #000; }.calibre11 { background-color:#EEE; border:1px solid #666; }</style>
                    </head>
                    <body>
                        <h1 class="calibre6">Primary heading</h1>
                        <h2 class="calibre11">Secondary heading</h2>
                        <p><a class="calibre3" href="#primary">Book link</a></p>
                    </body>
                </html>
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
            "color:blue;",
            "EPUB author link color");

        AssertContains(
            chapterHtml,
            "text-decoration:underline",
            "EPUB author link underline");

        AssertContains(
            chapterHtml,
            "background-color:#E7E7E7;",
            "EPUB author heading background");

        AssertContains(
            chapterHtml,
            "background-color:#EEE;",
            "EPUB author secondary heading background");

        var html = DocumentHtmlRenderer.Render(
            model,
            CreateRenderTheme());

        AssertContains(
            html,
            "body.flow-document .epub-chapter a[href] {",
            "EPUB themed link selector");

        AssertContains(
            html,
            "color: var(--muted) !important;",
            "EPUB themed link color");

        AssertContains(
            html,
            "text-decoration: none !important;",
            "EPUB link without underline");

        AssertContains(
            html,
            "body.flow-document .epub-chapter h1,",
            "EPUB themed heading selector");

        AssertContains(
            html,
            "color: var(--text) !important;",
            "EPUB themed heading color");

        AssertContains(
            html,
            "background-color: transparent !important;",
            "EPUB heading without author background");

        AssertContains(
            html,
            "border-color: transparent !important;",
            "EPUB heading without author border");
    }

    /// <summary>
    /// Записывает UTF-8 XML/XHTML/CSS part в ZIP-контейнер EPUB.
    /// </summary>
    private static void WriteEpubEntry(
        ZipArchive archive,
        string path,
        string content)
    {
        var entry = archive.CreateEntry(
            path,
            CompressionLevel.Optimal);

        using var stream = entry.Open();
        using var writer = new StreamWriter(
            stream,
            new UTF8Encoding(false));
        writer.Write(content);
    }
}
