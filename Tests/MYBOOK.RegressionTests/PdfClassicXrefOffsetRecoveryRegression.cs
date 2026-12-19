using System.Globalization;
using System.IO;
using System.Text;
using Book.Documents;
using Book.Formats.Pdf;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет восстановление classic xref table, когда startxref
    /// и часть object offsets содержат одинаковое смещение.
    /// </summary>
    private static void TestPdfClassicXrefOffsetRecovery(string directory)
    {
        const int offsetCorrection = 131;

        var path = Path.Combine(
            directory,
            "pdf-classic-xref-offset-recovery.pdf");
        using var memory = new MemoryStream();
        var offsets = new long[7];

        void Write(string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            memory.Write(
                bytes,
                0,
                bytes.Length);
        }

        void WriteObject(
            int number,
            string body)
        {
            offsets[number] = memory.Position;
            Write(
                number.ToString(
                    CultureInfo.InvariantCulture) +
                " 0 obj\n" +
                body +
                "\nendobj\n");
        }

        Write("%PDF-1.4\n");

        WriteObject(
            1,
            "<< /Type /Catalog /Pages 2 0 R >>");

        WriteObject(
            2,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");

        WriteObject(
            3,
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>");

        var content = Encoding.ASCII.GetBytes(
            "BT\n" +
            "/F1 12 Tf\n" +
            "1 0 0 1 20 100 Tm\n" +
            "(Xref recovery) Tj\n" +
            "ET\n");

        offsets[4] = memory.Position;
        Write(
            "4 0 obj\n" +
            "<< /Length " +
            content.Length.ToString(
                CultureInfo.InvariantCulture) +
            " >>\n" +
            "stream\n");
        memory.Write(
            content,
            0,
            content.Length);
        Write(
            "\nendstream\n" +
            "endobj\n");

        WriteObject(
            5,
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        offsets[6] = memory.Position;
        Write("6 0 obj\n(");

        var misplacedStartXref = memory.Position;
        var infoText = "Apache FOP Version svn-trunk";
        const string infoSuffix = ")\nendobj\n";
        var paddingLength =
            offsetCorrection -
            Encoding.ASCII.GetByteCount(infoText) -
            Encoding.ASCII.GetByteCount(infoSuffix);

        Assert(
            paddingLength >= 0,
            "PDF xref recovery fixture должен вмещать misplaced startxref token.");

        Write(
            infoText +
            new string(' ', paddingLength) +
            infoSuffix);

        var xrefOffset = memory.Position;

        Assert(
            xrefOffset - misplacedStartXref == offsetCorrection,
            "PDF xref recovery fixture должен задавать точное смещение 131 байт.");

        Write(
            "xref\n" +
            "0 7\n" +
            "0000000000 65535 f \n");

        for (var number = 1;
             number < offsets.Length;
             number++)
        {
            var offset = offsets[number];

            if (number == 6)
            {
                offset -= offsetCorrection;
            }

            Write(
                offset.ToString(
                    "D10",
                    CultureInfo.InvariantCulture) +
                " 00000 n \n");
        }

        Write(
            "trailer\n" +
            "<< /Size 7 /Root 1 0 R >>\n" +
            "startxref\n" +
            (xrefOffset - offsetCorrection).ToString(
                CultureInfo.InvariantCulture) +
            "\n%%EOF\n");

        File.WriteAllBytes(
            path,
            memory.ToArray());

        var page = PdfDocumentReader.Read(path)
            .Blocks
            .OfType<DocumentFixedPage>()
            .Single();

        Assert(
            page.Text.Contains(
                "Xref recovery",
                StringComparison.Ordinal),
            "PDF reader должен восстанавливать classic xref table и читать содержимое страницы.");
    }
}
