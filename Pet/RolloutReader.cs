using System;
using System.IO;
using System.Threading;

namespace AnbyPet
{
    // Rollouts contain large tool payloads between short status records.
    // Each poller owns a single small block. Only a relevant record crossing
    // a block boundary needs a separate, short-lived contiguous allocation.
    internal sealed class RolloutReader
    {
        internal delegate bool Match(ReadOnlySpan<byte> bytes);
        internal const int Tail = 2 * 1024 * 1024;
        internal const int Block = 64 * 1024;
        private byte[] buffer;
        private readonly Match relevant;

        internal RolloutReader(Match relevant) => this.relevant = relevant;

        private static void ReadAt(FileStream stream, Span<byte> destination, long offset)
        {
            while (!destination.IsEmpty)
            {
                int count = RandomAccess.Read(stream.SafeFileHandle, destination, offset);
                if (count == 0) throw new EndOfStreamException();
                destination = destination[count..];
                offset += count;
            }
        }

        private bool Visit(FileStream stream, long start, long end, long offset, int size, Match visit)
        {
            if (start >= end || end - start > Tail) return false;
            int length = (int)(end - start);
            if (start >= offset && end <= offset + size)
            {
                var span = buffer.AsSpan((int)(start - offset), length);
                return relevant(span[..Math.Min(256, length)]) && visit(span);
            }
            Span<byte> header = stackalloc byte[Math.Min(256, length)];
            ReadAt(stream, header, start);
            if (!relevant(header)) return false;
            if (length == header.Length) return visit(header);
            var record = GC.AllocateUninitializedArray<byte>(length);
            header.CopyTo(record);
            ReadAt(stream, record.AsSpan(header.Length), start + header.Length);
            return visit(record);
        }

        // Return the offset of the next unread line. A partial write at the end
        // is left for the next tick. A split at the beginning is eligible for
        // backward recovery, never a new announcement.
        internal long Forward(FileStream stream, long start, long end, bool partial, Match visit, out long split)
        {
            buffer ??= new byte[Block];
            long line = start;
            split = start;
            for (long offset = start; offset < end; offset += Block)
            {
                int size = (int)Math.Min(Block, end - offset);
                ReadAt(stream, buffer.AsSpan(0, size), offset);
                int pos = 0;
                while (pos < size)
                {
                    int n = buffer.AsSpan(pos, size - pos).IndexOf((byte)'\n');
                    if (n < 0) break;
                    pos += n;
                    if (partial) split = offset + pos;
                    else Visit(stream, line, offset + pos, offset, size, visit);
                    partial = false;
                    line = offset + ++pos;
                }
            }
            return line;
        }

        internal long Backward(FileStream stream, long floor, long end, long lineEnd, Match visit,
            CancellationToken cancel = default)
        {
            buffer ??= new byte[Block];
            while (end > floor && !cancel.IsCancellationRequested)
            {
                long offset = Math.Max(floor, end - Block);
                int size = (int)(end - offset);
                ReadAt(stream, buffer.AsSpan(0, size), offset);
                int pos = size;
                while (pos > 0 && !cancel.IsCancellationRequested)
                {
                    pos = buffer.AsSpan(0, pos).LastIndexOf((byte)'\n');
                    if (pos < 0) break;
                    if (Visit(stream, offset + pos + 1, lineEnd, offset, size, visit)) return offset;
                    lineEnd = offset + pos;
                }
                if (offset == 0 && !cancel.IsCancellationRequested)
                    Visit(stream, 0, lineEnd, offset, size, visit);
                end = offset;
            }
            return end;
        }
    }
}
