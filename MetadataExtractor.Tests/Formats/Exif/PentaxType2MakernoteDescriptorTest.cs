// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using MetadataExtractor.Formats.Exif.Makernotes;

namespace MetadataExtractor.Formats.Exif;

/// <summary>Unit tests for <see cref="PentaxType2MakernoteDescriptor"/>.</summary>
public sealed class PentaxType2MakernoteDescriptorTest
{
    private static (PentaxType2MakernoteDirectory, PentaxType2MakernoteDescriptor) Create()
    {
        var directory = new PentaxType2MakernoteDirectory();
        return (directory, new PentaxType2MakernoteDescriptor(directory));
    }

    [Theory]
    [InlineData(PentaxType2MakernoteDirectory.TagQuality, 2, "Best")]
    [InlineData(PentaxType2MakernoteDirectory.TagQuality, 99, "Unknown (99)")]
    [InlineData(PentaxType2MakernoteDirectory.TagMeteringMode, 2, "Spot")]
    [InlineData(PentaxType2MakernoteDirectory.TagWhiteBalance, 0xffff, "User-Selected")]
    [InlineData(PentaxType2MakernoteDirectory.TagWhiteBalanceMode, 10, "Auto (Cloudy)")]
    [InlineData(PentaxType2MakernoteDirectory.TagColorSpace, 1, "Adobe RGB")]
    [InlineData(PentaxType2MakernoteDirectory.TagAELock, 1, "On")]
    [InlineData(PentaxType2MakernoteDirectory.TagSaturation, 4, "+1 (medium high)")]
    [InlineData(PentaxType2MakernoteDirectory.TagBlueBalance, 512, "2")]
    [InlineData(PentaxType2MakernoteDirectory.TagDigitalZoom, 150, "1.5")]
    [InlineData(PentaxType2MakernoteDirectory.TagExposureCompensation, 53, "+0.3")]
    [InlineData(PentaxType2MakernoteDirectory.TagExposureCompensation, 50, "0")]
    [InlineData(PentaxType2MakernoteDirectory.TagSensitivityAdjust, 45, "-0.5")]
    [InlineData(PentaxType2MakernoteDirectory.TagCameraTemperature, 0xfb, "-5 C")]
    [InlineData(PentaxType2MakernoteDirectory.TagPentaxModelId, 76830, "K10D")]
    [InlineData(PentaxType2MakernoteDirectory.TagPentaxModelId, 77777, "Unknown (0x12fd1)")]
    [InlineData(PentaxType2MakernoteDirectory.TagIso, 12, "400")]
    [InlineData(PentaxType2MakernoteDirectory.TagIso, 65535, "Auto")]
    [InlineData(PentaxType2MakernoteDirectory.TagImageTone, 4, "Vibrant")]
    [InlineData(PentaxType2MakernoteDirectory.TagHometownCity, 56, "Tokyo")]
    [InlineData(PentaxType2MakernoteDirectory.TagPentaxImageSize, 10, "3264x2448")]
    [InlineData(PentaxType2MakernoteDirectory.TagHDF, 2, "Red Filter")]
    [InlineData(PentaxType2MakernoteDirectory.TagAspectRatio, 99, "Unknown (99)")]
    public void ScalarDescriptions(int tag, int value, string expected)
    {
        var (directory, descriptor) = Create();
        directory.Set(tag, value);
        Assert.Equal(expected, descriptor.GetDescription(tag));
    }

    [Theory]
    [InlineData(PentaxType2MakernoteDirectory.TagIntervalShooting, new[] { 0, 0 }, "Off")]
    [InlineData(PentaxType2MakernoteDirectory.TagIntervalShooting, new[] { 1, 5 }, "Shot 1 of 5")]
    [InlineData(PentaxType2MakernoteDirectory.TagClarityControl, new[] { 0, 0 }, "Off")]
    [InlineData(PentaxType2MakernoteDirectory.TagClarityControl, new[] { 1, 3 }, "+3")]
    [InlineData(PentaxType2MakernoteDirectory.TagClarityControl, new[] { 1, -2 }, "-2")]
    [InlineData(PentaxType2MakernoteDirectory.TagClarityControl, new[] { 1, 0 }, "0")]
    [InlineData(PentaxType2MakernoteDirectory.TagClarityControl, new[] { 2, 1 }, "Unknown (2 1)")]
    public void PairDescriptions(int tag, int[] values, string expected)
    {
        var (directory, descriptor) = Create();
        directory.Set(tag, values);
        Assert.Equal(expected, descriptor.GetDescription(tag));
    }

    [Fact]
    public void ConvertedDescriptions()
    {
        string? Describe(int tag, object value)
        {
            var (directory, descriptor) = Create();
            directory.Set(tag, value);
            return descriptor.GetDescription(tag);
        }

        Assert.Equal("2007:01:15", Describe(PentaxType2MakernoteDirectory.TagDate, new byte[] { 0x07, 0xd7, 1, 15 }));
        Assert.Equal("13:05:09", Describe(PentaxType2MakernoteDirectory.TagTime, new byte[] { 13, 5, 9 }));
        Assert.Equal("1/40", Describe(PentaxType2MakernoteDirectory.TagExposureTime, 2500));
        Assert.Equal("Unknown (Bulb)", Describe(PentaxType2MakernoteDirectory.TagExposureTime, 0xffffffffu));
        Assert.Equal("5.6", Describe(PentaxType2MakernoteDirectory.TagFNumber, 56));
        Assert.Equal("50.0 mm", Describe(PentaxType2MakernoteDirectory.TagFocalLength, 5000));
        Assert.Equal("-1", Describe(PentaxType2MakernoteDirectory.TagLightReading, 65535));
        Assert.Equal("-1.0", Describe(PentaxType2MakernoteDirectory.TagEffectiveLV, 0xfc00));
        Assert.Equal("23.788 x 15.924 mm", Describe(PentaxType2MakernoteDirectory.TagSensorSize, new ushort[] { 11894, 7962 }));
        Assert.Equal("1.02.03.04", Describe(PentaxType2MakernoteDirectory.TagDSPFirmwareVersion, new byte[] { 0xfe, 0xfd, 0xfc, 0xfb }));
        Assert.Equal("+0.5", Describe(PentaxType2MakernoteDirectory.TagFlashExposureComp, 128));
        Assert.Equal("0", Describe(PentaxType2MakernoteDirectory.TagFlashExposureComp, 0));
        Assert.Equal("5000", Describe(PentaxType2MakernoteDirectory.TagColorTemperature, 48190));
        Assert.Equal("5200  0 +1", Describe(PentaxType2MakernoteDirectory.TagColorTempDaylight, new byte[] { 0xbb, 0x76, 0, 0x10 }));
        Assert.Equal("1.00000 -0.50000", Describe(PentaxType2MakernoteDirectory.TagColorMatrixA, new[] { 8192, 0xf000 }));
        Assert.Equal("n/a 0 2.0", Describe(PentaxType2MakernoteDirectory.TagAEMeteringSegments, new byte[] { 255, 0, 64 }));
    }

    [Theory]
    [InlineData(new[] { 0 }, "0")]
    [InlineData(new[] { 3 }, "1.0")]
    [InlineData(new[] { 12 }, "2.5")]
    [InlineData(new[] { 3, 0 }, "1.0 EV, No Extended Bracket")]
    [InlineData(new[] { 0x1001, 0x0201 }, "1/2 EV, WB-GM+1")]
    [InlineData(new[] { 0x2002, 0x0902 }, "2/3 EV, Unknown(9)+2")]
    public void AutoBracketing(int[] values, string expected)
    {
        var (directory, descriptor) = Create();
        directory.Set(PentaxType2MakernoteDirectory.TagAutoBracketing, values);
        Assert.Equal(expected, descriptor.GetDescription(PentaxType2MakernoteDirectory.TagAutoBracketing));
    }

    [Fact]
    public void DecryptsShutterCount()
    {
        var (directory, descriptor) = Create();
        directory.Set(PentaxType2MakernoteDirectory.TagDate, new byte[] { 0x07, 0xd7, 1, 15 });
        directory.Set(PentaxType2MakernoteDirectory.TagTime, new byte[] { 13, 5, 9 });

        // Encrypt a count of 12345 with the date and time
        const uint date = 0x07d7010f;
        const uint time = 0x0d050900;
        var encrypted = 12345u ^ date ^ (0xffffffff - time);
        directory.Set(PentaxType2MakernoteDirectory.TagShutterCount, new[] { (byte)(encrypted >> 24), (byte)(encrypted >> 16), (byte)(encrypted >> 8), (byte)encrypted });

        Assert.Equal("12345", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagShutterCount));
    }

    [Theory]
    [InlineData(PentaxType2MakernoteDirectory.TagDynamicRangeExpansion, new[] { 1, 2, 0, 0 }, "On, Auto, 0, 0")]
    [InlineData(PentaxType2MakernoteDirectory.TagFaceDetect, new[] { 5, 2 }, "On (5 faces max), 2 faces detected")]
    [InlineData(PentaxType2MakernoteDirectory.TagFaceDetect, new[] { 0, 0 }, "Off, 0 faces detected")]
    [InlineData(PentaxType2MakernoteDirectory.TagHDR, new[] { 2, 1, 4, 0 }, "HDR 1, Auto-align On, 1 EV, 0")]
    [InlineData(PentaxType2MakernoteDirectory.TagSkinToneCorrection, new[] { 1, 2 }, "On (type 2)")]
    [InlineData(PentaxType2MakernoteDirectory.TagISOAutoParameters, new[] { 3, 0 }, "Auto Standard, 0")]
    [InlineData(PentaxType2MakernoteDirectory.TagHighISONoiseReduction, new[] { 4, 1, 56 }, "Medium, Active, ISO>800")]
    public void ListDescriptions(int tag, int[] values, string expected)
    {
        var (directory, descriptor) = Create();
        directory.Set(tag, values);
        Assert.Equal(expected, descriptor.GetDescription(tag));
    }

    [Fact]
    public void ShowsSecondValueOfSaturationAsIs()
    {
        var (directory, descriptor) = Create();
        directory.Set(PentaxType2MakernoteDirectory.TagSaturation, new ushort[] { 4, 7 });
        Assert.Equal("+1 (medium high), 7", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagSaturation));
    }

    [Fact]
    public void ArrayDescriptions()
    {
        var (directory, descriptor) = Create();
        directory.Set(PentaxType2MakernoteDirectory.TagPentaxVersion, new byte[] { 12, 3, 2, 0 });
        directory.Set(PentaxType2MakernoteDirectory.TagPreviewImageSize, new ushort[] { 640, 480 });
        directory.Set(PentaxType2MakernoteDirectory.TagContrast, new ushort[] { 2, 0 });

        directory.Set(PentaxType2MakernoteDirectory.TagCropMode, new ushort[] { 0, 5, 0 });
        directory.Set(PentaxType2MakernoteDirectory.TagSnapFocusDistance, new byte[] { 3, 0, 2 });

        Assert.Equal("Medium", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagCropMode));
        Assert.Equal("2 m - DOF2", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagSnapFocusDistance));
        Assert.Equal("12.3.2.0", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagPentaxVersion));
        Assert.Equal("640x480", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagPreviewImageSize));
        Assert.Equal("+2 (high), 0", descriptor.GetDescription(PentaxType2MakernoteDirectory.TagContrast));
    }
}
