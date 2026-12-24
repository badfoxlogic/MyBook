using System;
using System.Collections.Generic;
using System.IO;
using Book.Documents;
using Book.Formats.Doc;
using Book.Rendering;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет DOC sprmCKcd и sprmCDxaSpace в direct formatting,
/// character-style cascade, sprmCPlain, sprmCMajority и HTML rendering.
/// </summary>
internal static class DocCharacterEmphasisSpacingRegression
{
    /// <summary>
    /// Проверяет binary emphasis/spacing properties, ordered resets,
    /// character-style inheritance, majority defaults и представление HTML.
    /// </summary>
    internal static void Run()
    {
        for (byte emphasisKind = 0; emphasisKind <= 4; emphasisKind++)
        {
            var parsed = DocDocumentReader.ReadCharacterGrpprl(
                new byte[] { 0x34, 0x2A, emphasisKind });

            Assert(
                parsed.EmphasisKind == emphasisKind &&
                DocDocumentReader.ResolveDocEmphasisMark(emphasisKind) is not null,
                $"DOC sprmCKcd={emphasisKind} должен сохранять исходный emphasis kind.");
        }

        Assert(
            DocDocumentReader.ResolveDocEmphasisMark(0) == "none" &&
            DocDocumentReader.ResolveDocEmphasisMark(1) == "dot" &&
            DocDocumentReader.ResolveDocEmphasisMark(2) == "comma" &&
            DocDocumentReader.ResolveDocEmphasisMark(3) == "circle" &&
            DocDocumentReader.ResolveDocEmphasisMark(4) == "underDot" &&
            DocDocumentReader.ResolveDocEmphasisMark(null) == null,
            "DOC sprmCKcd должен преобразовываться в соответствующие semantic emphasis tokens.");

        foreach (var spacing in new[] { -31680, -1, 0, 1, 31680 })
        {
            var parsed = DocDocumentReader.ReadCharacterGrpprl(
                BuildCharacterSpacing(spacing));

            Assert(
                parsed.CharacterSpacingTwips == spacing,
                $"DOC sprmCDxaSpace должен сохранять signed XAS {spacing} twips.");
        }

        ExpectInvalidData(
            () => DocDocumentReader.ReadCharacterGrpprl(
                new byte[] { 0x34, 0x2A, 0x05 }),
            "DOC sprmCKcd должен отклонять emphasis kind вне диапазона 0–4.");

        ExpectInvalidData(
            () => DocDocumentReader.ReadCharacterGrpprl(
                BuildCharacterSpacing(-31681)),
            "DOC sprmCDxaSpace должен отклонять значение ниже минимального XAS.");

        ExpectInvalidData(
            () => DocDocumentReader.ReadCharacterGrpprl(
                BuildCharacterSpacing(31681)),
            "DOC sprmCDxaSpace должен отклонять значение выше максимального XAS.");

        var paragraphStyleFormatting = new DocDocumentReader.DocCharacterFormatting
        {
            EmphasisKind = 2,
            CharacterSpacingTwips = 40
        };
        var characterStyleFormatting = new DocDocumentReader.DocCharacterFormatting
        {
            EmphasisKind = 3,
            CharacterSpacingTwips = -20
        };
        var characterStyle = new DocDocumentReader.DocStyle(
            StyleIndex: 5,
            Sti: 0,
            Kind: 2,
            BaseStyleIndex: 0x0FFF,
            Name: "Emphasis spacing",
            ParagraphFormatting: new DocDocumentReader.DocParagraphFormatting
            {
                StyleIndex = 5
            },
            CharacterFormatting: characterStyleFormatting,
            HeadingLevel: 0);
        var styles = new Dictionary<ushort, DocDocumentReader.DocStyle>
        {
            [5] = characterStyle
        };

        var characterStyleDirect = new List<byte>();
        AddSprm(characterStyleDirect, 0x4A30, 0x05, 0x00);
        var characterStyleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(characterStyleDirect.ToArray()),
            styles);

        Assert(
            characterStyleResolved.EmphasisKind == 3 &&
            characterStyleResolved.CharacterSpacingTwips == -20,
            "DOC character style должен наследовать CKcd и CDxaSpace после paragraph style.");

        var plainResetBytes = new List<byte>();
        AddSprm(plainResetBytes, 0x2A34, 0x04);
        AddCharacterSpacing(plainResetBytes, -80);
        AddSprm(plainResetBytes, 0x2A33, 0x00);
        var plainReset = DocDocumentReader.ReadCharacterGrpprl(
            plainResetBytes.ToArray());
        var plainResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            plainReset,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        Assert(
            plainReset.EmphasisKind == null &&
            plainReset.CharacterSpacingTwips == null &&
            plainResolved.EmphasisKind == 2 &&
            plainResolved.CharacterSpacingTwips == 40,
            "DOC sprmCPlain должен возвращать emphasis и character spacing к paragraph style.");

        var majorityBytes = new List<byte>();
        AddSprm(majorityBytes, 0x2A34, 0x04);
        AddCharacterSpacing(majorityBytes, -80);
        AddMajority(
            majorityBytes,
            new byte[]
            {
                0x34, 0x2A, 0x04,
                0x40, 0x88, 0xB0, 0xFF
            });
        var majorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(majorityBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        Assert(
            majorityResolved.EmphasisKind == 2 &&
            majorityResolved.CharacterSpacingTwips == 40,
            "DOC sprmCMajority должен сбрасывать совпавшие emphasis и character spacing.");

        var defaultMajorityBytes = new List<byte>();
        AddSprm(defaultMajorityBytes, 0x2A34, 0x00);
        AddCharacterSpacing(defaultMajorityBytes, 0);
        AddMajority(defaultMajorityBytes);
        var defaultMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(defaultMajorityBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        Assert(
            defaultMajorityResolved.EmphasisKind == 2 &&
            defaultMajorityResolved.CharacterSpacingTwips == 40,
            "DOC sprmCMajority должен использовать default CKcd=0 и CDxaSpace=0 при отсутствии comparison controls.");

        var unmatchedMajorityBytes = new List<byte>();
        AddSprm(unmatchedMajorityBytes, 0x2A34, 0x03);
        AddCharacterSpacing(unmatchedMajorityBytes, -120);
        AddMajority(
            unmatchedMajorityBytes,
            new byte[]
            {
                0x34, 0x2A, 0x01,
                0x40, 0x88, 0x28, 0x00
            });
        var unmatchedMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(unmatchedMajorityBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        Assert(
            unmatchedMajorityResolved.EmphasisKind == 3 &&
            unmatchedMajorityResolved.CharacterSpacingTwips == -120,
            "DOC sprmCMajority должен сохранять значения, не совпадающие с comparison properties.");

        var orderedBytes = new List<byte>();
        AddSprm(orderedBytes, 0x2A34, 0x04);
        AddCharacterSpacing(orderedBytes, -80);
        AddMajority(
            orderedBytes,
            new byte[]
            {
                0x34, 0x2A, 0x04,
                0x40, 0x88, 0xB0, 0xFF
            });
        AddSprm(orderedBytes, 0x2A34, 0x01);
        AddCharacterSpacing(orderedBytes, 120);
        var orderedResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(orderedBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        Assert(
            orderedResolved.EmphasisKind == 1 &&
            orderedResolved.CharacterSpacingTwips == 120,
            "DOC direct CHPX после sprmCMajority должен сохранять более поздние emphasis и spacing.");

        var nonDefaultStyleBytes = new List<byte>();
        AddSprm(nonDefaultStyleBytes, 0x4A30, 0x05, 0x00);
        AddSprm(nonDefaultStyleBytes, 0x2A34, 0x04);
        AddCharacterSpacing(nonDefaultStyleBytes, -80);
        AddMajority(
            nonDefaultStyleBytes,
            new byte[]
            {
                0x34, 0x2A, 0x04,
                0x40, 0x88, 0xB0, 0xFF
            });
        var nonDefaultStyleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(nonDefaultStyleBytes.ToArray()),
            styles);

        Assert(
            nonDefaultStyleResolved.EmphasisKind == 4 &&
            nonDefaultStyleResolved.CharacterSpacingTwips == -80,
            "DOC sprmCMajority не должен сбрасывать properties при non-default character style.");

        var model = new DocumentModel
        {
            Title = "DOC emphasis and character spacing",
            Blocks = new DocumentBlock[]
            {
                new DocumentParagraph
                {
                    Inlines = new DocumentInline[]
                    {
                        new DocumentInline
                        {
                            Text = "Marked",
                            EmphasisMark = "comma",
                            DocEmphasisKind = 2,
                            CharacterSpacingTwips = -20
                        }
                    }
                }
            }
        };
        var html = DocumentHtmlRenderer.Render(
            model,
            new DocumentRenderTheme
            {
                Background = "#FFFFFF",
                Surface = "#FFFFFF",
                Text = "#000000",
                MutedText = "#666666",
                Border = "#CCCCCC",
                Primary = "#336699"
            });

        Assert(
            html.Contains("data-run-emphasis=\"comma\"", StringComparison.Ordinal) &&
            html.Contains("data-run-doc-emphasis-kind=\"2\"", StringComparison.Ordinal) &&
            html.Contains("data-run-character-spacing-twips=\"-20\"", StringComparison.Ordinal) &&
            html.Contains("letter-spacing:-1pt;", StringComparison.Ordinal),
            "HTML renderer должен сохранять source CKcd metadata и signed character spacing.");
    }

    /// <summary>
    /// Собирает sprmCDxaSpace с signed 16-bit XAS в little-endian порядке.
    /// </summary>
    private static byte[] BuildCharacterSpacing(
        int spacingTwips)
    {
        var bytes = new List<byte>();
        AddCharacterSpacing(bytes, spacingTwips);
        return bytes.ToArray();
    }

    /// <summary>
    /// Добавляет двухбайтовый SPRM и его operand в grpprl.
    /// </summary>
    private static void AddSprm(
        List<byte> grpprl,
        ushort sprm,
        params byte[] operand)
    {
        grpprl.Add((byte)sprm);
        grpprl.Add((byte)(sprm >> 8));
        grpprl.AddRange(operand);
    }

    /// <summary>
    /// Добавляет signed sprmCDxaSpace operand в twips.
    /// </summary>
    private static void AddCharacterSpacing(
        List<byte> grpprl,
        int spacingTwips)
    {
        var value = unchecked((ushort)(short)spacingTwips);
        AddSprm(
            grpprl,
            0x8840,
            (byte)value,
            (byte)(value >> 8));
    }

    /// <summary>
    /// Добавляет sprmCMajority вместе с длиной comparison grpprl.
    /// </summary>
    private static void AddMajority(
        List<byte> grpprl,
        byte[]? criteria = null)
    {
        criteria ??= Array.Empty<byte>();
        var operand = new List<byte>
        {
            checked((byte)criteria.Length)
        };
        operand.AddRange(criteria);
        AddSprm(grpprl, 0xCA47, operand.ToArray());
    }

    /// <summary>
    /// Проверяет условие regression и сообщает описание нарушения.
    /// </summary>
    private static void Assert(
        bool condition,
        string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>
    /// Проверяет, что действие отклоняет некорректный DOC grpprl через InvalidDataException.
    /// </summary>
    private static void ExpectInvalidData(
        Action action,
        string message)
    {
        try
        {
            action();
        }
        catch (InvalidDataException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }
}