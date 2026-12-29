using System;
using System.Collections.Generic;

namespace AnbyPet
{
    // The only user of these lazily decoded GDI images is the desktop pet on the STA.
    // Release all decoded layers when the module stops, even if the Hub lives for days.
    internal static class ArtworkPool
    {
        private static readonly List<Action> active = new List<Action>();
        internal static void Track(Action release) => active.Add(release);
        internal static void Release()
        {
            foreach (var release in active) release();
            active.Clear();
        }
    }

    internal sealed class CachedArtwork<T> where T : class, IDisposable
    {
        private readonly Func<T> create;
        private T item;
        private bool loaded;
        public CachedArtwork(Func<T> factory) => create = factory;
        internal T Value
        {
            get
            {
                if (!loaded)
                {
                    item = create();
                    loaded = true;
                    ArtworkPool.Track(Release);
                }
                return item;
            }
        }
        private void Release()
        {
            item?.Dispose();
            item = null;
            loaded = false;
        }
    }
}
