using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Book.Documents;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет Palm Database directory, MOBI/EXTH headers, UTF-8 metadata,
    /// PalmDOC LZ77 back-references, HTML output and removal of active markup.
    /// </summary>
    private static void TestMobiReader(string temporaryDirectory)
    {
        const string expectedText =
            "<p>hello hello!</p><script>alert(1)</script>";
        const string expectedTitle = "MOBI Sample";
        const string expectedAuthor = "Writer";

        var path = Path.Combine(
            temporaryDirectory,
            "reader-test.mobi");
        var compressedText = Encoding.ASCII.GetBytes(
            "<p>hello ");
        var suffix = Encoding.ASCII.GetBytes(
            "!</p><script>alert(1)</script>");
        var compressed = new byte[
            compressedText.Length +
            2 +
            suffix.Length];

        compressedText.CopyTo(
            compressed,
            0);
        compressed[compressedText.Length] = 0x80;
        compressed[compressedText.Length + 1] = 0x32;
        suffix.CopyTo(
            compressed,
            compressedText.Length + 2);

        var titleBytes = Encoding.UTF8.GetBytes(
            expectedTitle);
        var authorBytes = Encoding.UTF8.GetBytes(
            expectedAuthor);
        const int mobiHeaderLength = 0xE4;
        const int mobiHeaderEnd = 16 + mobiHeaderLength;
        var exthLength = 12 + 8 + authorBytes.Length;
        var titleOffset = mobiHeaderEnd + exthLength;
        var record0 = new byte[
            titleOffset +
            titleBytes.Length];

        BinaryPrimitives.WriteUInt16BigEndian(
            record0.AsSpan(0),
            2);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(4),
            checked((uint)expectedText.Length));
        BinaryPrimitives.WriteUInt16BigEndian(
            record0.AsSpan(8),
            1);
        BinaryPrimitives.WriteUInt16BigEndian(
            record0.AsSpan(10),
            4096);
        BinaryPrimitives.WriteUInt16BigEndian(
            record0.AsSpan(12),
            0);

        Encoding.ASCII.GetBytes("MOBI").CopyTo(
            record0,
            16);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(20),
            mobiHeaderLength);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(24),
            2);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(28),
            65001);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(0x68),
            6);
        BinaryPrimitives.WriteUInt16BigEndian(
            record0.AsSpan(0xF2),
            0x0007);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(84),
            checked((uint)titleOffset));
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(88),
            checked((uint)titleBytes.Length));
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(128),
            0x40);

        Encoding.ASCII.GetBytes("EXTH").CopyTo(
            record0,
            mobiHeaderEnd);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(mobiHeaderEnd + 4),
            checked((uint)exthLength));
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(mobiHeaderEnd + 8),
            1);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(mobiHeaderEnd + 12),
            100);
        BinaryPrimitives.WriteUInt32BigEndian(
            record0.AsSpan(mobiHeaderEnd + 16),
            checked((uint)(8 + authorBytes.Length)));
        authorBytes.CopyTo(
            record0,
            mobiHeaderEnd + 20);
        titleBytes.CopyTo(
            record0,
            titleOffset);

        var textRecord = new byte[
            compressed.Length + 6];
        compressed.CopyTo(
            textRecord,
            0);
        textRecord[compressed.Length] = 0;
        textRecord[compressed.Length + 1] = 0xA1;
        textRecord[compressed.Length + 2] = 0x82;
        textRecord[compressed.Length + 3] = 0xB2;
        textRecord[compressed.Length + 4] = 0xB3;
        textRecord[compressed.Length + 5] = 0x83;

        const int recordDirectoryEnd = 78 + 2 * 8;
        var textRecordOffset = recordDirectoryEnd + record0.Length;
        var file = new byte[
            textRecordOffset +
            textRecord.Length];

        Encoding.ASCII.GetBytes("MOBI regression").CopyTo(
            file,
            0);
        Encoding.ASCII.GetBytes("BOOK").CopyTo(
            file,
            60);
        Encoding.ASCII.GetBytes("MOBI").CopyTo(
            file,
            64);
        BinaryPrimitives.WriteUInt16BigEndian(
            file.AsSpan(76),
            2);
        BinaryPrimitives.WriteUInt32BigEndian(
            file.AsSpan(78),
            recordDirectoryEnd);
        BinaryPrimitives.WriteUInt32BigEndian(
            file.AsSpan(86),
            checked((uint)textRecordOffset));
        record0.CopyTo(
            file,
            recordDirectoryEnd);
        textRecord.CopyTo(
            file,
            textRecordOffset);

        File.WriteAllBytes(
            path,
            file);

        var model = SupportedFormatRegistry.ReadDocument(path);
        var html = model.Blocks
            .OfType<DocumentHtmlBlock>()
            .Single()
            .Html;

        AssertEqual(
            expectedTitle,
            model.Title,
            "MOBI title");
        AssertEqual(
            expectedAuthor,
            model.Author,
            "MOBI author");
        AssertContains(
            html,
            "<p>hello hello!</p>",
            "MOBI PalmDOC back-reference output");
        Assert(
            !html.Contains(
                "<script",
                StringComparison.OrdinalIgnoreCase) &&
            !html.Contains(
                "alert(1)",
                StringComparison.Ordinal),
            "MOBI reader must remove executable script markup.");
        AssertEqual(
            ".mobi",
            SupportedFormatRegistry.GetByPath(path).Extension,
            "MOBI path extension");
    }

    /// <summary>
    /// Проверяет чтение русскоязычной DRM-free MOBI-книги из книжного корпуса
    /// с фактическими PalmDOC records и EXTH metadata.
    /// </summary>
    private static void TestMobiCorpus(string repositoryRoot)
    {
        var path = Path.Combine(
            repositoryRoot,
            "Books",
            "Апокалипсис",
            "Апокалипсис или откровение святого Иоанна Богослова. Аверкий Таушев.mobi");

        Assert(
            File.Exists(path),
            $"MOBI corpus fixture не найден: {path}.");

        var model = SupportedFormatRegistry.ReadDocument(path);

        Assert(
            model.Blocks.Count > 0,
            "MOBI corpus reader должен вернуть содержимое книги.");

        Assert(
            !string.IsNullOrWhiteSpace(model.Title),
            "MOBI corpus reader должен вернуть название книги.");
    }
}
