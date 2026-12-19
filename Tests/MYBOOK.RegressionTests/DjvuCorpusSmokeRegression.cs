using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Book.Documents;
using Book.Formats.Djvu;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Открывает все DjVu-файлы каталога Books через container reader и
    /// SupportedFormatRegistry. Для multipage DJVM проверяет непосредственное
    /// чтение DIRM BZZ metadata, наличие directory model и deferred page rasters.
    /// </summary>
    private static void TestDjvuBooksSmoke(string repositoryRoot)
    {
        var booksDirectory = Path.Combine(
            repositoryRoot,
            "Books");
        var allPaths = Directory
            .EnumerateFiles(
                booksDirectory,
                "*",
                SearchOption.AllDirectories)
            .Where(path =>
                !Path.GetRelativePath(
                    booksDirectory,
                    path)
                    .StartsWith(
                        "Work" + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
            .Where(path =>
                string.Equals(
                    Path.GetExtension(path),
                    ".djvu",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(
                    Path.GetExtension(path),
                    ".djv",
                    StringComparison.OrdinalIgnoreCase))
            .OrderBy(
                path => path,
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var paths = allPaths
            .Where(path => new FileInfo(path).Length > 0)
            .ToArray();
        var emptyFileCount = allPaths.Length - paths.Length;

        Assert(
            paths.Length > 0,
            "Books corpus не содержит непустых DjVu-документов.");

        var openedCount = 0;
        var directoryCount = 0;

        foreach (var path in paths)
        {
            var directory = ReadDirectoryChunk(path);
            var container = DjvuContainerReader.Inspect(path);

            if (container.FormType == "DJVM")
            {
                Assert(
                    directory != null &&
                    container.Directory != null,
                    $"DjVu multipage document has no valid DIRM directory: {path}.");
                directoryCount++;
            }

            DocumentModel model;
            try
            {
                model = SupportedFormatRegistry.ReadDocument(path);
            }
            catch (Exception error)
            {
                throw new InvalidDataException(
                    $"DjVu document reader failed for '{path}'.",
                    error);
            }

            var pages = model.Blocks
                .OfType<DocumentFixedPage>()
                .ToArray();

            Assert(
                pages.Length > 0 &&
                pages.All(page =>
                    page.ImageRuns.Any(image =>
                        image.DeferredDataProvider != null)),
                $"DjVu reader did not return deferred fixed-page raster providers: {path}.");

            openedCount++;
        }

        Console.WriteLine(
            $"DJVU corpus files={allPaths.Length} opened={openedCount} directories={directoryCount} skipped-empty={emptyFileCount}");
    }

    /// <summary>
    /// Извлекает DIRM chunk из top-level FORM:DJVM и вызывает DIRM reader
    /// напрямую, сохраняя исходное исключение декодирования BZZ metadata.
    /// </summary>
    private static DjvuDirectoryHeader? ReadDirectoryChunk(
        string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 16 ||
            !bytes.AsSpan(0, 4).SequenceEqual("AT&T"u8) ||
            !bytes.AsSpan(4, 4).SequenceEqual("FORM"u8) ||
            !bytes.AsSpan(12, 4).SequenceEqual("DJVM"u8))
        {
            return null;
        }

        var formLength = BinaryPrimitives.ReadUInt32BigEndian(
            bytes.AsSpan(8, 4));
        var formEnd = 8L + formLength;
        if (formEnd > bytes.Length ||
            formEnd < 16)
        {
            throw new InvalidDataException(
                $"DjVu FORM:DJVM has an invalid length: {path}.");
        }

        var position = 16L;
        while (position + 8 <= formEnd)
        {
            var offset = checked((int)position);
            var chunkLength = BinaryPrimitives.ReadUInt32BigEndian(
                bytes.AsSpan(offset + 4, 4));
            var chunkEnd = position + 8L + chunkLength;
            if (chunkEnd > formEnd)
            {
                throw new InvalidDataException(
                    $"DjVu FORM:DJVM contains an out-of-range chunk: {path}.");
            }

            if (bytes.AsSpan(offset, 4).SequenceEqual("DIRM"u8))
            {
                return DjvuDirectoryReader.Read(
                    bytes.AsSpan(
                        offset + 8,
                        checked((int)chunkLength)),
                    bytes.Length);
            }

            position = chunkEnd + (chunkLength & 1);
        }

        return null;
    }
}
