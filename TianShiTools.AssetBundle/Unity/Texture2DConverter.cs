using System.Buffers.Binary;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Texture2DDecoder;

namespace TianShiTools.AssetBundle.Unity;

public enum TextureImageFormat
{
    WebP,
    Png,
}

/// <summary>
/// Decodes Unity Texture2D pixel data to ImageSharp images and WebP/PNG streams.
/// Ported from AKEDatabase's UnityPy Texture2DConverter.
/// </summary>
public static class Texture2DConverter
{
    public static MemoryStream ConvertToWebP(Texture2D texture, UnityBundle bundle, bool flip = true) =>
        ConvertToStream(texture, bundle, TextureImageFormat.WebP, flip);

    public static MemoryStream ConvertToStream(
        Texture2D texture,
        UnityBundle bundle,
        TextureImageFormat format = TextureImageFormat.WebP,
        bool flip = true)
    {
        var rawData = texture.GetImageData(bundle);
        using var image = DecodeToImage(texture, rawData, flip);
        var ms = new MemoryStream();
        switch (format)
        {
            case TextureImageFormat.WebP:
                image.SaveAsWebp(ms, new WebpEncoder { FileFormat = WebpFileFormatType.Lossless });
                break;
            case TextureImageFormat.Png:
                image.SaveAsPng(ms, new PngEncoder());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }

        ms.Position = 0;
        return ms;
    }

    public static Image<Rgba32> DecodeToImage(Texture2D texture, byte[] imageData, bool flip = true)
    {
        if (texture.Width <= 0 || texture.Height <= 0)
            return new Image<Rgba32>(1, 1);

        if (imageData.Length == 0)
            throw new InvalidDataException($"Texture2D '{texture.Name}' has no image data.");

        var originalWidth = texture.Width;
        var originalHeight = texture.Height;
        var format = texture.TextureFormat;

        var (width, height) = GetCompressedImageSize(originalWidth, originalHeight, format);

        var data = imageData;
        if (format is TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched
            or TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC2_RGBA8Crunched)
        {
            var isUnityCrunch =
                texture.UnityVersion.Major > 2017 ||
                (texture.UnityVersion.Major == 2017 && texture.UnityVersion.Minor >= 3) ||
                format is TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC2_RGBA8Crunched;

            data = isUnityCrunch
                ? TextureDecoder.UnpackUnityCrunch(data)
                : TextureDecoder.UnpackCrunch(data);
        }

        var image = DecodeFormat(data, width, height, format);

        if (width != originalWidth || height != originalHeight)
        {
            image.Mutate(ctx => ctx.Crop(new Rectangle(0, 0, originalWidth, originalHeight)));
        }

        if (flip)
        {
            image.Mutate(ctx => ctx.Flip(FlipMode.Vertical));
        }

        return image;
    }

    private static (int Width, int Height) GetCompressedImageSize(int width, int height, TextureFormat format)
    {
        var blockSize = GetBlockSize(format);
        if (blockSize is null)
            return (width, height);

        var (bw, bh) = blockSize.Value;
        return (Pad(width, bw), Pad(height, bh));
    }

    private static int Pad(int value, int align)
    {
        var rem = value % align;
        return rem == 0 ? value : value + (align - rem);
    }

    private static (int W, int H)? GetBlockSize(TextureFormat format) => format switch
    {
        TextureFormat.DXT1 or TextureFormat.DXT3 or TextureFormat.DXT5
            or TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched
            or TextureFormat.BC4 or TextureFormat.BC5 or TextureFormat.BC6H or TextureFormat.BC7
            or TextureFormat.ETC_RGB4 or TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC_RGB4_3DS or TextureFormat.ETC_RGBA8_3DS
            or TextureFormat.ETC2_RGB or TextureFormat.ETC2_RGBA1 or TextureFormat.ETC2_RGBA8 or TextureFormat.ETC2_RGBA8Crunched
            or TextureFormat.EAC_R or TextureFormat.EAC_R_SIGNED or TextureFormat.EAC_RG or TextureFormat.EAC_RG_SIGNED
            => (4, 4),
        TextureFormat.PVRTC_RGB2 or TextureFormat.PVRTC_RGBA2 => (8, 4),
        TextureFormat.PVRTC_RGB4 or TextureFormat.PVRTC_RGBA4 => (4, 4),
        TextureFormat.ASTC_RGB_4x4 or TextureFormat.ASTC_RGBA_4x4 or TextureFormat.ASTC_HDR_4x4 => (4, 4),
        TextureFormat.ASTC_RGB_5x5 or TextureFormat.ASTC_RGBA_5x5 or TextureFormat.ASTC_HDR_5x5 => (5, 5),
        TextureFormat.ASTC_RGB_6x6 or TextureFormat.ASTC_RGBA_6x6 or TextureFormat.ASTC_HDR_6x6 => (6, 6),
        TextureFormat.ASTC_RGB_8x8 or TextureFormat.ASTC_RGBA_8x8 or TextureFormat.ASTC_HDR_8x8 => (8, 8),
        TextureFormat.ASTC_RGB_10x10 or TextureFormat.ASTC_RGBA_10x10 or TextureFormat.ASTC_HDR_10x10 => (10, 10),
        TextureFormat.ASTC_RGB_12x12 or TextureFormat.ASTC_RGBA_12x12 or TextureFormat.ASTC_HDR_12x12 => (12, 12),
        _ => null,
    };

    private static Image<Rgba32> DecodeFormat(byte[] data, int width, int height, TextureFormat format)
    {
        switch (format)
        {
            // Native Texture2DDecoder formats (output is BGRA32)
            case TextureFormat.DXT1:
            case TextureFormat.DXT1Crunched:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeDXT1(data, width, height, dst), format);
            case TextureFormat.DXT5:
            case TextureFormat.DXT5Crunched:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeDXT5(data, width, height, dst), format);
            case TextureFormat.BC4:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeBC4(data, width, height, dst), format);
            case TextureFormat.BC5:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeBC5(data, width, height, dst), format);
            case TextureFormat.BC6H:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeBC6(data, width, height, dst), format);
            case TextureFormat.BC7:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeBC7(data, width, height, dst), format);
            case TextureFormat.ETC_RGB4:
            case TextureFormat.ETC_RGB4Crunched:
            case TextureFormat.ETC_RGB4_3DS:
            case TextureFormat.ETC_RGBA8_3DS:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeETC1(data, width, height, dst), format);
            case TextureFormat.ETC2_RGB:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeETC2(data, width, height, dst), format);
            case TextureFormat.ETC2_RGBA1:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeETC2A1(data, width, height, dst), format);
            case TextureFormat.ETC2_RGBA8:
            case TextureFormat.ETC2_RGBA8Crunched:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeETC2A8(data, width, height, dst), format);
            case TextureFormat.EAC_R:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeEACR(data, width, height, dst), format);
            case TextureFormat.EAC_R_SIGNED:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeEACRSigned(data, width, height, dst), format);
            case TextureFormat.EAC_RG:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeEACRG(data, width, height, dst), format);
            case TextureFormat.EAC_RG_SIGNED:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeEACRGSigned(data, width, height, dst), format);
            case TextureFormat.PVRTC_RGB2:
            case TextureFormat.PVRTC_RGBA2:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodePVRTC(data, width, height, dst, true), format);
            case TextureFormat.PVRTC_RGB4:
            case TextureFormat.PVRTC_RGBA4:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodePVRTC(data, width, height, dst, false), format);
            case TextureFormat.ATC_RGB4:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeATCRGB4(data, width, height, dst), format);
            case TextureFormat.ATC_RGBA8:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeATCRGBA8(data, width, height, dst), format);
            case TextureFormat.ASTC_RGB_4x4:
            case TextureFormat.ASTC_RGBA_4x4:
            case TextureFormat.ASTC_HDR_4x4:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeASTC(data, width, height, 4, 4, dst), format);
            case TextureFormat.ASTC_RGB_5x5:
            case TextureFormat.ASTC_RGBA_5x5:
            case TextureFormat.ASTC_HDR_5x5:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeASTC(data, width, height, 5, 5, dst), format);
            case TextureFormat.ASTC_RGB_6x6:
            case TextureFormat.ASTC_RGBA_6x6:
            case TextureFormat.ASTC_HDR_6x6:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeASTC(data, width, height, 6, 6, dst), format);
            case TextureFormat.ASTC_RGB_8x8:
            case TextureFormat.ASTC_RGBA_8x8:
            case TextureFormat.ASTC_HDR_8x8:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeASTC(data, width, height, 8, 8, dst), format);
            case TextureFormat.ASTC_RGB_10x10:
            case TextureFormat.ASTC_RGBA_10x10:
            case TextureFormat.ASTC_HDR_10x10:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeASTC(data, width, height, 10, 10, dst), format);
            case TextureFormat.ASTC_RGB_12x12:
            case TextureFormat.ASTC_RGBA_12x12:
            case TextureFormat.ASTC_HDR_12x12:
                return DecodeNativeBgra(width, height, dst => TextureDecoder.DecodeASTC(data, width, height, 12, 12, dst), format);

            // Uncompressed pixel formats
            case TextureFormat.RGBA32:
                return Image.LoadPixelData<Rgba32>(data.AsSpan(0, width * height * 4), width, height);
            case TextureFormat.BGRA32:
                return FromBgra32(data, width, height);
            case TextureFormat.ARGB32:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 4;
                    return new Rgba32(data[o + 1], data[o + 2], data[o + 3], data[o]);
                });
            case TextureFormat.RGB24:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 3;
                    return new Rgba32(data[o], data[o + 1], data[o + 2], 255);
                });
            case TextureFormat.BGR24:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 3;
                    return new Rgba32(data[o + 2], data[o + 1], data[o], 255);
                });
            case TextureFormat.Alpha8:
                return DecodeUncompressed(width, height, i => new Rgba32(255, 255, 255, data[i]));
            case TextureFormat.R8:
                return DecodeUncompressed(width, height, i => new Rgba32(data[i], 0, 0, 255));
            case TextureFormat.R16:
                return DecodeUncompressed(width, height, i =>
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * 2, 2));
                    return new Rgba32((byte)(v >> 8), 0, 0, 255);
                });
            case TextureFormat.RG16:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 2;
                    return new Rgba32(data[o], data[o + 1], 0, 255);
                });
            case TextureFormat.RGB565:
                return DecodeUncompressed(width, height, i =>
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * 2, 2));
                    var r = (byte)(((v >> 11) & 0x1F) * 255 / 31);
                    var g = (byte)(((v >> 5) & 0x3F) * 255 / 63);
                    var b = (byte)((v & 0x1F) * 255 / 31);
                    return new Rgba32(r, g, b, 255);
                });
            case TextureFormat.RGBA4444:
                return DecodeUncompressed(width, height, i =>
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * 2, 2));
                    var r = (byte)(((v >> 12) & 0xF) * 17);
                    var g = (byte)(((v >> 8) & 0xF) * 17);
                    var b = (byte)(((v >> 4) & 0xF) * 17);
                    var a = (byte)((v & 0xF) * 17);
                    return new Rgba32(r, g, b, a);
                });
            case TextureFormat.ARGB4444:
                return DecodeUncompressed(width, height, i =>
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * 2, 2));
                    var a = (byte)(((v >> 12) & 0xF) * 17);
                    var r = (byte)(((v >> 8) & 0xF) * 17);
                    var g = (byte)(((v >> 4) & 0xF) * 17);
                    var b = (byte)((v & 0xF) * 17);
                    return new Rgba32(r, g, b, a);
                });
            case TextureFormat.RHalf:
                return DecodeHalf(data, width, height, channels: 1);
            case TextureFormat.RGHalf:
                return DecodeHalf(data, width, height, channels: 2);
            case TextureFormat.RGBAHalf:
                return DecodeHalf(data, width, height, channels: 4);
            case TextureFormat.RFloat:
                return DecodeFloat(data, width, height, channels: 1);
            case TextureFormat.RGFloat:
                return DecodeFloat(data, width, height, channels: 2);
            case TextureFormat.RGBAFloat:
                return DecodeFloat(data, width, height, channels: 4);
            case TextureFormat.RG32:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 4;
                    var r = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o, 2)) >> 8);
                    var g = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 2, 2)) >> 8);
                    return new Rgba32(r, g, 0, 255);
                });
            case TextureFormat.RGB48:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 6;
                    var r = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o, 2)) >> 8);
                    var g = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 2, 2)) >> 8);
                    var b = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 4, 2)) >> 8);
                    return new Rgba32(r, g, b, 255);
                });
            case TextureFormat.RGBA64:
                return DecodeUncompressed(width, height, i =>
                {
                    var o = i * 8;
                    var r = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o, 2)) >> 8);
                    var g = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 2, 2)) >> 8);
                    var b = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 4, 2)) >> 8);
                    var a = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 6, 2)) >> 8);
                    return new Rgba32(r, g, b, a);
                });
            case TextureFormat.RGB9e5Float:
                return DecodeUncompressed(width, height, i =>
                {
                    var n = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 4, 4));
                    var scale = (int)((n >> 27) & 0x1F);
                    var scaleF = MathF.Pow(2f, scale - 24);
                    var r = FloatToByte((n & 0x1FF) * scaleF);
                    var g = FloatToByte(((n >> 9) & 0x1FF) * scaleF);
                    var b = FloatToByte(((n >> 18) & 0x1FF) * scaleF);
                    return new Rgba32(r, g, b, 255);
                });
            default:
                throw new NotSupportedException($"Unsupported TextureFormat: {format}");
        }
    }

    private delegate bool NativeDecodeFunc(Span<byte> dest);

    private static Image<Rgba32> DecodeNativeBgra(int width, int height, NativeDecodeFunc decode, TextureFormat format)
    {
        var buffer = new byte[width * height * 4];
        if (!decode(buffer))
            throw new InvalidDataException($"Failed to decode texture format {format} ({width}x{height})");
        return FromBgra32(buffer, width, height);
    }

    private static Image<Rgba32> FromBgra32(ReadOnlySpan<byte> bgra, int width, int height)
    {
        var pixels = new Rgba32[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            var o = i * 4;
            pixels[i] = new Rgba32(bgra[o + 2], bgra[o + 1], bgra[o], bgra[o + 3]);
        }

        return Image.LoadPixelData(pixels, width, height);
    }

    private static Image<Rgba32> DecodeUncompressed(int width, int height, Func<int, Rgba32> factory)
    {
        var pixels = new Rgba32[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = factory(i);
        }

        return Image.LoadPixelData(pixels, width, height);
    }

    private static Image<Rgba32> DecodeHalf(byte[] data, int width, int height, int channels)
    {
        var stride = channels * 2;
        return DecodeUncompressed(width, height, i =>
        {
            var o = i * stride;
            var r = FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.AsSpan(o, 2)));
            var g = channels >= 2 ? FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.AsSpan(o + 2, 2))) : (byte)0;
            var b = channels >= 3 ? FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.AsSpan(o + 4, 2))) : (byte)0;
            var a = channels >= 4 ? FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.AsSpan(o + 6, 2))) : (byte)255;
            return new Rgba32(r, g, b, a);
        });
    }

    private static Image<Rgba32> DecodeFloat(byte[] data, int width, int height, int channels)
    {
        var stride = channels * 4;
        return DecodeUncompressed(width, height, i =>
        {
            var o = i * stride;
            var r = FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(o, 4)));
            var g = channels >= 2 ? FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(o + 4, 4))) : (byte)0;
            var b = channels >= 3 ? FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(o + 8, 4))) : (byte)0;
            var a = channels >= 4 ? FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(o + 12, 4))) : (byte)255;
            return new Rgba32(r, g, b, a);
        });
    }

    private static byte FloatToByte(float value)
    {
        if (!(value > 0f)) return 0;
        if (value >= 1f) return 255;
        return (byte)MathF.Round(value * 255f);
    }
}
