using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Book.Documents;
using Book.Formats.Pdf;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет eager/deferred PDF image contracts для PNG и JPEG,
    /// MIME type возвращаемого ресурса и страницы с несколькими Image XObject.
    /// </summary>
    private static void TestPdfDeferredImages(string directory)
    {
        var singleImagePath = Path.Combine(
            directory,
            "pdf-deferred-single-image.pdf");
        WritePdfWithImages(
            singleImagePath,
            includeSecondImage: false);

        var eagerDocument = PdfDocumentReader.Read(
            singleImagePath);
        var eagerPage = eagerDocument.Blocks
            .OfType<DocumentFixedPage>()
            .Single();
        var eagerImage = eagerPage.ImageRuns.Single();

        Assert(
            eagerImage.Data.Length > 0 &&
            eagerImage.DeferredDataProvider == null &&
            eagerImage.DeferredResourceProvider == null &&
            eagerImage.ContentType == "image/png",
            "PDF default reader must materialize a single image immediately.");

        var deferredDocument = PdfDocumentReader.Read(
            singleImagePath,
            deferFixedPageImages: true);
        var deferredPage = deferredDocument.Blocks
            .OfType<DocumentFixedPage>()
            .Single();
        var deferredImage = deferredPage.ImageRuns.Single();

        Assert(
            deferredImage.Data.Length == 0 &&
            deferredImage.DeferredDataProvider == null &&
            deferredImage.DeferredResourceProvider != null,
            "PDF viewer reader must defer a single simple DeviceGray image.");

        var deferredResource = deferredImage.DeferredResourceProvider!(
            CancellationToken.None);

        Assert(
            deferredResource.Data.AsSpan().SequenceEqual(eagerImage.Data) &&
            deferredResource.ContentType == eagerImage.ContentType,
            "PDF deferred image provider must return the same raster bytes and MIME type as eager decoding.");

        Assert(
            deferredResource.Data.AsSpan(0, 8).SequenceEqual(
                new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "PDF deferred image provider must return a PNG raster for FlateDecode images.");

        var jpegImagePath = Path.Combine(
            directory,
            "pdf-deferred-jpeg-image.pdf");
        WritePdfWithImages(
            jpegImagePath,
            includeSecondImage: false,
            useJpeg: true);

        var eagerJpegDocument = PdfDocumentReader.Read(
            jpegImagePath);
        var eagerJpegImage = eagerJpegDocument.Blocks
            .OfType<DocumentFixedPage>()
            .Single()
            .ImageRuns
            .Single();

        Assert(
            eagerJpegImage.ContentType == "image/jpeg" &&
            eagerJpegImage.Data.AsSpan(0, 3).SequenceEqual(
                new byte[] { 255, 216, 255 }),
            "PDF eager reader must preserve a passthrough DCTDecode image as JPEG.");

        var deferredJpegDocument = PdfDocumentReader.Read(
            jpegImagePath,
            deferFixedPageImages: true);
        var deferredJpegImage = deferredJpegDocument.Blocks
            .OfType<DocumentFixedPage>()
            .Single()
            .ImageRuns
            .Single();
        var deferredJpegResource = deferredJpegImage.DeferredResourceProvider!(
            CancellationToken.None);

        Assert(
            deferredJpegImage.Data.Length == 0 &&
            deferredJpegResource.ContentType == "image/jpeg" &&
            deferredJpegResource.Data.AsSpan().SequenceEqual(
                eagerJpegImage.Data),
            "PDF deferred DCTDecode provider must preserve JPEG bytes and MIME type.");

        var multipleImagesPath = Path.Combine(
            directory,
            "pdf-deferred-multiple-images.pdf");
        WritePdfWithImages(
            multipleImagesPath,
            includeSecondImage: true);

        var multipleDocument = PdfDocumentReader.Read(
            multipleImagesPath,
            deferFixedPageImages: true);
        var multiplePage = multipleDocument.Blocks
            .OfType<DocumentFixedPage>()
            .Single();

        Assert(
            multiplePage.ImageRuns.Count == 2 &&
            multiplePage.ImageRuns.All(image =>
                image.Data.Length == 0 &&
                image.DeferredDataProvider == null &&
                image.DeferredResourceProvider != null),
            "PDF viewer reader must defer every supported image placement on a multi-image page.");

        foreach (var image in multiplePage.ImageRuns)
        {
            var resource = image.DeferredResourceProvider!(
                CancellationToken.None);
            Assert(
                resource.Data.Length >= 8 &&
                resource.Data.AsSpan(0, 8).SequenceEqual(
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
                resource.ContentType == "image/png",
                "PDF deferred FlateDecode image runs must each provide a valid PNG resource.");
        }
    }

    /// <summary>
    /// Создаёт минимальный PDF с одним или двумя 2×2 DeviceGray FlateDecode
    /// либо DeviceRGB DCTDecode Image XObject для проверки fixed-page image materialization.
    /// </summary>
    private static void WritePdfWithImages(
        string path,
        bool includeSecondImage,
        bool useJpeg = false)
    {
        var encoding = Encoding.ASCII;
        byte[] imageData;
        var colorSpace = "/DeviceGray";
        var filter = "/FlateDecode";

        if (useJpeg)
        {
            var pixels = new byte[]
            {
                220, 30, 20,
                20, 180, 40,
                30, 40, 220,
                210, 190, 30
            };
            var bitmap = BitmapSource.Create(
                2,
                2,
                96,
                96,
                PixelFormats.Rgb24,
                null,
                pixels,
                6);
            var encoder = new JpegBitmapEncoder
            {
                QualityLevel = 90
            };
            encoder.Frames.Add(
                BitmapFrame.Create(bitmap));

            using var jpeg = new MemoryStream();
            encoder.Save(jpeg);
            imageData = jpeg.ToArray();
            colorSpace = "/DeviceRGB";
            filter = "/DCTDecode";
        }
        else
        {
            var pixels = new byte[] { 0, 64, 128, 255 };
            using var compressed = new MemoryStream();

            using (var zlib = new ZLibStream(
                       compressed,
                       CompressionLevel.Optimal,
                       leaveOpen: true))
            {
                zlib.Write(
                    pixels,
                    0,
                    pixels.Length);
            }

            imageData = compressed.ToArray();
        }

        using var memory = new MemoryStream();
        var offsets = new List<long> { 0 };

        void Write(string value)
        {
            var bytes = encoding.GetBytes(value);
            memory.Write(
                bytes,
                0,
                bytes.Length);
        }

        void BeginObject(int number)
        {
            while (offsets.Count <= number)
            {
                offsets.Add(0);
            }

            offsets[number] = memory.Position;
            Write(
                number.ToString(CultureInfo.InvariantCulture) +
                " 0 obj\n");
        }

        void WriteImageObject(int number)
        {
            BeginObject(number);
            Write(
                "<< /Type /XObject /Subtype /Image /Width 2 /Height 2 " +
                $"/ColorSpace {colorSpace} /BitsPerComponent 8 /Filter {filter} " +
                $"/Length {imageData.Length} >>\nstream\n");
            memory.Write(
                imageData,
                0,
                imageData.Length);
            Write("\nendstream\nendobj\n");
        }

        var objectCount = includeSecondImage ? 7 : 6;
        var secondImageCommand = includeSecondImage
            ? "q 100 0 0 100 0 0 cm /Im2 Do Q\n"
            : string.Empty;
        var content = encoding.GetBytes(
            "q 100 0 0 100 0 0 cm /Im1 Do Q\n" +
            secondImageCommand);

        Write("%PDF-1.5\n");

        BeginObject(1);
        Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        BeginObject(2);
        Write("<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>\nendobj\n");

        BeginObject(3);
        Write(
            includeSecondImage
                ? "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << /Im1 5 0 R /Im2 6 0 R >> >> >>\nendobj\n"
                : "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << /Im1 5 0 R >> >> >>\nendobj\n");

        BeginObject(4);
        Write(
            $"<< /Length {content.Length} >>\nstream\n");
        memory.Write(
            content,
            0,
            content.Length);
        Write("\nendstream\nendobj\n");

        WriteImageObject(5);

        if (includeSecondImage)
        {
            WriteImageObject(6);
        }

        var xref = memory.Position;
        Write(
            "xref\n0 " +
            objectCount.ToString(CultureInfo.InvariantCulture) +
            "\n0000000000 65535 f \n");

        for (var number = 1; number < objectCount; number++)
        {
            Write(
                offsets[number].ToString(
                    "0000000000",
                    CultureInfo.InvariantCulture) +
                " 00000 n \n");
        }

        Write(
            "trailer\n" +
            "<< /Size " +
            objectCount.ToString(CultureInfo.InvariantCulture) +
            " /Root 1 0 R >>\n" +
            "startxref\n" +
            xref.ToString(CultureInfo.InvariantCulture) +
            "\n%%EOF\n");

        File.WriteAllBytes(
            path,
            memory.ToArray());
    }
}
