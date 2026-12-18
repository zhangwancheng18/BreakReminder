using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using BreakReminder.Models;
using BreakReminder.Services;
using BreakReminder.UI;

[assembly: AssemblyTitle("轻息 BreakReminder")]
[assembly: AssemblyDescription("智能久坐与护眼定时休息提醒助手")]
[assembly: AssemblyProduct("BreakReminder")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace BreakReminder
{
    public class BreakReminderApp : Application
    {
        private const string MutexName = "Local\\BreakReminder_SingleInstance_Mutex_v1";
        private const string ShowEventName = "Local\\BreakReminder_ShowDashboard_Event_v1";

        private static Mutex _instanceMutex;
        private static EventWaitHandle _showEvent;

        private readonly bool _startMinimizedArg;
        private BreakEngine _engine;
        private WebServer _webServer;
        private TrayIconManager _tray;
        private DashboardWindow _dashboard;
        private ReminderWindow _reminder;
        private DispatcherTimer _tickTimer;
        private volatile bool _exiting;
        private bool _isSessionLocked;

        public BreakReminderApp(bool startMinimized)
        {
            _startMinimizedArg = startMinimized;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _instanceMutex = new Mutex(true, MutexName, out createdNew);

            if (!createdNew)
            {
                try
                {
                    EventWaitHandle existing = EventWaitHandle.OpenExisting(ShowEventName);
                    existing.Set();
                    existing.Dispose();
                }
                catch
                {
                    // Ignore
                }
                return;
            }

            bool minimized = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(args[i], "-m", StringComparison.OrdinalIgnoreCase))
                    {
                        minimized = true;
                    }
                }
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

            try
            {
                BreakReminderApp app = new BreakReminderApp(minimized);
                app.Run();
            }
            finally
            {
                if (_showEvent != null)
                {
                    _showEvent.Dispose();
                }
                if (_instanceMutex != null)
                {
                    try { _instanceMutex.ReleaseMutex(); } catch { }
                    _instanceMutex.Dispose();
                }
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppSettings settings = AppSettings.Load();
            settings.AutoStart = StartupManager.IsAutoStartEnabled();

            StatsStore stats = StatsStore.Load();
            _engine = new BreakEngine(settings, stats, new WindowsActivityProvider(), new SystemClock(), true);

            _webServer = new WebServer(
                HandleApiGetState,
                HandleApiAction,
                HandleApiSaveSettings,
                WebServer.SerializeAllTips);

            bool webOk = _webServer.Start(settings.WebPort);
            string webUrl = webOk ? _webServer.BaseUrl : string.Format("http://127.0.0.1:{0}", settings.WebPort);
            if (webOk)
            {
                _engine.AddLog("SUCCESS", "本地网页控制台已就绪：" + webUrl);
            }
            else
            {
                _engine.AddLog("WARN", "本地网页端口启动失败");
            }

            _tray = new TrayIconManager(settings.AutoStart, webUrl, settings.Language);
            _dashboard = new DashboardWindow(_engine, webUrl);
            _reminder = new ReminderWindow(settings.ThemeMode, settings.Language);

            WireEvents();
            StartSingleInstanceListener();

            _tickTimer = new DispatcherTimer();
            _tickTimer.Interval = TimeSpan.FromSeconds(1);
            _tickTimer.Tick += delegate { _engine.Tick(); };
            _tickTimer.Start();

            EngineSnapshot initial = _engine.GetSnapshot();
            _tray.Update(initial);
            _dashboard.UpdateView(initial);

            if (_startMinimizedArg || settings.StartMinimized)
            {
                _tray.ShowBalloon("轻息已启动", string.Format("每 {0} 分钟提醒休息 {1} 分钟 · 网页入口 {2}", settings.WorkMinutes, settings.BreakMinutes, webUrl));
            }
            else
            {
                _dashboard.ShowAndActivate();
            }
        }

        private string HandleApiGetState()
        {
            if (_exiting) return "{}";
            return (string)Dispatcher.Invoke(new Func<string>(delegate()
            {
                string url = _webServer != null ? _webServer.BaseUrl : "http://127.0.0.1:8788";
                return WebServer.SerializeStatePayload(_engine, url);
            }));
        }

        private string HandleApiAction(string body)
        {
            if (_exiting) return "{\"ok\":false}";
            return (string)Dispatcher.Invoke(new Func<string>(delegate()
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string action = "";
                try
                {
                    Dictionary<string, object> req = ser.Deserialize<Dictionary<string, object>>(body);
                    if (req != null && req.ContainsKey("action") && req["action"] != null)
                    {
                        action = req["action"].ToString();
                    }
                }
                catch { }

                string msg = "操作已执行";
                switch (action)
                {
                    case "break_now":
                        _engine.StartBreakNow();
                        msg = "已开始休息倒计时，起身活动一下吧";
                        break;
                    case "pause_toggle":
                        _engine.ToggleManualPause();
                        msg = (_engine.State == EngineState.Working || _engine.State == EngineState.Snoozing) ? "已恢复专注计时" : "已暂停计时";
                        break;
                    case "dnd_30":
                        _engine.EnableTimedDnd(30);
                        msg = "已开启免打扰 30 分钟";
                        break;
                    case "dnd_60":
                        _engine.EnableTimedDnd(60);
                        msg = "已开启免打扰 1 小时";
                        break;
                    case "reset":
                        _engine.ResetCycle();
                        msg = "已重置本轮工作计时";
                        break;
                    case "snooze":
                        _engine.Snooze();
                        msg = string.Format("已推迟 {0} 分钟提醒", _engine.Settings.SnoozeMinutes);
                        break;
                    case "skip":
                        _engine.SkipBreak();
                        msg = "已跳过本次休息";
                        break;
                    case "end_early":
                        _engine.EndBreakEarly();
                        msg = "已结束休息，开启新一轮专注";
                        break;
                    case "preview":
                        ShowReminderPreview();
                        msg = "已弹出提醒窗口预览（不影响当前计时）";
                        break;
                    case "test_sound":
                        SoundService.PlayReminderChime();
                        msg = "正在播放轻柔风铃音";
                        break;
                    case "next_tip":
                        _engine.RotateTip();
                        msg = "已切换一条健康建议";
                        break;
                    case "show_desktop":
                        _dashboard.ShowAndActivate();
                        msg = "已唤起桌面主面板";
                        break;
                }

                string stateJson = WebServer.SerializeStatePayload(_engine, _webServer.BaseUrl);
                return string.Format("{{\"ok\":true,\"message\":{0},\"state\":{1}}}", ser.Serialize(msg), stateJson);
            }));
        }

        private string HandleApiSaveSettings(string body)
        {
            if (_exiting) return "{\"ok\":false}";
            return (string)Dispatcher.Invoke(new Func<string>(delegate()
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                try
                {
                    Dictionary<string, object> req = ser.Deserialize<Dictionary<string, object>>(body);
                    if (req != null)
                    {
                        AppSettings s = _engine.Settings.Clone();
                        s.WorkMinutes = ReadInt(req, "workMinutes", s.WorkMinutes);
                        s.BreakMinutes = ReadInt(req, "breakMinutes", s.BreakMinutes);
                        s.IdlePauseMinutes = ReadInt(req, "idlePauseMinutes", s.IdlePauseMinutes);
                        s.IdleResetMinutes = ReadInt(req, "idleResetMinutes", s.IdleResetMinutes);
                        s.SnoozeMinutes = ReadInt(req, "snoozeMinutes", s.SnoozeMinutes);
                        s.WebPort = ReadInt(req, "webPort", s.WebPort);
                        s.SoundEnabled = ReadBool(req, "soundEnabled", s.SoundEnabled);
                        s.AutoStart = ReadBool(req, "autoStart", s.AutoStart);
                        s.AutoResetOnLock = ReadBool(req, "autoResetOnLock", s.AutoResetOnLock);
                        s.FullscreenDnd = ReadBool(req, "fullscreenDnd", s.FullscreenDnd);
                        s.StartMinimized = ReadBool(req, "startMinimized", s.StartMinimized);
                        if (req.ContainsKey("themeMode") && req["themeMode"] != null)
                        {
                            s.ThemeMode = req["themeMode"].ToString();
                        }
                        if (req.ContainsKey("language") && req["language"] != null)
                        {
                            s.Language = req["language"].ToString();
                        }
                        ApplyAndPersistSettings(s);
                    }
                }
                catch { }

                string stateJson = WebServer.SerializeStatePayload(_engine, _webServer.BaseUrl);
                return string.Format("{{\"ok\":true,\"state\":{0}}}", stateJson);
            }));
        }

        private void ApplyAndPersistSettings(AppSettings updated)
        {
            updated.Normalize();
            StartupManager.SetAutoStart(updated.AutoStart);
            updated.AutoStart = StartupManager.IsAutoStartEnabled();
            updated.Save();

            _engine.UpdateSettings(updated);
            _tray.SyncAutoStartChecked(updated.AutoStart);
            _tray.SetLanguage(updated.Language);
            _tray.Update(_engine.GetSnapshot());
            _dashboard.SetThemeMode(updated.ThemeMode);
            _dashboard.SetLanguage(updated.Language);
            _dashboard.LoadSettingsToForm(updated);
            _reminder.SetThemeMode(updated.ThemeMode);
            _reminder.SetLanguage(updated.Language);
        }

        private int GetFocusedMinutes(EngineSnapshot snap)
        {
            int elapsedMin = snap != null ? (snap.WorkElapsedSeconds / 60) : 0;
            return Math.Max(_engine.Settings.WorkMinutes, elapsedMin);
        }

        private void ShowReminderPreview()
        {
            if (_engine.Settings.SoundEnabled)
            {
                SoundService.PlayReminderChime();
            }
            _reminder.ShowPreview(_engine.Settings.WorkMinutes, _engine.Settings.BreakMinutes, _engine.Settings.SnoozeMinutes, TipsProvider.GetNextTip());
        }

        private void OpenWebConsole()
        {
            try
            {
                string url = _webServer != null && _webServer.IsRunning ? _webServer.BaseUrl : "http://127.0.0.1:8788";
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                // Ignore shell launch error
            }
        }

        private void WireEvents()
        {
            _engine.StateUpdated += delegate(EngineSnapshot snap)
            {
                _tray.Update(snap);
                if (_dashboard.IsVisible)
                {
                    _dashboard.UpdateView(snap);
                }
                if (snap.State == EngineState.Resting)
                {
                    _reminder.ShowResting(snap, _engine.CurrentTip);
                }
                else if (snap.State == EngineState.Reminding)
                {
                    _reminder.UpdateRemindingMinutes(GetFocusedMinutes(snap));
                }
                else
                {
                    _reminder.HideIfStale();
                }
            };

            _engine.ReminderTriggered += delegate(EngineSnapshot snap)
            {
                if (_engine.Settings.SoundEnabled)
                {
                    SoundService.PlayReminderChime();
                }
                _reminder.ShowReminder(GetFocusedMinutes(snap), _engine.Settings.BreakMinutes, _engine.Settings.SnoozeMinutes, _engine.CurrentTip);
            };

            _engine.ReminderRenudged += delegate(EngineSnapshot snap)
            {
                if (_engine.Settings.SoundEnabled)
                {
                    SoundService.PlayReminderChime();
                }
                _reminder.ShowReminder(GetFocusedMinutes(snap), _engine.Settings.BreakMinutes, _engine.Settings.SnoozeMinutes, _engine.CurrentTip);
            };

            _engine.BreakCompleted += delegate(EngineSnapshot snap)
            {
                if (_engine.Settings.SoundEnabled)
                {
                    SoundService.PlayCompleteChime();
                }
                int count = snap.TodayStats != null ? snap.TodayStats.CompletedBreaks : 1;
                _reminder.ShowBreakCompleted(count);
            };

            _engine.ReminderDismissed += delegate(EngineSnapshot snap)
            {
                _reminder.HideSmooth();
            };

            _reminder.StartBreakClicked += delegate { _engine.StartBreakNow(); };
            _reminder.SnoozeClicked += delegate { _engine.Snooze(); };
            _reminder.SkipClicked += delegate { _engine.SkipBreak(); };
            _reminder.EndBreakEarlyClicked += delegate { _engine.EndBreakEarly(); };

            _dashboard.SettingsSaved += delegate(AppSettings updated)
            {
                ApplyAndPersistSettings(updated);
            };
            _dashboard.ThemeToggled += delegate(string nextMode)
            {
                AppSettings s = _engine.Settings.Clone();
                s.ThemeMode = nextMode;
                ApplyAndPersistSettings(s);
            };
            _dashboard.LanguageToggled += delegate(string nextLang)
            {
                AppSettings s = _engine.Settings.Clone();
                s.Language = nextLang;
                ApplyAndPersistSettings(s);
            };
            _dashboard.PreviewReminderRequested += ShowReminderPreview;
            _dashboard.TestSoundRequested += delegate { SoundService.PlayReminderChime(); };
            _dashboard.OpenWebConsoleRequested += OpenWebConsole;

            _tray.OpenWebConsoleRequested += OpenWebConsole;
            _tray.OpenDashboardRequested += delegate { _dashboard.ShowAndActivate(); };
            _tray.TakeBreakNowRequested += delegate { _engine.StartBreakNow(); };
            _tray.TogglePauseRequested += delegate { _engine.ToggleManualPause(); };
            _tray.DndOneHourRequested += delegate { _engine.EnableTimedDnd(60); };
            _tray.ResetCycleRequested += delegate { _engine.ResetCycle(); };
            _tray.PreviewReminderRequested += ShowReminderPreview;
            _tray.AutoStartToggled += delegate(bool enable)
            {
                AppSettings s = _engine.Settings.Clone();
                s.AutoStart = enable;
                ApplyAndPersistSettings(s);
            };
            _tray.ExitRequested += ExitApp;

            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }

        private void StartSingleInstanceListener()
        {
            Thread listener = new Thread(delegate()
            {
                while (!_exiting)
                {
                    if (_showEvent.WaitOne(500))
                    {
                        if (_exiting) break;
                        Dispatcher.BeginInvoke(new Action(delegate()
                        {
                            if (!_exiting && _dashboard != null)
                            {
                                _dashboard.ShowAndActivate();
                            }
                        }));
                    }
                }
            });
            listener.IsBackground = true;
            listener.Start();
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_exiting || _engine == null) return;
                if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect)
                {
                    _isSessionLocked = true;
                    _engine.OnSessionLocked();
                }
                else if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect)
                {
                    _isSessionLocked = false;
                    _engine.OnSessionUnlocked();
                }
            }));
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_exiting || _engine == null) return;
                if (e.Mode == PowerModes.Suspend)
                {
                    _engine.OnSessionLocked();
                }
                else if (e.Mode == PowerModes.Resume)
                {
                    // Do not unlock prematurely while Windows lock screen is still up
                    if (!_isSessionLocked)
                    {
                        _engine.OnSessionUnlocked();
                    }
                }
            }));
        }

        private void ExitApp()
        {
            _exiting = true;
            if (_tickTimer != null) _tickTimer.Stop();

            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;

            if (_webServer != null) _webServer.Dispose();
            if (_engine != null) _engine.FlushStats();
            if (_tray != null) _tray.Dispose();
            if (_reminder != null)
            {
                try { _reminder.Close(); } catch { }
            }
            if (_dashboard != null)
            {
                try { _dashboard.ForceClose(); } catch { }
            }

            Shutdown();
        }

        private static int ReadInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (!d.ContainsKey(key) || d[key] == null) return fallback;
            int v;
            return int.TryParse(d[key].ToString(), out v) ? v : fallback;
        }

        private static bool ReadBool(Dictionary<string, object> d, string key, bool fallback)
        {
            if (!d.ContainsKey(key) || d[key] == null) return fallback;
            bool v;
            return bool.TryParse(d[key].ToString(), out v) ? v : fallback;
        }
    }
}
