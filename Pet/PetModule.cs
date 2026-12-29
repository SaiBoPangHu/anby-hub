using System;
using System.Threading;
using System.Windows.Forms;
using AnbyPet;

namespace AnbyHub
{
    // The Hub owns the STA, the notification icon, all login preferences and the frame collector.
    public static class PetModule
    {
        private static TrayApp current;
        public static event Action StopRequested;
        public static NotifyIcon TrayIcon { get; set; }
        public static Func<string> FrameProvider { get; set; }
        public static bool Running => current != null;
        public static bool Visible => current?.PetVisible == true;
        public static string LastFrameText => current?.Frames;

        public static int? Dispatch(string[] args)
        {
            if (args?.Length != 1) return null;
            switch (args[0])
            {
                case "--antigravity-statusline":
                    return AntigravitySnapshots.Capture(new LocalStore(Application.ExecutablePath));
                case "--antigravity-usage-worker":
                    return AntigravityCli.RunUsageWorker(new LocalStore(Application.ExecutablePath));
                default:
                    return null;
            }
        }

        public static void Start()
        {
            if (current != null) return;
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("PetModule must start on the Hub UI thread.");
            var exe = Application.ExecutablePath;
            try
            {
                current = new TrayApp(exe, new LocalStore(exe));
                current.ShowPet();
            }
            catch
            {
                Stop();
                throw;
            }
        }

        public static void Stop()
        {
            var old = current;
            current = null;
            try { old?.Dispose(); }
            finally { ArtworkPool.Release(); }
        }

        public static void ToggleVisible() => current?.TogglePet();
        public static void OpenSettings() => current?.ShowPanel();
        internal static void RequestStop()
        {
            var stop = StopRequested;
            if (stop != null) stop();
            else Stop();
        }
    }
}
