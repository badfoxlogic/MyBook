using System;
using System.Collections.Generic;
using System.IO;
using Book.Documents;
using Book.Formats.Doc;
using Book.Rendering;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет DOC sprmCFNoProof, character-style cascade, sprmCPlain,
/// special sprmCMajority semantics и HTML proofing metadata.
/// </summary>
internal static class DocCharacterNoProofRegression
{
    /// <summary>
    /// Проверяет ToggleOperand, наследование, сбросы, majority comparison
    /// и атрибут spellcheck для DOC run, исключённого из проверки правописания.
    /// </summary>
    internal static void Run()
    {
        var enabled = DocDocumentReader.ReadCharacterGrpprl(BuildNoProof(0x01));
        Assert(
            enabled.NoProof == true && enabled.HasValues,
            "DOC sprmCFNoProof=1 должен исключать run из проверки правописания.");

        var disabled = DocDocumentReader.ReadCharacterGrpprl(BuildNoProof(0x00));
        Assert(
            disabled.NoProof == false,
            "DOC sprmCFNoProof=0 должен явно включать проверку правописания.");

        var inherited = DocDocumentReader.ReadCharacterGrpprl(BuildNoProof(0x80));
        Assert(
            inherited.NoProof == null &&
            !inherited.NoProofInvertStyle,
            "DOC sprmCFNoProof=0x80 должен сохранять inherited value.");

        var inverted = DocDocumentReader.ReadCharacterGrpprl(BuildNoProof(0x81));
        Assert(
            inverted.NoProof == null &&
            inverted.NoProofInvertStyle,
            "DOC sprmCFNoProof=0x81 должен сохранять invert-style toggle.");

        var inheritedResolved = DocDocumentReader.ResolveCharacterFormatting(
            new DocDocumentReader.DocCharacterFormatting
            {
                NoProof = true
            },
            inherited,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            inheritedResolved.NoProof == true,
            "DOC sprmCFNoProof=0x80 должен наследовать paragraph value.");

        var invertedResolved = DocDocumentReader.ResolveCharacterFormatting(
            new DocDocumentReader.DocCharacterFormatting
            {
                NoProof = false
            },
            inverted,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            invertedResolved.NoProof == true,
            "DOC sprmCFNoProof=0x81 должен инвертировать underlying paragraph value.");

        ExpectInvalidData(
            () => DocDocumentReader.ReadCharacterGrpprl(BuildNoProof(0x02)),
            "DOC sprmCFNoProof должен отклонять неизвестные ToggleOperand values.");

        var paragraphStyleFormatting = new DocDocumentReader.DocCharacterFormatting
        {
            NoProof = true
        };
        var characterStyleFormatting = new DocDocumentReader.DocCharacterFormatting
        {
            NoProof = false
        };
        var characterStyle = new DocDocumentReader.DocStyle(
            StyleIndex: 5,
            Sti: 0,
            Kind: 2,
            BaseStyleIndex: 0x0FFF,
            Name: "No proof character style",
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

        var styleBytes = new List<byte>();
        AddSprm(styleBytes, 0x4A30, 0x05, 0x00);
        var styleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(styleBytes.ToArray()),
            styles);
        Assert(
            styleResolved.NoProof == false,
            "DOC character style должен переопределять NoProof из paragraph style.");

        var invertedCharacterStyle = new DocDocumentReader.DocStyle(
            StyleIndex: 6,
            Sti: 0,
            Kind: 2,
            BaseStyleIndex: 0x0FFF,
            Name: "Inverted no proof character style",
            ParagraphFormatting: new DocDocumentReader.DocParagraphFormatting
            {
                StyleIndex = 6
            },
            CharacterFormatting: new DocDocumentReader.DocCharacterFormatting
            {
                NoProofInvertStyle = true
            },
            HeadingLevel: 0);
        var invertedStyles = new Dictionary<ushort, DocDocumentReader.DocStyle>
        {
            [6] = invertedCharacterStyle
        };
        var invertedStyleBytes = new List<byte>();
        AddSprm(invertedStyleBytes, 0x4A30, 0x06, 0x00);
        var invertedStyleFormatting = DocDocumentReader.ReadCharacterGrpprl(
            invertedStyleBytes.ToArray());
        var invertedStyleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            invertedStyleFormatting,
            invertedStyles);
        Assert(
            invertedStyleFormatting.HasValues &&
            invertedStyleResolved.NoProof == false,
            "DOC character style invert toggle должен инвертировать NoProof из paragraph style.");

        var plainResetBytes = new List<byte>();
        AddSprm(plainResetBytes, 0x0875, 0x01);
        AddSprm(plainResetBytes, 0x2A33, 0x00);
        var plainReset = DocDocumentReader.ReadCharacterGrpprl(plainResetBytes.ToArray());
        var plainResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            plainReset,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            plainReset.NoProof == null &&
            !plainReset.NoProofInvertStyle &&
            plainResolved.NoProof == true,
            "DOC sprmCPlain должен возвращать NoProof к paragraph style.");

        var majorityTrueBytes = new List<byte>();
        AddSprm(majorityTrueBytes, 0x0875, 0x01);
        AddMajority(majorityTrueBytes, new byte[] { 0x75, 0x08, 0x01 });
        var majorityTrue = DocDocumentReader.ResolveCharacterFormatting(
            new DocDocumentReader.DocCharacterFormatting
            {
                NoProof = false
            },
            DocDocumentReader.ReadCharacterGrpprl(majorityTrueBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            majorityTrue.NoProof == true,
            "DOC sprmCMajority не должен сбрасывать NoProof при совпадении true/true.");

        var majorityFalseBytes = new List<byte>();
        AddSprm(majorityFalseBytes, 0x0875, 0x00);
        AddMajority(majorityFalseBytes, new byte[] { 0x75, 0x08, 0x00 });
        var majorityFalse = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(majorityFalseBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            majorityFalse.NoProof == true,
            "DOC sprmCMajority должен сбрасывать совпавшее false к paragraph style.");

        var majorityUnmatchedBytes = new List<byte>();
        AddSprm(majorityUnmatchedBytes, 0x0875, 0x01);
        AddMajority(majorityUnmatchedBytes, new byte[] { 0x75, 0x08, 0x00 });
        var majorityUnmatched = DocDocumentReader.ResolveCharacterFormatting(
            new DocDocumentReader.DocCharacterFormatting
            {
                NoProof = false
            },
            DocDocumentReader.ReadCharacterGrpprl(majorityUnmatchedBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            majorityUnmatched.NoProof == true,
            "DOC sprmCMajority должен сохранять NoProof, не совпадающий с comparison value.");

        var majorityDefaultBytes = new List<byte>();
        AddSprm(majorityDefaultBytes, 0x0875, 0x00);
        AddMajority(majorityDefaultBytes);
        var majorityDefault = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(majorityDefaultBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            majorityDefault.NoProof == true,
            "DOC sprmCMajority должен использовать default NoProof=false без comparison control.");

        var nonDefaultStyleBytes = new List<byte>();
        AddSprm(nonDefaultStyleBytes, 0x4A30, 0x05, 0x00);
        AddSprm(nonDefaultStyleBytes, 0x0875, 0x00);
        AddMajority(nonDefaultStyleBytes, new byte[] { 0x75, 0x08, 0x00 });
        var nonDefaultStyleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(nonDefaultStyleBytes.ToArray()),
            styles);
        Assert(
            nonDefaultStyleResolved.NoProof == false,
            "DOC sprmCMajority не должен сбрасывать NoProof при non-default character style.");

        var orderedBytes = new List<byte>();
        AddSprm(orderedBytes, 0x0875, 0x00);
        AddMajority(orderedBytes, new byte[] { 0x75, 0x08, 0x00 });
        AddSprm(orderedBytes, 0x0875, 0x00);
        var orderedResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(orderedBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            orderedResolved.NoProof == false,
            "DOC direct sprmCFNoProof после sprmCMajority должен сохранять порядок CHPX operations.");

        var malformedMajorityBytes = new List<byte>();
        AddMajority(malformedMajorityBytes, new byte[] { 0x75, 0x08, 0x02 });
        ExpectInvalidData(
            () => DocDocumentReader.ReadCharacterGrpprl(malformedMajorityBytes.ToArray()),
            "DOC sprmCMajority должен отклонять недопустимый NoProof ToggleOperand.");

        var model = new DocumentModel
        {
            Title = "DOC no-proof",
            Blocks = new DocumentBlock[]
            {
                new DocumentParagraph
                {
                    Inlines = new DocumentInline[]
                    {
                        new DocumentInline
                        {
                            Text = "Unproofed",
                            NoProof = true
                        },
                        new DocumentInline
                        {
                            Text = "Proofed"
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
            html.Contains(
                "<span data-run-no-proof=\"true\" spellcheck=\"false\">Unproofed</span>Proofed</p>",
                StringComparison.Ordinal),
            "HTML renderer должен сохранять NoProof metadata и отключать spellcheck для run.");
    }

    /// <summary>
    /// Собирает DOC sprmCFNoProof с точным ToggleOperand.
    /// </summary>
    private static byte[] BuildNoProof(
        byte value)
    {
        var bytes = new List<byte>();
        AddSprm(bytes, 0x0875, value);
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
