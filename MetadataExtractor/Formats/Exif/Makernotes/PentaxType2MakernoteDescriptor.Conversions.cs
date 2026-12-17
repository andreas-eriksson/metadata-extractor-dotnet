// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using static MetadataExtractor.Formats.Exif.Makernotes.PentaxType2MakernoteDirectory;

namespace MetadataExtractor.Formats.Exif.Makernotes;

/// <summary>Value conversions of the Pentax maker note that are not simple lookups, from the ValueConv and PrintConv code of ExifTool.</summary>
public sealed partial class PentaxType2MakernoteDescriptor
{
    private string? GetConvertedDescription(int tagType)
    {
        return tagType switch
        {
            TagDate => GetDateDescription(),
            TagTime => GetTimeDescription(),
            TagExposureTime => GetExposureTimeDescription(),
            TagFNumber => GetFNumberDescription(),
            TagLightReading => GetSignedNumberDescription(tagType),
            TagAutoBracketing => GetAutoBracketingDescription(),
            TagFocalLength => GetFocalLengthDescription(),
            TagDSPFirmwareVersion or TagCPUFirmwareVersion => GetFirmwareVersionDescription(tagType),
            TagEffectiveLV => GetEffectiveLVDescription(),
            TagSensorSize => GetSensorSizeDescription(),
            TagFlashExposureComp => GetFlashExposureCompDescription(),
            TagColorTemperature => GetColorTemperatureDescription(),
            >= TagColorTempDaylight and <= TagColorTempFlash => GetColorTempDescription(tagType),
            TagShutterCount => GetShutterCountDescription(),
            TagDynamicRangeExpansion => DescribeUnsignedList(tagType, _offOn, new Dictionary<int, string> { [0] = "0", [1] = "Enabled", [2] = "Auto" }),
            TagFineSharpness => DescribeUnsignedList(tagType, _offOn, new Dictionary<int, string> { [0] = "Normal", [2] = "Extra fine" }),
            TagHighISONoiseReduction => DescribeUnsignedList(tagType,
                new Dictionary<int, string> { [0] = "Off", [1] = "Weakest", [2] = "Weak", [3] = "Strong", [4] = "Medium", [255] = "Auto" },
                new Dictionary<int, string> { [0] = "Inactive", [1] = "Active", [2] = "Active (Weak)", [3] = "Active (Strong)", [4] = "Active (Medium)" },
                new Dictionary<int, string> { [48] = "ISO>400", [56] = "ISO>800", [64] = "ISO>1600", [72] = "ISO>3200" }),
            TagFaceDetect => GetFaceDetectDescription(),
            TagISOAutoParameters => GetIsoAutoMinSpeedDescription(),
            TagBlurControl => DescribeUnsignedList(tagType, new Dictionary<int, string> { [0] = "Off", [1] = "Low", [2] = "Medium", [3] = "High" }),
            TagHDR => DescribeUnsignedList(tagType,
                new Dictionary<int, string> { [0] = "Off", [1] = "HDR Auto", [2] = "HDR 1", [3] = "HDR 2", [4] = "HDR 3", [5] = "HDR Advanced" },
                new Dictionary<int, string> { [0] = "Auto-align Off", [1] = "Auto-align On" },
                new Dictionary<int, string> { [0] = "n/a", [4] = "1 EV", [8] = "2 EV", [12] = "3 EV" }),
            TagSkinToneCorrection => GetSkinToneCorrectionDescription(),
            TagColorMatrixA or TagColorMatrixB => GetColorMatrixDescription(tagType),
            TagAEMeteringSegments or TagFlashMeteringSegments or TagSlaveFlashMeteringSegments => GetMeteringSegmentsDescription(tagType),
            _ => null,
        };
    }

    /// <summary>The values of a tag that ExifTool reads as unsigned bytes. Arrays of bytes are signed when read as integers.</summary>
    private int[]? GetUnsignedValues(int tagType)
    {
        var values = GetValues(tagType);
        return Directory.GetObject(tagType) is byte[] or sbyte[] ? values?.Select(v => v & 0xff).ToArray() : values;
    }

    private string? DescribeUnsignedList(int tagType, params Dictionary<int, string>[] tables)
    {
        if (GetUnsignedValues(tagType) is not { } values)
            return null;

        return string.Join("; ", values.Select((v, i) => i < tables.Length
            ? Describe(v, tables[i], hex: false)
            : v.ToString(CultureInfo.InvariantCulture)));
    }

    private static readonly Dictionary<int, string> _offOn = new() { [0] = "Off", [1] = "On" };

    private static string F(double value, string format) => PentaxBinary.Fixed(value, format.Length - 2);

    private static string Join(IEnumerable<string> values, string separator = " ") => string.Join(separator, values);

    private bool TryGetBytes(int tagType, out byte[] bytes)
    {
        bytes = Directory.GetByteArray(tagType)!;
        return bytes is not null;
    }

    private string? GetDateDescription()
    {
        if (!TryGetBytes(TagDate, out var bytes))
            return null;
        return bytes.Length == 4
            ? FormattableString.Invariant($"{(bytes[0] << 8) | bytes[1]:D4}:{bytes[2]:D2}:{bytes[3]:D2}")
            : null;
    }

    private string? GetTimeDescription()
    {
        if (!TryGetBytes(TagTime, out var bytes))
            return null;
        return bytes.Length >= 3 ? FormattableString.Invariant($"{bytes[0]:D2}:{bytes[1]:D2}:{bytes[2]:D2}") : null;
    }

    private string? GetExposureTimeDescription()
    {
        if (!Directory.TryGetInt64(TagExposureTime, out var raw))
            return null;
        var seconds = raw * 1e-5;
        // The value may be 0xffffffff in bulb mode
        return seconds > 42949 ? "Unknown (Bulb)" : PentaxBinary.FormatExposureTime(seconds);
    }

    private string? GetFNumberDescription()
        => Directory.TryGetInt64(TagFNumber, out var raw) ? F(raw / 10.0, "0.0") : null;

    private string? GetSignedNumberDescription(int tagType)
        => Directory.TryGetInt32(tagType, out var raw) ? ((short)raw).ToString(CultureInfo.InvariantCulture) : null;

    private string? GetAutoBracketingDescription()
    {
        if (GetValues(TagAutoBracketing) is not { } values)
            return null;

        var parts = new List<string>();

        // The step is in thirds of EV below 10, then in half EVs offset by 9.5, then a fraction marked by 0x1000 (halves) or 0x2000 (thirds)
        var first = values[0];
        string text;
        if (first < 10)
            text = first == 0 ? "0" : F(first / 3.0, "0.0");
        else if (first < 20)
            text = F(first - 9.5, "0.0");
        else if ((first & 0x1000) != 0)
            text = FormattableString.Invariant($"{first - 0x1000}/2");
        else if ((first & 0x2000) != 0)
            text = FormattableString.Invariant($"{first - 0x2000}/3");
        else
            text = F(first, "0.0");
        parts.Add(text);

        if (values.Length > 1)
        {
            var extended = values[1];
            if (extended != 0)
            {
                var type = extended >> 8;
                var name = type switch
                {
                    1 => "WB-BA",
                    2 => "WB-GM",
                    3 => "Saturation",
                    4 => "Sharpness",
                    5 => "Contrast",
                    6 => "Hue",
                    7 => "HighLowKey",
                    _ => FormattableString.Invariant($"Unknown({type})"),
                };
                parts.Add(FormattableString.Invariant($"{name}+{extended & 0xff}"));
            }
            else
            {
                parts.Add("No Extended Bracket");
            }
        }

        return Join(parts, " EV, ");
    }

    private string? GetFocalLengthDescription()
    {
        if (!Directory.TryGetInt64(TagFocalLength, out var raw))
            return null;
        var divisor = ModelMatches(@"^PENTAX Optio (30|33WR|43WR|450|550|555|750Z|X)\b") ? 10.0 : 100.0;
        return F(raw / divisor, "0.0") + " mm";
    }

    private string? GetFirmwareVersionDescription(int tagType)
    {
        if (!TryGetBytes(tagType, out var bytes) || bytes.Length != 4)
            return null;
        // The value is encrypted by toggling all bits
        return string.Join(".", bytes.Select((b, i) => (b ^ 0xff).ToString(i == 0 ? "D" : "D2", CultureInfo.InvariantCulture)));
    }

    private string? GetEffectiveLVDescription()
    {
        if (!Directory.TryGetInt64(TagEffectiveLV, out var raw))
            return null;
        // Negative values are valid even though Pentax writes them as unsigned (16 bits, or 32 bits for some models)
        var value = raw is >= 0 and <= 0xffff ? (short)raw : (int)raw;
        return F(value / 1024.0, "0.0");
    }

    private string? GetSensorSizeDescription()
    {
        return Directory.GetInt32Array(TagSensorSize) is { Length: >= 2 } values
            ? FormattableString.Invariant($"{values[0] / 500.0:0.000} x {values[1] / 500.0:0.000} mm")
            : null;
    }

    private string? GetFlashExposureCompDescription()
    {
        if (GetValues(TagFlashExposureComp) is not { } values)
            return null;

        // One 32 bit value in 1/256 EV, or two 8 bit values of which the first is in 1/6 EV
        var comp = values.Length == 1 ? values[0] / 256.0 : (sbyte)values[0] / 6.0;
        var parts = new List<string> { comp != 0 ? comp.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) : "0" };
        parts.AddRange(values.Skip(1).Select(v => v.ToString(CultureInfo.InvariantCulture)));
        return Join(parts, "; ");
    }

    private string? GetColorTemperatureDescription()
        => Directory.TryGetInt32(TagColorTemperature, out var raw) && raw != 0 ? (53190 - raw).ToString(CultureInfo.InvariantCulture) : null;

    private string? GetColorTempDescription(int tagType)
    {
        if (!TryGetBytes(tagType, out var bytes) || bytes.Length != 4)
            return null;

        // Kelvin, shift AB and shift GM, with the shifts as signed nibbles
        var kelvin = 53190 - ((bytes[0] << 8) | bytes[1]);
        var ab = bytes[3] & 0x0f;
        if (ab >= 8)
            ab -= 16;
        var gm = bytes[3] >> 4;
        if (gm >= 8)
            gm -= 16;

        var text = FormattableString.Invariant($"{kelvin} {ab} {gm}");
        text = Regex.Replace(text, " ([1-9])", " +$1");
        return text.Replace(" 0", "  0");
    }

    private string? GetShutterCountDescription()
    {
        // The count is a big-endian number that is encrypted using the date and time
        if (!TryGetBytes(TagShutterCount, out var count) || count.Length != 4
            || !TryGetBytes(TagDate, out var date) || date.Length != 4
            || !TryGetBytes(TagTime, out var time) || time.Length < 3)
        {
            return null;
        }

        // The time is padded with a null byte if it has only three
        static uint Be(byte[] b, int length) => (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | (length > 3 ? b[3] : 0));

        var decrypted = Be(count, 4) ^ Be(date, 4) ^ (0xffffffff - Be(time, time.Length));
        return decrypted.ToString(CultureInfo.InvariantCulture);
    }

    private string? GetFaceDetectDescription()
    {
        if (GetUnsignedValues(TagFaceDetect) is not { } values)
            return null;

        var parts = new List<string>
        {
            values[0] != 0 ? FormattableString.Invariant($"On ({values[0]} faces max)") : "Off",
        };
        if (values.Length > 1)
            parts.Add(FormattableString.Invariant($"{values[1]} faces detected"));
        parts.AddRange(values.Skip(2).Select(v => v.ToString(CultureInfo.InvariantCulture)));
        return Join(parts, "; ");
    }

    private string? GetIsoAutoMinSpeedDescription()
    {
        if (GetUnsignedValues(TagISOAutoParameters) is not { } values)
            return null;

        var modes = new Dictionary<int, string>
        {
            [1] = "Shutter Speed Control",
            [2] = "Auto Slow",
            [3] = "Auto Standard",
            [4] = "Auto Fast",
        };

        var parts = new List<string> { Describe(values[0], modes, hex: false) };
        if (values.Length > 1)
            parts.Add(values[1] != 0 ? PentaxBinary.FormatExposureTime(Math.Pow(2, -PentaxBinary.PentaxEv(values[1] - 68))) : "0");
        parts.AddRange(values.Skip(2).Select(v => v.ToString(CultureInfo.InvariantCulture)));
        return Join(parts, "; ");
    }

    private string? GetSkinToneCorrectionDescription()
    {
        if (GetValues(TagSkinToneCorrection) is not { } values)
            return null;

        var key = Join(values.Select(v => v.ToString(CultureInfo.InvariantCulture)));
        return key switch
        {
            "0 0" or "0 0 0" => "Off",
            "1 1" => "On (type 1)",
            "1 2" => "On (type 2)",
            _ => $"Unknown ({key})",
        };
    }

    private string? GetColorMatrixDescription(int tagType)
    {
        return Directory.GetInt32Array(tagType) is { Length: > 0 } values
            ? Join(values.Select(v => F((short)v / 8192.0, "0.00000")))
            : null;
    }

    private string? GetMeteringSegmentsDescription(int tagType)
    {
        return GetUnsignedValues(tagType) is { Length: > 0 } values
            ? Join(values.Select(v => v == 255 ? "n/a" : v == 0 ? "0" : F(v / 8.0 - 6, "0.0")))
            : null;
    }
}
