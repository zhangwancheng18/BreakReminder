# BreakReminder (轻息)

**English** | [简体中文](./README.zh-CN.md)

A lightweight, native Windows **smart eye-care & posture break reminder** built with C# + WPF and an embedded zero-dependency local Web Console. Compiles into a single standalone `.exe` (~175 KB) with no Python or external runtime installation required.

## Highlights

- **Desktop App + Local Web Console (Real-Time Sync)**
  - Clean **Light** theme by default with one-click **Light / Dark** theme switching, synced across the borderless Windows 11 desktop panel, popup card, and browser dashboard (`http://127.0.0.1:8788`).
  - Instant **English / 中文** bilingual toggle across Web UI, desktop window, reminder popup, system tray menu, and all 14 built-in wellness tips.
  - Web Console includes **Overview** (circular countdown ring, 4 KPI cards, live idle monitor bar, real-time event log), **7-Day Statistics** (capsule bar chart + daily table), **Wellness Tips Library** (category pills + search), and **Settings**.
- **Smart Activity & Lock-Screen Detection**
  - Default cycle: **30 min focus → 3 min break** (every threshold is customizable).
  - Uses Win32 `GetLastInputInfo` to **auto-pause after 4 min of inactivity** and **auto-reset after 8 min away** (or when locked/asleep for a full break duration).
  - **Auto Check-In**: If you simply stand up and walk away when the reminder pops up, completing the full break duration automatically logs the break and dismisses the card.
- **Gentle Non-Intrusive Reminder Popup**
  - Appears centered on the cursor's active monitor with `ShowActivated = false` so it **never steals keyboard focus** while you type.
  - Offers **Start Break**, **Snooze (5 min)**, **Skip**, and **End Early**, paired with an in-memory synthesized soft wind-chime sound.
- **System Tray & Windows Startup**
  - Dynamic circular progress tray icon color-coded by state, single-instance guard, optional fullscreen Do-Not-Disturb, and current-user startup registration (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).

## Quick Start

1. Build from source (requires only built-in Windows `.NET Framework 4.x`, no Visual Studio needed):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -RunTests
   ```
2. Run `dist\BreakReminder.exe` (or double-click `start_silent.vbs` to launch silently in the system tray).
3. Open the Web Console at `http://127.0.0.1:8788` (or double-click `open_web_console.url`).

## Project Structure

```
BreakReminder/
├── src/
│   ├── Program.cs                  # Entry point, single-instance Mutex, event wiring
│   ├── Models/
│   │   ├── AppSettings.cs          # JSON config persistence (%APPDATA%\BreakReminder\config.json)
│   │   └── DailyStats.cs           # 7-day & 30-day check-in statistics (stats.json)
│   ├── Services/
│   │   ├── BreakEngine.cs          # Core timer & idle/lock/DND state machine
│   │   ├── NativeInterop.cs        # Win32 GetLastInputInfo, Fullscreen & DWM APIs
│   │   ├── SoundService.cs         # In-memory gentle wind-chime WAV synthesizer
│   │   ├── StartupManager.cs       # Current-user Windows startup registry manager
│   │   ├── TipsProvider.cs         # 14 bilingual (EN/ZH) ergonomic & eye-care tips
│   │   └── WebServer.cs            # Zero-dependency loopback HTTP server & JSON API
│   └── UI/
│       ├── DashboardWindow.cs      # Borderless Win11 WPF companion panel
│       ├── ReminderWindow.cs       # Non-focus-stealing topmost reminder & rest ring
│       ├── TrayIconManager.cs      # Dynamic GDI+ progress ring system tray icon
│       └── Theme.cs                # Light / Dark palette & vector helpers
├── frontend/index.html             # Embedded responsive Web Console (EN / 中文)
├── tests/EngineTests.cs            # 45 unit assertions covering all engine states
├── build.ps1                       # One-click build & test script
└── generate_icon.ps1               # Multi-resolution .ico generator
```
