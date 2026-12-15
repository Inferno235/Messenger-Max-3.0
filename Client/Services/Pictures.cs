using System.IO;
using System.Windows.Media.Imaging;
using Shared;

namespace Client.Services;

public static class Pictures
{
    public static byte[] Read(string path)
    {
        if (new FileInfo(path).Length > Limits.Image)
            throw new InvalidDataException("Изображение больше 5 МБ.");
        var bytes = File.ReadAllBytes(path);
        if (!Limits.IsSupported(bytes) || Preview(bytes) == null)
            throw new InvalidDataException("Выберите корректный файл PNG, JPG или JPEG.");
        return bytes;
    }

    public static BitmapImage? Preview(byte[]? bytes)
    {
        if (bytes == null)
            return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if ((long)frame.PixelWidth * frame.PixelHeight > 100_000_000)
                return null;
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            if (frame.PixelWidth >= frame.PixelHeight)
                bitmap.DecodePixelWidth = Math.Min(600, frame.PixelWidth);
            else
                bitmap.DecodePixelHeight = Math.Min(600, frame.PixelHeight);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception) { return null; }
    }
}
