using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using AnbyHub;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace AnbyPet
{
    internal sealed class TrayApp : ApplicationContext
    {
        private const int QuietInterval = 5000;
        private const int OpenInterval = 1000;
        private static readonly TimeSpan ResetAnnouncementAge = TimeSpan.FromDays(2);
        private const string SettingsFile = "settings.json";
        private readonly string exe;
        private readonly LocalStore store;
        private readonly Icon icon;
        private readonly Dashboard dashboard;
        private readonly PanelMenu applicationMenu, petActionMenu, panelAnnouncementMenu;
        private NotifyIcon tray => AnbyHub.PetModule.TrayIcon;
        private long nextFrames, nextReadingRefresh;
        internal bool PetVisible => pet != null && pet.Visible;
        internal string Frames => readings.Frames;
        private readonly Timer timer;
        private readonly Timer fullscreenTimer;
        private readonly int ownProcess;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly PanelData readings = new PanelData();
        private readonly QuotaResetAnnouncements quotaResetAnnouncements;
        private readonly Queue<QuotaResetAnnouncement> pendingResetNotices = new Queue<QuotaResetAnnouncement>();
        private long nextResetNotice;
        private bool resetAnnouncementPending, resetNoticeActive;
        private readonly HashSet<DesktopApp> appActions = new HashSet<DesktopApp>();
        private bool disposed, monitoringVisible, autoPatrol;
        internal bool PanelOpen => dashboard.Visible && dashboard.WindowState != FormWindowState.Minimized;
        internal bool Busy(DesktopApp app) => appActions.Contains(app);
        private DesktopPet pet;
        private AiTaskToast taskToast;

        internal TrayApp(string exe, LocalStore store)
        {
            this.exe = exe;
            this.store = store;
            quotaResetAnnouncements = new QuotaResetAnnouncements(store);
            using (var process = Process.GetCurrentProcess()) ownProcess = process.Id;
            icon = (Icon)(tray?.Icon ?? SystemIcons.Application).Clone();

            applicationMenu = new PanelMenu("应用管理");
            applicationMenu.Items.AddRange(ApplicationCommands());
            petActionMenu = new PanelMenu("桌宠动作") { ShowCheckMargin = true };
            Action updatePanelActions;
            petActionMenu.Items.AddRange(PetActionCommands(true, out updatePanelActions));
            petActionMenu.Opening += delegate { updatePanelActions(); };
            panelAnnouncementMenu = new PanelMenu("额度重置公告");
            panelAnnouncementMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                PopulateResetAnnouncementMenu(panelAnnouncementMenu.Items);
                args.Cancel = false;
            };
            dashboard = new Dashboard(icon, applicationMenu, petActionMenu, panelAnnouncementMenu, PetBounds);
            if (tray != null) tray.BalloonTipClicked += OnNoticeClick;
            autoPatrol = Json.Flag(Json.Parse(store.Read(SettingsFile)), "autoPatrol");
            timer = new Timer { Interval = QuietInterval };
            timer.Tick += delegate { Sample(); };
            fullscreenTimer = new Timer { Interval = 1000 };
            fullscreenTimer.Tick += delegate { PlaceFullscreenWindows(); };
            dashboard.VisibleChanged += MonitorVisibilityChanged;
            QueueResetNotices(quotaResetAnnouncements.Latest, DateTimeOffset.UtcNow);
            timer.Start();
        }

        private void OnNoticeClick(object sender, EventArgs e)
        {
            if (disposed) return;
            if (resetNoticeActive) panelAnnouncementMenu.Show(Cursor.Position);
            else ShowPanel();
        }

        private void ToggleAutoPatrol()
        {
            bool wanted = !autoPatrol;
            var settings = Json.Parse(store.Read(SettingsFile)) ?? new Dictionary<string,object>();
            settings["autoPatrol"] = wanted;
            if (!store.Write(SettingsFile, Json.Serialize(settings)))
            {
                MessageBox.Show("无法写入 Data\\Pet 设置目录。", "安比桌宠", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            autoPatrol = wanted;
            if (pet != null) pet.SetAutoPatrol(wanted);
        }

        private void AntigravitySetup()
        {
            string configuration = AntigravitySnapshots.StatusLineSettings(exe);
            try { Clipboard.SetText(configuration); }
            catch (ExternalException)
            {
                MessageBox.Show("剪贴板暂时不可用，请重试。", "Antigravity 同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string cli = new AntigravityCli().FindExecutable(store);
            if (!string.IsNullOrEmpty(cli)) Workbench.SetupChanged();
            string message = !string.IsNullOrEmpty(cli)
                ? "已检测到本机 Antigravity CLI，启动 Antigravity 后会自动通过 /usage 同步额度。\n\n" +
                  "同时已复制 statusLine 配置，若在终端中使用 agy，可将其合并到 ~/.gemini/antigravity-cli/settings.json 以开启实时推送。"
                : "请将 Windows 版 agy.exe 放入以下位置：\n" +
                  Path.Combine(store.Folder, AntigravityCli.RelativeExecutable) + "\n\n" +
                  "同时也已复制 statusLine 配置，可合并到 ~/.gemini/antigravity-cli/settings.json。";
            MessageBox.Show(message, "Antigravity 同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        internal void TogglePet()
        {
            if (pet != null && pet.Visible) pet.Hide();
            else ShowPet();
        }

        internal void ShowPet()
        {
            if (disposed) return;
            if (pet == null || pet.IsDisposed)
            {
                pet = new DesktopPet(ShowPanel);
                pet.SetAutoPatrol(autoPatrol);
                pet.SetPanelOpen(dashboard.Visible);
                pet.VisibleChanged += MonitorVisibilityChanged;
                pet.PlacementChanged += delegate
                {
                    dashboard.AvoidPet();
                    RepositionTaskToast();
                };
            }
            bool alreadyVisible = pet.Visible;
            if (!alreadyVisible) pet.UpdateReadings(readings);
            pet.Open();
            if (alreadyVisible)
            {
                SampleResetAnnouncements();
                return;
            }
            Sample();
        }

        private ToolStripItem[] PetActionCommands(bool fromPanel, out Action update)
        {
            var previewPatrol = PetPreviewItem("预览桌面巡游", desktop => desktop.PreviewPatrol());
            var automatic = new ToolStripMenuItem("自动桌面巡游", null, delegate { ToggleAutoPatrol(); });
            var returnToLane = PetPreviewItem("回到任务栏上方", desktop => desktop.ReturnToPatrolLane());
            var lounge = PanelMenu.CreateGroup("沙发动作预览");
            lounge.DropDownItems.AddRange(new ToolStripItem[]
            {
                PetPreviewItem("落座回弹", desktop => desktop.PreviewLoungeAction(PetLoungeAction.Settle)),
                PetPreviewItem("伸腿换姿势", desktop => desktop.PreviewLoungeAction(PetLoungeAction.Stretch)),
                PetPreviewItem("扶耳罩侧听", desktop => desktop.PreviewLoungeAction(PetLoungeAction.Listen)),
                PetPreviewItem("收脚让位", desktop => desktop.PreviewLoungeAction(PetLoungeAction.Tuck)),
                PetPreviewItem("汉堡补给", desktop => desktop.PreviewLoungeAction(PetLoungeAction.Restock)),
                PetPreviewItem("拉毯子打盹", desktop => desktop.PreviewLoungeAction(PetLoungeAction.Blanket))
            });
            var vignettes = PanelMenu.CreateGroup("桌面演出");
            vignettes.DropDownItems.AddRange(new ToolStripItem[]
            {
                PetPreviewItem("轻型飞行器", desktop => desktop.PreviewVignette(PetVignetteKind.Plane)),
                PetPreviewItem("空艇巡航", desktop => desktop.PreviewVignette(PetVignetteKind.Airship)),
                PetPreviewItem("以骸遭遇", desktop => desktop.PreviewVignette(PetVignetteKind.Encounter))
            });
            update = delegate
            {
                automatic.Checked = autoPatrol;
                bool previewAvailable = fromPanel || !dashboard.Visible;
                previewPatrol.Enabled = returnToLane.Enabled = previewAvailable;
                lounge.Enabled = vignettes.Enabled = previewAvailable;
            };
            return new ToolStripItem[] { previewPatrol, automatic, returnToLane, lounge, vignettes };
        }

        private ToolStripMenuItem PetPreviewItem(string label, Action<DesktopPet> preview)
        {
            return new ToolStripMenuItem(label, null, delegate
            {
                if (disposed) return;
                if (dashboard.Visible) dashboard.Hide();
                if (pet == null || !pet.Visible) ShowPet();
                pet.CloseQuotaHint();
                preview(pet);
            });
        }

        private ToolStripItem[] ApplicationCommands()
        {
            return new ToolStripItem[]
            {
                new ToolStripMenuItem("AI 工作台", null, delegate { Workbench.OpenRequested?.Invoke(); }),
                new ToolStripSeparator(),
                new ToolStripMenuItem("启动 Codex", null, delegate { ControlApp(DesktopApp.Codex, true); }),
                new ToolStripMenuItem("退出 Codex", null, delegate { ControlApp(DesktopApp.Codex, false); }),
                new ToolStripSeparator(),
                new ToolStripMenuItem("启动 Antigravity", null, delegate { ControlApp(DesktopApp.Antigravity, true); }),
                new ToolStripMenuItem("退出 Antigravity", null, delegate { ControlApp(DesktopApp.Antigravity, false); }),
                new ToolStripMenuItem("设置 Antigravity 同步", null, delegate { AntigravitySetup(); }),
                new ToolStripSeparator(),
                new ToolStripMenuItem("停用桌宠", null, delegate { AnbyHub.PetModule.RequestStop(); })
            };
        }

        private async void ControlApp(DesktopApp app, bool launch)
        {
            if (disposed || !appActions.Add(app)) return;
            string name = DesktopApps.Name(app);
            try
            {
                if (launch)
                {
                    DesktopApps.Launch(app);
                    return;
                }
                string executable = app == DesktopApp.Antigravity ? DesktopApps.AntigravityExecutable() : null;
                var exit = await Task.Run(() => DesktopExit.Capture(app, executable));
                if (disposed) return;
                if (exit.Count == 0)
                {
                    ShowSystemNotice(1800, "安比桌宠", name + " 桌面端当前未运行。", ToolTipIcon.Info);
                    return;
                }
                if (app == DesktopApp.Codex &&
                    !ConfirmAppExit("退出 Codex 也会关闭本机的 ChatGPT 桌面端。要继续吗？", name))
                    return;
                Workbench.Cancel(app);
                int remaining = await Task.Run(() => exit.RequestClose());
                if (disposed) return;
                if (remaining != 0)
                {
                    if (!ConfirmAppExit(name + " 仍有 " + remaining + " 个所属进程在运行。强制结束会中断任务，并可能丢失未保存的内容。要继续吗？", name))
                        return;
                    remaining = await Task.Run(() => exit.ForceClose());
                }
                if (remaining == 0 && !disposed)
                    remaining = await Task.Run(() => DesktopExit.Capture(app, executable).Count);
                if (disposed) return;
                if (remaining == 0) ShowSystemNotice(1800, "安比桌宠", name + " 桌面端已退出。", ToolTipIcon.Info);
                else AppMessage(name + " 仍有 " + remaining + " 个所属进程在运行。", MessageBoxIcon.Warning);
            }
            catch (Exception error)
            {
                if (!disposed) AppMessage(name + " 操作失败。\n" + error.GetBaseException().Message, MessageBoxIcon.Warning);
            }
            finally
            {
                appActions.Remove(app);
                if (!disposed) Workbench.ProviderChanged();
            }
        }

        private bool ConfirmAppExit(string message, string app)
        {
            return MessageBox.Show(dashboard.Visible ? dashboard : null, message, "退出 " + app,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void AppMessage(string message, MessageBoxIcon icon)
        {
            MessageBox.Show(dashboard.Visible ? dashboard : null, message, "应用管理", MessageBoxButtons.OK, icon);
        }

        internal void ShowPanel()
        {
            ShowPanel(default(PetDisplays.Display));
        }

        private void ShowPanel(PetDisplays.Display display)
        {
            if (disposed) return;
            if (pet != null) pet.CloseQuotaHint();
            dashboard.Open(readings, display);
            Sample();
        }

        private Rectangle PetBounds()
        {
            return pet != null && pet.Visible && pet.IsHandleCreated
                ? PetDisplays.WindowBounds(pet.Handle) : Rectangle.Empty;
        }

        private void MonitorVisibilityChanged(object sender, EventArgs e)
        {
            if (disposed) return;
            bool petVisible = pet != null && pet.Visible;
            if (!petVisible) readings.Frames = null;
            nextFrames = 0;
            if (pet != null) pet.SetPanelOpen(dashboard.Visible);
            bool visible = dashboard.Visible || petVisible;
            if (monitoringVisible != visible)
            {
                monitoringVisible = visible;
                timer.Interval = visible ? OpenInterval : QuietInterval;
            }
            Workbench.Attach(this);
            UpdateFullscreenTimer();
        }

        private void UpdateFullscreenTimer()
        {
            if (disposed) return;
            fullscreenTimer.Enabled = dashboard.Visible || (pet != null && pet.Visible) ||
                (taskToast != null && taskToast.Visible);
            if (fullscreenTimer.Enabled) PlaceFullscreenWindows();
        }

        private void PlaceFullscreenWindows()
        {
            using (PetDisplays.PhysicalCoordinates.Enter())
            {
                var primary = PetDisplays.Primary();
                if (primary.Handle == IntPtr.Zero) return;
                bool fullscreen = PetDisplays.PrimaryIsFullscreen(primary, ownProcess);
                if (taskToast?.Visible == true && (fullscreen || Workbench.GameActive?.Invoke() == true))
                    HideReminders();
                var secondary = fullscreen ? PetDisplays.Secondary(primary) : new PetDisplays.Display();
                dashboard.PlaceForFullscreen(secondary);
                if (pet != null && pet.Visible)
                {
                    pet.SetFullscreenActive(fullscreen);
                    var occupied = secondary.Handle != IntPtr.Zero && dashboard.Visible
                        ? PetDisplays.WindowBounds(dashboard.Handle) : Rectangle.Empty;
                    if (!secondary.WorkArea.IntersectsWith(occupied)) occupied = Rectangle.Empty;
                    pet.PlaceForFullscreen(secondary, occupied);
                    if (!fullscreen || secondary.Handle != IntPtr.Zero) pet.RestoreIfCovered(ownProcess);
                }
                RepositionTaskToast();
            }
        }

        private void Sample()
        {
            if (disposed) return;
            long time = clock.ElapsedMilliseconds;
            var priorFrame = readings.Frames;
            bool refresh = time >= nextReadingRefresh;
            if (PetVisible && time >= nextFrames)
            {
                // The host owns game discovery and the single frame stream. Only renew while visible.
                nextFrames = time + 825;
                try { readings.Frames = AnbyHub.PetModule.FrameProvider?.Invoke(); }
                catch (Exception) { readings.Frames = null; }
            }
            Workbench.Attach(this);
            SampleResetAnnouncements();
            ShowNextResetNotice(time);
            if (refresh || PanelOpen || readings.Frames != priorFrame) UpdateUi();
        }

        private async void SampleResetAnnouncements()
        {
            if (resetAnnouncementPending || !quotaResetAnnouncements.BeginCheck(DateTimeOffset.UtcNow)) return;
            resetAnnouncementPending = true;
            QuotaResetAnnouncement[] announcements;
            try { announcements = await Task.Run(() => QuotaResetAnnouncements.Read()); }
            finally { resetAnnouncementPending = false; }
            if (disposed || announcements == null) return;
            quotaResetAnnouncements.Remember(announcements);
            QueueResetNotices(announcements, DateTimeOffset.UtcNow);
            ShowNextResetNotice(clock.ElapsedMilliseconds);
        }

        private void QueueResetNotices(QuotaResetAnnouncement[] announcements, DateTimeOffset now)
        {
            if (announcements == null) return;
            var cutoff = now - ResetAnnouncementAge;
            foreach (var item in announcements)
            {
                if (item.Time >= cutoff && item.Time <= now && !quotaResetAnnouncements.WasNotified(item) &&
                    !pendingResetNotices.Any(pending => pending.PostId == item.PostId))
                    pendingResetNotices.Enqueue(item);
            }
        }

        private void ShowNextResetNotice(long time)
        {
            if (time < nextResetNotice || pendingResetNotices.Count == 0) return;
            var item = pendingResetNotices.Dequeue();
            if (DateTimeOffset.UtcNow - item.Time > ResetAnnouncementAge) return;
            var text = item.DateLabel + " · " + item.Scope;
            if (item.Reason.Length != 0) text += "\n" + item.Reason;
            ShowSystemNotice(15000, item.Provider + " · " + item.Kind + "公告",
                text + "\n在安比面板「额度重置公告」查看 X 原帖", ToolTipIcon.Info, true);
            quotaResetAnnouncements.MarkNotified(item);
        }

        private void ShowSystemNotice(int timeout, string title, string text, ToolTipIcon type,
            bool resetAnnouncement = false)
        {
            resetNoticeActive = resetAnnouncement;
            nextResetNotice = clock.ElapsedMilliseconds + (resetAnnouncement ? 20000 : 10000);
            tray?.ShowBalloonTip(timeout, title, text, type);
        }

        private void PopulateResetAnnouncementMenu(ToolStripItemCollection menuItems)
        {
            foreach (var oldItem in menuItems.Cast<ToolStripItem>().ToArray())
            {
                menuItems.Remove(oldItem);
                oldItem.Dispose();
            }
            var announcements = quotaResetAnnouncements.Latest;
            if (announcements != null)
            {
                foreach (var provider in new[] { "Codex", "Antigravity" })
                {
                    foreach (var item in announcements.Where(entry => entry.Provider == provider).Take(3))
                        menuItems.Add(new ToolStripMenuItem(item.Provider + " · " + item.DateLabel + " · " + item.Kind,
                            null, delegate { OpenResetAnnouncement(item); }) { ToolTipText = item.Scope + " · " + item.Reason });
                }
            }
            if (menuItems.Count == 0)
                menuItems.Add(new ToolStripMenuItem(resetAnnouncementPending || !quotaResetAnnouncements.LastChecked.HasValue
                    ? "正在检查公开公告…" : announcements == null ? "上次检查未取得公告" : "暂无公告") { Enabled = false });
        }

        private void OpenResetAnnouncement(QuotaResetAnnouncement item)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(item.Post.AbsoluteUri) { UseShellExecute = true })) { }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                AppMessage("无法打开 X 原帖。\n" + item.Post.AbsoluteUri, MessageBoxIcon.Information);
            }
        }

        internal void HideReminders()
        {
            if (disposed) return;
            taskToast?.ClearContent();
        }

        internal void ApplyReminders(AiTaskWaiting[] waiting, ReminderNotice notice)
        {
            if (disposed) return;
            if (notice == null)
            {
                ShowTaskToast(Array.Empty<string>(), waiting);
                return;
            }
            string provider = notice.Group switch
            {
                "gemini" => "Gemini", "claude" => "Claude & GPT",
                _ => notice.Id == "codex" ? "Codex" : "反重力"
            };
            string window = notice.Period switch { "week" => "周", "5h" => "5 小时", _ => "" };
            string message = notice.Kind switch
            {
                "low" => window + "额度剩余不足 " + notice.Threshold + "%",
                "completed" => "任务已完成", "ended" => "任务已结束",
                "failed" => "任务失败", "interrupted" => "任务已中断", _ => ""
            };
            ShowTaskToast(new[] { provider + " " + message }, waiting);
            if (notice.Kind == "failed") pet?.NotifyTaskFailed();
            else if (notice.Kind is "completed" or "ended") pet?.NotifyTaskCompleted();
        }

        private void ShowTaskToast(string[] notices, AiTaskWaiting[] prompts)
        {
            if (notices.Length == 0 && prompts.Length == 0 && taskToast?.HasContent != true) return;
            var waiting = Array.ConvertAll(prompts, item => item.Text);
            using (PetDisplays.PhysicalCoordinates.Enter())
            {
                bool showByPet = pet != null && pet.Visible;
                var anchor = showByPet ? PetDisplays.WindowBounds(pet.Handle) : Rectangle.Empty;
                var display = anchor.IsEmpty ? PetDisplays.AtCursor() : PetDisplays.ForBounds(anchor);
                if (anchor.IsEmpty)
                {
                    var primary = PetDisplays.Primary();
                    if (display.Handle == primary.Handle && PetDisplays.PrimaryIsFullscreen(primary, ownProcess))
                    {
                        var secondary = PetDisplays.Secondary(primary);
                        if (secondary.Handle != IntPtr.Zero) display = secondary;
                    }
                }
                if (display.Handle == IntPtr.Zero) return;
                if (taskToast == null)
                {
                    taskToast = new AiTaskToast();
                    taskToast.Dismissed += delegate { Workbench.DismissPet(); };
                    taskToast.VisibleChanged += delegate { UpdateFullscreenTimer(); };
                }
                taskToast.Present(notices, waiting, display, anchor, showByPet ? pet.TaskNoticeObstacle : Rectangle.Empty);
            }
        }

        private void RepositionTaskToast()
        {
            if (disposed || taskToast == null || !taskToast.Visible) return;
            using (PetDisplays.PhysicalCoordinates.Enter())
            {
                bool showByPet = pet != null && pet.Visible;
                var anchor = showByPet ? PetDisplays.WindowBounds(pet.Handle) : Rectangle.Empty;
                var display = showByPet
                    ? PetDisplays.ForBounds(anchor)
                    : PetDisplays.ForBounds(PetDisplays.WindowBounds(taskToast.Handle));
                if (anchor.IsEmpty)
                {
                    var primary = PetDisplays.Primary();
                    if (display.Handle == primary.Handle && PetDisplays.PrimaryIsFullscreen(primary, ownProcess))
                    {
                        var secondary = PetDisplays.Secondary(primary);
                        if (secondary.Handle != IntPtr.Zero) display = secondary;
                    }
                }
                if (display.Handle == IntPtr.Zero) return;
                taskToast.Reposition(display, anchor, showByPet ? pet.TaskNoticeObstacle : Rectangle.Empty);
            }
        }

        internal void UpdateUi()
        {
            if (disposed) return;
            nextReadingRefresh = clock.ElapsedMilliseconds + QuietInterval;
            Workbench.CopyTo(readings);
            readings.StorageError = store.Error ?? readings.StorageError;
            if (dashboard.Visible) dashboard.UpdateReadings(readings);
            if (pet != null && pet.Visible) pet.UpdateReadings(readings);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                Workbench.Detach(this);
                timer.Dispose();
                fullscreenTimer.Dispose();
                dashboard.VisibleChanged -= MonitorVisibilityChanged;
                if (tray != null) tray.BalloonTipClicked -= OnNoticeClick;
                applicationMenu.Dispose();
                if (taskToast != null) taskToast.Dispose();
                if (pet != null)
                {
                    pet.VisibleChanged -= MonitorVisibilityChanged;
                    pet.Dispose();
                }
                dashboard.Dispose();
                petActionMenu.Dispose();
                panelAnnouncementMenu.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
