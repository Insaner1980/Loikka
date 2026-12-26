using Windows.Graphics.Imaging;
using System.Runtime.InteropServices;

namespace Loikka_App.Services;

public sealed record NativeImageInfo(uint Width, uint Height, uint Frames);
public static class NativeImageCodec
{
    public static async Task<NativeImageInfo> DecodeAsync(string original, string? thumbnail = null)
    {
        string? createdThumbnail = null;
        try
        {
            using var input = File.OpenRead(original); using var randomInput = input.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(randomInput);
            double ratio = Math.Min(1, 300.0 / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
            var transform = new BitmapTransform { ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * ratio)), ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * ratio)) };
            using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
            var info = new NativeImageInfo(decoder.PixelWidth, decoder.PixelHeight, decoder.FrameCount);
            if (thumbnail is null) return info;
            using var output = new FileStream(thumbnail, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            createdThumbnail = thumbnail;
            using var randomOutput = output.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, randomOutput);
            encoder.SetSoftwareBitmap(bitmap); await encoder.FlushAsync();
            return info;
        }
        catch (Exception error)
        {
            if (createdThumbnail is not null) File.Delete(createdThumbnail);
            if (error is not (COMException or ArgumentException)) throw;
            throw new InvalidDataException(thumbnail is null
                ? "Kuvaa ei voitu avata. Tarkista tiedosto ja Windowsin kuvatuki."
                : "Kuvaa ei voitu avata tai pienoiskuvaa tallentaa. Tarkista tiedosto ja Windowsin kuvatuki.", error);
        }
    }
}
