using System.IO;
using System.IO.Compression;
using System.Text;
using Book.Documents;
using MYBOOK.Services;

namespace MYBOOK.RegressionTests;

internal static partial class Program
{
    /// <summary>
    /// Проверяет paragraph-style numbering через basedOn и default paragraph
    /// style, независимое наследование numId/ilvl, прямое переопределение
    /// каждого поля, numId=0 и разрешение уровня через numbering lvl/pStyle.
    /// Неоднозначная привязка уровня сохраняет текст абзаца без маркера.
    /// DOCX создаётся во временном каталоге regression suite.
    /// </summary>
    private static void TestDocxStyleBasedListNumbering(string directory)
    {
        const string stylesXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:style w:type="paragraph" w:styleId="Normal" w:default="1">
                <w:pPr>
                  <w:numPr><w:numId w:val="6"/></w:numPr>
                </w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="ListBase">
                <w:basedOn w:val="Normal"/>
                <w:pPr>
                  <w:numPr><w:numId w:val="4"/></w:numPr>
                </w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="ListMapped">
                <w:basedOn w:val="Normal"/>
                <w:pPr>
                  <w:numPr><w:numId w:val="4"/></w:numPr>
                </w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="ListDerivedLevel">
                <w:basedOn w:val="ListBase"/>
                <w:pPr>
                  <w:numPr><w:ilvl w:val="1"/></w:numPr>
                </w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="ListDerivedNumber">
                <w:basedOn w:val="ListBase"/>
                <w:pPr>
                  <w:numPr><w:numId w:val="5"/></w:numPr>
                </w:pPr>
              </w:style>
              <w:style w:type="paragraph" w:styleId="Ambiguous">
                <w:pPr>
                  <w:numPr><w:numId w:val="8"/></w:numPr>
                </w:pPr>
              </w:style>
            </w:styles>
            """;

        const string numberingXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:numbering xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:abstractNum w:abstractNumId="10">
                <w:lvl w:ilvl="0">
                  <w:start w:val="2"/>
                  <w:numFmt w:val="decimal"/>
                  <w:lvlText w:val="%1."/>
                  <w:pStyle w:val="ListBase"/>
                </w:lvl>
                <w:lvl w:ilvl="1">
                  <w:start w:val="1"/>
                  <w:numFmt w:val="lowerLetter"/>
                  <w:lvlText w:val="%1.%2)"/>
                  <w:pStyle w:val="ListMapped"/>
                </w:lvl>
              </w:abstractNum>
              <w:abstractNum w:abstractNumId="11">
                <w:lvl w:ilvl="0">
                  <w:start w:val="5"/>
                  <w:numFmt w:val="upperLetter"/>
                  <w:lvlText w:val="%1."/>
                  <w:pStyle w:val="ListDerivedNumber"/>
                </w:lvl>
                <w:lvl w:ilvl="1">
                  <w:start w:val="3"/>
                  <w:numFmt w:val="lowerRoman"/>
                  <w:lvlText w:val="%1-%2)"/>
                  <w:pStyle w:val="ListDerivedLevel"/>
                </w:lvl>
              </w:abstractNum>
              <w:abstractNum w:abstractNumId="12">
                <w:lvl w:ilvl="0">
                  <w:start w:val="4"/>
                  <w:numFmt w:val="decimal"/>
                  <w:lvlText w:val="%1."/>
                  <w:pStyle w:val="Normal"/>
                </w:lvl>
              </w:abstractNum>
              <w:abstractNum w:abstractNumId="13">
                <w:lvl w:ilvl="0">
                  <w:start w:val="1"/>
                  <w:numFmt w:val="decimal"/>
                  <w:lvlText w:val="%1."/>
                  <w:pStyle w:val="Ambiguous"/>
                </w:lvl>
                <w:lvl w:ilvl="1">
                  <w:start w:val="1"/>
                  <w:numFmt w:val="lowerLetter"/>
                  <w:lvlText w:val="%2)"/>
                  <w:pStyle w:val="Ambiguous"/>
                </w:lvl>
              </w:abstractNum>
              <w:num w:numId="4">
                <w:abstractNumId w:val="10"/>
              </w:num>
              <w:num w:numId="5">
                <w:abstractNumId w:val="11"/>
              </w:num>
              <w:num w:numId="6">
                <w:abstractNumId w:val="12"/>
              </w:num>
              <w:num w:numId="8">
                <w:abstractNumId w:val="13"/>
              </w:num>
            </w:numbering>
            """;

        const string documentXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p>
                  <w:pPr><w:pStyle w:val="ListBase"/></w:pPr>
                  <w:r><w:t>Base style mapping</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="ListMapped"/></w:pPr>
                  <w:r><w:t>Nonzero style mapping</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="ListDerivedLevel"/></w:pPr>
                  <w:r><w:t>BasedOn level override</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr>
                    <w:pStyle w:val="ListDerivedLevel"/>
                    <w:numPr><w:ilvl w:val="0"/></w:numPr>
                  </w:pPr>
                  <w:r><w:t>Direct level override</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr>
                    <w:pStyle w:val="ListDerivedLevel"/>
                    <w:numPr><w:numId w:val="5"/></w:numPr>
                  </w:pPr>
                  <w:r><w:t>Direct number override</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="ListDerivedNumber"/></w:pPr>
                  <w:r><w:t>BasedOn number override</w:t></w:r>
                </w:p>
                <w:p>
                  <w:r><w:t>Default paragraph style</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr>
                    <w:pStyle w:val="ListBase"/>
                    <w:numPr><w:numId w:val="0"/></w:numPr>
                  </w:pPr>
                  <w:r><w:t>Direct numbering disabled</w:t></w:r>
                </w:p>
                <w:p>
                  <w:pPr><w:pStyle w:val="Ambiguous"/></w:pPr>
                  <w:r><w:t>Ambiguous style mapping</w:t></w:r>
                </w:p>
              </w:body>
            </w:document>
            """;

        var path = Path.Combine(
            directory,
            "docx-style-based-numbering.docx");

        using (var archive = ZipFile.Open(
                   path,
                   ZipArchiveMode.Create))
        {
            /// <summary>
            /// Записывает XML part как UTF-8 без BOM в созданный DOCX package.
            /// </summary>
            void AddPart(
                string entryName,
                string xml)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(entryName).Open(),
                    new UTF8Encoding(false));
                writer.Write(xml);
            }

            AddPart("word/document.xml", documentXml);
            AddPart("word/styles.xml", stylesXml);
            AddPart("word/numbering.xml", numberingXml);
        }

        var document = SupportedFormatRegistry.ReadDocument(path);
        var paragraphs = document.Blocks
            .OfType<DocumentParagraph>()
            .ToArray();

        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Base style mapping"] = "2. Base style mapping",
            ["Nonzero style mapping"] = "2.a) Nonzero style mapping",
            ["BasedOn level override"] = "2.b) BasedOn level override",
            ["Direct level override"] = "3. Direct level override",
            ["Direct number override"] = "E-iii) Direct number override",
            ["BasedOn number override"] = "E. BasedOn number override",
            ["Default paragraph style"] = "4. Default paragraph style",
            ["Direct numbering disabled"] = "Direct numbering disabled",
            ["Ambiguous style mapping"] = "Ambiguous style mapping"
        };

        foreach (var item in expected)
        {
            var paragraph = paragraphs.SingleOrDefault(candidate =>
                string.Concat(candidate.Inlines.Select(inline => inline.Text))
                    .Replace('\u00A0', ' ')
                    .EndsWith(
                        item.Key,
                        StringComparison.Ordinal));

            if (paragraph == null)
            {
                throw new InvalidOperationException(
                    $"DOCX style-based numbering не сохранил абзац: {item.Key}.");
            }

            var actual = string.Concat(
                    paragraph.Inlines.Select(inline => inline.Text))
                .Replace('\u00A0', ' ')
                .TrimStart();

            AssertEqual(
                item.Value,
                actual,
                $"DOCX style-based numbering: {item.Key}");
        }
    }
}
