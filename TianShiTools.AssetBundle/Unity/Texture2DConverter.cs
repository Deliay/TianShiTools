using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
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
    private static readonly WebpEncoder LosslessWebpEncoder = new() { FileFormat = WebpFileFormatType.Lossless };
    private static readonly PngEncoder DefaultPngEncoder = new();

    public static MemoryStream ConvertToWebP(Texture2D texture, UnityBundle bundle, bool flip = true) =>
        ConvertToStream(texture, bundle, TextureImageFormat.WebP, flip);

    public static Task<MemoryStream> ConvertToWebPAsync(
        Texture2D texture,
        UnityBundle bundle,
        bool flip = true,
        CancellationToken cancellationToken = default) =>
        ConvertToStreamAsync(texture, bundle, TextureImageFormat.WebP, flip, cancellationToken);

    public static MemoryStream ConvertToStream(
        Texture2D texture,
        UnityBundle bundle,
        TextureImageFormat format = TextureImageFormat.WebP,
        bool flip = true)
    {
        using var pooledData = texture.GetImageDataPooled(bundle);
        using var image = DecodeToImage(texture, pooledData.Span, flip);
        var ms = new MemoryStream();
        SaveToStream(image, ms, format);
        ms.Position = 0;
        return ms;
    }

    public static async Task<MemoryStream> ConvertToStreamAsync(
        Texture2D texture,
        UnityBundle bundle,
        TextureImageFormat format = TextureImageFormat.WebP,
        bool flip = true,
        CancellationToken cancellationToken = default)
    {
        var ms = new MemoryStream();
        await ConvertToStreamAsync(texture, bundle, ms, format, flip, cancellationToken).ConfigureAwait(false);
        ms.Position = 0;
        return ms;
    }

    public static async Task ConvertToStreamAsync(
        Texture2D texture,
        UnityBundle bundle,
        Stream destination,
        TextureImageFormat format = TextureImageFormat.WebP,
        bool flip = true,
        CancellationToken cancellationToken = default)
    {
        using var pooledData = await texture.GetImageDataPooledAsync(bundle, cancellationToken).ConfigureAwait(false);
        using var image = DecodeToImage(texture, pooledData.Span, flip);
        await SaveToStreamAsync(image, destination, format, cancellationToken).ConfigureAwait(false);
    }

    private static void SaveToStream(Image<Rgba32> image, Stream destination, TextureImageFormat format)
    {
        switch (format)
        {
            case TextureImageFormat.WebP:
                image.SaveAsWebp(destination, LosslessWebpEncoder);
                break;
            case TextureImageFormat.Png:
                image.SaveAsPng(destination, DefaultPngEncoder);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }
    }

    private static Task SaveToStreamAsync(
        Image<Rgba32> image,
        Stream destination,
        TextureImageFormat format,
        CancellationToken cancellationToken) =>
        format switch
        {
            TextureImageFormat.WebP => image.SaveAsWebpAsync(destination, LosslessWebpEncoder, cancellationToken),
            TextureImageFormat.Png => image.SaveAsPngAsync(destination, DefaultPngEncoder, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };

    public static Image<Rgba32> DecodeToImage(Texture2D texture, byte[] imageData, bool flip = true) =>
        DecodeToImage(texture, imageData.AsSpan(), flip);

    public static Image<Rgba32> DecodeToImage(Texture2D texture, ReadOnlySpan<byte> imageData, bool flip = true)
    {
        if (texture.Width <= 0 || texture.Height <= 0)
            return new Image<Rgba32>(1, 1);

        if (imageData.IsEmpty)
            throw new InvalidDataException($"Texture2D '{texture.Name}' has no image data.");

        var originalWidth = texture.Width;
        var originalHeight = texture.Height;
        var format = texture.TextureFormat;

        var (width, height) = GetCompressedImageSize(originalWidth, originalHeight, format);

        var data = imageData;
        byte[]? unpackedCrunch = null;
        if (format is TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched
            or TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC2_RGBA8Crunched)
        {
            var isUnityCrunch =
                texture.UnityVersion.Major > 2017 ||
                (texture.UnityVersion.Major == 2017 && texture.UnityVersion.Minor >= 3) ||
                format is TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC2_RGBA8Crunched;

            unpackedCrunch = isUnityCrunch
                ? TextureDecoder.UnpackUnityCrunch(data)
                : TextureDecoder.UnpackCrunch(data);
            data = unpackedCrunch;
        }

        return DecodeFormat(data, width, height, originalWidth, originalHeight, format, flip);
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

    private static Image<Rgba32> DecodeFormat(
        ReadOnlySpan<byte> data,
        int width,
        int height,
        int originalWidth,
        int originalHeight,
        TextureFormat format,
        bool flip)
    {
        if (IsNativeBgraFormat(format))
        {
            return DecodeNativeBgra(data, width, height, originalWidth, originalHeight, format, flip);
        }

        return DecodeUncompressed(data, width, originalWidth, originalHeight, format, flip);
    }

    private static bool IsNativeBgraFormat(TextureFormat format) => format switch
    {
        TextureFormat.DXT1 or TextureFormat.DXT1Crunched
            or TextureFormat.DXT5 or TextureFormat.DXT5Crunched
            or TextureFormat.BC4 or TextureFormat.BC5 or TextureFormat.BC6H or TextureFormat.BC7
            or TextureFormat.ETC_RGB4 or TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC_RGB4_3DS or TextureFormat.ETC_RGBA8_3DS
            or TextureFormat.ETC2_RGB or TextureFormat.ETC2_RGBA1 or TextureFormat.ETC2_RGBA8 or TextureFormat.ETC2_RGBA8Crunched
            or TextureFormat.EAC_R or TextureFormat.EAC_R_SIGNED or TextureFormat.EAC_RG or TextureFormat.EAC_RG_SIGNED
            or TextureFormat.PVRTC_RGB2 or TextureFormat.PVRTC_RGBA2 or TextureFormat.PVRTC_RGB4 or TextureFormat.PVRTC_RGBA4
            or TextureFormat.ATC_RGB4 or TextureFormat.ATC_RGBA8
            or TextureFormat.ASTC_RGB_4x4 or TextureFormat.ASTC_RGBA_4x4 or TextureFormat.ASTC_HDR_4x4
            or TextureFormat.ASTC_RGB_5x5 or TextureFormat.ASTC_RGBA_5x5 or TextureFormat.ASTC_HDR_5x5
            or TextureFormat.ASTC_RGB_6x6 or TextureFormat.ASTC_RGBA_6x6 or TextureFormat.ASTC_HDR_6x6
            or TextureFormat.ASTC_RGB_8x8 or TextureFormat.ASTC_RGBA_8x8 or TextureFormat.ASTC_HDR_8x8
            or TextureFormat.ASTC_RGB_10x10 or TextureFormat.ASTC_RGBA_10x10 or TextureFormat.ASTC_HDR_10x10
            or TextureFormat.ASTC_RGB_12x12 or TextureFormat.ASTC_RGBA_12x12 or TextureFormat.ASTC_HDR_12x12
            => true,
        _ => false,
    };

    private static Image<Rgba32> DecodeNativeBgra(
        ReadOnlySpan<byte> data,
        int width,
        int height,
        int originalWidth,
        int originalHeight,
        TextureFormat format,
        bool flip)
    {
        var byteCount = width * height * 4;
        var rented = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            var dst = rented.AsSpan(0, byteCount);
            var ok = format switch
            {
                TextureFormat.DXT1 or TextureFormat.DXT1Crunched => TextureDecoder.DecodeDXT1(data, width, height, dst),
                TextureFormat.DXT5 or TextureFormat.DXT5Crunched => TextureDecoder.DecodeDXT5(data, width, height, dst),
                TextureFormat.BC4 => TextureDecoder.DecodeBC4(data, width, height, dst),
                TextureFormat.BC5 => TextureDecoder.DecodeBC5(data, width, height, dst),
                TextureFormat.BC6H => TextureDecoder.DecodeBC6(data, width, height, dst),
                TextureFormat.BC7 => TextureDecoder.DecodeBC7(data, width, height, dst),
                TextureFormat.ETC_RGB4 or TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC_RGB4_3DS or TextureFormat.ETC_RGBA8_3DS
                    => TextureDecoder.DecodeETC1(data, width, height, dst),
                TextureFormat.ETC2_RGB => TextureDecoder.DecodeETC2(data, width, height, dst),
                TextureFormat.ETC2_RGBA1 => TextureDecoder.DecodeETC2A1(data, width, height, dst),
                TextureFormat.ETC2_RGBA8 or TextureFormat.ETC2_RGBA8Crunched => TextureDecoder.DecodeETC2A8(data, width, height, dst),
                TextureFormat.EAC_R => TextureDecoder.DecodeEACR(data, width, height, dst),
                TextureFormat.EAC_R_SIGNED => TextureDecoder.DecodeEACRSigned(data, width, height, dst),
                TextureFormat.EAC_RG => TextureDecoder.DecodeEACRG(data, width, height, dst),
                TextureFormat.EAC_RG_SIGNED => TextureDecoder.DecodeEACRGSigned(data, width, height, dst),
                TextureFormat.PVRTC_RGB2 or TextureFormat.PVRTC_RGBA2 => TextureDecoder.DecodePVRTC(data, width, height, dst, true),
                TextureFormat.PVRTC_RGB4 or TextureFormat.PVRTC_RGBA4 => TextureDecoder.DecodePVRTC(data, width, height, dst, false),
                TextureFormat.ATC_RGB4 => TextureDecoder.DecodeATCRGB4(data, width, height, dst),
                TextureFormat.ATC_RGBA8 => TextureDecoder.DecodeATCRGBA8(data, width, height, dst),
                TextureFormat.ASTC_RGB_4x4 or TextureFormat.ASTC_RGBA_4x4 or TextureFormat.ASTC_HDR_4x4 => TextureDecoder.DecodeASTC(data, width, height, 4, 4, dst),
                TextureFormat.ASTC_RGB_5x5 or TextureFormat.ASTC_RGBA_5x5 or TextureFormat.ASTC_HDR_5x5 => TextureDecoder.DecodeASTC(data, width, height, 5, 5, dst),
                TextureFormat.ASTC_RGB_6x6 or TextureFormat.ASTC_RGBA_6x6 or TextureFormat.ASTC_HDR_6x6 => TextureDecoder.DecodeASTC(data, width, height, 6, 6, dst),
                TextureFormat.ASTC_RGB_8x8 or TextureFormat.ASTC_RGBA_8x8 or TextureFormat.ASTC_HDR_8x8 => TextureDecoder.DecodeASTC(data, width, height, 8, 8, dst),
                TextureFormat.ASTC_RGB_10x10 or TextureFormat.ASTC_RGBA_10x10 or TextureFormat.ASTC_HDR_10x10 => TextureDecoder.DecodeASTC(data, width, height, 10, 10, dst),
                TextureFormat.ASTC_RGB_12x12 or TextureFormat.ASTC_RGBA_12x12 or TextureFormat.ASTC_HDR_12x12 => TextureDecoder.DecodeASTC(data, width, height, 12, 12, dst),
                _ => false,
            };

            if (!ok)
                throw new InvalidDataException($"Failed to decode texture format {format} ({width}x{height})");

            // Single-pass BGRA -> RGBA swizzle + crop + vertical flip directly into Image<Rgba32>
            return FromBgra32Direct(rented, width, originalWidth, originalHeight, flip);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static Image<Rgba32> FromBgra32Direct(
        byte[] bgra,
        int srcStridePixels,
        int dstWidth,
        int dstHeight,
        bool flip)
    {
        var image = new Image<Rgba32>(dstWidth, dstHeight);
        image.ProcessPixelRows(accessor =>
        {
            var srcRowBytes = srcStridePixels * 4;
            for (var y = 0; y < dstHeight; y++)
            {
                var dstY = flip ? dstHeight - 1 - y : y;
                var row = accessor.GetRowSpan(dstY);
                var srcRow = bgra.AsSpan(y * srcRowBytes, dstWidth * 4);
                var bgraPixels = MemoryMarshal.Cast<byte, Bgra32>(srcRow);
                for (var x = 0; x < dstWidth; x++)
                {
                    var p = bgraPixels[x];
                    row[x] = new Rgba32(p.R, p.G, p.B, p.A);
                }
            }
        });
        return image;
    }

    private static Image<Rgba32> DecodeUncompressed(
        ReadOnlySpan<byte> data,
        int srcWidth,
        int dstWidth,
        int dstHeight,
        TextureFormat format,
        bool flip)
    {
        // Copy to a local array reference only if needed? No: ProcessPixelRows takes a delegate,
        // which cannot capture a ReadOnlySpan<byte>. For uncompressed formats we can get single-pixel
        // memory or rent if not contiguous; ImageSharp's Image<Rgba32> for typical textures is contiguous,
        // and DangerousTryGetSinglePixelMemory avoids any delegate capture of Span!
        var image = new Image<Rgba32>(dstWidth, dstHeight);
        if (image.DangerousTryGetSinglePixelMemory(out var memory))
        {
            FillUncompressedPixels(data, memory.Span, srcWidth, dstWidth, dstHeight, format, flip);
            return image;
        }

        // Fallback for very large images (>2GB) with discontiguous memory groups
        var tempData = data.ToArray();
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < dstHeight; y++)
            {
                var dstY = flip ? dstHeight - 1 - y : y;
                var row = accessor.GetRowSpan(dstY);
                FillUncompressedRow(tempData, y * srcWidth, row, dstWidth, format);
            }
        });
        return image;
    }

    private static void FillUncompressedPixels(
        ReadOnlySpan<byte> data,
        Span<Rgba32> pixels,
        int srcWidth,
        int dstWidth,
        int dstHeight,
        TextureFormat format,
        bool flip)
    {
        for (var y = 0; y < dstHeight; y++)
        {
            var dstY = flip ? dstHeight - 1 - y : y;
            var row = pixels.Slice(dstY * dstWidth, dstWidth);
            FillUncompressedRow(data, y * srcWidth, row, dstWidth, format);
        }
    }

    private static void FillUncompressedRow(
        ReadOnlySpan<byte> data,
        int srcPixelOffset,
        Span<Rgba32> row,
        int width,
        TextureFormat format)
    {
        switch (format)
        {
            case TextureFormat.RGBA32:
                MemoryMarshal.Cast<byte, Rgba32>(data.Slice(srcPixelOffset * 4, width * 4)).CopyTo(row);
                break;

            case TextureFormat.BGRA32:
            {
                var src = MemoryMarshal.Cast<byte, Bgra32>(data.Slice(srcPixelOffset * 4, width * 4));
                for (var x = 0; x < width; x++)
                {
                    var p = src[x];
                    row[x] = new Rgba32(p.R, p.G, p.B, p.A);
                }

                break;
            }

            case TextureFormat.ARGB32:
            {
                var o = srcPixelOffset * 4;
                for (var x = 0; x < width; x++, o += 4)
                    row[x] = new Rgba32(data[o + 1], data[o + 2], data[o + 3], data[o]);
                break;
            }

            case TextureFormat.RGB24:
            {
                var o = srcPixelOffset * 3;
                for (var x = 0; x < width; x++, o += 3)
                    row[x] = new Rgba32(data[o], data[o + 1], data[o + 2], 255);
                break;
            }

            case TextureFormat.BGR24:
            {
                var o = srcPixelOffset * 3;
                for (var x = 0; x < width; x++, o += 3)
                    row[x] = new Rgba32(data[o + 2], data[o + 1], data[o], 255);
                break;
            }

            case TextureFormat.Alpha8:
            {
                var o = srcPixelOffset;
                for (var x = 0; x < width; x++, o++)
                    row[x] = new Rgba32(255, 255, 255, data[o]);
                break;
            }

            case TextureFormat.R8:
            {
                var o = srcPixelOffset;
                for (var x = 0; x < width; x++, o++)
                    row[x] = new Rgba32(data[o], 0, 0, 255);
                break;
            }

            case TextureFormat.R16:
            {
                var o = srcPixelOffset * 2;
                for (var x = 0; x < width; x++, o += 2)
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2));
                    row[x] = new Rgba32((byte)(v >> 8), 0, 0, 255);
                }

                break;
            }

            case TextureFormat.RG16:
            {
                var o = srcPixelOffset * 2;
                for (var x = 0; x < width; x++, o += 2)
                    row[x] = new Rgba32(data[o], data[o + 1], 0, 255);
                break;
            }

            case TextureFormat.RGB565:
            {
                var o = srcPixelOffset * 2;
                for (var x = 0; x < width; x++, o += 2)
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2));
                    var r = (byte)(((v >> 11) & 0x1F) * 255 / 31);
                    var g = (byte)(((v >> 5) & 0x3F) * 255 / 63);
                    var b = (byte)((v & 0x1F) * 255 / 31);
                    row[x] = new Rgba32(r, g, b, 255);
                }

                break;
            }

            case TextureFormat.RGBA4444:
            {
                var o = srcPixelOffset * 2;
                for (var x = 0; x < width; x++, o += 2)
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2));
                    row[x] = new Rgba32(
                        (byte)(((v >> 12) & 0xF) * 17),
                        (byte)(((v >> 8) & 0xF) * 17),
                        (byte)(((v >> 4) & 0xF) * 17),
                        (byte)((v & 0xF) * 17));
                }

                break;
            }

            case TextureFormat.ARGB4444:
            {
                var o = srcPixelOffset * 2;
                for (var x = 0; x < width; x++, o += 2)
                {
                    var v = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2));
                    row[x] = new Rgba32(
                        (byte)(((v >> 8) & 0xF) * 17),
                        (byte)(((v >> 4) & 0xF) * 17),
                        (byte)((v & 0xF) * 17),
                        (byte)(((v >> 12) & 0xF) * 17));
                }

                break;
            }

            case TextureFormat.RHalf:
                FillHalfRow(data, srcPixelOffset, row, width, 1);
                break;
            case TextureFormat.RGHalf:
                FillHalfRow(data, srcPixelOffset, row, width, 2);
                break;
            case TextureFormat.RGBAHalf:
                FillHalfRow(data, srcPixelOffset, row, width, 4);
                break;
            case TextureFormat.RFloat:
                FillFloatRow(data, srcPixelOffset, row, width, 1);
                break;
            case TextureFormat.RGFloat:
                FillFloatRow(data, srcPixelOffset, row, width, 2);
                break;
            case TextureFormat.RGBAFloat:
                FillFloatRow(data, srcPixelOffset, row, width, 4);
                break;

            case TextureFormat.RG32:
            {
                var o = srcPixelOffset * 4;
                for (var x = 0; x < width; x++, o += 4)
                {
                    var r = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2)) >> 8);
                    var g = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 2, 2)) >> 8);
                    row[x] = new Rgba32(r, g, 0, 255);
                }

                break;
            }

            case TextureFormat.RGB48:
            {
                var o = srcPixelOffset * 6;
                for (var x = 0; x < width; x++, o += 6)
                {
                    var r = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2)) >> 8);
                    var g = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 2, 2)) >> 8);
                    var b = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 4, 2)) >> 8);
                    row[x] = new Rgba32(r, g, b, 255);
                }

                break;
            }

            case TextureFormat.RGBA64:
            {
                var o = srcPixelOffset * 8;
                for (var x = 0; x < width; x++, o += 8)
                {
                    var r = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2)) >> 8);
                    var g = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 2, 2)) >> 8);
                    var b = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 4, 2)) >> 8);
                    var a = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 6, 2)) >> 8);
                    row[x] = new Rgba32(r, g, b, a);
                }

                break;
            }

            case TextureFormat.RGB9e5Float:
            {
                var o = srcPixelOffset * 4;
                for (var x = 0; x < width; x++, o += 4)
                {
                    var n = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o, 4));
                    var scale = (int)((n >> 27) & 0x1F);
                    var scaleF = MathF.ScaleB(1f, scale - 24);
                    var r = FloatToByte((n & 0x1FF) * scaleF);
                    var g = FloatToByte(((n >> 9) & 0x1FF) * scaleF);
                    var b = FloatToByte(((n >> 18) & 0x1FF) * scaleF);
                    row[x] = new Rgba32(r, g, b, 255);
                }

                break;
            }

            default:
                throw new NotSupportedException($"Unsupported TextureFormat: {format}");
        }
    }

    private static void FillHalfRow(ReadOnlySpan<byte> data, int srcPixelOffset, Span<Rgba32> row, int width, int channels)
    {
        var stride = channels * 2;
        var o = srcPixelOffset * stride;
        for (var x = 0; x < width; x++, o += stride)
        {
            var r = FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.Slice(o, 2)));
            var g = channels >= 2 ? FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.Slice(o + 2, 2))) : (byte)0;
            var b = channels >= 3 ? FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.Slice(o + 4, 2))) : (byte)0;
            var a = channels >= 4 ? FloatToByte((float)BinaryPrimitives.ReadHalfLittleEndian(data.Slice(o + 6, 2))) : (byte)255;
            row[x] = new Rgba32(r, g, b, a);
        }
    }

    private static void FillFloatRow(ReadOnlySpan<byte> data, int srcPixelOffset, Span<Rgba32> row, int width, int channels)
    {
        var stride = channels * 4;
        var o = srcPixelOffset * stride;
        for (var x = 0; x < width; x++, o += stride)
        {
            var r = FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o, 4)));
            var g = channels >= 2 ? FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o + 4, 4))) : (byte)0;
            var b = channels >= 3 ? FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o + 8, 4))) : (byte)0;
            var a = channels >= 4 ? FloatToByte(BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o + 12, 4))) : (byte)255;
            row[x] = new Rgba32(r, g, b, a);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte FloatToByte(float value)
    {
        if (!(value > 0f)) return 0;
        if (value >= 1f) return 255;
        return (byte)MathF.Round(value * 255f);
    }
}
