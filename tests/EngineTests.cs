using System;
using System.IO;
using BreakReminder.Models;
using BreakReminder.Services;

namespace BreakReminder.Tests
{
    internal class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; }
        public DateTime LocalNow { get { return UtcNow.ToLocalTime(); } }

        public FakeClock()
        {
            UtcNow = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        }

        public void AdvanceSeconds(int seconds)
        {
            UtcNow = UtcNow.AddSeconds(seconds);
        }
    }

    internal class FakeActivity : ISystemActivityProvider
    {
        public double IdleSeconds { get; set; }
        public bool Fullscreen { get; set; }

        public double GetIdleSeconds() { return IdleSeconds; }
        public bool IsForegroundFullscreen() { return Fullscreen; }
    }

    public static class EngineTests
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string message)
        {
            if (cond)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + message);
            }
        }

        private static void AdvanceTicks(BreakEngine engine, FakeClock clock, int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                clock.AdvanceSeconds(1);
                engine.Tick();
            }
        }

        public static int Main()
        {
            TestDefaultsAndConfigRoundtrip();
            TestWorkCountdownTriggersReminder();
            TestFourMinuteIdlePauseRollbackAndShortReturn();
            TestEightMinuteIdleResetAndNaturalBreakCredit();
            TestPostBreakWaitingForReturnNoInstantIdlePause();
            TestSessionLockDuringRestPreservesAndCompletes();
            TestSessionLockResetAndPreserve();
            TestDedicatedSnoozeStateAndBreakCompletion();
            TestSnoozeIdleRollbackPreservesAccurateFocusTime();
            TestSmartAutoBreakOnReminderWalkAway();
            TestRemindingActiveRenudge();
            TestSilentVisualSettingsUpdateNoLogSpam();
            TestFullscreenDndDeferral();
            TestTimedDndAutoResume();
            TestDoubleLockPreservesOriginalTimestamp();
            TestWallClockJumpDoesNotDoubleCreditLockedReminder();
            TestActionStateGuardsIdempotent();
            TestIdleResetWorksWhenIdlePauseDisabled();

            Console.WriteLine(string.Format("Tests finished: {0} passed, {1} failed.", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void TestDefaultsAndConfigRoundtrip()
        {
            AppSettings s = new AppSettings();
            Assert(s.WorkMinutes == 30, "Default WorkMinutes should be 30");
            Assert(s.BreakMinutes == 3, "Default BreakMinutes should be 3");
            Assert(s.IdlePauseMinutes == 4, "Default IdlePauseMinutes should be 4");
            Assert(s.IdleResetMinutes == 8, "Default IdleResetMinutes should be 8");
            Assert(s.SnoozeMinutes == 5, "Default SnoozeMinutes should be 5");

            string tmp = Path.Combine(Path.GetTempPath(), "break_reminder_test_cfg.json");
            try
            {
                s.WorkMinutes = 45;
                s.IdlePauseMinutes = 4;
                s.IdleResetMinutes = 2; // should normalize up to >= IdlePauseMinutes (4)
                s.SaveTo(tmp);

                AppSettings loaded = AppSettings.LoadFrom(tmp);
                Assert(loaded.WorkMinutes == 45, "Loaded WorkMinutes should be 45");
                Assert(loaded.IdleResetMinutes == 4, "IdleResetMinutes should normalize >= IdlePauseMinutes");
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private static void TestWorkCountdownTriggersReminder()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings();
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            int triggered = 0;
            engine.ReminderTriggered += delegate { triggered++; };

            AdvanceTicks(engine, clock, 1799);
            Assert(engine.State == EngineState.Working, "Still working at 29:59");
            Assert(triggered == 0, "No reminder before 30:00");

            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Reminding, "Should be Reminding at 30:00");
            Assert(triggered == 1, "ReminderTriggered should fire once");
        }

        private static void TestFourMinuteIdlePauseRollbackAndShortReturn()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // IdlePause=4 (240s), IdleReset=8 (480s)
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            // Actively work for 10 minutes (600s)
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 600);
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 600, "Worked 600s actively");
            Assert(engine.GetSnapshot().TodayStats.ActiveWorkSeconds == 600, "ActiveWorkSeconds is 600s");

            // User stops touching keyboard/mouse; idle grows from 1s to 239s (still Working)
            for (int sec = 1; sec <= 239; sec++)
            {
                act.IdleSeconds = sec;
                AdvanceTicks(engine, clock, 1);
            }
            Assert(engine.State == EngineState.Working, "Should not pause at 239s idle");

            // Idle reaches 240s (4 minutes) -> IdlePaused AND rolls back the 240s of idle
            act.IdleSeconds = 240;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.IdlePaused, "Should pause at 4 minutes (240s) idle");

            EngineSnapshot pausedSnap = engine.GetSnapshot();
            Assert(pausedSnap.WorkElapsedSeconds == 600, "WorkElapsed rolled back by 240s to true active 600s");
            Assert(pausedSnap.TodayStats.ActiveWorkSeconds == 600, "ActiveWorkSeconds rolled back by 240s to 600s");

            // Stay idle until 6 minutes (360s < 480s reset threshold)
            act.IdleSeconds = 360;
            AdvanceTicks(engine, clock, 10);
            Assert(engine.State == EngineState.IdlePaused, "Still idle paused at 6 min");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 600, "Elapsed freezes while paused");

            // Return to computer -> resumes from 600s without reset
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Working, "Resumes working when user returns");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 600, "Elapsed preserved on short return");
        }

        private static void TestEightMinuteIdleResetAndNaturalBreakCredit()
        {
            // Case 1: Worked < 50% (400s < 900s) -> 8 min idle resets WITHOUT crediting a break
            FakeClock clock1 = new FakeClock();
            FakeActivity act1 = new FakeActivity();
            AppSettings s1 = new AppSettings(); // Work=30 (1800s), Break=3, IdlePause=4, IdleReset=8
            BreakEngine eng1 = new BreakEngine(s1, new StatsStore(), act1, clock1, false);

            AdvanceTicks(eng1, clock1, 400);
            for (int sec = 1; sec <= 240; sec++)
            {
                act1.IdleSeconds = sec;
                AdvanceTicks(eng1, clock1, 1);
            }
            Assert(eng1.State == EngineState.IdlePaused, "Case 1 paused at 4 min idle");

            act1.IdleSeconds = 480;
            AdvanceTicks(eng1, clock1, 1);
            Assert(eng1.GetSnapshot().WorkElapsedSeconds == 0, "Case 1 resets to 0 at 8 min idle");
            Assert(eng1.GetSnapshot().TodayStats.CompletedBreaks == 0, "Case 1 (<50% work) should not credit break");

            // Case 2: Worked >= 50% (1000s >= 900s) -> 8 min idle resets AND credits natural break
            FakeClock clock2 = new FakeClock();
            FakeActivity act2 = new FakeActivity();
            AppSettings s2 = new AppSettings();
            BreakEngine eng2 = new BreakEngine(s2, new StatsStore(), act2, clock2, false);

            AdvanceTicks(eng2, clock2, 1000);
            for (int sec = 1; sec <= 240; sec++)
            {
                act2.IdleSeconds = sec;
                AdvanceTicks(eng2, clock2, 1);
            }
            Assert(eng2.State == EngineState.IdlePaused, "Case 2 paused at 4 min idle");

            act2.IdleSeconds = 480;
            AdvanceTicks(eng2, clock2, 1);
            Assert(eng2.GetSnapshot().WorkElapsedSeconds == 0, "Case 2 resets to 0 at 8 min idle");
            Assert(eng2.GetSnapshot().TodayStats.CompletedBreaks == 1, "Case 2 (>=50% work) credits natural break");

            // User returns
            act2.IdleSeconds = 0;
            AdvanceTicks(eng2, clock2, 1);
            Assert(eng2.State == EngineState.Working, "Back to working after idle reset");
            Assert(eng2.GetSnapshot().WorkElapsedSeconds == 0, "Starts fresh cycle at 0");
        }

        private static void TestPostBreakWaitingForReturnNoInstantIdlePause()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Work=24, Break=4, IdlePause=4, IdleReset=8
            s.WorkMinutes = 24;
            s.BreakMinutes = 4;
            s.IdlePauseMinutes = 4;
            s.IdleResetMinutes = 8;
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            engine.StartBreakNow();
            Assert(engine.State == EngineState.Resting, "Started 4m break");

            // User actually walks away during the 4m break -> idle grows to 240s by break end
            for (int sec = 1; sec <= 240; sec++)
            {
                act.IdleSeconds = sec;
                AdvanceTicks(engine, clock, 1);
            }

            Assert(engine.State == EngineState.WaitingForReturn, "After break while away, must enter WaitingForReturn (NOT IdlePaused)");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "Break counted once");
            int logsAfterBreak = engine.GetRecentLogs().Count;

            // User stays away another 6 minutes (idle reaches 600s > 480s) -> stays WaitingForReturn with NO spurious logs
            act.IdleSeconds = 600;
            AdvanceTicks(engine, clock, 10);
            Assert(engine.State == EngineState.WaitingForReturn, "Stays WaitingForReturn while still away");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "WorkElapsed remains 0 while waiting");
            Assert(engine.GetRecentLogs().Count == logsAfterBreak, "No spurious idle pause/reset log spam while waiting");

            // User finally sits back down and moves mouse -> transitions cleanly to Working
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Working, "Starts Working cleanly upon return");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "Fresh cycle starts at 0");
        }

        private static void TestSessionLockDuringRestPreservesAndCompletes()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Break=4 min (240s)
            s.BreakMinutes = 4;
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            int reminded = 0;
            int completed = 0;
            engine.ReminderTriggered += delegate { reminded++; };
            engine.BreakCompleted += delegate { completed++; };

            engine.StartBreakNow();
            AdvanceTicks(engine, clock, 10); // 230s remaining
            Assert(engine.GetSnapshot().RestRemainingSeconds == 230, "230s rest remaining before lock");

            // User hits Win+L briefly (20s) then unlocks -> MUST stay Resting with 210s left and NOT pop reminder
            engine.OnSessionLocked();
            Assert(engine.State == EngineState.Resting, "Remains Resting while screen locked");
            clock.AdvanceSeconds(20);
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Resting, "Still Resting after short unlock");
            Assert(engine.GetSnapshot().RestRemainingSeconds == 210, "Deducted 20s locked rest time -> 210s left");
            Assert(reminded == 0, "Must NOT re-pop reminder on unlock during rest");

            // User locks again for 250s (>= 210s remaining) -> unlocks and completes break!
            engine.OnSessionLocked();
            clock.AdvanceSeconds(250);
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Working, "Break completed on unlock -> Working");
            Assert(completed == 1, "BreakCompleted fired once");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "CompletedBreaks == 1");
            Assert(reminded == 0, "Still no spurious reminder popup");
        }

        private static void TestSessionLockResetAndPreserve()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Work=30m (1800s), Break=3m (180s)
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 1000); // > 50% of 1800s
            engine.OnSessionLocked();
            Assert(engine.State == EngineState.LockPaused, "State is LockPaused");

            // Short lock: 60s (< 180s break) -> should preserve
            clock.AdvanceSeconds(60);
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Working, "Unlocked resumes working");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 1000, "Short lock preserves elapsed");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 0, "Short lock does not credit break");

            // Long lock: 200s (>= 180s break) -> resets AND credits natural break because worked >= 50%
            engine.OnSessionLocked();
            clock.AdvanceSeconds(200);
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Working, "Long lock unlocks to working");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "Long lock resets work elapsed");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "Long lock after >=50% work credits natural break");
        }

        private static void TestDedicatedSnoozeStateAndBreakCompletion()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Work=30, Break=3, Snooze=5
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            int completed = 0;
            engine.BreakCompleted += delegate { completed++; };

            AdvanceTicks(engine, clock, 1800);
            Assert(engine.State == EngineState.Reminding, "Reminding at 30m");

            engine.Snooze();
            Assert(engine.State == EngineState.Snoozing, "Snooze enters dedicated Snoozing state");
            Assert(engine.GetSnapshot().SnoozeRemainingSeconds == 300, "Snooze remaining is 300s");
            Assert(engine.GetSnapshot().WorkRemainingSeconds == 300, "WorkRemainingSeconds proxies snooze remaining");
            Assert(engine.GetSnapshot().TodayStats.SnoozeCount == 1, "SnoozeCount incremented");

            AdvanceTicks(engine, clock, 300);
            Assert(engine.State == EngineState.Reminding, "Reminds again after 5m snooze");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 2100, "Snooze time counts into cycle WorkElapsedSeconds (1800 + 300)");
            Assert(engine.GetSnapshot().TodayStats.ActiveWorkSeconds == 2100, "Snooze time counts into today ActiveWorkSeconds");

            engine.StartBreakNow();
            Assert(engine.State == EngineState.Resting, "Starts resting");

            // User is actively present at end of break (idle = 0) -> returns directly to Working
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 180);
            Assert(engine.State == EngineState.Working, "Returns to Working when present at break end");
            Assert(completed == 1, "BreakCompleted fired");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "CompletedBreaks incremented");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "WorkElapsed reset after break");
            Assert(engine.GetSnapshot().WorkTotalSeconds == 1800, "Next cycle remains full 30m");
        }

        private static void TestSnoozeIdleRollbackPreservesAccurateFocusTime()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Work=30m (1800s), IdlePause=4m (240s), Snooze=5m (300s)
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 1800);
            engine.Snooze();

            // Focus actively for 30s during snooze
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 30);
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 1830, "WorkElapsed grew to 1830 during snooze");
            Assert(engine.GetSnapshot().SnoozeRemainingSeconds == 270, "Snooze remaining is 270s");

            // Walk away during snooze: idle 1..240s -> triggers IdlePaused and rolls back 239 idle ticks
            for (int sec = 1; sec <= 239; sec++)
            {
                act.IdleSeconds = sec;
                AdvanceTicks(engine, clock, 1);
            }
            act.IdleSeconds = 240;
            AdvanceTicks(engine, clock, 1);

            Assert(engine.State == EngineState.IdlePaused, "Entered IdlePaused during snooze");
            EngineSnapshot snap = engine.GetSnapshot();
            Assert(snap.WorkElapsedSeconds == 1830, "Snooze WorkElapsed rolled back accurately to 1830");
            Assert(snap.TodayStats.ActiveWorkSeconds == 1830, "ActiveWorkSeconds rolled back accurately to 1830");
            Assert(snap.SnoozeRemainingSeconds == 270, "SnoozeRemainingSeconds restored to 270");
        }

        private static void TestSmartAutoBreakOnReminderWalkAway()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Break=3m (180s)
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            int dismissed = 0;
            engine.ReminderDismissed += delegate { dismissed++; };

            AdvanceTicks(engine, clock, 1800);
            Assert(engine.State == EngineState.Reminding, "Reminding");

            // User walks away immediately without clicking buttons
            act.IdleSeconds = 180;
            AdvanceTicks(engine, clock, 1);
            Assert(dismissed == 1, "Auto-dismissed reminder after full break idle");
            Assert(engine.State == EngineState.WaitingForReturn, "Transitions to WaitingForReturn after auto-break");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "Credited completed break automatically");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "WorkElapsed reset automatically");
        }

        private static void TestRemindingActiveRenudge()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Snooze=5m (300s)
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            int renudged = 0;
            engine.ReminderRenudged += delegate { renudged++; };

            AdvanceTicks(engine, clock, 1800);
            Assert(engine.State == EngineState.Reminding, "Reminding");

            // User ignores popup and keeps typing actively for 5 minutes (300s)
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 299);
            Assert(renudged == 0, "No re-nudge before snooze interval");

            AdvanceTicks(engine, clock, 1);
            Assert(renudged == 1, "ReminderRenudged fires after snooze interval of active use");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 2100, "Active work while Reminding popup is open counts into WorkElapsedSeconds");
            Assert(engine.GetSnapshot().TodayStats.ActiveWorkSeconds == 2100, "Active work while Reminding popup is open counts into ActiveWorkSeconds");
        }

        private static void TestSilentVisualSettingsUpdateNoLogSpam()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings();
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            int initialLogs = engine.GetRecentLogs().Count;

            // Change only ThemeMode and Language -> must NOT add a log entry
            AppSettings visualOnly = s.Clone();
            visualOnly.ThemeMode = "dark";
            visualOnly.Language = "en";
            engine.UpdateSettings(visualOnly);
            Assert(engine.GetRecentLogs().Count == initialLogs, "Theme/Language toggle should not spam settings logs");

            // Change WorkMinutes -> MUST add a log entry
            AppSettings timingChange = visualOnly.Clone();
            timingChange.WorkMinutes = 25;
            engine.UpdateSettings(timingChange);
            Assert(engine.GetRecentLogs().Count == initialLogs + 1, "Timing change should log settings update");
        }

        private static void TestFullscreenDndDeferral()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings();
            s.FullscreenDnd = true;
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            act.Fullscreen = true;
            AdvanceTicks(engine, clock, 1800);
            Assert(engine.State == EngineState.FullscreenDeferred, "Deferred while fullscreen");

            act.Fullscreen = false;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Reminding, "Reminds immediately after exiting fullscreen");
        }

        private static void TestTimedDndAutoResume()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings();
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            engine.EnableTimedDnd(60);
            Assert(engine.State == EngineState.TimedDnd, "In TimedDnd");

            clock.AdvanceSeconds(3600);
            engine.Tick();
            Assert(engine.State == EngineState.Working, "Auto-resumes after 60m DND");
        }

        private static void TestDoubleLockPreservesOriginalTimestamp()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Work=30m (1800s), Break=3m (180s)
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 1200); // > 50%
            engine.OnSessionLocked(); // Win+L at t=0
            clock.AdvanceSeconds(150);
            engine.OnSessionLocked(); // Windows Suspend at t=150s -> MUST NOT overwrite lock start time!
            clock.AdvanceSeconds(50); // Total locked = 200s >= 180s
            engine.OnSessionUnlocked();

            Assert(engine.State == EngineState.Working, "Double lock unlocks cleanly to Working");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "Total 200s lock resets cycle");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "Total 200s lock credits 1 natural break");
        }

        private static void TestWallClockJumpDoesNotDoubleCreditLockedReminder()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Work=30m, Break=3m
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 1800);
            Assert(engine.State == EngineState.Reminding, "Reminding at 30m");

            engine.OnSessionLocked();
            Assert(engine.State == EngineState.LockPaused, "LockPaused after locking during reminder");

            // PC sleeps for 10 minutes; wake tick fires before SessionUnlock
            clock.AdvanceSeconds(600);
            engine.Tick();
            Assert(engine.State == EngineState.LockPaused, "Still LockPaused until SessionUnlock");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 0, "Not credited before unlock");

            // Now user actually unlocks
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Working, "Unlocks cleanly to Working");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "Credited exactly once (no double credit)");
        }

        private static void TestActionStateGuardsIdempotent()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings();
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 100);
            engine.Snooze();
            engine.SkipBreak();
            Assert(engine.State == EngineState.Working, "Snooze/Skip ignored while Working");
            Assert(engine.GetSnapshot().TodayStats.SnoozeCount == 0, "SnoozeCount untouched");
            Assert(engine.GetSnapshot().TodayStats.SkippedBreaks == 0, "SkippedBreaks untouched");

            engine.StartBreakNow();
            AdvanceTicks(engine, clock, 30);
            int remBefore = engine.GetSnapshot().RestRemainingSeconds;
            engine.StartBreakNow(); // duplicate call while already Resting
            Assert(engine.GetSnapshot().RestRemainingSeconds == remBefore, "Duplicate StartBreakNow does not reset rest timer");
        }

        private static void TestIdleResetWorksWhenIdlePauseDisabled()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings();
            s.IdlePauseMinutes = 0; // disabled
            s.IdleResetMinutes = 5; // 300s
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 500);
            act.IdleSeconds = 300;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "Idle reset works even when IdlePauseMinutes == 0");
        }
    }
}
