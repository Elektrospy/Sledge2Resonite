using Sledge2Resonite.Materials;
using Sledge2Resonite.Textures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class HdrTests
{
    private static byte[] Bytes(params Action<BinaryWriter>[] writes)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (Action<BinaryWriter> write in writes)
        {
            write(writer);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static Action<BinaryWriter> Halves(params float[] values) => w => { foreach (float v in values) { w.Write((Half)v); } };

    private static Action<BinaryWriter> Floats(params float[] values) => w => { foreach (float v in values) { w.Write(v); } };

    private static Action<BinaryWriter> UShorts(params ushort[] values) => w => { foreach (ushort v in values) { w.Write(v); } };

    public static void Register()
    {
        TestRunner.Add("HDR: half floats keep values far above 1, and NaN, infinity and negatives are cleaned", () =>
        {
            byte[] data = Bytes(Halves(0.5f, 10f, 1000f, 1f), Halves(float.NaN, float.PositiveInfinity, -3f, 0.25f));
            float[] pixels = HdrPixels.Decode(HdrFormat.Half4, data, 2, 1);
            Assert.Floats(new[] { 0.5f, 10f, 1000f, 1f, 0f, 65504f, 0f, 0.25f }, pixels);
        });

        TestRunner.Add("HDR: 16 bit integers are 0 to 1", () =>
        {
            float[] pixels = HdrPixels.Decode(HdrFormat.UShort4, Bytes(UShorts(0, 65535, 32768, 65535)), 1, 1);
            Assert.Floats(new[] { 0f, 1f, 32768f / 65535f, 1f }, pixels);
        });

        TestRunner.Add("HDR: one float is gray with alpha 1, three floats get alpha 1, four floats are read as they are", () =>
        {
            Assert.Floats(new[] { 2.5f, 2.5f, 2.5f, 1f }, HdrPixels.Decode(HdrFormat.Float1, Bytes(Floats(2.5f)), 1, 1));
            Assert.Floats(new[] { 1f, 2f, 300f, 1f }, HdrPixels.Decode(HdrFormat.Float3, Bytes(Floats(1f, 2f, 300f)), 1, 1));
            Assert.Floats(new[] { 1f, 2f, 3f, 0.5f }, HdrPixels.Decode(HdrFormat.Float4, Bytes(Floats(1f, 2f, 3f, 0.5f)), 1, 1));
            Assert.Floats(new[] { 0f, 65504f, 0f, 1f }, HdrPixels.Decode(HdrFormat.Float4, Bytes(Floats(float.NaN, 1e30f, float.NegativeInfinity, 1f)), 1, 1), "bad floats");
        });

        TestRunner.Add("HDR: several pixels keep their order", () =>
        {
            byte[] data = Bytes(Floats(1f, 2f, 3f), Floats(4f, 5f, 6f), Floats(7f, 8f, 9f), Floats(10f, 11f, 12f));
            float[] pixels = HdrPixels.Decode(HdrFormat.Float3, data, 2, 2);
            Assert.Floats(new[] { 1f, 2f, 3f, 1f, 4f, 5f, 6f, 1f, 7f, 8f, 9f, 1f, 10f, 11f, 12f, 1f }, pixels);
        });

        TestRunner.Add("HDR: compressed HDR is read like the sky HDR, rgb times alpha times 16", () =>
        {
            byte[] bgra = { 0, 0, 255, 16 };
            Assert.Floats(SkyPixels.DecodeCompressedHdr(bgra), HdrPixels.Decode(HdrFormat.CompressedBgra8, bgra, 1, 1));
        });

        TestRunner.Add("HDR: too little data is refused with the size it needs", () =>
        {
            try
            {
                HdrPixels.Decode(HdrFormat.Half4, new byte[15], 2, 1);
                Assert.True(false, "no exception");
            }
            catch (ArgumentException ex)
            {
                Assert.True(ex.Message.Contains("16"), ex.Message);
            }
        });

        TestRunner.Add("HDR: bytes per pixel of each format", () =>
        {
            Assert.Equal(8, HdrPixels.BytesPerPixel(HdrFormat.Half4));
            Assert.Equal(8, HdrPixels.BytesPerPixel(HdrFormat.UShort4));
            Assert.Equal(4, HdrPixels.BytesPerPixel(HdrFormat.Float1));
            Assert.Equal(12, HdrPixels.BytesPerPixel(HdrFormat.Float3));
            Assert.Equal(16, HdrPixels.BytesPerPixel(HdrFormat.Float4));
            Assert.Equal(4, HdrPixels.BytesPerPixel(HdrFormat.CompressedBgra8));
        });

        TestRunner.Add("VTF kind: six or seven faces are a cubemap, several slices a volume, the rest flat", () =>
        {
            Assert.Equal(VtfKind.Flat, HdrPixels.Classify(1, 1));
            Assert.Equal(VtfKind.Cubemap, HdrPixels.Classify(6, 1));
            Assert.Equal(VtfKind.Cubemap, HdrPixels.Classify(7, 1));
            Assert.Equal(VtfKind.Volume, HdrPixels.Classify(1, 32));
            Assert.Equal(VtfKind.Cubemap, HdrPixels.Classify(6, 4), "faces win");
            Assert.Equal(VtfKind.Flat, HdrPixels.Classify(0, 0));
        });

        TestRunner.Add("VTF kind: names ending in hdr mark compressed HDR, with or without a dot", () =>
        {
            Assert.True(HdrPixels.NameMarksHdr("c0_0_0.hdr"));
            Assert.True(HdrPixels.NameMarksHdr("sky_day01_01HDR"));
            Assert.False(HdrPixels.NameMarksHdr("c0_0_0"));
            Assert.False(HdrPixels.NameMarksHdr(null));
            Assert.False(HdrPixels.NameMarksHdr("hdr_lights"));
        });

        TestRunner.Add("VTF cubemap: the six face indexes are each used once, in the order of the file format, and match the sky layout", () =>
        {
            var layout = SkyFaces.Layout(0, 0);
            var indexes = layout.Select(slot => HdrPixels.VtfFaceIndex(slot.Source)).OrderBy(i => i).ToArray();
            Assert.Equal("0,1,2,3,4,5", string.Join(",", indexes));
            Assert.Equal(0, HdrPixels.VtfFaceIndex(SkyFace.Right));
            Assert.Equal(1, HdrPixels.VtfFaceIndex(SkyFace.Left));
            Assert.Equal(2, HdrPixels.VtfFaceIndex(SkyFace.Back));
            Assert.Equal(3, HdrPixels.VtfFaceIndex(SkyFace.Front));
            Assert.Equal(4, HdrPixels.VtfFaceIndex(SkyFace.Up));
            Assert.Equal(5, HdrPixels.VtfFaceIndex(SkyFace.Down));
        });
    }
}
