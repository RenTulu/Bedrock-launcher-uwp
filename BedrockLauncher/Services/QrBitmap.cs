using System;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.UI.Xaml.Media.Imaging;
using ZXing;
using ZXing.Common;

namespace BedrockLauncher.Services
{
    public static class QrBitmap
    {
        public static WriteableBitmap Create(string text, int size)
        {
            var writer = new BarcodeWriterPixelData
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new EncodingOptions
                {
                    Width = size,
                    Height = size,
                    Margin = 1
                }
            };

            var pixels = writer.Write(text ?? "");
            var bitmap = new WriteableBitmap(pixels.Width, pixels.Height);
            using (var stream = bitmap.PixelBuffer.AsStream())
            {
                stream.Write(pixels.Pixels, 0, pixels.Pixels.Length);
            }
            bitmap.Invalidate();
            return bitmap;
        }
    }
}
