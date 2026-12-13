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
            TestFourMinuteIdlePauseAndShortReturn();
            TestEightMinuteIdleReset();
            TestSessionLockResetAndPreserve();
            TestSnoozeAndBreakCompletion();
            TestSmartAutoBreakOnReminderWalkAway();
            TestFullscreenDndDeferral();
            TestTimedDndAutoResume();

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

        private static void TestFourMinuteIdlePauseAndShortReturn()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // IdlePause=4, IdleReset=8
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            // Work for 10 minutes
            AdvanceTicks(engine, clock, 600);
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 600, "Worked 600s");

            // Idle for 3m59s (239s) -> still Working
            act.IdleSeconds = 239;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Working, "Should not pause at 239s idle");

            // Idle reaches 4 minutes (240s) -> IdlePaused
            act.IdleSeconds = 240;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.IdlePaused, "Should pause at 4 minutes (240s) idle");

            int pausedAt = engine.GetSnapshot().WorkElapsedSeconds;

            // Stay idle until 6 minutes (360s < 480s reset threshold)
            act.IdleSeconds = 360;
            AdvanceTicks(engine, clock, 10);
            Assert(engine.State == EngineState.IdlePaused, "Still idle paused at 6 min");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == pausedAt, "Elapsed should freeze while paused");

            // Return to computer -> resumes from pausedAt without reset
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Working, "Resumes working when user returns");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == pausedAt, "Elapsed preserved on short return");
        }

        private static void TestEightMinuteIdleReset()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // IdlePause=4, IdleReset=8
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 900);
            act.IdleSeconds = 240;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.IdlePaused, "Paused at 4 min idle");

            // Idle hits 8 minutes (480s) -> auto reset
            act.IdleSeconds = 480;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "WorkElapsed resets to 0 at 8 min idle");

            // User returns
            act.IdleSeconds = 0;
            AdvanceTicks(engine, clock, 1);
            Assert(engine.State == EngineState.Working, "Back to working");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "Starts fresh cycle at 0");
        }

        private static void TestSessionLockResetAndPreserve()
        {
            FakeClock clock = new FakeClock();
            FakeActivity act = new FakeActivity();
            AppSettings s = new AppSettings(); // Break=3 min
            BreakEngine engine = new BreakEngine(s, new StatsStore(), act, clock, false);

            AdvanceTicks(engine, clock, 1000);
            engine.OnSessionLocked();
            Assert(engine.State == EngineState.LockPaused, "State is LockPaused");

            // Short lock: 60s (< 180s break) -> should preserve
            clock.AdvanceSeconds(60);
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Working, "Unlocked resumes working");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 1000, "Short lock preserves elapsed");

            // Long lock: 200s (>= 180s break) -> should reset
            engine.OnSessionLocked();
            clock.AdvanceSeconds(200);
            engine.OnSessionUnlocked();
            Assert(engine.State == EngineState.Working, "Long lock unlocks to working");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "Long lock resets work elapsed");
        }

        private static void TestSnoozeAndBreakCompletion()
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
            Assert(engine.State == EngineState.Working, "Snooze returns to Working");
            Assert(engine.GetSnapshot().WorkRemainingSeconds == 300, "Snooze leaves 5m remaining");
            Assert(engine.GetSnapshot().TodayStats.SnoozeCount == 1, "SnoozeCount incremented");

            AdvanceTicks(engine, clock, 300);
            Assert(engine.State == EngineState.Reminding, "Reminds again after 5m snooze");

            engine.StartBreakNow();
            Assert(engine.State == EngineState.Resting, "Starts resting");

            AdvanceTicks(engine, clock, 180);
            Assert(engine.State == EngineState.Working, "Returns to Working after 3m rest");
            Assert(completed == 1, "BreakCompleted fired");
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "CompletedBreaks incremented");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "WorkElapsed reset after break");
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
            Assert(engine.GetSnapshot().TodayStats.CompletedBreaks == 1, "Credited completed break automatically");
            Assert(engine.GetSnapshot().WorkElapsedSeconds == 0, "WorkElapsed reset automatically");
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
    }
}
