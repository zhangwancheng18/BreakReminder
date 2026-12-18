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
        Snoozing,
        WaitingForReturn,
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
        public int SnoozeRemainingSeconds { get; set; }
        public int SnoozeTotalSeconds { get; set; }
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
                if (State == EngineState.Snoozing)
                {
                    return SnoozeRemainingSeconds < 0 ? 0 : SnoozeRemainingSeconds;
                }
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
                    return Clamp01(done);
                }
                if (State == EngineState.Snoozing)
                {
                    if (SnoozeTotalSeconds <= 0) return 1.0;
                    double done = (double)(SnoozeTotalSeconds - SnoozeRemainingSeconds) / SnoozeTotalSeconds;
                    return Clamp01(done);
                }
                if (State == EngineState.WaitingForReturn)
                {
                    return 0.0;
                }
                if (WorkTotalSeconds <= 0) return 1.0;
                return Clamp01((double)WorkElapsedSeconds / WorkTotalSeconds);
            }
        }

        private static double Clamp01(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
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
        private EngineState _stateBeforePause;
        private int _workElapsedSeconds;
        private int _activeSecondsThisStretch;
        private int _uncreditedIdleTicks;
        private int _snoozeRemainingSeconds;
        private int _snoozeTotalSeconds;
        private int _restRemainingSeconds;
        private int _restTotalSeconds;
        private int _remindingActiveSeconds;
        private bool _lockedWhileResting;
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
        public event Action<EngineSnapshot> ReminderRenudged;
        public event Action<EngineSnapshot> BreakCompleted;
        public event Action<EngineSnapshot> ReminderDismissed;

        public AppSettings Settings { get { return _settings; } }
        public StatsStore Stats { get { return _stats; } }
        public EngineState State { get { return _state; } }
        public HealthTip CurrentTip { get { return _currentTip; } }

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
            _stateBeforePause = EngineState.Working;
            _workElapsedSeconds = 0;
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _snoozeRemainingSeconds = 0;
            _snoozeTotalSeconds = _settings.SnoozeMinutes * 60;
            _restRemainingSeconds = 0;
            _restTotalSeconds = _settings.BreakMinutes * 60;
            _remindingActiveSeconds = 0;
            _lockedWhileResting = false;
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
            snap.SnoozeRemainingSeconds = _snoozeRemainingSeconds;
            snap.SnoozeTotalSeconds = _snoozeTotalSeconds > 0 ? _snoozeTotalSeconds : _settings.SnoozeMinutes * 60;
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
            AppSettings old = _settings;
            AppSettings normalized = newSettings.Clone();
            normalized.Normalize();

            bool timingChanged =
                old.WorkMinutes != normalized.WorkMinutes ||
                old.BreakMinutes != normalized.BreakMinutes ||
                old.IdlePauseMinutes != normalized.IdlePauseMinutes ||
                old.IdleResetMinutes != normalized.IdleResetMinutes ||
                old.SnoozeMinutes != normalized.SnoozeMinutes;

            bool behaviorChanged =
                old.SoundEnabled != normalized.SoundEnabled ||
                old.AutoStart != normalized.AutoStart ||
                old.AutoResetOnLock != normalized.AutoResetOnLock ||
                old.FullscreenDnd != normalized.FullscreenDnd ||
                old.StartMinimized != normalized.StartMinimized;

            _settings = normalized;

            int newWorkTotal = _settings.WorkMinutes * 60;
            if (_workElapsedSeconds > newWorkTotal && _state == EngineState.Working)
            {
                _workElapsedSeconds = newWorkTotal;
            }
            if (_state != EngineState.Resting)
            {
                _restTotalSeconds = _settings.BreakMinutes * 60;
            }
            if (_state != EngineState.Snoozing)
            {
                _snoozeTotalSeconds = _settings.SnoozeMinutes * 60;
            }

            // Only emit settings-changed log when timer/behavior actually changed (silent on theme/language toggle)
            if (timingChanged)
            {
                AddLog("INFO", string.Format("周期已更新：专注 {0}m / 休息 {1}m / 暂停 {2}m / 重置 {3}m",
                    _settings.WorkMinutes, _settings.BreakMinutes, _settings.IdlePauseMinutes, _settings.IdleResetMinutes));
            }
            else if (behaviorChanged)
            {
                AddLog("INFO", "提醒偏好设置已更新");
            }

            RaiseStateUpdated();
        }

        public void Tick()
        {
            DateTime nowUtc = _clock.UtcNow;
            double wallGap = (nowUtc - _lastTickUtc).TotalSeconds;
            _lastTickUtc = nowUtc;

            if (wallGap > 30.0)
            {
                if (HandleWallClockJump(wallGap))
                {
                    return;
                }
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
                        EnterIdlePaused(EngineState.Working, idlePauseThreshold, idleResetThreshold, workTotal);
                        return;
                    }
                    if (idlePauseThreshold == 0 && idleResetThreshold > 0 && _currentIdleSeconds >= idleResetThreshold)
                    {
                        EnterIdlePaused(EngineState.Working, 0, idleResetThreshold, workTotal);
                        return;
                    }

                    _workElapsedSeconds++;
                    _activeSecondsThisStretch++;
                    if (_currentIdleSeconds < 1.0)
                    {
                        _uncreditedIdleTicks = 0;
                    }
                    else
                    {
                        _uncreditedIdleTicks++;
                    }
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

                case EngineState.Snoozing:
                {
                    if (idlePauseThreshold > 0 && _currentIdleSeconds >= idlePauseThreshold)
                    {
                        EnterIdlePaused(EngineState.Snoozing, idlePauseThreshold, idleResetThreshold, workTotal);
                        return;
                    }
                    if (idlePauseThreshold == 0 && idleResetThreshold > 0 && _currentIdleSeconds >= idleResetThreshold)
                    {
                        EnterIdlePaused(EngineState.Snoozing, 0, idleResetThreshold, workTotal);
                        return;
                    }

                    _snoozeRemainingSeconds--;
                    _workElapsedSeconds++;
                    _activeSecondsThisStretch++;
                    if (_currentIdleSeconds < 1.0)
                    {
                        _uncreditedIdleTicks = 0;
                    }
                    else
                    {
                        _uncreditedIdleTicks++;
                    }
                    DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                    today.ActiveWorkSeconds++;
                    _statsDirtySeconds++;
                    if (_persistStats && _statsDirtySeconds >= 60)
                    {
                        _statsDirtySeconds = 0;
                        _stats.Save();
                    }

                    if (_snoozeRemainingSeconds <= 0)
                    {
                        _snoozeRemainingSeconds = 0;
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

                    _statusMessage = "专注工作中（已推迟休息）";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.WaitingForReturn:
                {
                    // Stay cleanly ready at 00:00 until user actually returns and touches keyboard/mouse
                    if (_currentIdleSeconds < 3.0)
                    {
                        _workElapsedSeconds = 0;
                        _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
                        _state = EngineState.Working;
                        _statusMessage = "欢迎回来，已开启新一轮专注";
                        AddLog("INFO", _statusMessage);
                    }
                    else
                    {
                        _statusMessage = "已就绪，回到电脑后自动开始新一轮计时";
                    }
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.FullscreenDeferred:
                {
                    if (idlePauseThreshold > 0 && _currentIdleSeconds >= idlePauseThreshold)
                    {
                        EnterIdlePaused(EngineState.Working, idlePauseThreshold, idleResetThreshold, workTotal);
                        return;
                    }

                    if (!_settings.FullscreenDnd || !_activity.IsForegroundFullscreen())
                    {
                        TriggerReminder();
                        return;
                    }

                    if (_currentIdleSeconds < 5.0)
                    {
                        _workElapsedSeconds++;
                        DayRecord todayFs = _stats.GetOrCreateToday(_clock.LocalNow);
                        todayFs.ActiveWorkSeconds++;
                        _statsDirtySeconds++;
                        if (_persistStats && _statsDirtySeconds >= 60)
                        {
                            _statsDirtySeconds = 0;
                            _stats.Save();
                        }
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
                    CheckIdleReset(idleResetThreshold, workTotal);
                    if (!beforeReset && _idleAlreadyResetThisPause)
                    {
                        // Reset already logged inside CheckIdleReset
                    }

                    if (_currentIdleSeconds < 3.0)
                    {
                        _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
                        if (_idleAlreadyResetThisPause)
                        {
                            _state = EngineState.Working;
                            _statusMessage = "欢迎回来，已开启新一轮计时";
                        }
                        else
                        {
                            _state = (_stateBeforePause == EngineState.Snoozing && _snoozeRemainingSeconds > 0)
                                ? EngineState.Snoozing
                                : EngineState.Working;
                            _statusMessage = "检测到操作，已恢复计时";
                        }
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
                        _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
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
                        _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
                        _snoozeRemainingSeconds = 0;
                        _remindingActiveSeconds = 0;
                        _state = EngineState.WaitingForReturn;
                        _statusMessage = "检测到您已起身休息，本轮自动打卡完成";
                        AddLog("SUCCESS", string.Format("起身自动打卡完成（今日第 {0} 次休息）", today.CompletedBreaks));

                        RaiseReminderDismissed();
                        RaiseStateUpdated();
                        return;
                    }

                    // Count active computer use while popup is waiting for user action
                    if (_currentIdleSeconds < 5.0)
                    {
                        _workElapsedSeconds++;
                        DayRecord todayAct = _stats.GetOrCreateToday(_clock.LocalNow);
                        todayAct.ActiveWorkSeconds++;
                        _statsDirtySeconds++;
                        if (_persistStats && _statsDirtySeconds >= 60)
                        {
                            _statsDirtySeconds = 0;
                            _stats.Save();
                        }
                    }

                    // Gentle re-nudge if user keeps working actively without handling popup
                    if (_currentIdleSeconds < 30.0)
                    {
                        _remindingActiveSeconds++;
                        int renudgeInterval = Math.Max(60, _settings.SnoozeMinutes * 60);
                        if (_remindingActiveSeconds >= renudgeInterval)
                        {
                            _remindingActiveSeconds = 0;
                            AddLog("WARN", "提醒弹窗长时间未处理，再次轻声提醒");
                            Action<EngineSnapshot> rn = ReminderRenudged;
                            if (rn != null) rn(GetSnapshot());
                        }
                    }

                    _statusMessage = "该起来走走，放松一下啦";
                    RaiseStateUpdated();
                    break;
                }

                case EngineState.Resting:
                {
                    // While screen is locked during rest, wall clock advances rest when unlocked
                    if (_lockedWhileResting)
                    {
                        _statusMessage = "锁屏休息中...";
                        RaiseStateUpdated();
                        break;
                    }

                    _restRemainingSeconds--;
                    DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                    today.TotalRestSeconds++;

                    if (_restRemainingSeconds <= 0)
                    {
                        CompleteBreakInternal(today);
                        return;
                    }

                    _statusMessage = "正在休息中，离开屏幕走动一下吧";
                    RaiseStateUpdated();
                    break;
                }
            }
        }

        private void EnterIdlePaused(EngineState previousState, int idlePauseThreshold, int idleResetThreshold, int workTotal)
        {
            // Back-correct the exact idle ticks that were counted as active work before reaching threshold
            int rollback = Math.Min(_uncreditedIdleTicks, _activeSecondsThisStretch);
            _uncreditedIdleTicks = 0;
            if (rollback > 0)
            {
                if (previousState == EngineState.Working)
                {
                    int wSub = Math.Min(rollback, _workElapsedSeconds);
                    _workElapsedSeconds -= wSub;
                }
                else if (previousState == EngineState.Snoozing)
                {
                    int wSub = Math.Min(rollback, _workElapsedSeconds);
                    _workElapsedSeconds -= wSub;
                    _snoozeRemainingSeconds = Math.Min(_snoozeTotalSeconds, _snoozeRemainingSeconds + rollback);
                }

                DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                int aSub = Math.Min(rollback, today.ActiveWorkSeconds);
                today.ActiveWorkSeconds -= aSub;
                _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            }

            _stateBeforePause = previousState;
            _state = EngineState.IdlePaused;
            _maxIdleDuringPause = _currentIdleSeconds;
            _idleAlreadyResetThisPause = false;

            bool hadProgress = (_workElapsedSeconds > 0 || (previousState == EngineState.Snoozing && _snoozeRemainingSeconds > 0));
            if (hadProgress)
            {
                CheckIdleReset(idleResetThreshold, workTotal);
            }
            else
            {
                // Nothing to reset; transition cleanly to WaitingForReturn instead of cluttering logs
                _state = EngineState.WaitingForReturn;
                _statusMessage = "已就绪，回到电脑后自动开始新一轮计时";
                RaiseStateUpdated();
                return;
            }

            if (!_idleAlreadyResetThisPause)
            {
                _statusMessage = string.Format("无操作满 {0} 分钟，已暂停并回滚无效计时", _settings.IdlePauseMinutes);
                AddLog("WARN", _statusMessage);
            }
            RaiseStateUpdated();
        }

        private void CompleteBreakInternal(DayRecord today)
        {
            _restRemainingSeconds = 0;
            _lockedWhileResting = false;
            today.CompletedBreaks++;
            SaveStatsIfEnabled();

            _workElapsedSeconds = 0;
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _snoozeRemainingSeconds = 0;
            _remindingActiveSeconds = 0;

            // If user is still away from keyboard/mouse when break ends, wait for return instead of instant idle pause!
            if (_currentIdleSeconds >= 3.0)
            {
                _state = EngineState.WaitingForReturn;
                _statusMessage = "休息完成！回到电脑后自动开启新一轮专注";
            }
            else
            {
                _state = EngineState.Working;
                _statusMessage = "休息完成，开始新一轮专注！";
            }

            AddLog("SUCCESS", string.Format("休息完成！今日已打卡 {0} 次", today.CompletedBreaks));
            RaiseBreakCompleted();
            RaiseStateUpdated();
        }

        private void CheckIdleReset(int idleResetThreshold, int workTotal)
        {
            if (idleResetThreshold <= 0 || _idleAlreadyResetThisPause) return;
            if (_maxIdleDuringPause < idleResetThreshold) return;

            bool hadWork = (_workElapsedSeconds > 0 || _stateBeforePause == EngineState.Snoozing);
            if (!hadWork)
            {
                _idleAlreadyResetThisPause = true;
                return;
            }

            int breakSec = _settings.BreakMinutes * 60;
            bool qualifyNaturalBreak = (_workElapsedSeconds >= workTotal / 2 || _stateBeforePause == EngineState.Snoozing)
                                       && _maxIdleDuringPause >= breakSec;

            if (qualifyNaturalBreak)
            {
                DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                today.CompletedBreaks++;
                today.TotalRestSeconds += breakSec;
                SaveStatsIfEnabled();
                _statusMessage = string.Format("离开满 {0} 分钟，已计入自然休息并重置计时", _settings.IdleResetMinutes);
                AddLog("SUCCESS", string.Format("离开满 {0} 分钟，自动计入自然休息（今日第 {1} 次）并重置计时", _settings.IdleResetMinutes, today.CompletedBreaks));
            }
            else
            {
                _statusMessage = string.Format("离开满 {0} 分钟，已自动重置本轮计时", _settings.IdleResetMinutes);
                AddLog("INFO", _statusMessage);
            }

            _workElapsedSeconds = 0;
            _snoozeRemainingSeconds = 0;
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _idleAlreadyResetThisPause = true;
        }

        private bool HandleWallClockJump(double gapSeconds)
        {
            // When already locked, let OnSessionUnlocked compute the full locked duration cleanly (prevents double credit)
            if (_state == EngineState.LockPaused || _lockedWhileResting)
            {
                return false;
            }

            if (_state == EngineState.Resting)
            {
                int restCredit = Math.Min(_restRemainingSeconds, (int)gapSeconds);
                _restRemainingSeconds -= (int)gapSeconds;
                DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                if (restCredit > 0) today.TotalRestSeconds += restCredit;
                if (_restRemainingSeconds <= 0)
                {
                    _currentIdleSeconds = 0; // Just woke up
                    CompleteBreakInternal(today);
                    return true;
                }
                return false;
            }

            if (_settings.AutoResetOnLock && gapSeconds >= _settings.BreakMinutes * 60)
            {
                bool didChange = false;
                if (_workElapsedSeconds > 0 || _state == EngineState.Reminding || _state == EngineState.Snoozing)
                {
                    int workTotal = _settings.WorkMinutes * 60;
                    if (_workElapsedSeconds >= workTotal / 2 || _state == EngineState.Reminding || _state == EngineState.Snoozing)
                    {
                        DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                        today.CompletedBreaks++;
                        today.TotalRestSeconds += _settings.BreakMinutes * 60;
                        SaveStatsIfEnabled();
                    }
                    _workElapsedSeconds = 0;
                    _snoozeRemainingSeconds = 0;
                    _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
                    AddLog("INFO", string.Format("检测到休眠离开 {0} 分钟，已重置本轮计时", (int)(gapSeconds / 60)));
                    didChange = true;
                }
                if (_state == EngineState.Reminding || _state == EngineState.FullscreenDeferred || _state == EngineState.Snoozing)
                {
                    _state = EngineState.Working;
                    RaiseReminderDismissed();
                    didChange = true;
                }
                if (didChange)
                {
                    RaiseStateUpdated();
                    return true;
                }
            }
            return false;
        }

        private void TriggerReminder()
        {
            _currentTip = TipsProvider.GetNextTip();
            _state = EngineState.Reminding;
            _remindingActiveSeconds = 0;
            _statusMessage = "该起来走走，放松一下啦";
            AddLog("WARN", "触发休息提醒弹窗");
            EngineSnapshot snap = GetSnapshot();
            Action<EngineSnapshot> handler = ReminderTriggered;
            if (handler != null) handler(snap);
            RaiseStateUpdated();
        }

        public void StartBreakNow()
        {
            if (_state == EngineState.Resting) return;

            _currentTip = TipsProvider.GetNextTip();
            _workElapsedSeconds = 0;
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _snoozeRemainingSeconds = 0;
            _remindingActiveSeconds = 0;
            _lockedWhileResting = false;
            _restTotalSeconds = _settings.BreakMinutes * 60;
            _restRemainingSeconds = _restTotalSeconds;
            _state = EngineState.Resting;
            _statusMessage = "正在休息中，离开屏幕走动一下吧";
            AddLog("INFO", string.Format("开始休息倒计时（{0} 分钟）", _settings.BreakMinutes));
            RaiseStateUpdated();
        }

        public void Snooze()
        {
            if (_state != EngineState.Reminding && _state != EngineState.FullscreenDeferred) return;

            DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
            today.SnoozeCount++;
            SaveStatsIfEnabled();

            _snoozeTotalSeconds = _settings.SnoozeMinutes * 60;
            _snoozeRemainingSeconds = _snoozeTotalSeconds;
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _remindingActiveSeconds = 0;
            _state = EngineState.Snoozing;
            _statusMessage = string.Format("已推迟 {0} 分钟后再次提醒", _settings.SnoozeMinutes);
            AddLog("WARN", _statusMessage);

            RaiseReminderDismissed();
            RaiseStateUpdated();
        }

        public void SkipBreak()
        {
            if (_state != EngineState.Reminding && _state != EngineState.Snoozing && _state != EngineState.FullscreenDeferred) return;

            DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
            today.SkippedBreaks++;
            SaveStatsIfEnabled();

            _workElapsedSeconds = 0;
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _snoozeRemainingSeconds = 0;
            _remindingActiveSeconds = 0;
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
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _restRemainingSeconds = 0;
            _lockedWhileResting = false;
            _state = EngineState.Working;
            _statusMessage = "已结束休息，开始新一轮专注";

            RaiseReminderDismissed();
            RaiseStateUpdated();
        }

        public void ToggleManualPause()
        {
            if (_state == EngineState.ManualPaused || _state == EngineState.TimedDnd)
            {
                _state = (_stateBeforePause == EngineState.Snoozing && _snoozeRemainingSeconds > 0)
                    ? EngineState.Snoozing
                    : EngineState.Working;
                _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
                _statusMessage = "已恢复计时";
                AddLog("INFO", "手动恢复专注计时");
            }
            else if (_state == EngineState.Working || _state == EngineState.Snoozing ||
                     _state == EngineState.IdlePaused || _state == EngineState.FullscreenDeferred ||
                     _state == EngineState.WaitingForReturn)
            {
                _stateBeforePause = _state;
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
            _stateBeforePause = EngineState.Working;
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
            _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;
            _snoozeRemainingSeconds = 0;
            _restRemainingSeconds = 0;
            _remindingActiveSeconds = 0;
            _lockedWhileResting = false;
            _state = EngineState.Working;
            _statusMessage = "已重置本轮工作计时";
            AddLog("INFO", _statusMessage);
            RaiseStateUpdated();
        }

        public void OnSessionLocked()
        {
            // Idempotent: if already locked (e.g., Win+L followed by Windows Sleep), preserve original lock timestamp
            if (_state == EngineState.LockPaused || (_state == EngineState.Resting && _lockedWhileResting))
            {
                return;
            }

            _lockStartedUtc = _clock.UtcNow;

            // Keep Resting alive across Win+L lock! Users naturally lock their PC before walking away for a break.
            if (_state == EngineState.Resting)
            {
                _lockedWhileResting = true;
                AddLog("INFO", "休息期间锁屏，休息倒计时继续进行");
                RaiseStateUpdated();
                return;
            }

            if (_state == EngineState.Reminding)
            {
                RaiseReminderDismissed();
                _stateBeforePause = EngineState.Reminding;
                _state = EngineState.LockPaused;
                _statusMessage = "屏幕已锁定，离开满休息时长将自动打卡";
                AddLog("INFO", "提醒期间锁屏，计时暂停");
                RaiseStateUpdated();
                return;
            }

            if (_state == EngineState.Working || _state == EngineState.Snoozing ||
                _state == EngineState.IdlePaused || _state == EngineState.FullscreenDeferred)
            {
                _stateBeforePause = _state;
                _state = EngineState.LockPaused;
                _statusMessage = "屏幕已锁定，计时暂停";
                AddLog("INFO", _statusMessage);
                RaiseStateUpdated();
            }
        }

        public void OnSessionUnlocked()
        {
            double lockedSeconds = Math.Max(0.0, (_clock.UtcNow - _lockStartedUtc).TotalSeconds);

            if (_state == EngineState.Resting && _lockedWhileResting)
            {
                _lockedWhileResting = false;
                int credit = Math.Min(_restRemainingSeconds, (int)Math.Floor(lockedSeconds));
                DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                if (credit > 0) today.TotalRestSeconds += credit;

                _restRemainingSeconds -= (int)Math.Floor(lockedSeconds);
                if (_restRemainingSeconds <= 0)
                {
                    _currentIdleSeconds = 0; // User just unlocked
                    CompleteBreakInternal(today);
                }
                else
                {
                    _statusMessage = "已解锁，继续完成剩余休息";
                    AddLog("INFO", string.Format("解锁返回，剩余休息 {0} 秒", _restRemainingSeconds));
                    RaiseStateUpdated();
                }
                return;
            }

            if (_state == EngineState.LockPaused)
            {
                int breakSec = _settings.BreakMinutes * 60;
                int workTotal = _settings.WorkMinutes * 60;
                _activeSecondsThisStretch = 0; _uncreditedIdleTicks = 0;

                if (_settings.AutoResetOnLock && lockedSeconds >= breakSec)
                {
                    bool qualifyBreak = (_workElapsedSeconds >= workTotal / 2 ||
                                         _stateBeforePause == EngineState.Reminding ||
                                         _stateBeforePause == EngineState.Snoozing);
                    if (qualifyBreak)
                    {
                        DayRecord today = _stats.GetOrCreateToday(_clock.LocalNow);
                        today.CompletedBreaks++;
                        today.TotalRestSeconds += breakSec;
                        SaveStatsIfEnabled();
                        _statusMessage = "锁屏休息已满，已自动打卡并开启新一轮计时";
                        AddLog("SUCCESS", string.Format("锁屏休息已满，自动打卡完成（今日第 {0} 次）", today.CompletedBreaks));
                    }
                    else if (_workElapsedSeconds > 0)
                    {
                        _statusMessage = "锁屏休息已满，重新开始计时";
                        AddLog("INFO", _statusMessage);
                    }
                    else
                    {
                        _statusMessage = "屏幕已解锁，开始专注";
                    }
                    _workElapsedSeconds = 0;
                    _snoozeRemainingSeconds = 0;
                    _state = EngineState.Working;
                }
                else
                {
                    if (_stateBeforePause == EngineState.Reminding)
                    {
                        TriggerReminder();
                        return;
                    }
                    _state = (_stateBeforePause == EngineState.Snoozing && _snoozeRemainingSeconds > 0)
                        ? EngineState.Snoozing
                        : EngineState.Working;
                    _statusMessage = "屏幕已解锁，继续计时";
                    AddLog("INFO", _statusMessage);
                }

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
