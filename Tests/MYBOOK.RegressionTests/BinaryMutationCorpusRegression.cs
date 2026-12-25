using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Book.Documents;
using Book.Formats.Doc;
using Book.Formats.Pdf;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет DOC и PDF readers на воспроизводимых структурных мутациях валидных документов.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Формирует DOC/PDF mutation corpus и проверяет обработку каждого повреждённого варианта.
    /// </summary>
    private static void TestBinaryMutationCorpus(
        string directory,
        string repositoryRoot,
        bool extended)
    {
        var docSeedPath = Path.Combine(
            repositoryRoot,
            "Tests",
            "Fixtures",
            "Regression_Word97_Binary.doc");
        var docBytes = File.ReadAllBytes(docSeedPath);

        AssertContains(
            FlattenText(DocDocumentReader.Read(docSeedPath)),
            "Binary DOC marker",
            "DOC mutation seed");

        var docMutationOffsets = new List<int>
        {
            0,
            7,
            0x1C,
            0x1E,
            0x20,
            0x2C,
            0x30,
            0x38,
            0x3C,
            0x40,
            0x44,
            0x48,
            0x4C,
            0x50,
            0x54,
            0x58,
            0x5C,
            0x60,
            0x64,
            0x68,
            0x6C,
            0x70
        };

        for (var offset = 512;
             offset < docBytes.Length;
             offset += 512)
        {
            docMutationOffsets.Add(offset);
        }

        var pdfSeedPath = Path.Combine(
            directory,
            "mutation-seed.pdf");

        CreateSimplePdf(
            pdfSeedPath,
            "PDF mutation corpus marker");

        var pdfBytes = File.ReadAllBytes(pdfSeedPath);
        var pdfBaseline = PdfDocumentReader.Read(pdfSeedPath);

        Assert(
            pdfBaseline.Blocks
                .OfType<DocumentFixedPage>()
                .Any(page => page.Text.Contains(
                    "PDF mutation corpus marker",
                    StringComparison.Ordinal)),
            "PDF mutation seed должен содержать исходный текст.");

        var pdfMutationOffsets = FindAsciiMarkerOffsets(
            pdfBytes,
            "%PDF-",
            " obj",
            "endobj",
            "/Root",
            "/Pages",
            "stream",
            "endstream",
            "xref",
            "startxref",
            "%%EOF");

        var mutationCount = extended
            ? 2048
            : 128;

        RunBinaryMutationCorpus(
            directory,
            "doc",
            docBytes,
            docMutationOffsets.ToArray(),
            mutationCount,
            0x444F434D,
            path => _ = DocDocumentReader.Read(path));

        RunBinaryMutationCorpus(
            directory,
            "pdf",
            pdfBytes,
            pdfMutationOffsets,
            mutationCount,
            0x5044464D,
            path => _ = PdfDocumentReader.Read(path));

        Console.WriteLine(
            $"MUTATION corpus DOC={mutationCount} PDF={mutationCount} extended={extended}");
    }

    /// <summary>
    /// Создаёт детерминированные варианты исходного файла с изменениями байтовых структур.
    /// </summary>
    private static void RunBinaryMutationCorpus(
        string directory,
        string format,
        byte[] seed,
        int[] structuralOffsets,
        int mutationCount,
        int randomSeed,
        Action<string> readDocument)
    {
        Assert(
            seed.Length > 32,
            $"{format.ToUpperInvariant()} mutation seed должен содержать структурные данные.");

        Assert(
            structuralOffsets.Length > 0,
            $"{format.ToUpperInvariant()} mutation corpus должен содержать структурные offsets.");

        for (var index = 0; index < mutationCount; index++)
        {
            var mutation = CreateBinaryMutation(
                seed,
                structuralOffsets,
                index,
                randomSeed);

            var path = Path.Combine(
                directory,
                $"mutation-{format}-{index:D4}.{format}");

            File.WriteAllBytes(
                path,
                mutation);

            AssertBinaryMutationHandled(
                () => readDocument(path),
                $"{format.ToUpperInvariant()} mutation {index}");
        }
    }

    /// <summary>
    /// Применяет одну детерминированную операцию к копии исходного бинарного документа.
    /// </summary>
    private static byte[] CreateBinaryMutation(
        byte[] seed,
        int[] structuralOffsets,
        int index,
        int randomSeed)
    {
        var mutation = seed.ToArray();
        var random = new Random(
            unchecked(randomSeed + index * 7919));
        var sequence = index / 8;
        var structuralOffset = structuralOffsets[
            sequence % structuralOffsets.Length];

        switch (index % 8)
        {
            case 0:
            {
                var length = 1 +
                    (int)((long)(sequence + 1) * 131 % (seed.Length - 1));

                Array.Resize(
                    ref mutation,
                    length);
                break;
            }
            case 1:
            {
                mutation[structuralOffset] ^=
                    (byte)(1 << (sequence % 8));
                break;
            }
            case 2:
            {
                mutation[structuralOffset] =
                    (byte)random.Next(0, 256);
                break;
            }
            case 3:
            {
                var count = Math.Min(
                    4,
                    mutation.Length - structuralOffset);

                for (var offset = 0; offset < count; offset++)
                {
                    mutation[structuralOffset + offset] =
                        (byte)random.Next(0, 256);
                }

                break;
            }
            case 4:
            {
                var offset = random.Next(
                    0,
                    mutation.Length);

                mutation[offset] ^=
                    (byte)(1 << random.Next(0, 8));
                break;
            }
            case 5:
            {
                var offset = random.Next(
                    0,
                    mutation.Length);
                var count = random.Next(
                    1,
                    Math.Min(16, mutation.Length - offset) + 1);

                Array.Fill(
                    mutation,
                    (byte)0,
                    offset,
                    count);
                break;
            }
            case 6:
            {
                var appendedBytes = new byte[
                    1 + sequence % 16];
                random.NextBytes(appendedBytes);

                var originalLength = mutation.Length;
                Array.Resize(
                    ref mutation,
                    originalLength + appendedBytes.Length);
                Array.Copy(
                    appendedBytes,
                    0,
                    mutation,
                    originalLength,
                    appendedBytes.Length);
                break;
            }
            case 7:
            {
                var otherOffset = random.Next(
                    0,
                    mutation.Length);
                (mutation[structuralOffset], mutation[otherOffset]) =
                    (mutation[otherOffset], mutation[structuralOffset]);
                break;
            }
        }

        return mutation;
    }

    /// <summary>
    /// Возвращает позиции структурных ASCII-маркеров в бинарном документе.
    /// </summary>
    private static int[] FindAsciiMarkerOffsets(
        byte[] data,
        params string[] markers)
    {
        var offsets = new List<int>();

        foreach (var marker in markers)
        {
            var markerBytes = Encoding.ASCII.GetBytes(marker);

            for (var offset = 0;
                 offset <= data.Length - markerBytes.Length;
                 offset++)
            {
                if (data.AsSpan(
                        offset,
                        markerBytes.Length)
                    .SequenceEqual(markerBytes))
                {
                    offsets.Add(offset);

                    for (var relativeOffset = 1;
                         relativeOffset < markerBytes.Length;
                         relativeOffset++)
                    {
                        offsets.Add(offset + relativeOffset);
                    }
                }
            }
        }

        return offsets
            .Distinct()
            .OrderBy(offset => offset)
            .ToArray();
    }

    /// <summary>
    /// Допускает успешное чтение либо документированную ошибку структуры входного файла.
    /// </summary>
    private static void AssertBinaryMutationHandled(
        Action action,
        string context)
    {
        try
        {
            action();
        }
        catch (Exception error)
            when (error is InvalidDataException or
                  EndOfStreamException or
                  IOException or
                  NotSupportedException or
                  ArgumentException)
        {
        }
        catch (Exception error)
        {
            throw new InvalidOperationException(
                $"{context}: reader выбросил непредусмотренное исключение: {error}",
                error);
        }
    }
}
