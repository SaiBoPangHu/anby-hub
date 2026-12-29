using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AnbyPet
{
    // Copy one scanline at a time instead of materialising a managed duplicate of each decoded frame.
    // LockBits supplies signed stride, so each row starts at its own GDI+ offset.
    internal sealed class ArgbRows : IDisposable
    {
        private readonly Bitmap image;
        private readonly BitmapData data;
        internal readonly int[] Pixels;
        internal ArgbRows(Bitmap image, ImageLockMode mode)
        {
            this.image = image;
            Pixels = new int[image.Width];
            data = image.LockBits(new Rectangle(Point.Empty, image.Size), mode, PixelFormat.Format32bppArgb);
        }
        private IntPtr Row(int y)
        {
            if ((uint)y >= (uint)data.Height) throw new ArgumentOutOfRangeException(nameof(y));
            return IntPtr.Add(data.Scan0, checked(y * data.Stride));
        }
        internal void Read(int y) => Marshal.Copy(Row(y), Pixels, 0, Pixels.Length);
        internal void Write(int y) => Marshal.Copy(Pixels, 0, Row(y), Pixels.Length);
        public void Dispose() => image.UnlockBits(data);
    }
}
