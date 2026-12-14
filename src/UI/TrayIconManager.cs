using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BreakReminder.Services;

namespace BreakReminder.UI
{
    public class TrayIconManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _webItem;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _breakNowItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _dndItem;
        private readonly ToolStripMenuItem _resetItem;
        private readonly ToolStripMenuItem _previewItem;
        private readonly ToolStripMenuItem _autoStartItem;
        private readonly ToolStripMenuItem _exitItem;
        private readonly string _webHostLabel;

        private bool _isEn;
        private Icon _currentIcon;
        private EngineState _lastIconState;
        private int _lastIconBucket;
        private bool _disposed;

        public event Action OpenWebConsoleRequested;
        public event Action OpenDashboardRequested;
        public event Action TakeBreakNowRequested;
        public event Action TogglePauseRequested;
        public event Action DndOneHourRequested;
        public event Action ResetCycleRequested;
        public event Action PreviewReminderRequested;
        public event Action<bool> AutoStartToggled;
        public event Action ExitRequested;

        public TrayIconManager(bool initialAutoStart, string webUrl, string initialLang)
        {
            _lastIconBucket = -1;
            _lastIconState = EngineState.Working;
            _isEn = string.Equals(initialLang, "en", StringComparison.OrdinalIgnoreCase);
            _webHostLabel = string.IsNullOrEmpty(webUrl) ? "127.0.0.1:8788" : webUrl.Replace("http://", "");

            _menu = new ContextMenuStrip();
            _menu.Font = new Font("Microsoft YaHei UI", 9.5f);

            _statusItem = new ToolStripMenuItem("BreakReminder");
            _statusItem.Enabled = false;
            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new ToolStripSeparator());

            _webItem = new ToolStripMenuItem();
            _webItem.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _webItem.Click += delegate { if (OpenWebConsoleRequested != null) OpenWebConsoleRequested(); };
            _menu.Items.Add(_webItem);

            _openItem = new ToolStripMenuItem();
            _openItem.Click += delegate { if (OpenDashboardRequested != null) OpenDashboardRequested(); };
            _menu.Items.Add(_openItem);

            _menu.Items.Add(new ToolStripSeparator());

            _breakNowItem = new ToolStripMenuItem();
            _breakNowItem.Click += delegate { if (TakeBreakNowRequested != null) TakeBreakNowRequested(); };
            _menu.Items.Add(_breakNowItem);

            _pauseItem = new ToolStripMenuItem();
            _pauseItem.Click += delegate { if (TogglePauseRequested != null) TogglePauseRequested(); };
            _menu.Items.Add(_pauseItem);

            _dndItem = new ToolStripMenuItem();
            _dndItem.Click += delegate { if (DndOneHourRequested != null) DndOneHourRequested(); };
            _menu.Items.Add(_dndItem);

            _resetItem = new ToolStripMenuItem();
            _resetItem.Click += delegate { if (ResetCycleRequested != null) ResetCycleRequested(); };
            _menu.Items.Add(_resetItem);

            _menu.Items.Add(new ToolStripSeparator());

            _previewItem = new ToolStripMenuItem();
            _previewItem.Click += delegate { if (PreviewReminderRequested != null) PreviewReminderRequested(); };
            _menu.Items.Add(_previewItem);

            _autoStartItem = new ToolStripMenuItem();
            _autoStartItem.CheckOnClick = true;
            _autoStartItem.Checked = initialAutoStart;
            _autoStartItem.Click += delegate
            {
                if (AutoStartToggled != null) AutoStartToggled(_autoStartItem.Checked);
            };
            _menu.Items.Add(_autoStartItem);

            _menu.Items.Add(new ToolStripSeparator());

            _exitItem = new ToolStripMenuItem();
            _exitItem.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            _menu.Items.Add(_exitItem);

            ApplyMenuLanguage();

            _notifyIcon = new NotifyIcon();
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.Visible = true;
            _notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (OpenDashboardRequested != null) OpenDashboardRequested();
                }
            };

            UpdateIcon(EngineState.Working, 0.0);
        }

        public void SetLanguage(string lang)
        {
            _isEn = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
            ApplyMenuLanguage();
        }

        private void ApplyMenuLanguage()
        {
            _webItem.Text = _isEn
                ? string.Format("Open Web Console ({0})", _webHostLabel)
                : string.Format("打开网页控制台 ({0})", _webHostLabel);
            _openItem.Text = _isEn ? "Open Desktop Dashboard" : "打开桌面主面板";
            _breakNowItem.Text = _isEn ? "Take a Break Now" : "立即开始休息";
            _dndItem.Text = _isEn ? "Do Not Disturb (1h)" : "免打扰 1 小时";
            _resetItem.Text = _isEn ? "Reset Current Cycle" : "重置本轮计时";
            _previewItem.Text = _isEn ? "Preview Reminder Popup" : "预览提醒弹窗";
            _autoStartItem.Text = _isEn ? "Launch at Startup" : "开机自动启动";
            _exitItem.Text = _isEn ? "Exit" : "退出程序";
        }

        public void SyncAutoStartChecked(bool enabled)
        {
            if (_disposed) return;
            _autoStartItem.Checked = enabled;
        }

        public void Update(EngineSnapshot snap)
        {
            if (_disposed || snap == null) return;

            string shortStatus;
            string tooltip;
            int breaksToday = snap.TodayStats != null ? snap.TodayStats.CompletedBreaks : 0;

            switch (snap.State)
            {
                case EngineState.Working:
                    shortStatus = _isEn
                        ? string.Format("Focusing · Break in {0}", Theme.FormatMmSs(snap.WorkRemainingSeconds))
                        : string.Format("工作中 · 距休息 {0}", Theme.FormatMmSs(snap.WorkRemainingSeconds));
                    tooltip = _isEn
                        ? string.Format("BreakReminder - Next break in {0}\nBreaks today: {1}", Theme.FormatMmSs(snap.WorkRemainingSeconds), breaksToday)
                        : string.Format("轻息 - 距下次休息 {0}\n今日已休息 {1} 次", Theme.FormatMmSs(snap.WorkRemainingSeconds), breaksToday);
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                case EngineState.Snoozing:
                    shortStatus = _isEn
                        ? string.Format("Snoozed · {0} left", Theme.FormatMmSs(snap.SnoozeRemainingSeconds))
                        : string.Format("已推迟 · 剩 {0}", Theme.FormatMmSs(snap.SnoozeRemainingSeconds));
                    tooltip = _isEn
                        ? string.Format("BreakReminder - Snoozed {0}\nBreaks today: {1}", Theme.FormatMmSs(snap.SnoozeRemainingSeconds), breaksToday)
                        : string.Format("轻息 - 推迟提醒剩余 {0}\n今日已休息 {1} 次", Theme.FormatMmSs(snap.SnoozeRemainingSeconds), breaksToday);
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                case EngineState.WaitingForReturn:
                    shortStatus = _isEn ? "Ready · Starts on return" : "已就绪 · 回来后开始";
                    tooltip = _isEn
                        ? string.Format("BreakReminder - Ready for next cycle\nBreaks today: {0}", breaksToday)
                        : string.Format("轻息 - 休息完毕，回到电脑自动开始\n今日已休息 {0} 次", breaksToday);
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                case EngineState.Resting:
                    shortStatus = _isEn
                        ? string.Format("Resting · {0} left", Theme.FormatMmSs(snap.RestRemainingSeconds))
                        : string.Format("休息中 · 剩余 {0}", Theme.FormatMmSs(snap.RestRemainingSeconds));
                    tooltip = _isEn
                        ? string.Format("BreakReminder - Resting {0}", Theme.FormatMmSs(snap.RestRemainingSeconds))
                        : string.Format("轻息 - 正在休息 {0}\n起来走走放松一下", Theme.FormatMmSs(snap.RestRemainingSeconds));
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                case EngineState.Reminding:
                    shortStatus = _isEn ? "Break Time!" : "到点啦 · 请起身休息";
                    tooltip = _isEn ? "BreakReminder - Time to stretch!" : "轻息 - 该起来走走啦！";
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                case EngineState.IdlePaused:
                    shortStatus = _isEn ? "Idle · Auto-paused" : "无操作 · 自动暂停中";
                    tooltip = _isEn
                        ? string.Format("BreakReminder - Idle paused\nBreaks today: {0}", breaksToday)
                        : string.Format("轻息 - 无操作已暂停\n今日已休息 {0} 次", breaksToday);
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                case EngineState.ManualPaused:
                    shortStatus = _isEn ? "Paused" : "已手动暂停";
                    tooltip = _isEn ? "BreakReminder - Paused" : "轻息 - 计时已手动暂停";
                    _pauseItem.Text = _isEn ? "Resume Timer" : "恢复计时";
                    break;
                case EngineState.TimedDnd:
                    shortStatus = _isEn
                        ? string.Format("DND · {0} left", Theme.FormatMmSs(snap.DndRemainingSeconds))
                        : string.Format("免打扰 · 剩 {0}", Theme.FormatMmSs(snap.DndRemainingSeconds));
                    tooltip = _isEn
                        ? string.Format("BreakReminder - DND {0}", Theme.FormatMmSs(snap.DndRemainingSeconds))
                        : string.Format("轻息 - 免打扰剩余 {0}", Theme.FormatMmSs(snap.DndRemainingSeconds));
                    _pauseItem.Text = _isEn ? "End DND" : "结束免打扰";
                    break;
                case EngineState.FullscreenDeferred:
                    shortStatus = _isEn ? "Fullscreen DND · Deferred" : "全屏免打扰 · 延后提醒";
                    tooltip = _isEn ? "BreakReminder - Fullscreen active" : "轻息 - 全屏使用中，退出后提醒";
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
                default:
                    shortStatus = _isEn ? "Locked · Paused" : "屏幕锁定 · 暂停中";
                    tooltip = _isEn ? "BreakReminder - Paused" : "轻息 - 暂停中";
                    _pauseItem.Text = _isEn ? "Pause Timer" : "暂停计时";
                    break;
            }

            _statusItem.Text = shortStatus;
            if (tooltip.Length > 62)
            {
                tooltip = tooltip.Substring(0, 62);
            }
            _notifyIcon.Text = tooltip;

            int bucket = (int)Math.Round(snap.ProgressRatio * 36.0);
            if (snap.State != _lastIconState || bucket != _lastIconBucket)
            {
                UpdateIcon(snap.State, snap.ProgressRatio);
                _lastIconState = snap.State;
                _lastIconBucket = bucket;
            }
        }

        public void ShowBalloon(string title, string text)
        {
            if (_disposed) return;
            try
            {
                _notifyIcon.ShowBalloonTip(3000, title, text, ToolTipIcon.Info);
            }
            catch { }
        }

        private void UpdateIcon(EngineState state, double progress)
        {
            Color bgA;
            Color bgB;

            switch (state)
            {
                case EngineState.Resting:
                    bgA = Color.FromArgb(255, 14, 165, 233);
                    bgB = Color.FromArgb(255, 16, 185, 129);
                    break;
                case EngineState.WaitingForReturn:
                    bgA = Color.FromArgb(255, 16, 185, 129);
                    bgB = Color.FromArgb(255, 20, 184, 166);
                    break;
                case EngineState.Snoozing:
                case EngineState.Reminding:
                case EngineState.FullscreenDeferred:
                    bgA = Color.FromArgb(255, 245, 158, 11);
                    bgB = Color.FromArgb(255, 249, 115, 22);
                    break;
                case EngineState.IdlePaused:
                case EngineState.ManualPaused:
                case EngineState.TimedDnd:
                case EngineState.LockPaused:
                    bgA = Color.FromArgb(255, 100, 116, 139);
                    bgB = Color.FromArgb(255, 71, 85, 105);
                    break;
                default:
                    bgA = Color.FromArgb(255, 99, 102, 241);
                    bgB = Color.FromArgb(255, 56, 189, 248);
                    break;
            }

            bool isPaused = state == EngineState.ManualPaused || state == EngineState.IdlePaused || state == EngineState.TimedDnd || state == EngineState.LockPaused;
            Icon newIcon = RenderTrayIcon(bgA, bgB, progress, isPaused);
            Icon oldIcon = _currentIcon;
            _currentIcon = newIcon;
            _notifyIcon.Icon = newIcon;

            if (oldIcon != null)
            {
                IntPtr h = oldIcon.Handle;
                oldIcon.Dispose();
                WindowsActivityProvider.DestroyIcon(h);
            }
        }

        private static Icon RenderTrayIcon(Color bgA, Color bgB, double progress, bool isPaused)
        {
            const int sz = 32;
            using (Bitmap bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                RectangleF outerRect = new RectangleF(1.5f, 1.5f, sz - 3f, sz - 3f);
                using (LinearGradientBrush bg = new LinearGradientBrush(outerRect, bgA, bgB, 45f))
                {
                    g.FillEllipse(bg, outerRect);
                }

                RectangleF ringRect = new RectangleF(5.5f, 5.5f, sz - 11f, sz - 11f);
                using (Pen trackPen = new Pen(Color.FromArgb(85, 255, 255, 255), 3.0f))
                {
                    g.DrawEllipse(trackPen, ringRect);
                }

                float sweep = (float)(Math.Max(0.0, Math.Min(1.0, progress)) * 360.0);
                if (sweep > 4f)
                {
                    using (Pen arcPen = new Pen(Color.White, 3.0f))
                    {
                        arcPen.StartCap = LineCap.Round;
                        arcPen.EndCap = LineCap.Round;
                        g.DrawArc(arcPen, ringRect, -90f, sweep);
                    }
                }

                if (isPaused)
                {
                    using (SolidBrush barBrush = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(barBrush, 12.0f, 11.5f, 2.8f, 9.0f);
                        g.FillRectangle(barBrush, 17.2f, 11.5f, 2.8f, 9.0f);
                    }
                }
                else
                {
                    using (SolidBrush dot = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(dot, 13.5f, 13.5f, 5.0f, 5.0f);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();

            if (_currentIcon != null)
            {
                IntPtr h = _currentIcon.Handle;
                _currentIcon.Dispose();
                WindowsActivityProvider.DestroyIcon(h);
                _currentIcon = null;
            }
        }
    }
}
