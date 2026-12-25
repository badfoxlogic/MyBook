using System;
using System.Collections.Generic;
using Book.Documents;
using Book.Formats.Doc;
using Book.Rendering;

namespace MYBOOK.RegressionTests;

/// <summary>
/// Проверяет binary DOC character effects, наследование toggle-свойств,
/// ordered reset operations, sprmCMajority и HTML rendering.
/// </summary>
internal static class DocCharacterEffectsRegression
{
    private static readonly (ushort Sprm, int Property, string Name)[] Effects =
    {
        (0x0838, 0, "outline"),
        (0x0839, 1, "shadow"),
        (0x083A, 2, "small caps"),
        (0x083B, 3, "all caps"),
        (0x2A53, 4, "double strikethrough"),
        (0x0854, 5, "imprint"),
        (0x0858, 6, "emboss")
    };

    /// <summary>
    /// Проверяет четыре ToggleOperand values, style inheritance, plain reset,
    /// majority comparison и сериализацию character effects в HTML.
    /// </summary>
    internal static void Run()
    {
        foreach (var effect in Effects)
        {
            foreach (var operand in new byte[] { 0x00, 0x01, 0x80, 0x81 })
            {
                var parsed = ReadEffect(effect.Sprm, operand);
                var expectedValue = operand switch
                {
                    0x00 => false,
                    0x01 => true,
                    _ => (bool?)null
                };
                var expectedInvertStyle = operand == 0x81;

                Assert(
                    GetValue(parsed, effect.Property) == expectedValue &&
                    GetInvertStyle(parsed, effect.Property) == expectedInvertStyle,
                    $"DOC sprm 0x{effect.Sprm:X4} должен сохранять ToggleOperand 0x{operand:X2}.");

                var resolved = DocDocumentReader.ResolveCharacterFormatting(
                    CreateFormatting(false),
                    parsed,
                    new Dictionary<ushort, DocDocumentReader.DocStyle>());

                Assert(
                    GetValue(resolved, effect.Property) == (operand is 0x01 or 0x81),
                    $"DOC {effect.Name} должен разрешать ToggleOperand 0x{operand:X2} относительно false.");

                var inherited = DocDocumentReader.ResolveCharacterFormatting(
                    CreateFormatting(true),
                    parsed,
                    new Dictionary<ushort, DocDocumentReader.DocStyle>());

                Assert(
                    GetValue(inherited, effect.Property) == (operand is 0x01 or 0x80),
                    $"DOC {effect.Name} должен наследовать или инвертировать базовое значение для 0x{operand:X2}.");
            }

            ExpectInvalidData(
                () => ReadEffect(effect.Sprm, 0x02),
                $"DOC sprm 0x{effect.Sprm:X4} должен отклонять недопустимый ToggleOperand.");

            ExpectInvalidData(
                () => DocDocumentReader.ReadCharacterGrpprl(new[]
                {
                    (byte)effect.Sprm,
                    (byte)(effect.Sprm >> 8)
                }),
                $"DOC sprm 0x{effect.Sprm:X4} должен отклонять отсутствующий ToggleOperand.");
        }

        var paragraphStyleFormatting = CreateFormatting(true);
        var characterStyleFormatting = CreateFormatting(false);
        var characterStyle = new DocDocumentReader.DocStyle(
            StyleIndex: 7,
            Sti: 0,
            Kind: 2,
            BaseStyleIndex: 0x0FFF,
            Name: "Character effects",
            ParagraphFormatting: new DocDocumentReader.DocParagraphFormatting
            {
                StyleIndex = 7
            },
            CharacterFormatting: characterStyleFormatting,
            HeadingLevel: 0);
        var styles = new Dictionary<ushort, DocDocumentReader.DocStyle>
        {
            [7] = characterStyle
        };
        var styleBytes = new List<byte>();
        AddSprm(styleBytes, 0x4A30, 0x07, 0x00);
        var styleResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(styleBytes.ToArray()),
            styles);

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(styleResolved, effect.Property) == false,
                $"DOC character style должен переопределять {effect.Name} из paragraph style.");
        }

        var invertStyleBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(invertStyleBytes, effect.Sprm, 0x81);
        }

        var inverted = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(invertStyleBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(inverted, effect.Property) == false,
                $"DOC invert-style {effect.Name} должен инвертировать paragraph style.");
        }

        var plainResetBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(plainResetBytes, effect.Sprm, 0x00);
        }
        AddSprm(plainResetBytes, 0x2A33, 0x00);

        var plainDirect = DocDocumentReader.ReadCharacterGrpprl(plainResetBytes.ToArray());
        var plainResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            plainDirect,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(plainResolved, effect.Property) == true,
                $"DOC sprmCPlain должен возвращать {effect.Name} к paragraph style.");
        }

        var orderedPlainBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(orderedPlainBytes, effect.Sprm, 0x00);
        }
        AddSprm(orderedPlainBytes, 0x2A33, 0x00);
        foreach (var effect in Effects)
        {
            AddSprm(orderedPlainBytes, effect.Sprm, 0x01);
        }
        var orderedPlainResolved = DocDocumentReader.ResolveCharacterFormatting(
            CreateFormatting(false),
            DocDocumentReader.ReadCharacterGrpprl(orderedPlainBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(orderedPlainResolved, effect.Property) == true,
                $"DOC direct {effect.Name} после sprmCPlain должен переопределять paragraph style.");
        }

        var majorityCriteria = new List<byte>();
        var majorityBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(majorityBytes, effect.Sprm, 0x00);
            AddSprm(majorityCriteria, effect.Sprm, 0x00);
        }
        AddMajority(majorityBytes, majorityCriteria.ToArray());

        var majorityDirect = DocDocumentReader.ReadCharacterGrpprl(majorityBytes.ToArray());
        var majorityOperation = majorityDirect.ResetOperations[^1];
        var majorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            majorityDirect,
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        Assert(
            majorityOperation.MajorityCriteria != null &&
            majorityOperation.MajorityCriteria.Outline == false &&
            majorityOperation.MajorityCriteria.Shadow == false &&
            majorityOperation.MajorityCriteria.SmallCaps == false &&
            majorityOperation.MajorityCriteria.AllCaps == false &&
            majorityOperation.MajorityCriteria.DoubleStrikethrough == false &&
            majorityOperation.MajorityCriteria.Imprint == false &&
            majorityOperation.MajorityCriteria.Emboss == false,
            "DOC sprmCMajority должен сохранять comparison values всех семи character effects.");

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(majorityResolved, effect.Property) == true,
                $"DOC sprmCMajority должен сбрасывать matching {effect.Name} к paragraph style.");
        }

        var defaultMajorityBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(defaultMajorityBytes, effect.Sprm, 0x00);
        }
        AddMajority(defaultMajorityBytes);
        var defaultMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(defaultMajorityBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(defaultMajorityResolved, effect.Property) == true,
                $"DOC sprmCMajority должен использовать default false для {effect.Name} без comparison control.");
        }

        var nonDefaultMajorityBytes = new List<byte>();
        AddSprm(nonDefaultMajorityBytes, 0x4A30, 0x07, 0x00);
        foreach (var effect in Effects)
        {
            AddSprm(nonDefaultMajorityBytes, effect.Sprm, 0x00);
        }
        AddMajority(nonDefaultMajorityBytes, majorityCriteria.ToArray());
        var nonDefaultMajorityResolved = DocDocumentReader.ResolveCharacterFormatting(
            paragraphStyleFormatting,
            DocDocumentReader.ReadCharacterGrpprl(nonDefaultMajorityBytes.ToArray()),
            styles);

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(nonDefaultMajorityResolved, effect.Property) == false,
                $"DOC sprmCMajority не должен сбрасывать {effect.Name} для non-default character style.");
        }

        var mismatchBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(mismatchBytes, effect.Sprm, 0x01);
        }
        var mismatchCriteria = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(mismatchCriteria, effect.Sprm, 0x00);
        }
        AddMajority(mismatchBytes, mismatchCriteria.ToArray());
        var mismatchResolved = DocDocumentReader.ResolveCharacterFormatting(
            CreateFormatting(false),
            DocDocumentReader.ReadCharacterGrpprl(mismatchBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(mismatchResolved, effect.Property) == true,
                $"DOC sprmCMajority должен сохранять non-matching {effect.Name}.");
        }

        var orderedBytes = new List<byte>();
        foreach (var effect in Effects)
        {
            AddSprm(orderedBytes, effect.Sprm, 0x00);
        }
        AddMajority(orderedBytes, majorityCriteria.ToArray());
        foreach (var effect in Effects)
        {
            AddSprm(orderedBytes, effect.Sprm, 0x01);
        }
        var orderedResolved = DocDocumentReader.ResolveCharacterFormatting(
            CreateFormatting(false),
            DocDocumentReader.ReadCharacterGrpprl(orderedBytes.ToArray()),
            new Dictionary<ushort, DocDocumentReader.DocStyle>());

        foreach (var effect in Effects)
        {
            Assert(
                GetValue(orderedResolved, effect.Property) == true,
                $"DOC direct {effect.Name} после sprmCMajority должен сохранять более позднее formatting.");
        }

        var html = DocumentHtmlRenderer.Render(
            new DocumentModel
            {
                Title = "DOC character effects",
                Blocks = new DocumentBlock[]
                {
                    new DocumentParagraph
                    {
                        Inlines = new DocumentInline[]
                        {
                            new DocumentInline { Text = "Outline", Outline = true },
                            new DocumentInline { Text = "Shadow", Shadow = true },
                            new DocumentInline { Text = "Small caps", SmallCaps = true },
                            new DocumentInline { Text = "All caps", AllCaps = true },
                            new DocumentInline { Text = "Double strike", DoubleStrikethrough = true },
                            new DocumentInline { Text = "Imprint", Imprint = true },
                            new DocumentInline { Text = "Emboss", Emboss = true }
                        }
                    }
                }
            },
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
            html.Contains("data-run-outline=\"true\"", StringComparison.Ordinal) &&
            html.Contains("data-run-shadow=\"true\"", StringComparison.Ordinal) &&
            html.Contains("data-run-small-caps=\"true\"", StringComparison.Ordinal) &&
            html.Contains("data-run-caps=\"true\"", StringComparison.Ordinal) &&
            html.Contains("data-run-dstrike=\"true\"", StringComparison.Ordinal) &&
            html.Contains("data-run-imprint=\"true\"", StringComparison.Ordinal) &&
            html.Contains("data-run-emboss=\"true\"", StringComparison.Ordinal) &&
            html.Contains("double-strikethrough", StringComparison.Ordinal) &&
            html.Contains("text-transform:uppercase;", StringComparison.Ordinal) &&
            html.Contains("font-variant-caps:small-caps;", StringComparison.Ordinal),
            "DOC character effects должны сохраняться в HTML metadata и CSS.");
    }

    /// <summary>
    /// Читает одно из поддерживаемых DOC ToggleOperand character properties.
    /// </summary>
    private static DocDocumentReader.DocCharacterFormatting ReadEffect(
        ushort sprm,
        byte operand)
    {
        return DocDocumentReader.ReadCharacterGrpprl(new[]
        {
            (byte)sprm,
            (byte)(sprm >> 8),
            operand
        });
    }

    /// <summary>
    /// Создаёт базовое состояние character formatting для семи toggle-свойств.
    /// </summary>
    private static DocDocumentReader.DocCharacterFormatting CreateFormatting(
        bool value)
    {
        var formatting = new DocDocumentReader.DocCharacterFormatting();
        foreach (var effect in Effects)
        {
            SetValue(formatting, effect.Property, value, false);
        }

        return formatting;
    }

    /// <summary>
    /// Возвращает значение одного character effect.
    /// </summary>
    private static bool? GetValue(
        DocDocumentReader.DocCharacterFormatting formatting,
        int property)
    {
        return property switch
        {
            0 => formatting.Outline,
            1 => formatting.Shadow,
            2 => formatting.SmallCaps,
            3 => formatting.AllCaps,
            4 => formatting.DoubleStrikethrough,
            5 => formatting.Imprint,
            6 => formatting.Emboss,
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
    }

    /// <summary>
    /// Возвращает invert-style состояние одного character effect.
    /// </summary>
    private static bool GetInvertStyle(
        DocDocumentReader.DocCharacterFormatting formatting,
        int property)
    {
        return property switch
        {
            0 => formatting.OutlineInvertStyle,
            1 => formatting.ShadowInvertStyle,
            2 => formatting.SmallCapsInvertStyle,
            3 => formatting.AllCapsInvertStyle,
            4 => formatting.DoubleStrikethroughInvertStyle,
            5 => formatting.ImprintInvertStyle,
            6 => formatting.EmbossInvertStyle,
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
    }

    /// <summary>
    /// Устанавливает значение и invert-style состояние одного character effect.
    /// </summary>
    private static void SetValue(
        DocDocumentReader.DocCharacterFormatting formatting,
        int property,
        bool? value,
        bool invertStyle)
    {
        switch (property)
        {
            case 0:
                formatting.Outline = value;
                formatting.OutlineInvertStyle = invertStyle;
                break;
            case 1:
                formatting.Shadow = value;
                formatting.ShadowInvertStyle = invertStyle;
                break;
            case 2:
                formatting.SmallCaps = value;
                formatting.SmallCapsInvertStyle = invertStyle;
                break;
            case 3:
                formatting.AllCaps = value;
                formatting.AllCapsInvertStyle = invertStyle;
                break;
            case 4:
                formatting.DoubleStrikethrough = value;
                formatting.DoubleStrikethroughInvertStyle = invertStyle;
                break;
            case 5:
                formatting.Imprint = value;
                formatting.ImprintInvertStyle = invertStyle;
                break;
            case 6:
                formatting.Emboss = value;
                formatting.EmbossInvertStyle = invertStyle;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(property));
        }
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
    /// Проверяет результат regression condition и сообщает описание нарушения.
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
    /// Проверяет отклонение некорректного DOC grpprl через InvalidDataException.
    /// </summary>
    private static void ExpectInvalidData(
        Action action,
        string message)
    {
        try
        {
            action();
        }
        catch (System.IO.InvalidDataException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }
}
