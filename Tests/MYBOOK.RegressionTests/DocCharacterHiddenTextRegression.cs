using System;
using System.Collections.Generic;
using System.IO;
using Book.Documents;
using Book.Formats.Doc;
using Book.Rendering;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет DOC sprmCFVanish, character-style inheritance,
/// sprmCPlain, sprmCMajority и HTML hidden-text rendering.
/// </summary>
internal static class DocCharacterHiddenTextRegression
{
    /// <summary>
    /// Проверяет ToggleOperand values, style cascade, ordered reset operations,
    /// majority defaults и HTML metadata для скрытого текста.
    /// </summary>
    internal static void Run()
    {
        var hidden = DocDocumentReader.ReadCharacterGrpprl(
            new byte[] { 0x3C, 0x08, 0x01 });
        Assert(
            hidden.HiddenText == true,
            "DOC sprmCFVanish=1 должен задавать hidden text.");

        var visible = DocDocumentReader.ReadCharacterGrpprl(
            new byte[] { 0x3C, 0x08, 0x00 });
        Assert(
            visible.HiddenText == false,
            "DOC sprmCFVanish=0 должен явно отключать hidden text.");

        var inherited = DocDocumentReader.ReadCharacterGrpprl(
            new byte[] { 0x3C, 0x08, 0x80 });
        Assert(
            inherited.HiddenText == null &&
            !inherited.HiddenTextInvertStyle,
            "DOC sprmCFVanish=0x80 должен сохранять наследуемое значение.");

        var inverted = DocDocumentReader.ReadCharacterGrpprl(
            new byte[] { 0x3C, 0x08, 0x81 });
        Assert(
            inverted.HiddenText == null &&
            inverted.HiddenTextInvertStyle,
            "DOC sprmCFVanish=0x81 должен сохранять invert-style toggle.");

        var invertedResolved = DocDocumentReader.ResolveCharacterFormatting(
            new DocDocumentReader.DocCharacterFormatting
            {
                HiddenText = false
            },
            inverted,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            invertedResolved.HiddenText == true,
            "DOC sprmCFVanish invert-style должен инвертировать underlying paragraph value.");

        ExpectInvalidData(
            () => DocDocumentReader.ReadCharacterGrpprl(
                new byte[] { 0x3C, 0x08, 0x02 }),
            "DOC sprmCFVanish должен отклонять значения ToggleOperand вне 0, 1, 0x80 и 0x81.");

        var paragraphStyleFormatting = new DocDocumentReader.DocCharacterFormatting
        {
            HiddenText = true
        };
        var characterStyleFormatting = new DocDocumentReader.DocCharacterFormatting
        {
            HiddenText = false
        };
        var characterStyle = new DocDocumentReader.DocStyle(
            StyleIndex: 5,
            Sti: 0,
            Kind: 2,
            BaseStyleIndex: 0x0FFF,
            Name: "Visible character style",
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

        var styleDirect = new List<byte>();
        AddSprm(styleDirect, 0x4A30, 0x05, 0x00);
        var styleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(styleDirect.ToArray()),
            styles);
        Assert(
            styleResolved.HiddenText == false,
            "DOC character style должен переопределять hidden text из paragraph style.");

        var plainResetBytes = new List<byte>();
        AddSprm(plainResetBytes, 0x4A30, 0x05, 0x00);
        AddSprm(plainResetBytes, 0x083C, 0x01);
        AddSprm(plainResetBytes, 0x2A33, 0x00);
        var plainReset = DocDocumentReader.ReadCharacterGrpprl(
            plainResetBytes.ToArray());
        var plainResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            plainReset,
            styles);
        Assert(
            plainReset.HiddenText == null &&
            plainResolved.HiddenText == true,
            "DOC sprmCPlain должен возвращать hidden text к underlying paragraph style.");

        var majorityBytes = new List<byte>();
        AddSprm(majorityBytes, 0x083C, 0x00);
        AddMajority(
            majorityBytes,
            new byte[] { 0x3C, 0x08, 0x00 });
        var majorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(majorityBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            majorityResolved.HiddenText == true,
            "DOC sprmCMajority должен сбрасывать matching CFVanish default к paragraph style.");

        var defaultMajorityBytes = new List<byte>();
        AddSprm(defaultMajorityBytes, 0x083C, 0x00);
        AddMajority(defaultMajorityBytes);
        var defaultMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(defaultMajorityBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            defaultMajorityResolved.HiddenText == true,
            "DOC sprmCMajority должен использовать hidden-text default false при отсутствии comparison control.");

        var unmatchedMajorityBytes = new List<byte>();
        AddSprm(unmatchedMajorityBytes, 0x083C, 0x01);
        AddMajority(
            unmatchedMajorityBytes,
            new byte[] { 0x3C, 0x08, 0x00 });
        var unmatchedMajorityDirect = DocDocumentReader.ReadCharacterGrpprl(
            unmatchedMajorityBytes.ToArray());
        var majorityOperation = unmatchedMajorityDirect.ResetOperations.Count > 1
            ? unmatchedMajorityDirect.ResetOperations[1]
            : null;
        Assert(
            unmatchedMajorityDirect.HiddenText == true &&
            majorityOperation?.MajorityApplies == true &&
            majorityOperation.MajorityCriteria?.HiddenText == false,
            $"DOC sprmCMajority hidden comparison mismatch: value={unmatchedMajorityDirect.HiddenText}, operations={unmatchedMajorityDirect.ResetOperations.Count}, kind={majorityOperation?.Kind}, applies={majorityOperation?.MajorityApplies}, criteria={majorityOperation?.MajorityCriteria?.HiddenText}.");

        var unmatchedMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            new DocDocumentReader.DocCharacterFormatting
            {
                HiddenText = false
            },
            unmatchedMajorityDirect,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            unmatchedMajorityResolved.HiddenText == true,
            "DOC sprmCMajority должен сохранять non-matching hidden text.");

        var characterStyleMajorityBytes = new List<byte>();
        AddSprm(characterStyleMajorityBytes, 0x4A30, 0x05, 0x00);
        AddSprm(characterStyleMajorityBytes, 0x083C, 0x00);
        AddMajority(
            characterStyleMajorityBytes,
            new byte[] { 0x3C, 0x08, 0x00 });
        var characterStyleMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(characterStyleMajorityBytes.ToArray()),
            styles);
        Assert(
            characterStyleMajorityResolved.HiddenText == false,
            "DOC sprmCMajority не должен менять hidden text при non-default character style.");

        var orderedBytes = new List<byte>();
        AddSprm(orderedBytes, 0x083C, 0x00);
        AddMajority(
            orderedBytes,
            new byte[] { 0x3C, 0x08, 0x00 });
        AddSprm(orderedBytes, 0x083C, 0x00);
        var orderedResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(orderedBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());
        Assert(
            orderedResolved.HiddenText == false,
            "DOC direct CFVanish после sprmCMajority должен сохранять более позднее formatting.");

        var model = new DocumentModel
        {
            Title = "DOC hidden text",
            Blocks = new DocumentBlock[]
            {
                new DocumentParagraph
                {
                    Inlines = new DocumentInline[]
                    {
                        new DocumentInline
                        {
                            Text = "Hidden",
                            HiddenText = true
                        },
                        new DocumentInline
                        {
                            Text = "Visible"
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
            html.Contains("<span data-run-vanish=\"true\">Hidden</span>Visible</p>", StringComparison.Ordinal) &&
            html.Contains("[data-run-vanish=\"true\"],", StringComparison.Ordinal) &&
            html.Contains("display: none;", StringComparison.Ordinal) &&
            html.Contains("Hidden</span>Visible", StringComparison.Ordinal),
            "HTML renderer должен скрывать CFVanish runs и сохранять текст в DOM.");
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