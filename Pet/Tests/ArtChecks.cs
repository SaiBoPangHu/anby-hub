using System;
using AnbyPet;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;

internal static class ArtChecks
{
    public static void Run()
    {
        var watch = new Stopwatch();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        using var first = PetArtwork.Render(210, 65);
        watch.Stop();
        Console.WriteLine($"First render {watch.Elapsed.TotalMilliseconds:0.0} ms. Managed allocations {(GC.GetAllocatedBytesForCurrentThread()-bytes)/1024.0:0.0} KiB.");
        using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int count = 0;
        foreach (var edge in new [] { 210, 263, 315 })
        foreach (var value in new double?[] { null, 0, 60, 100 })
        foreach (var expression in new [] { PetExpression.Neutral, PetExpression.BlinkClosed })
        foreach (var turn in new []{ PointF.Empty, new PointF(-.5f, .5f), new PointF(1,-1) })
        {
            using var frame = new Bitmap(edge,edge,PixelFormat.Format32bppPArgb);
            using (var graphic = Graphics.FromImage(frame)) PetArtwork.DrawSeated(graphic, edge, value, expression, turn);
            using var data = new MemoryStream();
            frame.Save(data, ImageFormat.Png);
            sum.AppendData(data.GetBuffer(),0,(int)data.Length);
            count++;
        }
        Console.WriteLine("frames " + count + ", SHA256 " + Convert.ToHexString(sum.GetHashAndReset()));
        AnbyHub.PetModule.Stop();
    }
}
