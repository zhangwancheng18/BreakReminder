using System;
using System.Collections.Generic;
using BreakReminder.Models;

namespace BreakReminder.Services
{
    public interface IClock
    {
        DateTime UtcNow { get; }
        DateTime LocalNow { get; }
    }

    public class SystemClock : IClock
    {
        public DateTime UtcNow { get { return DateTime.UtcNow; } }
        public DateTime LocalNow { get { return DateTime.Now; } }
    }

    public enum EngineState
    {
        Working,
        IdlePaused,
        LockPaused,
        ManualPaused,
        TimedDnd,
        FullscreenDeferred,
        Reminding,
        Resting
    }

    public class ActivityLogEntry
    {
        public string Time { get; set; }
        public string Level { get; set; }
        public string Message { get; set; }

        public ActivityLogEntry(string time, string level, string message)
        {
            Time = time;
            Level = level;
            Message = message;
        }
    }

    public class EngineSnapshot
    {
        public EngineState State { get; set; }
        public int WorkElapsedSeconds { get; set; }
        public int WorkTotalSeconds { get; set; }
        public int RestRemainingSeconds { get; set; }
        public int RestTotalSeconds { get; set; }
        public int DndRemainingSeconds { get; set; }
        public double CurrentIdleSeconds { get; set; }
        public string StatusMessage { get; set; }
        public DayRecord TodayStats { get; set; }

        public int WorkRemainingSeconds
        {
            get
            {
                int rem = WorkTotalSeconds - WorkElapsedSeconds;
                return rem < 0 ? 0 : rem;
            }
        }

        public double ProgressRatio
        {
            get
            {
                if (State == EngineState.Resting)
                {
                    if (RestTotalSeconds <= 0) return 1.0;
                    double done = (double)(RestTotalSeconds - RestRemainingSeconds) / RestTotalSeconds;
                    if (done < 0.0) return 0.0;
                    if (done > 1.0) return 1.0;
                    return done;
                }
                else
                {
                    if (WorkTotalSeconds <= 0) return 1.0;
                    double done = (double)WorkElapsedSeconds / WorkTotalSeconds;
                    if (done < 0.0) return 0.0;
                    if (done > 1.0) return 1.0;
                    return done;
                }
            }
        }
    }

    public class BreakEngine
    {
        private AppSettings _settings;
        private readonly StatsStore _stats;
        private readonly ISystemActivityProvider _activity;
        private readonly IClock _clock;
        private readonly bool _persistStats;
        private readonly List<ActivityLogEntry> _logs;

        private EngineState _state;
        private int _workElapsedSeconds;
        private int _restRemainingSeconds;
        private int _restTotalSeconds;
        private DateTime _dndUntilUtc;
        private DateTime _lockStartedUtc;
        private DateTime _lastTickUtc;
        private double _maxIdleDuringPause;
        private bool _idleAlreadyResetThisPause;
        private double _currentIdleSeconds;
        private string _statusMessage;
        private int _statsDirtySeconds;
        private HealthTip _currentTip;

        public event Action<EngineSnapshot> StateUpdated;
        public event Action<EngineSnapshot> ReminderTriggered;
        public event Action<EngineSnapshot> BreakCompleted;
        public event Action<EngineSnapshot> ReminderDismissed;

        public AppSettings Settings
        {
            get { return _settings; }
        }

        public StatsStore Stats
        {
            get { return _stats; }
        }

        public EngineState State
        {
            get { return _state; }
        }

        public HealthTip CurrentTip
        {
            get { return _currentTip; }
        }

        public BreakEngine(AppSettings settings, StatsStore stats, ISystemActivityProvider activity, IClock clock, bool persistStats)
        {
            _settings = settings != null ? settings.Clone() : new AppSettings();
            _settings.Normalize();
            _stats = stats != null ? stats : new StatsStore();
            _activity = activity != null ? activity : new WindowsActivityProvider();
            _clock = clock != null ? clock : new SystemClock();
            _persistStats = persistStats;
            _logs = new List<ActivityLogEntry>();

            _state = EngineState.Working;
            _workElapsedSeconds = 0;
            _restRemainingSeconds = 0;
            _restTotalSeconds = _settings.BreakMinutes * 60;
            _lastTickUtc = _clock.UtcNow;
            _statusMessage = "专注工作中";
            _currentTip = TipsProvider.GetNextTip();

            AddLog("INFO", string.Format("轻息引擎已启动：专注 {0} 分钟 / 休息 {1} 分钟 / 无操作 {2} 分钟暂停",
                _settings.WorkMinutes, _settings.BreakMinutes, _settings.IdlePauseMinutes));
        }

        public HealthTip RotateTip()
        {
            _currentTip = TipsProvider.GetNextTip();
            return _currentTip;
        }

        public List<ActivityLogEntry> GetRecentLogs()
        {
            return new List<ActivityLogEntry>(_logs);
        }

        public void AddLog(string level, string message)
        {
            string ts = _clock.LocalNow.ToString("HH:mm:ss");
            _logs.Add(new ActivityLogEntry(ts, level, message));
            if (_logs.Count > 80)
            {
                _logs.RemoveAt(0);
            }
        }

        public EngineSnapshot GetSnapshot()
        {
            EngineSnapshot snap = new EngineSnapshot();
            snap.State = _state;
            snap.WorkElapsedSeconds = _workElapsedSeconds;
            snap.WorkTotalSeconds = _settings.WorkMinutes * 60;
            snap.RestRemainingSeconds = _restRemainingSeconds;
            snap.RestTotalSeconds = _restTotalSeconds > 0 ? _restTotalSeconds : _settings.BreakMinutes * 60;
            snap.CurrentIdleSeconds = _currentIdleSeconds;
            snap.StatusMessage = _statusMessage;
            snap.TodayStats = _stats.GetOrCreateToday(_clock.LocalNow);

            if (_state == EngineState.TimedDnd)
            {
                int rem = (int)Math.Ceiling((_dndUntilUtc - _clock.UtcNow).TotalSeconds);
                snap.DndRemainingSeconds = rem > 0 ? rem : 0;
            }
            return snap;
        }

        public void UpdateSettings(AppSettings newSettings)
        {
            if (newSettings == null) return;
            _settings = newSettings.Clone();
            _settings.Normalize();

            int newWorkTotal = _settings.WorkMinutes * 60;
            if (_workElapsedSeconds > newWorkTotal && _state == EngineState.Working)
            {
                _workElapsedSeconds = newWorkTotal;
            }
            if (_state != EngineState.Resting)
            {
                _restTotalSeconds = _settings.BreakMinutes * 60;
            }
            AddLog("INFO", string.Format("配置已更新：专注 {0}m / 休息 {1}m / 暂停 {2}m / 重置 {3}m",
                _settings.WorkMinutes, _settings.BreakMinutes, _settings.IdlePauseMinutes, _settings.IdleResetMinutes));
            RaiseStateUpdated();
        }

        public void Tick()
        {
            DateTime nowUtc = _clock.UtcNow;
            double wallGap = (nowUtc - _lastTickUtc).TotalSeconds;
            _lastTickUtc = nowUtc;

            if (wallGap > 30.0)
            {
                HandleWallClockJump(wallGap);
            }

            _currentIdleSeconds = _activity.GetIdleSeconds();
            int workTotal = _settings.WorkMinutes * 60;
            int idlePauseThreshold = _settings.IdlePauseMinutes * 60;
            int idleResetThreshold = _settings.IdleResetMinutes * 60;

            switch (_state)
            {
                case EngineState.Working:
                {
                    if (idlePauseThreshold > 0 && _currentIdleSeconds >= idlePauseThreshold)
                    {
                        _state = EngineState.IdlePaused;
                        _maxIdleDuringPause = _currentIdleSeconds;
                        _idleAlreadyResetThisPause = false;
                        CheckIdleReset(idleResetThreshold);
                        _statusMessage = _idleAlreadyResetThisPause
                            ? "离开较久，已自动重置计时"
                            : string.Format("无操作满 {0} 分钟，已自动暂停", _settings.IdlePauseMinutes);
                        AddLog("WARN", _statusMessage);
                        RaiseStateUpdated();
                        return;
                    }

                    _workElapsedSeconds++;
                    DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                    today.ActiveWorkSeconds++;
                    _statsDirtySeconds++;
                    if (_persistStats && _statsDirtySeconds >= 60)
                    {
                        _statsDirtySeconds = 0;
                        _stats.Save();
                    }

                    if (_workElapsedSeconds >= workTotal)
                    {
                        if (_settings.FullscreenDnd && _activity.IsForegroundFullscreen())
                        {
                            _state = EngineState.FullscreenDeferred;
                            _statusMessage = "全屏免打扰中，退出全屏后提醒";
                            AddLog("INFO", _statusMessage);
                            RaiseStateUpdated();
                            return;
                        }

                        TriggerReminder();
                        return;
                    }

                    _statusMessage = "专注工作中";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.FullscreenDeferred:
                {
                    if (idlePauseThreshold > 0 && _currentIdleSeconds >= idlePauseThreshold)
                    {
                        _state = EngineState.IdlePaused;
                        _maxIdleDuringPause = _currentIdleSeconds;
                        _idleAlreadyResetThisPause = false;
                        CheckIdleReset(idleResetThreshold);
                        _statusMessage = "无操作已自动暂停";
                        RaiseStateUpdated();
                        return;
                    }

                    if (!_settings.FullscreenDnd || !_activity.IsForegroundFullscreen())
                    {
                        TriggerReminder();
                        return;
                    }

                    _statusMessage = "全屏免打扰中，退出全屏后提醒";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.IdlePaused:
                {
                    if (_currentIdleSeconds > _maxIdleDuringPause)
                    {
                        _maxIdleDuringPause = _currentIdleSeconds;
                    }

                    bool beforeReset = _idleAlreadyResetThisPause;
                    CheckIdleReset(idleResetThreshold);
                    if (!beforeReset && _idleAlreadyResetThisPause)
                    {
                        AddLog("INFO", string.Format("离开已满 {0} 分钟，自动重置本轮专注计时", _settings.IdleResetMinutes));
                    }

                    if (_currentIdleSeconds < 5.0)
                    {
                        _state = EngineState.Working;
                        _statusMessage = _idleAlreadyResetThisPause
                            ? "欢迎回来，已开启新一轮计时"
                            : "检测到操作，已恢复计时";
                        AddLog("INFO", _statusMessage);
                        _maxIdleDuringPause = 0;
                        _idleAlreadyResetThisPause = false;
                    }
                    else
                    {
                        _statusMessage = _idleAlreadyResetThisPause
                            ? "已充分休息，返回后重新开始计时"
                            : string.Format("无操作暂停中（已离开 {0} 分钟）", (int)(_currentIdleSeconds / 60));
                    }

                    RaiseStateUpdated();
                    break;
                }

                case EngineState.LockPaused:
                {
                    _statusMessage = "屏幕已锁定，计时暂停";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.ManualPaused:
                {
                    _statusMessage = "已手动暂停计时";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.TimedDnd:
                {
                    if (nowUtc >= _dndUntilUtc)
                    {
                        _state = EngineState.Working;
                        _statusMessage = "免打扰已结束，恢复计时";
                        AddLog("INFO", _statusMessage);
                    }
                    else
                    {
                        int remMin = (int)Math.Ceiling((_dndUntilUtc - nowUtc).TotalMinutes);
                        _statusMessage = string.Format("免打扰中（约剩 {0} 分钟）", remMin);
                    }
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.Reminding:
                {
                    int breakSec = _settings.BreakMinutes * 60;
                    if (_currentIdleSeconds >= breakSec)
                    {
                        DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                        today.CompletedBreaks++;
                        today.TotalRestSeconds += breakSec;
                        SaveStatsIfEnabled();

                        _workElapsedSeconds = 0;
                        _state = EngineState.IdlePaused;
                        _maxIdleDuringPause = _currentIdleSeconds;
                        _idleAlreadyResetThisPause = true;
                        _statusMessage = "检测到您已起身休息，本轮自动打卡完成";
                        AddLog("SUCCESS", string.Format("起身自动打卡完成（今日第 {0} 次休息）", today.CompletedBreaks));

                        RaiseReminderDismissed();
                        RaiseStateUpdated();
                        return;
                    }

                    _statusMessage = "该起来走走，放松一下啦";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.Resting:
                {
                    _restRemainingSeconds--;
                    DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                    today.TotalRestSeconds++;

                    if (_restRemainingSeconds <= 0)
                    {
                        _restRemainingSeconds = 0;
                        today.CompletedBreaks++;
                        SaveStatsIfEnabled();

                        _workElapsedSeconds = 0;
                        _state = EngineState.Working;
                        _statusMessage = "休息完成，开始新一轮专注！";
                        AddLog("SUCCESS", string.Format("休息完成！今日已打卡 {0} 次", today.CompletedBreaks));
                        RaiseBreakCompleted();
                        RaiseStateUpdated();
                        return;
                    }

                    _statusMessage = "正在休息中，离开屏幕走动一下吧";
                    RaiseStateUpdated();
                    break;
                }
            }
        }

        private void CheckIdleReset(int idleResetThreshold)
        {
            if (idleResetThreshold > 0 && !_idleAlreadyResetThisPause && _maxIdleDuringPause >= idleResetThreshold)
            {
                _workElapsedSeconds = 0;
                _idleAlreadyResetThisPause = true;
            }
        }

        private void HandleWallClockJump(double gapSeconds)
        {
            if (_state == EngineState.Resting)
            {
                _restRemainingSeconds -= (int)gapSeconds;
                if (_restRemainingSeconds < 0) _restRemainingSeconds = 0;
                return;
            }

            if (_settings.AutoResetOnLock && gapSeconds >= _settings.BreakMinutes * 60)
            {
                _workElapsedSeconds = 0;
                AddLog("INFO", string.Format("检测到休眠离开 {0} 分钟，已重置本轮计时", (int)(gapSeconds / 60)));
                if (_state == EngineState.Reminding || _state == EngineState.FullscreenDeferred)
                {
                    _state = EngineState.Working;
                    RaiseReminderDismissed();
                }
            }
        }

        private void TriggerReminder()
        {
            _currentTip = TipsProvider.GetNextTip();
            _state = EngineState.Reminding;
            _statusMessage = "该起来走走，放松一下啦";
            AddLog("WARN", "触发休息提醒弹窗");
            EngineSnapshot snap = GetSnapshot();
            Action<EngineSnapshot> handler = ReminderTriggered;
            if (handler != null) handler(snap);
            RaiseStateUpdated();
        }

        public void StartBreakNow()
        {
            _currentTip = TipsProvider.GetNextTip();
            _restTotalSeconds = _settings.BreakMinutes * 60;
            _restRemainingSeconds = _restTotalSeconds;
            _state = EngineState.Resting;
            _statusMessage = "正在休息中，离开屏幕走动一下吧";
            AddLog("INFO", string.Format("开始休息倒计时（{0} 分钟）", _settings.BreakMinutes));
            RaiseStateUpdated();
        }

        public void TriggerReminderPreview()
        {
            TriggerReminder();
        }

        public void Snooze()
        {
            DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
            today.SnoozeCount++;
            SaveStatsIfEnabled();

            int workTotal = _settings.WorkMinutes * 60;
            int snoozeSec = _settings.SnoozeMinutes * 60;
            int targetElapsed = workTotal - snoozeSec;
            _workElapsedSeconds = targetElapsed > 0 ? targetElapsed : 0;
            _state = EngineState.Working;
            _statusMessage = string.Format("已推迟 {0} 分钟后再次提醒", _settings.SnoozeMinutes);
            AddLog("WARN", _statusMessage);

            RaiseReminderDismissed();
            RaiseStateUpdated();
        }

        public void SkipBreak()
        {
            DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
            today.SkippedBreaks++;
            SaveStatsIfEnabled();

            _workElapsedSeconds = 0;
            _state = EngineState.Working;
            _statusMessage = "已跳过本次休息，开启新一轮计时";
            AddLog("WARN", _statusMessage);

            RaiseReminderDismissed();
            RaiseStateUpdated();
        }

        public void EndBreakEarly()
        {
            if (_state != EngineState.Resting) return;

            int elapsedRest = _restTotalSeconds - _restRemainingSeconds;
            DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
            if (elapsedRest >= Math.Max(30, _restTotalSeconds / 2))
            {
                today.CompletedBreaks++;
                AddLog("SUCCESS", string.Format("提前结束休息（已休 {0} 秒，计入今日第 {1} 次打卡）", elapsedRest, today.CompletedBreaks));
            }
            else
            {
                AddLog("WARN", string.Format("提前结束休息（仅休 {0} 秒，未计入打卡）", elapsedRest));
            }
            SaveStatsIfEnabled();

            _workElapsedSeconds = 0;
            _restRemainingSeconds = 0;
            _state = EngineState.Working;
            _statusMessage = "已结束休息，开始新一轮专注";

            RaiseReminderDismissed();
            RaiseStateUpdated();
        }

        public void ToggleManualPause()
        {
            if (_state == EngineState.ManualPaused || _state == EngineState.TimedDnd)
            {
                _state = EngineState.Working;
                _statusMessage = "已恢复计时";
                AddLog("INFO", "手动恢复专注计时");
            }
            else if (_state == EngineState.Working || _state == EngineState.IdlePaused || _state == EngineState.FullscreenDeferred)
            {
                _state = EngineState.ManualPaused;
                _statusMessage = "已手动暂停计时";
                AddLog("WARN", "已手动暂停计时");
            }
            RaiseStateUpdated();
        }

        public void EnableTimedDnd(int minutes)
        {
            if (minutes <= 0) return;
            if (_state == EngineState.Reminding || _state == EngineState.Resting)
            {
                RaiseReminderDismissed();
            }
            _dndUntilUtc = _clock.UtcNow.AddMinutes(minutes);
            _state = EngineState.TimedDnd;
            _statusMessage = string.Format("免打扰中（约剩 {0} 分钟）", minutes);
            AddLog("WARN", string.Format("开启免打扰模式（{0} 分钟）", minutes));
            RaiseStateUpdated();
        }

        public void ResetCycle()
        {
            if (_state == EngineState.Reminding || _state == EngineState.Resting)
            {
                RaiseReminderDismissed();
            }
            _workElapsedSeconds = 0;
            _restRemainingSeconds = 0;
            _state = EngineState.Working;
            _statusMessage = "已重置本轮工作计时";
            AddLog("INFO", _statusMessage);
            RaiseStateUpdated();
        }

        public void OnSessionLocked()
        {
            _lockStartedUtc = _clock.UtcNow;
            if (_state == EngineState.Reminding)
            {
                RaiseReminderDismissed();
            }
            if (_state != EngineState.ManualPaused && _state != EngineState.TimedDnd)
            {
                _state = EngineState.LockPaused;
                _statusMessage = "屏幕已锁定，计时暂停";
                AddLog("INFO", _statusMessage);
                RaiseStateUpdated();
            }
        }

        public void OnSessionUnlocked()
        {
            double lockedSeconds = (_clock.UtcNow - _lockStartedUtc).TotalSeconds;
            if (_state == EngineState.LockPaused)
            {
                if (_settings.AutoResetOnLock && lockedSeconds >= _settings.BreakMinutes * 60)
                {
                    _workElapsedSeconds = 0;
                    _statusMessage = "锁屏休息已满，重新开始计时";
                }
                else
                {
                    _statusMessage = "屏幕已解锁，继续计时";
                }
                _state = EngineState.Working;
                AddLog("INFO", _statusMessage);
                RaiseStateUpdated();
            }
        }

        public void FlushStats()
        {
            SaveStatsIfEnabled();
        }

        private void SaveStatsIfEnabled()
        {
            if (_persistStats)
            {
                _stats.Save();
            }
        }

        private void RaiseStateUpdated()
        {
            Action<EngineSnapshot> handler = StateUpdated;
            if (handler != null) handler(GetSnapshot());
        }

        private void RaiseBreakCompleted()
        {
            Action<EngineSnapshot> handler = BreakCompleted;
            if (handler != null) handler(GetSnapshot());
        }

        private void RaiseReminderDismissed()
        {
            Action<EngineSnapshot> handler = ReminderDismissed;
            if (handler != null) handler(GetSnapshot());
        }
    }
}
