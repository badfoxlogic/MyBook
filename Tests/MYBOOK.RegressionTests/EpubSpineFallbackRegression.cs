using System.IO;
using System.IO.Compression;
using System.Text;
using Book.Documents;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет EPUB OPF manifest fallback chains для foreign spine items,
    /// выбор XHTML, порядок глав, ссылки на исходный spine resource,
    /// пропуск отсутствующих spine IDREF и ошибки циклических/неразрешимых
    /// fallback chains. Создаёт ZIP fixtures во временном каталоге regression suite.
    /// </summary>
    private static void TestEpubSpineFallback(string directory)
    {
        const string manifest =
            """
            <item id="foreign" href="Text/source.bin" media-type="application/x-epub-test" fallback="intermediate"/>
            <item id="intermediate" href="Text/alternate.bin" media-type="application/x-epub-alternate" fallback="chapter"/>
            <item id="chapter" href="Text/chapter.xhtml" media-type="application/xhtml+xml"/>
            <item id="next" href="Text/next.xhtml" media-type="application/xhtml+xml" fallback="missing-but-unused"/>
            <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>
            <item id="legacy-html" href="Text/legacy.html" media-type="text/html"/>
            """;

        /// <summary>
        /// Создаёт EPUB 3 с заданными OPF manifest и spine, XHTML-главами и nav.
        /// Все части архива формируются из констант без чтения внешних книг.
        /// </summary>
        string CreateEpub(
            string fileName,
            string manifestItems,
            string spineItems)
        {
            var path = Path.Combine(
                directory,
                fileName);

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
                    <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                      <rootfiles>
                        <rootfile full-path="OPS/package.opf"
                                  media-type="application/oebps-package+xml"/>
                      </rootfiles>
                    </container>
                    """);

                WriteZipEntry(
                    archive,
                    "OPS/package.opf",
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <package version="3.0" xmlns="http://www.idpf.org/2007/opf">
                      <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                        <dc:title>EPUB Fallback Regression</dc:title>
                      </metadata>
                      <manifest>
                    """ +
                    manifestItems +
                    """
                      </manifest>
                      <spine>
                    """ +
                    spineItems +
                    """
                      </spine>
                    </package>
                    """);

                WriteZipEntry(
                    archive,
                    "OPS/Text/source.bin",
                    "Foreign primary content");

                WriteZipEntry(
                    archive,
                    "OPS/Text/alternate.bin",
                    "Foreign intermediate content");

                WriteZipEntry(
                    archive,
                    "OPS/Text/chapter.xhtml",
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <html xmlns="http://www.w3.org/1999/xhtml">
                      <head><title>Fallback</title></head>
                      <body>
                        <h1 id="fallback-heading">Fallback XHTML chapter</h1>
                        <p>Foreign resource fallback text.</p>
                        <a href="next.xhtml#next-heading">Continue</a>
                      </body>
                    </html>
                    """);

                WriteZipEntry(
                    archive,
                    "OPS/Text/next.xhtml",
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <html xmlns="http://www.w3.org/1999/xhtml">
                      <head><title>Next</title></head>
                      <body>
                        <h1 id="next-heading">Next XHTML chapter</h1>
                        <a href="source.bin">Back to foreign spine item</a>
                      </body>
                    </html>
                    """);

                WriteZipEntry(
                    archive,
                    "OPS/Text/legacy.html",
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <html xmlns="http://www.w3.org/1999/xhtml">
                      <head><title>Legacy HTML</title></head>
                      <body><h1>Legacy text/html content document</h1></body>
                    </html>
                    """);

                WriteZipEntry(
                    archive,
                    "OPS/nav.xhtml",
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <html xmlns="http://www.w3.org/1999/xhtml"
                          xmlns:epub="http://www.idpf.org/2007/ops">
                      <body>
                        <nav epub:type="toc">
                          <ol>
                            <li><a href="Text/source.bin">Foreign section</a></li>
                            <li><a href="Text/next.xhtml#next-heading">Next section</a></li>
                          </ol>
                        </nav>
                      </body>
                    </html>
                    """);
            }

            return path;
        }

        var validPath = CreateEpub(
            "epub-manifest-fallback-valid.epub",
            manifest,
            """
            <itemref idref="foreign"/>
            <itemref idref="next"/>
            """);

        var document = SupportedFormatRegistry.ReadDocument(
            validPath);
        var chapters = document.Blocks
            .OfType<DocumentHtmlBlock>()
            .ToArray();

        AssertEqual(
            2,
            chapters.Length,
            "EPUB fallback должен сохранять spine chapter count.");

        AssertContains(
            chapters[0].Html,
            "Foreign resource fallback text.",
            "EPUB foreign item должен отображать XHTML fallback.");

        AssertContains(
            chapters[1].Html,
            "Next XHTML chapter",
            "EPUB следующий XHTML spine item должен сохранять порядок глав.");

        AssertContains(
            chapters[0].Html,
            "href=\"#epub-chapter-2-next-heading\"",
            "EPUB fallback должен сохранять относительные ссылки в XHTML.");

        AssertContains(
            chapters[1].Html,
            "href=\"#epub-chapter-1\"",
            "EPUB должен перенаправлять ссылки на foreign spine resource к XHTML fallback.");

        Assert(
            document.Outlines.Any(item =>
                item.Title == "Foreign section" &&
                item.TargetAnchorId == "epub-chapter-1") &&
            document.Outlines.Any(item =>
                item.Title == "Next section" &&
                item.TargetAnchorId == "epub-chapter-2-next-heading"),
            "EPUB navigation должен разрешать foreign spine path и XHTML anchor.");

        var nativePath = CreateEpub(
            "epub-manifest-fallback-native.epub",
            manifest,
            """
            <itemref idref="next"/>
            <itemref idref="legacy-html"/>
            """);

        var native = SupportedFormatRegistry.ReadDocument(
            nativePath);
        var nativeChapters = native.Blocks
            .OfType<DocumentHtmlBlock>()
            .ToArray();
        Assert(
            nativeChapters.Length == 2 &&
            nativeChapters[0].Html.Contains(
                "Next XHTML chapter",
                StringComparison.Ordinal) &&
            nativeChapters[1].Html.Contains(
                "Legacy text/html content document",
                StringComparison.Ordinal),
            "EPUB XHTML and XML-compatible text/html spine items must be read without fallback chains.");

        var missingCoverReferencePath = CreateEpub(
            "epub-spine-missing-cover-manifest-item.epub",
            manifest,
            """
            <itemref idref="cover"/>
            <itemref idref="next"/>
            """);
        var missingCoverReference =
            SupportedFormatRegistry.ReadDocument(
                missingCoverReferencePath);
        var missingCoverChapters = missingCoverReference.Blocks
            .OfType<DocumentHtmlBlock>()
            .ToArray();
        Assert(
            missingCoverChapters.Length == 1 &&
            missingCoverChapters[0].Html.Contains(
                "Next XHTML chapter",
                StringComparison.Ordinal) &&
            missingCoverReference.Cover == null,
            "A missing optional cover itemref must be skipped while valid spine chapters remain readable.");

        var missingIdRefPath = CreateEpub(
            "epub-spine-skips-itemref-without-idref.epub",
            manifest,
            """
            <itemref/>
            <itemref idref="next"/>
            """);
        var missingIdRefDocument =
            SupportedFormatRegistry.ReadDocument(
                missingIdRefPath);
        Assert(
            missingIdRefDocument.Blocks
                .OfType<DocumentHtmlBlock>()
                .Any(chapter => chapter.Html.Contains(
                    "Next XHTML chapter",
                    StringComparison.Ordinal)),
            "An itemref without idref must not prevent following valid spine entries from rendering.");

        /// <summary>
        /// Проверяет сохранение читаемых EPUB-глав при повреждённой
        /// fallback-цепочке отдельного spine item.
        /// </summary>
        void AssertRecovered(
            string fileName,
            string manifestItems,
            string spineItems,
            string message)
        {
            var path = CreateEpub(
                fileName,
                manifestItems,
                spineItems);
            var recovered = SupportedFormatRegistry.ReadDocument(
                path);
            var html = string.Join(
                "\\n",
                recovered.Blocks
                    .OfType<DocumentHtmlBlock>()
                    .Select(block => block.Html));

            Assert(
                html.Contains(
                    "Fallback XHTML chapter",
                    StringComparison.Ordinal) &&
                html.Contains(
                    "Next XHTML chapter",
                    StringComparison.Ordinal),
                $"EPUB must retain readable chapters after recovering {fileName}: {message}.");
        }

        AssertRecovered(
            "epub-fallback-cycle.epub",
            manifest.Replace(
                "fallback=\"chapter\"",
                "fallback=\"foreign\"",
                StringComparison.Ordinal),
            """<itemref idref="foreign"/>""",
            "цикл");

        AssertRecovered(
            "epub-fallback-self.epub",
            manifest.Replace(
                "fallback=\"intermediate\"",
                "fallback=\"foreign\"",
                StringComparison.Ordinal),
            """<itemref idref="foreign"/>""",
            "цикл");

        AssertRecovered(
            "epub-fallback-missing-id.epub",
            manifest.Replace(
                "fallback=\"intermediate\"",
                "fallback=\"nonexistent\"",
                StringComparison.Ordinal),
            """<itemref idref="foreign"/>""",
            "manifest не содержит item");

        AssertRecovered(
            "epub-fallback-no-xhtml.epub",
            manifest.Replace(
                " fallback=\"chapter\"",
                string.Empty,
                StringComparison.Ordinal),
            """<itemref idref="foreign"/>""",
            "не содержит XHTML fallback");

        AssertRecovered(
            "epub-fallback-no-declaration.epub",
            manifest.Replace(
                " fallback=\"intermediate\"",
                string.Empty,
                StringComparison.Ordinal),
            """<itemref idref="foreign"/>""",
            "не содержит XHTML fallback");

        var missingManifestPath = CreateEpub(
            "epub-missing-manifest-content-recovery.epub",
            string.Empty,
            """<itemref idref="missing-from-manifest"/>""");
        var missingManifestDocument =
            SupportedFormatRegistry.ReadDocument(
                missingManifestPath);
        var missingManifestHtml = string.Join(
            "\\n",
            missingManifestDocument.Blocks
                .OfType<DocumentHtmlBlock>()
                .Select(block => block.Html));
        Assert(
            missingManifestHtml.Contains(
                "Fallback XHTML chapter",
                StringComparison.Ordinal) &&
            missingManifestHtml.Contains(
                "Next XHTML chapter",
                StringComparison.Ordinal),
            "An EPUB without usable manifest/spine references must recover content documents from its ZIP archive.");

        var damagedSpinePath = CreateEpub(
            "epub-damaged-spine-part.epub",
            manifest + """<item id="missing-chapter" href="Text/missing.xhtml" media-type="application/xhtml+xml"/>""",
            """
            <itemref idref="missing-chapter"/>
            <itemref idref="next"/>
            """);
        var damagedSpineDocument =
            SupportedFormatRegistry.ReadDocument(
                damagedSpinePath);
        Assert(
            damagedSpineDocument.Blocks
                .OfType<DocumentHtmlBlock>()
                .Any(chapter => chapter.Html.Contains(
                    "Next XHTML chapter",
                    StringComparison.Ordinal)),
            "A missing chapter resource must not prevent later spine chapters from rendering.");

        var archiveOnlyPath = Path.Combine(
            directory,
            "epub-without-package-metadata.epub");
        using (var archive = ZipFile.Open(
                   archiveOnlyPath,
                   ZipArchiveMode.Create))
        {
            WriteZipEntry(
                archive,
                "mimetype",
                "application/epub+zip",
                CompressionLevel.NoCompression);
            WriteZipEntry(
                archive,
                "Text/recovered.xhtml",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml">
                  <body><h1>Recovered without OPF package</h1></body>
                </html>
                """);
        }

        var archiveOnlyDocument =
            SupportedFormatRegistry.ReadDocument(
                archiveOnlyPath);
        Assert(
            archiveOnlyDocument.Blocks
                .OfType<DocumentHtmlBlock>()
                .Any(chapter => chapter.Html.Contains(
                    "Recovered without OPF package",
                    StringComparison.Ordinal)),
            "Readable XHTML entries must be recovered when container.xml and OPF are missing.");

        /// <summary>
        /// Создаёт EPUB с отдельной обложкой и XHTML-страницей обложки
        /// в spine. Метаданные и ссылки на ресурсы используют OPF 2 или 3.
        /// </summary>
        string CreateDuplicateCoverEpub(
            string fileName,
            bool epub3)
        {
            var path = Path.Combine(
                directory,
                fileName);
            var coverItem = epub3
                ? "<item id=\"cover-image\" href=\"Images/cover.jpg\" media-type=\"image/jpeg\" properties=\"cover-image\"/>"
                : "<item id=\"cover-image\" href=\"Images/cover.jpg\" media-type=\"image/jpeg\"/>";
            var coverMetadata = epub3
                ? string.Empty
                : "<meta name=\"cover\" content=\"cover-image\"/>";
            var coverGuide = epub3
                ? string.Empty
                : "<guide><reference type=\"cover\" title=\"Cover\" href=\"Text/cover.xhtml\"/></guide>";
            var coverPage = epub3
                ? """
                  <html xmlns="http://www.w3.org/1999/xhtml"
                        xmlns:epub="http://www.idpf.org/2007/ops">
                    <head><title>Cover</title></head>
                    <body epub:type="cover">
                      <img src="../Images/cover.jpg" alt="Cover"/>
                    </body>
                  </html>
                  """
                : """
                  <html xmlns="http://www.w3.org/1999/xhtml"
                        xmlns:xlink="http://www.w3.org/1999/xlink">
                    <head>
                      <title>Cover</title>
                      <meta name="calibre:cover" content="true"/>
                    </head>
                    <body>
                      <svg xmlns="http://www.w3.org/2000/svg">
                        <image xlink:href="../Images/cover.jpg"/>
                      </svg>
                    </body>
                  </html>
                  """;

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
                    <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                      <rootfiles>
                        <rootfile full-path="OPS/package.opf"
                                  media-type="application/oebps-package+xml"/>
                      </rootfiles>
                    </container>
                    """);
                WriteZipEntry(
                    archive,
                    "OPS/package.opf",
                    $"""
                    <?xml version="1.0" encoding="utf-8"?>
                    <package version="{(epub3 ? "3.0" : "2.0")}" xmlns="http://www.idpf.org/2007/opf">
                      <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                        <dc:title>Duplicate Cover Regression</dc:title>
                        {coverMetadata}
                      </metadata>
                      <manifest>
                        {coverItem}
                        <item id="cover-page" href="Text/cover.xhtml" media-type="application/xhtml+xml"/>
                        <item id="chapter" href="Text/chapter.xhtml" media-type="application/xhtml+xml"/>
                      </manifest>
                      <spine>
                        <itemref idref="cover-page"/>
                        <itemref idref="chapter"/>
                      </spine>
                      {coverGuide}
                    </package>
                    """);
                WriteZipEntry(
                    archive,
                    "OPS/Images/cover.jpg",
                    "cover image payload");
                WriteZipEntry(
                    archive,
                    "OPS/Text/cover.xhtml",
                    coverPage);
                WriteZipEntry(
                    archive,
                    "OPS/Text/chapter.xhtml",
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <html xmlns="http://www.w3.org/1999/xhtml">
                      <body><p>First actual chapter.</p></body>
                    </html>
                    """);
            }

            return path;
        }

        foreach (var epub3 in new[] { false, true })
        {
            var duplicateCoverPath = CreateDuplicateCoverEpub(
                epub3
                    ? "epub3-duplicate-cover-page.epub"
                    : "epub2-duplicate-cover-page.epub",
                epub3);
            var duplicateCoverDocument =
                SupportedFormatRegistry.ReadDocument(
                    duplicateCoverPath);
            var duplicateCoverChapters = duplicateCoverDocument.Blocks
                .OfType<DocumentHtmlBlock>()
                .ToArray();

            Assert(
                duplicateCoverDocument.Cover != null &&
                Encoding.UTF8.GetString(
                    duplicateCoverDocument.Cover.Data) ==
                    "cover image payload",
                "EPUB cover image must remain available as the document cover.");
            Assert(
                duplicateCoverChapters.Length == 1 &&
                duplicateCoverChapters[0].Html.Contains(
                    "First actual chapter",
                    StringComparison.Ordinal) &&
                !duplicateCoverChapters[0].Html.Contains(
                    "Cover",
                    StringComparison.Ordinal),
                $"EPUB {(epub3 ? "3" : "2")} cover page must not be repeated as the first spine chapter.");
        }

        var smokePath = Environment.GetEnvironmentVariable(
            "MYBOOK_EPUB_COVER_SMOKE_PATH");
        if (!string.IsNullOrWhiteSpace(smokePath))
        {
            var smokeDocument = SupportedFormatRegistry.ReadDocument(
                smokePath);
            var smokeCover = smokeDocument.Cover
                ?? throw new InvalidOperationException(
                    "EPUB smoke input must contain a standalone cover.");
            var smokeChapters = smokeDocument.Blocks
                .OfType<DocumentHtmlBlock>()
                .ToArray();

            Assert(
                smokeChapters.Length > 0 &&
                !smokeChapters[0].Html.Contains(
                    Convert.ToBase64String(smokeCover.Data),
                    StringComparison.Ordinal),
                "EPUB smoke input must not repeat its standalone cover in the first spine chapter.");

            Console.WriteLine(
                $"EPUB cover smoke rendered chapters={smokeChapters.Length}, cover-bytes={smokeCover.Data.Length}.");
        }
    }

    /// <summary>
    /// Проверяет реальную EPUB-книгу с отсутствующим manifest item для
    /// необязательного cover spine reference. Чтение пропускает эту запись
    /// и возвращает доступные XHTML-главы без обязательной обложки.
    /// </summary>
    private static void TestEpubMissingSpineCoverReference(
        string repositoryRoot)
    {
        var path = Path.Combine(
            repositoryRoot,
            "Books",
            "Дом",
            "Domovodstvo_-_uchebnik_dlya_V-VII_klassov_vosmiletney_shkoly.epub");

        if (!File.Exists(path))
        {
            return;
        }

        var document = SupportedFormatRegistry.ReadDocument(
            path);

        var chapters = document.Blocks
            .OfType<DocumentHtmlBlock>()
            .ToArray();
        Assert(
            chapters.Length > 1 &&
            chapters.Any(chapter => chapter.Html.Contains(
                "ЧЕБНИК ДЛЯ",
                StringComparison.Ordinal)),
            "An EPUB with a missing cover itemref and text/html spine documents must still render its pages.");

        Assert(
            document.Cover == null,
            "An EPUB without declared cover metadata must not synthesize a manifest cover item.");
    }
}
