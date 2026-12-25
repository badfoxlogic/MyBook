using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Buffers.Binary;
using Book.Documents;
using Book.Formats;
using Book.Formats.Pdf;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет PDF RunLengthDecode для обычного потока, Image XObject,
    /// граничных literal/repeat runs и обязательного EOD marker 128.
    /// </summary>
    private static void TestPdfRunLengthFilter(string directory)
    {
        var mixedRuns = PdfStreamFilterDecoder.DecodeRunLength(
        [
            2, 0x11, 0x22, 0x33,
            255, 0x44,
            0, 0x55,
            128, 0x99
        ]);

        Assert(
            mixedRuns.AsSpan().SequenceEqual(
                new byte[]
                {
                    0x11, 0x22, 0x33,
                    0x44, 0x44,
                    0x55
                }),
            "PDF RunLengthDecode must preserve literal and repeat runs and stop at EOD.");

        var literalBoundary = new byte[130];
        literalBoundary[0] = 127;
        for (var index = 0; index < 128; index++)
        {
            literalBoundary[index + 1] =
                checked((byte)index);
        }
        literalBoundary[^1] = 128;

        var literalBoundaryDecoded =
            PdfStreamFilterDecoder.DecodeRunLength(
                literalBoundary);

        Assert(
            literalBoundaryDecoded.Length == 128 &&
            literalBoundaryDecoded[0] == 0 &&
            literalBoundaryDecoded[^1] == 127,
            "PDF RunLengthDecode must accept the maximum 128-byte literal run.");

        var repeatBoundary =
            PdfStreamFilterDecoder.DecodeRunLength(
            [
                129,
                0xA5,
                128
            ]);

        Assert(
            repeatBoundary.Length == 128 &&
            repeatBoundary.All(value => value == 0xA5),
            "PDF RunLengthDecode must accept the maximum 128-byte repeat run.");

        static bool Rejects(
            byte[] data,
            string diagnostic)
        {
            try
            {
                _ = PdfStreamFilterDecoder.DecodeRunLength(data);
                return false;
            }
            catch (InvalidDataException error)
            {
                return error.Message.Contains(
                    diagnostic,
                    StringComparison.Ordinal);
            }
        }

        Assert(
            Rejects(
                [1, 0x44],
                "literal run") &&
            Rejects(
                [255],
                "repeat run") &&
            Rejects(
                [0, 0x44],
                "EOD marker 128"),
            "PDF RunLengthDecode must reject truncated literal/repeat runs and streams without EOD.");

        var imagePath = Path.Combine(
            directory,
            "regression-runlength-image-xobject.pdf");
        CreateRunLengthImagePdf(imagePath);

        var imageModel = SupportedFormatRegistry.ReadDocument(
            imagePath);
        var imagePage = imageModel.Blocks
            .OfType<DocumentFixedPage>()
            .Single();
        var image = imagePage.ImageRuns.Single();

        Assert(
            string.Equals(
                image.ContentType,
                "image/png",
                StringComparison.Ordinal) &&
            image.Data.Length >= 24 &&
            image.Data.AsSpan(0, 8).SequenceEqual(
                new byte[]
                {
                    137, 80, 78, 71,
                    13, 10, 26, 10
                }) &&
            BinaryPrimitives.ReadUInt32BigEndian(
                image.Data.AsSpan(16, 4)) == 2 &&
            BinaryPrimitives.ReadUInt32BigEndian(
                image.Data.AsSpan(20, 4)) == 1,
            "PDF Image XObject with /RL must decode its two source samples into a 2x1 PNG raster.");
    }

    /// <summary>
    /// Создаёт PDF с двухпиксельным grayscale Image XObject,
    /// чьи raw samples закодированы фильтром RunLengthDecode.
    /// </summary>
    private static void CreateRunLengthImagePdf(string path)
    {
        var encoding = Encoding.ASCII;
        var imageData = new byte[]
        {
            1,
            0x2A,
            0xC6,
            128
        };
        var content = encoding.GetBytes(
            "q\n" +
            "80 0 0 40 10 10 cm\n" +
            "/Im1 Do\n" +
            "Q\n");

        using var memory = new MemoryStream();
        var offsets = new long[6];

        void Write(string value)
        {
            var bytes = encoding.GetBytes(value);
            memory.Write(
                bytes,
                0,
                bytes.Length);
        }

        void BeginObject(int objectNumber)
        {
            offsets[objectNumber] = memory.Position;
            Write(
                objectNumber.ToString(
                    CultureInfo.InvariantCulture) +
                " 0 obj\n");
        }

        Write("%PDF-1.4\n");

        BeginObject(1);
        Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        BeginObject(2);
        Write("<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>\nendobj\n");

        BeginObject(3);
        Write(
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R " +
            "/Resources << /XObject << /Im1 5 0 R >> >> >>\nendobj\n");

        BeginObject(4);
        Write(
            $"<< /Length {content.Length} >>\nstream\n");
        memory.Write(
            content,
            0,
            content.Length);
        Write("\nendstream\nendobj\n");

        BeginObject(5);
        Write(
            $"<< /Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /RL /Length {imageData.Length} >>\nstream\n");
        memory.Write(
            imageData,
            0,
            imageData.Length);
        Write("\nendstream\nendobj\n");

        var xref = memory.Position;
        Write("xref\n0 6\n0000000000 65535 f \n");

        for (var objectNumber = 1;
             objectNumber <= 5;
             objectNumber++)
        {
            Write(
                offsets[objectNumber].ToString(
                    "0000000000",
                    CultureInfo.InvariantCulture) +
                " 00000 n \n");
        }

        Write(
            "trailer\n" +
            "<< /Size 6 /Root 1 0 R >>\n" +
            "startxref\n" +
            xref.ToString(
                CultureInfo.InvariantCulture) +
            "\n%%EOF\n");

        File.WriteAllBytes(
            path,
            memory.ToArray());
    }
}
