using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using BreakReminder.Models;
using BreakReminder.Services;

namespace BreakReminder.UI
{
    public class DashboardWindow : Window
    {
        private readonly BreakEngine _engine;
        private readonly string _webUrl;
        private ThemePalette _palette;
        private bool _isEn;
        private bool _allowClose;
        private bool _showingOverview;
        private string _lastChartSignature;

        private readonly List<Border> _cards = new List<Border>();
        private readonly List<TextBlock> _primaryTexts = new List<TextBlock>();
        private readonly List<TextBlock> _secondaryTexts = new List<TextBlock>();
        private readonly List<TextBlock> _mutedTexts = new List<TextBlock>();
        private readonly List<TextBox> _numberInputs = new List<TextBox>();
        private readonly List<CheckBox> _checkBoxes = new List<CheckBox>();

        private Border _windowRootBorder;
        private Border _dragHeader;
        private TextBlock _appTitleText;
        private TextBlock _appSubText;
        private Ellipse _liveDot;
        private Border _tabShell;
        private Button _tabOverviewBtn;
        private Button _tabSettingsBtn;
        private Button _webPortalBtn;
        private Button _langToggleBtn;
        private Button _themeToggleBtn;
        private Button _minWinBtn;
        private Button _closeWinBtn;
        private UIElement _overviewView;
        private UIElement _settingsView;

        // Overview elements
        private Ellipse _ringTrack;
        private Path _ringArc;
        private TextBlock _bigTimerText;
        private Border _stateBadge;
        private TextBlock _stateBadgeText;
        private TextBlock _statusSubtitleText;
        private TextBlock _idleHintText;
        private Button _breakNowBtn;
        private Button _pauseResumeBtn;
        private Button _dndBtn;
        private Button _resetBtn;
        private Button _previewBtn;
        private TextBlock _statBreaksValue;
        private TextBlock _statBreaksLbl;
        private TextBlock _statWorkValue;
        private TextBlock _statWorkLbl;
        private TextBlock _statSnoozeValue;
        private TextBlock _statSnoozeLbl;
        private TextBlock _chartTitleText;
        private Border _weekSummaryBadge;
        private TextBlock _weekSummaryText;
        private Grid _weekChartGrid;

        // Settings elements
        private TextBlock _sec1Title;
        private TextBlock _sec2Title;
        private TextBlock _lblWork, _subWork, _unitWork;
        private TextBlock _lblBreak, _subBreak, _unitBreak;
        private TextBlock _lblIdlePause, _subIdlePause, _unitIdlePause;
        private TextBlock _lblIdleReset, _subIdleReset, _unitIdleReset;
        private TextBlock _lblSnooze, _subSnooze, _unitSnooze;
        private TextBox _workMinBox;
        private TextBox _breakMinBox;
        private TextBox _idlePauseBox;
        private TextBox _idleResetBox;
        private TextBox _snoozeMinBox;
        private CheckBox _soundCheck;
        private CheckBox _autoStartCheck;
        private CheckBox _lockResetCheck;
        private CheckBox _fullscreenDndCheck;
        private CheckBox _startMinCheck;
        private Button _testSoundBtn;
        private Button _saveBtn;
        private Button _defaultBtn;
        private TextBlock _saveNoticeText;
        private TextBlock _webUrlFooterText;

        public event Action<AppSettings> SettingsSaved;
        public event Action PreviewReminderRequested;
        public event Action TestSoundRequested;
        public event Action OpenWebConsoleRequested;
        public event Action<string> ThemeToggled;
        public event Action<string> LanguageToggled;

        public DashboardWindow(BreakEngine engine, string webUrl)
        {
            _engine = engine;
            _webUrl = string.IsNullOrEmpty(webUrl) ? "http://127.0.0.1:8788" : webUrl;
            _palette = Theme.Get(engine.Settings.ThemeMode);
            _isEn = string.Equals(engine.Settings.Language, "en", StringComparison.OrdinalIgnoreCase);
            _allowClose = false;
            _showingOverview = true;

            Title = "轻息 · BreakReminder";
            Width = 504;
            Height = 720;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Theme.MainFont;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(12);
            WindowChrome.SetWindowChrome(this, chrome);

            SourceInitialized += delegate { ApplyNativeFrame(); };

            BuildUi();
            ApplyTheme(_palette);
            ApplyLanguageText();
            LoadSettingsToForm(_engine.Settings);
            UpdateView(_engine.GetSnapshot());

            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!_allowClose)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
        }

        private void ApplyNativeFrame()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                WindowsActivityProvider.ApplyModernWindowFrame(hwnd, _palette.IsDark);
            }
            catch { }
        }

        public void SetThemeMode(string mode)
        {
            _palette = Theme.Get(mode);
            ApplyTheme(_palette);
            ApplyNativeFrame();
            UpdateView(_engine.GetSnapshot());
        }

        public void SetLanguage(string lang)
        {
            _isEn = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
            ApplyLanguageText();
            UpdateView(_engine.GetSnapshot());
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        public void ShowAndActivate()
        {
            LoadSettingsToForm(_engine.Settings);
            UpdateView(_engine.GetSnapshot());
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void BuildUi()
        {
            _windowRootBorder = new Border();
            _windowRootBorder.BorderThickness = new Thickness(1);

            DockPanel root = new DockPanel();
            root.Margin = new Thickness(18, 14, 18, 14);

            // Unified Draggable Custom Title Bar + Brand Header
            _dragHeader = new Border();
            _dragHeader.Background = Brushes.Transparent;
            _dragHeader.Margin = new Thickness(0, 0, 0, 12);
            _dragHeader.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };
            DockPanel.SetDock(_dragHeader, Dock.Top);

            DockPanel header = new DockPanel();

            StackPanel brandRow = new StackPanel();
            brandRow.Orientation = Orientation.Horizontal;
            brandRow.VerticalAlignment = VerticalAlignment.Center;

            Border brandLogo = new Border();
            brandLogo.Width = 34;
            brandLogo.Height = 34;
            brandLogo.CornerRadius = new CornerRadius(10);
            brandLogo.Background = Theme.Dark.BrandGradient;
            brandLogo.Margin = new Thickness(0, 0, 10, 0);

            Canvas clockIcon = new Canvas();
            clockIcon.Width = 20;
            clockIcon.Height = 20;
            Ellipse cCircle = new Ellipse();
            cCircle.Width = 18;
            cCircle.Height = 18;
            cCircle.Stroke = Brushes.White;
            cCircle.StrokeThickness = 1.9;
            Canvas.SetLeft(cCircle, 1);
            Canvas.SetTop(cCircle, 1);
            clockIcon.Children.Add(cCircle);

            Polyline cHands = new Polyline();
            cHands.Points = new PointCollection(new Point[] { new Point(10, 5.5), new Point(10, 10.5), new Point(13.5, 12.2) });
            cHands.Stroke = Brushes.White;
            cHands.StrokeThickness = 1.9;
            cHands.StrokeStartLineCap = PenLineCap.Round;
            cHands.StrokeEndLineCap = PenLineCap.Round;
            cHands.StrokeLineJoin = PenLineJoin.Round;
            clockIcon.Children.Add(cHands);

            brandLogo.Child = clockIcon;
            brandRow.Children.Add(brandLogo);

            StackPanel titleStack = new StackPanel();
            _appTitleText = new TextBlock();
            _appTitleText.FontSize = 15;
            _appTitleText.FontWeight = FontWeights.Bold;
            _primaryTexts.Add(_appTitleText);
            titleStack.Children.Add(_appTitleText);

            StackPanel subRow = new StackPanel();
            subRow.Orientation = Orientation.Horizontal;
            subRow.Margin = new Thickness(0, 2, 0, 0);

            _liveDot = new Ellipse();
            _liveDot.Width = 7;
            _liveDot.Height = 7;
            _liveDot.VerticalAlignment = VerticalAlignment.Center;
            _liveDot.Margin = new Thickness(0, 0, 6, 0);
            subRow.Children.Add(_liveDot);

            _appSubText = new TextBlock();
            _appSubText.FontSize = 11;
            _mutedTexts.Add(_appSubText);
            subRow.Children.Add(_appSubText);

            titleStack.Children.Add(subRow);
            brandRow.Children.Add(titleStack);

            DockPanel.SetDock(brandRow, Dock.Left);
            header.Children.Add(brandRow);

            // Top-right quick controls (Web + Lang + Theme + Min/Close)
            StackPanel navActions = new StackPanel();
            navActions.Orientation = Orientation.Horizontal;
            navActions.HorizontalAlignment = HorizontalAlignment.Right;
            navActions.VerticalAlignment = VerticalAlignment.Center;

            _webPortalBtn = Theme.CreatePillButton("网页端 ↗", _palette.AccentSoft, _palette.Accent, _palette.BgHover, 30, 11.5, 9, 8);
            _webPortalBtn.Margin = new Thickness(0, 0, 5, 0);
            _webPortalBtn.Click += delegate { if (OpenWebConsoleRequested != null) OpenWebConsoleRequested(); };
            navActions.Children.Add(_webPortalBtn);

            _langToggleBtn = Theme.CreatePillButton("EN", _palette.BgSubtle, _palette.TextSecondary, _palette.BgHover, 30, 11.5, 8, 8);
            _langToggleBtn.Margin = new Thickness(0, 0, 5, 0);
            _langToggleBtn.Click += delegate
            {
                string next = _isEn ? "zh" : "en";
                if (LanguageToggled != null) LanguageToggled(next);
            };
            navActions.Children.Add(_langToggleBtn);

            _themeToggleBtn = CreateIconButton(30, 30, 8);
            _themeToggleBtn.Margin = new Thickness(0, 0, 6, 0);
            _themeToggleBtn.Click += delegate
            {
                string next = _palette.IsDark ? "light" : "dark";
                if (ThemeToggled != null) ThemeToggled(next);
            };
            navActions.Children.Add(_themeToggleBtn);

            _minWinBtn = CreateIconButton(26, 26, 7);
            _minWinBtn.Margin = new Thickness(0, 0, 3, 0);
            _minWinBtn.Click += delegate { WindowState = WindowState.Minimized; };
            navActions.Children.Add(_minWinBtn);

            _closeWinBtn = CreateIconButton(26, 26, 7);
            _closeWinBtn.Click += delegate { Hide(); };
            navActions.Children.Add(_closeWinBtn);

            header.Children.Add(navActions);
            _dragHeader.Child = header;
            root.Children.Add(_dragHeader);

            // Segmented Tab Bar
            _tabShell = new Border();
            _tabShell.CornerRadius = new CornerRadius(11);
            _tabShell.BorderThickness = new Thickness(1);
            _tabShell.Padding = new Thickness(3);
            _tabShell.Margin = new Thickness(0, 0, 0, 12);
            DockPanel.SetDock(_tabShell, Dock.Top);

            Grid tabGrid = new Grid();
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition());
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition());

            _tabOverviewBtn = CreateTabButton("总览控制");
            _tabOverviewBtn.Click += delegate { SwitchTab(true); };
            Grid.SetColumn(_tabOverviewBtn, 0);
            tabGrid.Children.Add(_tabOverviewBtn);

            _tabSettingsBtn = CreateTabButton("系统设置");
            _tabSettingsBtn.Click += delegate { SwitchTab(false); };
            Grid.SetColumn(_tabSettingsBtn, 1);
            tabGrid.Children.Add(_tabSettingsBtn);

            _tabShell.Child = tabGrid;
            root.Children.Add(_tabShell);

            // Footer Bar
            DockPanel footer = new DockPanel();
            footer.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(footer, Dock.Bottom);

            _webUrlFooterText = new TextBlock();
            _webUrlFooterText.FontSize = 11;
            _webUrlFooterText.VerticalAlignment = VerticalAlignment.Center;
            _mutedTexts.Add(_webUrlFooterText);
            DockPanel.SetDock(_webUrlFooterText, Dock.Left);
            footer.Children.Add(_webUrlFooterText);

            _previewBtn = new Button();
            _previewBtn.Background = Brushes.Transparent;
            _previewBtn.BorderThickness = new Thickness(0);
            _previewBtn.FontFamily = Theme.MainFont;
            _previewBtn.FontSize = 11.5;
            _previewBtn.FontWeight = FontWeights.SemiBold;
            _previewBtn.Cursor = Cursors.Hand;
            _previewBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _previewBtn.Click += delegate { if (PreviewReminderRequested != null) PreviewReminderRequested(); };
            footer.Children.Add(_previewBtn);

            root.Children.Add(footer);

            // Content Host
            Grid contentHost = new Grid();
            _overviewView = BuildOverviewTab();
            _settingsView = BuildSettingsTab();
            _settingsView.Visibility = Visibility.Collapsed;

            contentHost.Children.Add(_overviewView);
            contentHost.Children.Add(_settingsView);
            root.Children.Add(contentHost);

            _windowRootBorder.Child = root;
            Content = _windowRootBorder;
        }

        private UIElement BuildOverviewTab()
        {
            StackPanel stack = new StackPanel();

            Border timerCard = CreateCard(18, 15);
            timerCard.Margin = new Thickness(0, 0, 0, 10);

            StackPanel timerBody = new StackPanel();

            Grid ringGrid = new Grid();
            ringGrid.Width = 162;
            ringGrid.Height = 162;
            ringGrid.HorizontalAlignment = HorizontalAlignment.Center;
            ringGrid.Margin = new Thickness(0, 0, 0, 6);

            _ringTrack = new Ellipse();
            _ringTrack.Width = 148;
            _ringTrack.Height = 148;
            _ringTrack.StrokeThickness = 9.5;
            ringGrid.Children.Add(_ringTrack);

            _ringArc = new Path();
            _ringArc.StrokeThickness = 9.5;
            _ringArc.StrokeStartLineCap = PenLineCap.Round;
            _ringArc.StrokeEndLineCap = PenLineCap.Round;
            DropShadowEffect ringGlow = new DropShadowEffect();
            ringGlow.Color = (Color)ColorConverter.ConvertFromString("#6366F1");
            ringGlow.BlurRadius = 12;
            ringGlow.ShadowDepth = 0;
            ringGlow.Opacity = 0.38;
            _ringArc.Effect = ringGlow;
            ringGrid.Children.Add(_ringArc);

            StackPanel ringCenter = new StackPanel();
            ringCenter.VerticalAlignment = VerticalAlignment.Center;
            ringCenter.HorizontalAlignment = HorizontalAlignment.Center;

            _stateBadge = new Border();
            _stateBadge.CornerRadius = new CornerRadius(99);
            _stateBadge.Padding = new Thickness(10, 2, 10, 2);
            _stateBadge.HorizontalAlignment = HorizontalAlignment.Center;
            _stateBadge.Margin = new Thickness(0, 0, 0, 3);

            _stateBadgeText = new TextBlock();
            _stateBadgeText.FontSize = 11;
            _stateBadgeText.FontWeight = FontWeights.SemiBold;
            _stateBadge.Child = _stateBadgeText;
            ringCenter.Children.Add(_stateBadge);

            _bigTimerText = new TextBlock();
            _bigTimerText.Text = "30:00";
            _bigTimerText.FontSize = 34;
            _bigTimerText.FontWeight = FontWeights.Bold;
            _bigTimerText.HorizontalAlignment = HorizontalAlignment.Center;
            _primaryTexts.Add(_bigTimerText);
            ringCenter.Children.Add(_bigTimerText);

            _statusSubtitleText = new TextBlock();
            _statusSubtitleText.FontSize = 11;
            _statusSubtitleText.HorizontalAlignment = HorizontalAlignment.Center;
            _mutedTexts.Add(_statusSubtitleText);
            ringCenter.Children.Add(_statusSubtitleText);

            ringGrid.Children.Add(ringCenter);
            timerBody.Children.Add(ringGrid);

            _idleHintText = new TextBlock();
            _idleHintText.FontSize = 11.5;
            _idleHintText.HorizontalAlignment = HorizontalAlignment.Center;
            _idleHintText.Margin = new Thickness(0, 0, 0, 12);
            _secondaryTexts.Add(_idleHintText);
            timerBody.Children.Add(_idleHintText);

            _breakNowBtn = Theme.CreatePillButton("立即起来休息", _palette.PrimaryGradient, Brushes.White, _palette.AccentHover, 38, 13.5, 18, 10);
            _breakNowBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            _breakNowBtn.Click += delegate
            {
                if (_engine.State == EngineState.Resting)
                {
                    _engine.EndBreakEarly();
                }
                else
                {
                    _engine.StartBreakNow();
                }
            };
            timerBody.Children.Add(_breakNowBtn);

            Grid actionRow = new Grid();
            actionRow.Margin = new Thickness(0, 8, 0, 0);
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());
            actionRow.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(8) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());
            actionRow.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(8) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());

            _pauseResumeBtn = Theme.CreatePillButton("暂停计时", _palette.BgSubtle, _palette.TextPrimary, _palette.BgHover, 33, 12.5, 8, 8);
            _pauseResumeBtn.Click += delegate { _engine.ToggleManualPause(); };
            Grid.SetColumn(_pauseResumeBtn, 0);
            actionRow.Children.Add(_pauseResumeBtn);

            _dndBtn = Theme.CreatePillButton("免打扰 1h", _palette.BgSubtle, _palette.TextPrimary, _palette.BgHover, 33, 12.5, 8, 8);
            _dndBtn.Click += delegate { _engine.EnableTimedDnd(60); };
            Grid.SetColumn(_dndBtn, 2);
            actionRow.Children.Add(_dndBtn);

            _resetBtn = Theme.CreatePillButton("重置本轮", _palette.BgSubtle, _palette.TextSecondary, _palette.BgHover, 33, 12.5, 8, 8);
            _resetBtn.Click += delegate { _engine.ResetCycle(); };
            Grid.SetColumn(_resetBtn, 4);
            actionRow.Children.Add(_resetBtn);

            timerBody.Children.Add(actionRow);
            timerCard.Child = timerBody;
            stack.Children.Add(timerCard);

            Grid metricsGrid = new Grid();
            metricsGrid.Margin = new Thickness(0, 0, 0, 10);
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition());
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(10) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition());
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(10) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Border m1 = CreateMetricCard("今日休息", "0", out _statBreaksValue, out _statBreaksLbl);
            Grid.SetColumn(m1, 0);
            metricsGrid.Children.Add(m1);

            Border m2 = CreateMetricCard("累计专注", "0", out _statWorkValue, out _statWorkLbl);
            Grid.SetColumn(m2, 2);
            metricsGrid.Children.Add(m2);

            Border m3 = CreateMetricCard("推迟提醒", "0", out _statSnoozeValue, out _statSnoozeLbl);
            Grid.SetColumn(m3, 4);
            metricsGrid.Children.Add(m3);

            stack.Children.Add(metricsGrid);

            Border chartCard = CreateCard(16, 13);
            StackPanel chartStack = new StackPanel();

            DockPanel chartHeader = new DockPanel();
            chartHeader.Margin = new Thickness(0, 0, 0, 10);

            StackPanel chartTitleWrap = new StackPanel();
            chartTitleWrap.Orientation = Orientation.Horizontal;
            chartTitleWrap.VerticalAlignment = VerticalAlignment.Center;

            Border chartAccentDot = new Border();
            chartAccentDot.Width = 4;
            chartAccentDot.Height = 14;
            chartAccentDot.CornerRadius = new CornerRadius(2);
            chartAccentDot.Background = Theme.Dark.BrandGradient;
            chartAccentDot.Margin = new Thickness(0, 0, 8, 0);
            chartTitleWrap.Children.Add(chartAccentDot);

            _chartTitleText = new TextBlock();
            _chartTitleText.FontSize = 13;
            _chartTitleText.FontWeight = FontWeights.SemiBold;
            _primaryTexts.Add(_chartTitleText);
            chartTitleWrap.Children.Add(_chartTitleText);

            DockPanel.SetDock(chartTitleWrap, Dock.Left);
            chartHeader.Children.Add(chartTitleWrap);

            _weekSummaryBadge = new Border();
            _weekSummaryBadge.CornerRadius = new CornerRadius(99);
            _weekSummaryBadge.Padding = new Thickness(9, 2, 9, 2);
            _weekSummaryBadge.HorizontalAlignment = HorizontalAlignment.Right;

            _weekSummaryText = new TextBlock();
            _weekSummaryText.FontSize = 11;
            _weekSummaryText.FontWeight = FontWeights.SemiBold;
            _weekSummaryBadge.Child = _weekSummaryText;
            chartHeader.Children.Add(_weekSummaryBadge);

            chartStack.Children.Add(chartHeader);

            _weekChartGrid = new Grid();
            _weekChartGrid.Height = 110;
            chartStack.Children.Add(_weekChartGrid);

            chartCard.Child = chartStack;
            stack.Children.Add(chartCard);

            return stack;
        }

        private UIElement BuildSettingsTab()
        {
            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

            StackPanel stack = new StackPanel();

            Border timeCard = CreateCard(16, 14);
            timeCard.Margin = new Thickness(0, 0, 0, 12);
            StackPanel timeStack = new StackPanel();

            _sec1Title = new TextBlock();
            _sec1Title.FontSize = 13.5;
            _sec1Title.FontWeight = FontWeights.Bold;
            _sec1Title.Margin = new Thickness(0, 0, 0, 10);
            _primaryTexts.Add(_sec1Title);
            timeStack.Children.Add(_sec1Title);

            _workMinBox = AddNumberRow(timeStack, "30", out _lblWork, out _subWork, out _unitWork);
            _breakMinBox = AddNumberRow(timeStack, "3", out _lblBreak, out _subBreak, out _unitBreak);
            _idlePauseBox = AddNumberRow(timeStack, "4", out _lblIdlePause, out _subIdlePause, out _unitIdlePause);
            _idleResetBox = AddNumberRow(timeStack, "8", out _lblIdleReset, out _subIdleReset, out _unitIdleReset);
            _snoozeMinBox = AddNumberRow(timeStack, "5", out _lblSnooze, out _subSnooze, out _unitSnooze);

            timeCard.Child = timeStack;
            stack.Children.Add(timeCard);

            Border optCard = CreateCard(16, 14);
            optCard.Margin = new Thickness(0, 0, 0, 12);
            StackPanel optStack = new StackPanel();

            _sec2Title = new TextBlock();
            _sec2Title.FontSize = 13.5;
            _sec2Title.FontWeight = FontWeights.Bold;
            _sec2Title.Margin = new Thickness(0, 0, 0, 8);
            _primaryTexts.Add(_sec2Title);
            optStack.Children.Add(_sec2Title);

            DockPanel soundRow = new DockPanel();
            soundRow.Margin = new Thickness(0, 2, 0, 4);
            _soundCheck = CreateStyledCheckBox();
            DockPanel.SetDock(_soundCheck, Dock.Left);
            soundRow.Children.Add(_soundCheck);

            _testSoundBtn = Theme.CreatePillButton("试听 ♪", _palette.BgSubtle, _palette.Accent, _palette.BgHover, 26, 11.5, 10, 7);
            _testSoundBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _testSoundBtn.Click += delegate { if (TestSoundRequested != null) TestSoundRequested(); };
            soundRow.Children.Add(_testSoundBtn);
            optStack.Children.Add(soundRow);

            _autoStartCheck = CreateStyledCheckBox();
            optStack.Children.Add(_autoStartCheck);

            _lockResetCheck = CreateStyledCheckBox();
            optStack.Children.Add(_lockResetCheck);

            _fullscreenDndCheck = CreateStyledCheckBox();
            optStack.Children.Add(_fullscreenDndCheck);

            _startMinCheck = CreateStyledCheckBox();
            optStack.Children.Add(_startMinCheck);

            optCard.Child = optStack;
            stack.Children.Add(optCard);

            Grid btnRow = new Grid();
            btnRow.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(2, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(10) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });

            _saveBtn = Theme.CreatePillButton("保存并立即生效", _palette.PrimaryGradient, Brushes.White, _palette.AccentHover, 40, 13.5, 16, 10);
            _saveBtn.Click += OnSaveSettingsClicked;
            Grid.SetColumn(_saveBtn, 0);
            btnRow.Children.Add(_saveBtn);

            _defaultBtn = Theme.CreatePillButton("恢复默认", _palette.BgSubtle, _palette.TextSecondary, _palette.BgHover, 40, 13, 12, 10);
            _defaultBtn.Click += delegate
            {
                AppSettings def = new AppSettings();
                def.AutoStart = _autoStartCheck.IsChecked == true;
                def.ThemeMode = _engine.Settings.ThemeMode;
                def.Language = _engine.Settings.Language;
                LoadSettingsToForm(def);
                _saveNoticeText.Text = _isEn ? "Defaults restored — click Save to apply" : "已填回默认值，点击「保存并立即生效」应用";
                _saveNoticeText.Foreground = _palette.TextSecondary;
            };
            Grid.SetColumn(_defaultBtn, 2);
            btnRow.Children.Add(_defaultBtn);
            stack.Children.Add(btnRow);

            _saveNoticeText = new TextBlock();
            _saveNoticeText.Text = "";
            _saveNoticeText.FontSize = 12;
            _saveNoticeText.HorizontalAlignment = HorizontalAlignment.Center;
            _saveNoticeText.Margin = new Thickness(0, 8, 0, 4);
            stack.Children.Add(_saveNoticeText);

            sv.Content = stack;
            return sv;
        }

        private void ApplyLanguageText()
        {
            Title = _isEn ? "BreakReminder" : "轻息 · BreakReminder";
            _appTitleText.Text = _isEn ? "BreakReminder" : "轻息 · BreakReminder";
            _appSubText.Text = _isEn ? "Smart Eye & Break Guardian" : "智能护眼与久坐守护";
            _webPortalBtn.Content = _isEn ? "Web UI ↗" : "网页端 ↗";
            _webPortalBtn.ToolTip = _isEn ? "Open full web console in browser" : "在浏览器中打开完整网页控制台";
            _langToggleBtn.Content = _isEn ? "中文" : "EN";
            _langToggleBtn.ToolTip = _isEn ? "Switch to Chinese" : "Switch to English";
            _themeToggleBtn.ToolTip = _isEn ? "Toggle Light / Dark theme" : "切换深色 / 浅色主题";
            _minWinBtn.ToolTip = _isEn ? "Minimize" : "最小化";
            _closeWinBtn.ToolTip = _isEn ? "Hide to system tray" : "隐藏到系统托盘";

            _tabOverviewBtn.Content = _isEn ? "Overview" : "总览控制";
            _tabSettingsBtn.Content = _isEn ? "Settings" : "系统设置";
            _webUrlFooterText.Text = _isEn
                ? string.Format("Web UI: {0} (stays in tray)", _webUrl)
                : string.Format("网页入口：{0}（关闭后驻留托盘）", _webUrl);
            _previewBtn.Content = _isEn ? "Preview Popup ↗" : "预览弹窗 ↗";

            _breakNowBtn.Content = _isEn ? "Take a Break Now" : "立即起来休息";
            _dndBtn.Content = _isEn ? "DND 1h" : "免打扰 1h";
            _resetBtn.Content = _isEn ? "Reset" : "重置本轮";

            _statBreaksLbl.Text = _isEn ? "Breaks Today" : "今日休息";
            _statWorkLbl.Text = _isEn ? "Focus Time" : "累计专注";
            _statSnoozeLbl.Text = _isEn ? "Snoozes" : "推迟提醒";
            _chartTitleText.Text = _isEn ? "Last 7 Days Check-Ins" : "近 7 天休息打卡";

            string uMin = _isEn ? "min" : "分钟";
            _sec1Title.Text = _isEn ? "Cycle & Smart Idle Rules" : "周期与智能暂停";
            _lblWork.Text = _isEn ? "Focus Interval" : "专注提醒间隔";
            _subWork.Text = _isEn ? "Minutes of computer use before reminder" : "每使用电脑多久提醒一次";
            _unitWork.Text = uMin;

            _lblBreak.Text = _isEn ? "Break Duration" : "每次休息时长";
            _subBreak.Text = _isEn ? "Recommended 3–5 minutes away from screen" : "建议起身走动 3~5 分钟";
            _unitBreak.Text = uMin;

            _lblIdlePause.Text = _isEn ? "Idle Auto-Pause" : "无操作自动暂停";
            _subIdlePause.Text = _isEn ? "Pause after N idle minutes (0 to disable)" : "键鼠无操作达此时长暂停计时（0关闭）";
            _unitIdlePause.Text = uMin;

            _lblIdleReset.Text = _isEn ? "Idle Auto-Reset" : "离开自动重置";
            _subIdleReset.Text = _isEn ? "Reset cycle after N away minutes (0 to disable)" : "持续离开达此时长视为已休息并清零（0关闭）";
            _unitIdleReset.Text = uMin;

            _lblSnooze.Text = _isEn ? "Snooze Interval" : "推迟提醒时长";
            _subSnooze.Text = _isEn ? "Delay when clicking Snooze on popup" : "点击“推迟”后再次提醒的间隔";
            _unitSnooze.Text = uMin;

            _sec2Title.Text = _isEn ? "Behavior & System Integration" : "行为与系统集成";
            _soundCheck.Content = _isEn ? "Play gentle chime on reminder & completion" : "提醒与休息结束时播放轻柔风铃音";
            _testSoundBtn.Content = _isEn ? "Test ♪" : "试听 ♪";
            _autoStartCheck.Content = _isEn ? "Launch silently at Windows startup" : "开机自动启动（静默运行于系统托盘）";
            _lockResetCheck.Content = _isEn ? "Reset cycle when locked/asleep for full break" : "锁屏或休眠满休息时长后，解锁自动重置计时";
            _fullscreenDndCheck.Content = _isEn ? "Defer reminders during fullscreen apps" : "全屏应用免打扰（看视频/演示时暂缓弹窗）";
            _startMinCheck.Content = _isEn ? "Start minimized to system tray" : "手动启动程序时直接最小化到系统托盘";

            _saveBtn.Content = _isEn ? "Save & Apply Now" : "保存并立即生效";
            _defaultBtn.Content = _isEn ? "Defaults" : "恢复默认";
        }

        private void ApplyTheme(ThemePalette p)
        {
            Background = p.BgCanvas;
            _windowRootBorder.Background = p.BgCanvas;
            _windowRootBorder.BorderBrush = p.Border;

            for (int i = 0; i < _cards.Count; i++)
            {
                _cards[i].Background = p.BgCard;
                _cards[i].BorderBrush = p.Border;
                if (!p.IsDark)
                {
                    DropShadowEffect cardShadow = new DropShadowEffect();
                    cardShadow.Color = (Color)ColorConverter.ConvertFromString("#0F172A");
                    cardShadow.BlurRadius = 14;
                    cardShadow.ShadowDepth = 2;
                    cardShadow.Direction = 270;
                    cardShadow.Opacity = 0.05;
                    _cards[i].Effect = cardShadow;
                }
                else
                {
                    _cards[i].Effect = null;
                }
            }
            for (int i = 0; i < _primaryTexts.Count; i++) _primaryTexts[i].Foreground = p.TextPrimary;
            for (int i = 0; i < _secondaryTexts.Count; i++) _secondaryTexts[i].Foreground = p.TextSecondary;
            for (int i = 0; i < _mutedTexts.Count; i++) _mutedTexts[i].Foreground = p.TextMuted;
            for (int i = 0; i < _numberInputs.Count; i++)
            {
                _numberInputs[i].Background = p.BgSubtle;
                _numberInputs[i].Foreground = p.TextPrimary;
                _numberInputs[i].BorderBrush = p.BorderStrong;
                _numberInputs[i].CaretBrush = p.TextPrimary;
            }
            for (int i = 0; i < _checkBoxes.Count; i++) _checkBoxes[i].Foreground = p.TextPrimary;

            _tabShell.Background = p.BgSubtle;
            _tabShell.BorderBrush = p.Border;
            StyleTabButtons();

            _webPortalBtn.Background = p.AccentSoft;
            _webPortalBtn.Foreground = p.Accent;
            Theme.ApplyButtonTemplate(_webPortalBtn, p.BgHover, 8, p.Border);

            _langToggleBtn.Background = p.BgSubtle;
            _langToggleBtn.Foreground = p.TextSecondary;
            Theme.ApplyButtonTemplate(_langToggleBtn, p.BgHover, 8, p.Border);

            _themeToggleBtn.Content = BuildThemeVectorIcon(p.IsDark, p.TextSecondary);
            _themeToggleBtn.Background = p.BgSubtle;
            Theme.ApplyButtonTemplate(_themeToggleBtn, p.BgHover, 8, p.Border);

            _minWinBtn.Content = BuildMinVectorIcon(p.TextMuted);
            _minWinBtn.Background = Brushes.Transparent;
            Theme.ApplyButtonTemplate(_minWinBtn, p.BgSubtle, 7, null);

            _closeWinBtn.Content = BuildCloseVectorIcon(p.TextMuted);
            _closeWinBtn.Background = Brushes.Transparent;
            SolidColorBrush closeHover = Theme.Brush(p.IsDark ? "#3B1D2A" : "#FEE2E2");
            Theme.ApplyButtonTemplate(_closeWinBtn, closeHover, 7, null);

            _previewBtn.Foreground = p.Accent;

            _breakNowBtn.Background = p.PrimaryGradient;
            _breakNowBtn.Foreground = Brushes.White;
            Theme.ApplyButtonTemplate(_breakNowBtn, p.AccentHover, 10, null);

            _pauseResumeBtn.Background = p.BgSubtle;
            _pauseResumeBtn.Foreground = p.TextPrimary;
            Theme.ApplyButtonTemplate(_pauseResumeBtn, p.BgHover, 8, p.Border);

            _dndBtn.Background = p.BgSubtle;
            _dndBtn.Foreground = p.TextPrimary;
            Theme.ApplyButtonTemplate(_dndBtn, p.BgHover, 8, p.Border);

            _resetBtn.Background = p.BgSubtle;
            _resetBtn.Foreground = p.TextSecondary;
            Theme.ApplyButtonTemplate(_resetBtn, p.BgHover, 8, p.Border);

            _testSoundBtn.Background = p.BgSubtle;
            _testSoundBtn.Foreground = p.Accent;
            Theme.ApplyButtonTemplate(_testSoundBtn, p.BgHover, 7, p.Border);

            _saveBtn.Background = p.PrimaryGradient;
            _saveBtn.Foreground = Brushes.White;
            Theme.ApplyButtonTemplate(_saveBtn, p.AccentHover, 10, null);

            _defaultBtn.Background = p.BgSubtle;
            _defaultBtn.Foreground = p.TextSecondary;
            Theme.ApplyButtonTemplate(_defaultBtn, p.BgHover, 10, p.Border);

            _statBreaksValue.Foreground = p.Emerald;
            _statWorkValue.Foreground = p.Cyan;
            _statSnoozeValue.Foreground = p.Amber;

            _weekSummaryBadge.Background = p.AccentSoft;
            _weekSummaryText.Foreground = p.Accent;
        }

        private void OnSaveSettingsClicked(object sender, RoutedEventArgs e)
        {
            AppSettings s = _engine.Settings.Clone();
            s.WorkMinutes = ParseInt(_workMinBox.Text, 30);
            s.BreakMinutes = ParseInt(_breakMinBox.Text, 3);
            s.IdlePauseMinutes = ParseInt(_idlePauseBox.Text, 4);
            s.IdleResetMinutes = ParseInt(_idleResetBox.Text, 8);
            s.SnoozeMinutes = ParseInt(_snoozeMinBox.Text, 5);
            s.SoundEnabled = _soundCheck.IsChecked == true;
            s.AutoStart = _autoStartCheck.IsChecked == true;
            s.AutoResetOnLock = _lockResetCheck.IsChecked == true;
            s.FullscreenDnd = _fullscreenDndCheck.IsChecked == true;
            s.StartMinimized = _startMinCheck.IsChecked == true;
            s.Normalize();

            LoadSettingsToForm(s);
            if (SettingsSaved != null) SettingsSaved(s);

            _saveNoticeText.Text = _isEn ? "✓ Saved & synced with Web UI" : "✓ 设置已保存并与网页端同步生效";
            _saveNoticeText.Foreground = _palette.Emerald;
        }

        public void LoadSettingsToForm(AppSettings s)
        {
            if (s == null) return;
            _workMinBox.Text = s.WorkMinutes.ToString();
            _breakMinBox.Text = s.BreakMinutes.ToString();
            _idlePauseBox.Text = s.IdlePauseMinutes.ToString();
            _idleResetBox.Text = s.IdleResetMinutes.ToString();
            _snoozeMinBox.Text = s.SnoozeMinutes.ToString();
            _soundCheck.IsChecked = s.SoundEnabled;
            _autoStartCheck.IsChecked = s.AutoStart;
            _lockResetCheck.IsChecked = s.AutoResetOnLock;
            _fullscreenDndCheck.IsChecked = s.FullscreenDnd;
            _startMinCheck.IsChecked = s.StartMinimized;
        }

        public void UpdateView(EngineSnapshot snap)
        {
            if (snap == null) return;

            System.Windows.Media.Brush ringBrush = _palette.BrandGradient;
            SolidColorBrush badgeBg = _palette.AccentSoft;
            SolidColorBrush badgeFg = _palette.Accent;
            SolidColorBrush dotBrush = _palette.Emerald;
            string badgeLabel = _isEn ? "Focusing" : "专注中";
            string subLabel = _isEn ? "Until next break" : "距下次休息";
            string mainClock = Theme.FormatMmSs(snap.WorkRemainingSeconds);

            switch (snap.State)
            {
                case EngineState.Working:
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                case EngineState.Snoozing:
                    ringBrush = _palette.BrandGradient;
                    badgeBg = _palette.AccentSoft;
                    badgeFg = _palette.Accent;
                    dotBrush = _palette.Emerald;
                    badgeLabel = _isEn ? "Focusing" : "专注中";
                    subLabel = _isEn ? "Snoozed · until break" : "已推迟 · 距下次提醒";
                    mainClock = Theme.FormatMmSs(snap.SnoozeRemainingSeconds);
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                case EngineState.WaitingForReturn:
                    ringBrush = _palette.SuccessGradient;
                    badgeBg = _palette.EmeraldSoft;
                    badgeFg = _palette.Emerald;
                    dotBrush = _palette.Emerald;
                    badgeLabel = _isEn ? "Ready" : "已就绪";
                    subLabel = _isEn ? "Starts on return" : "回到电脑自动开始";
                    mainClock = Theme.FormatMmSs(snap.WorkTotalSeconds);
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                case EngineState.Resting:
                    ringBrush = _palette.RestGradient;
                    badgeBg = _palette.CyanSoft;
                    badgeFg = _palette.Cyan;
                    dotBrush = _palette.Cyan;
                    badgeLabel = _isEn ? "Resting" : "休息中";
                    subLabel = _isEn ? "Break remaining" : "剩余休息时间";
                    mainClock = Theme.FormatMmSs(snap.RestRemainingSeconds);
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                case EngineState.Reminding:
                    ringBrush = _palette.RemindGradient;
                    badgeBg = _palette.AmberSoft;
                    badgeFg = _palette.Amber;
                    dotBrush = _palette.Amber;
                    badgeLabel = _isEn ? "Break Time" : "该休息啦";
                    subLabel = _isEn ? "Stand up & stretch" : "起身活动一下";
                    mainClock = "00:00";
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                case EngineState.IdlePaused:
                    ringBrush = _palette.Slate;
                    badgeBg = _palette.SlateSoft;
                    badgeFg = _palette.Slate;
                    dotBrush = _palette.Slate;
                    badgeLabel = _isEn ? "Idle Paused" : "无操作暂停";
                    subLabel = _isEn ? "Auto-resumes on return" : "回来后自动恢复";
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                case EngineState.ManualPaused:
                    ringBrush = _palette.Slate;
                    badgeBg = _palette.SlateSoft;
                    badgeFg = _palette.Slate;
                    dotBrush = _palette.Slate;
                    badgeLabel = _isEn ? "Paused" : "已暂停";
                    subLabel = _isEn ? "Click Resume to continue" : "点击恢复继续计时";
                    _pauseResumeBtn.Content = _isEn ? "Resume" : "恢复计时";
                    break;
                case EngineState.TimedDnd:
                    ringBrush = _palette.Slate;
                    badgeBg = _palette.SlateSoft;
                    badgeFg = _palette.Amber;
                    dotBrush = _palette.Amber;
                    badgeLabel = _isEn ? "DND Mode" : "免打扰中";
                    subLabel = _isEn ? "DND remaining" : "免打扰剩余";
                    mainClock = Theme.FormatMmSs(snap.DndRemainingSeconds);
                    _pauseResumeBtn.Content = _isEn ? "End DND" : "结束免打扰";
                    break;
                case EngineState.FullscreenDeferred:
                    ringBrush = _palette.RemindGradient;
                    badgeBg = _palette.AmberSoft;
                    badgeFg = _palette.Amber;
                    dotBrush = _palette.Amber;
                    badgeLabel = _isEn ? "Fullscreen DND" : "全屏免打扰";
                    subLabel = _isEn ? "Will remind after exit" : "退出全屏后提醒";
                    mainClock = "00:00";
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
                default:
                    ringBrush = _palette.Slate;
                    badgeBg = _palette.SlateSoft;
                    badgeFg = _palette.Slate;
                    dotBrush = _palette.Slate;
                    badgeLabel = _isEn ? "Locked" : "锁屏暂停";
                    subLabel = _isEn ? "Resumes on unlock" : "解锁后自动恢复";
                    _pauseResumeBtn.Content = _isEn ? "Pause" : "暂停计时";
                    break;
            }

            _liveDot.Fill = dotBrush;
            _ringTrack.Stroke = _palette.RingTrack;
            _ringArc.Stroke = ringBrush;
            _ringArc.Data = Theme.BuildArcGeometry(81, 81, 74, snap.ProgressRatio);

            _stateBadge.Background = badgeBg;
            _stateBadgeText.Foreground = badgeFg;
            _stateBadgeText.Text = badgeLabel;
            _bigTimerText.Text = mainClock;
            _statusSubtitleText.Text = subLabel;
            _breakNowBtn.Content = (snap.State == EngineState.Resting)
                ? (_isEn ? "End Break Early" : "提前结束休息")
                : (_isEn ? "Take a Break Now" : "立即起来休息");

            if (snap.State == EngineState.Working)
            {
                DateTime nextAt = DateTime.Now.AddSeconds(snap.WorkRemainingSeconds);
                if (_engine.Settings.IdlePauseMinutes > 0)
                {
                    _idleHintText.Text = _isEn
                        ? string.Format("Next break ~{0} · Auto-pauses after {1}m idle", nextAt.ToString("HH:mm"), _engine.Settings.IdlePauseMinutes)
                        : string.Format("预计 {0} 提醒休息 · 无操作满 {1} 分钟自动暂停", nextAt.ToString("HH:mm"), _engine.Settings.IdlePauseMinutes);
                }
                else
                {
                    _idleHintText.Text = _isEn
                        ? string.Format("Next break ~{0}", nextAt.ToString("HH:mm"))
                        : string.Format("预计 {0} 提醒休息", nextAt.ToString("HH:mm"));
                }
            }
            else if (snap.State == EngineState.Snoozing)
            {
                DateTime nextAt = DateTime.Now.AddSeconds(snap.SnoozeRemainingSeconds);
                _idleHintText.Text = _isEn
                    ? string.Format("Focused {0} (incl. snooze) · Next reminder ~{1}", Theme.FormatMmSs(snap.WorkElapsedSeconds), nextAt.ToString("HH:mm"))
                    : string.Format("本轮已专注 {0}（含推迟）· 预计 {1} 再次提醒", Theme.FormatMmSs(snap.WorkElapsedSeconds), nextAt.ToString("HH:mm"));
            }
            else if (snap.State == EngineState.WaitingForReturn)
            {
                _idleHintText.Text = _isEn
                    ? "Break completed · Starts fresh cycle when you return"
                    : "休息完成 · 回到电脑后自动开始新一轮计时";
            }
            else
            {
                _idleHintText.Text = _isEn ? badgeLabel : snap.StatusMessage;
            }

            if (snap.TodayStats != null)
            {
                _statBreaksValue.Text = _isEn ? snap.TodayStats.CompletedBreaks.ToString() : string.Format("{0} 次", snap.TodayStats.CompletedBreaks);
                _statWorkValue.Text = FormatDurationLocalized(snap.TodayStats.ActiveWorkSeconds);
                _statSnoozeValue.Text = _isEn ? snap.TodayStats.SnoozeCount.ToString() : string.Format("{0} 次", snap.TodayStats.SnoozeCount);
            }

            RenderWeekChart();
        }

        private string FormatDurationLocalized(int sec)
        {
            if (!_isEn) return Theme.FormatDurationCn(sec);
            if (sec < 60) return string.Format("{0}s", sec);
            int h = sec / 3600;
            int m = (sec % 3600) / 60;
            return h > 0 ? string.Format("{0}h {1}m", h, m) : string.Format("{0}m", m);
        }

        private void RenderWeekChart()
        {
            List<DayRecord> recent = _engine.Stats.GetRecentDays(7, DateTime.Now);

            System.Text.StringBuilder sig = new System.Text.StringBuilder();
            sig.Append(_isEn ? "en|" : "zh|").Append(_palette.IsDark ? "d|" : "l|");
            for (int i = 0; i < recent.Count; i++)
            {
                sig.Append(recent[i].DateKey).Append(':')
                   .Append(recent[i].CompletedBreaks).Append(':')
                   .Append(recent[i].ActiveWorkSeconds / 60).Append(';');
            }
            string currentSig = sig.ToString();
            if (currentSig == _lastChartSignature)
            {
                return;
            }
            _lastChartSignature = currentSig;

            _weekChartGrid.Children.Clear();
            _weekChartGrid.ColumnDefinitions.Clear();

            int maxBreaks = 1;
            int totalBreaks = 0;
            for (int i = 0; i < recent.Count; i++)
            {
                totalBreaks += recent[i].CompletedBreaks;
                if (recent[i].CompletedBreaks > maxBreaks) maxBreaks = recent[i].CompletedBreaks;
            }

            double avg = totalBreaks / 7.0;
            _weekSummaryText.Text = _isEn
                ? string.Format("7d total {0} · Avg {1:F1}/d", totalBreaks, avg)
                : string.Format("7日共 {0} 次 · 日均 {1:F1}", totalBreaks, avg);

            string[] cnWeek = new string[] { "日", "一", "二", "三", "四", "五", "六" };
            string[] enWeek = new string[] { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

            for (int i = 0; i < recent.Count; i++)
            {
                _weekChartGrid.ColumnDefinitions.Add(new ColumnDefinition());
                DayRecord rec = recent[i];
                bool isToday = (i == recent.Count - 1);

                StackPanel col = new StackPanel();
                col.VerticalAlignment = VerticalAlignment.Bottom;
                col.HorizontalAlignment = HorizontalAlignment.Center;
                col.ToolTip = _isEn
                    ? string.Format("{0}{1}\nBreaks: {2}\nFocus: {3}", rec.DateKey, isToday ? " (Today)" : "", rec.CompletedBreaks, FormatDurationLocalized(rec.ActiveWorkSeconds))
                    : string.Format("{0}{1}\n完成休息：{2} 次\n累计专注：{3}", rec.DateKey, isToday ? "（今日）" : "", rec.CompletedBreaks, Theme.FormatDurationCn(rec.ActiveWorkSeconds));

                TextBlock countTxt = new TextBlock();
                countTxt.Text = rec.CompletedBreaks.ToString();
                countTxt.FontSize = 11;
                countTxt.Foreground = isToday ? _palette.Cyan : (rec.CompletedBreaks > 0 ? _palette.TextSecondary : _palette.TextMuted);
                countTxt.FontWeight = (isToday || rec.CompletedBreaks > 0) ? FontWeights.Bold : FontWeights.Normal;
                countTxt.HorizontalAlignment = HorizontalAlignment.Center;
                countTxt.Margin = new Thickness(0, 0, 0, 5);
                col.Children.Add(countTxt);

                Border track = new Border();
                track.Width = 24;
                track.Height = 60;
                track.CornerRadius = new CornerRadius(8);
                track.Background = _palette.BgSubtle;
                track.BorderBrush = isToday ? _palette.Accent : _palette.Border;
                track.BorderThickness = new Thickness(isToday ? 1.2 : 1.0);
                track.Padding = new Thickness(2);

                Grid trackInner = new Grid();
                trackInner.VerticalAlignment = VerticalAlignment.Bottom;

                Border fillBar = new Border();
                fillBar.HorizontalAlignment = HorizontalAlignment.Stretch;
                fillBar.VerticalAlignment = VerticalAlignment.Bottom;

                if (rec.CompletedBreaks > 0)
                {
                    double ratio = (double)rec.CompletedBreaks / maxBreaks;
                    fillBar.Height = 14.0 + 40.0 * ratio;
                    fillBar.CornerRadius = new CornerRadius(6);
                    fillBar.Background = isToday ? (System.Windows.Media.Brush)_palette.BrandGradient : (System.Windows.Media.Brush)_palette.PrimaryGradient;
                }
                else
                {
                    fillBar.Height = 5;
                    fillBar.CornerRadius = new CornerRadius(3);
                    fillBar.Background = isToday ? _palette.AccentSoft : _palette.Border;
                }

                trackInner.Children.Add(fillBar);
                track.Child = trackInner;
                col.Children.Add(track);

                DateTime dt;
                string dayLabel = isToday ? (_isEn ? "Today" : "今日") : "";
                if (!isToday && DateTime.TryParse(rec.DateKey, out dt))
                {
                    dayLabel = _isEn ? enWeek[(int)dt.DayOfWeek] : ("周" + cnWeek[(int)dt.DayOfWeek]);
                }

                Border lblPill = new Border();
                lblPill.CornerRadius = new CornerRadius(6);
                lblPill.Padding = new Thickness(5, 1.5, 5, 1.5);
                lblPill.Margin = new Thickness(0, 6, 0, 0);
                lblPill.HorizontalAlignment = HorizontalAlignment.Center;
                lblPill.Background = isToday ? _palette.AccentSoft : Brushes.Transparent;

                TextBlock lbl = new TextBlock();
                lbl.Text = dayLabel;
                lbl.FontSize = 10.5;
                lbl.Foreground = isToday ? _palette.Accent : _palette.TextMuted;
                lbl.FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal;
                lblPill.Child = lbl;
                col.Children.Add(lblPill);

                Grid.SetColumn(col, i);
                _weekChartGrid.Children.Add(col);
            }
        }

        private void SwitchTab(bool showOverview)
        {
            _showingOverview = showOverview;
            _overviewView.Visibility = showOverview ? Visibility.Visible : Visibility.Collapsed;
            _settingsView.Visibility = showOverview ? Visibility.Collapsed : Visibility.Visible;
            StyleTabButtons();
            if (!showOverview)
            {
                _saveNoticeText.Text = "";
                LoadSettingsToForm(_engine.Settings);
            }
        }

        private void StyleTabButtons()
        {
            _tabOverviewBtn.Background = _showingOverview ? _palette.BgCard : Brushes.Transparent;
            _tabOverviewBtn.Foreground = _showingOverview ? _palette.Accent : _palette.TextMuted;
            _tabOverviewBtn.FontWeight = FontWeights.SemiBold;

            _tabSettingsBtn.Background = !_showingOverview ? _palette.BgCard : Brushes.Transparent;
            _tabSettingsBtn.Foreground = !_showingOverview ? _palette.Accent : _palette.TextMuted;
            _tabSettingsBtn.FontWeight = FontWeights.SemiBold;
        }

        private static Button CreateIconButton(double w, double h, double radius)
        {
            Button btn = new Button();
            btn.Width = w;
            btn.Height = h;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.Padding = new Thickness(0);
            return btn;
        }

        private static UIElement BuildThemeVectorIcon(bool isDark, System.Windows.Media.Brush stroke)
        {
            Canvas c = new Canvas();
            c.Width = 15;
            c.Height = 15;
            if (isDark)
            {
                Ellipse sun = new Ellipse();
                sun.Width = 6.5;
                sun.Height = 6.5;
                sun.Stroke = stroke;
                sun.StrokeThickness = 1.6;
                Canvas.SetLeft(sun, 4.25);
                Canvas.SetTop(sun, 4.25);
                c.Children.Add(sun);

                double[,] rays = new double[,]
                {
                    {7.5, 0.8, 7.5, 2.4}, {7.5, 12.6, 7.5, 14.2},
                    {0.8, 7.5, 2.4, 7.5}, {12.6, 7.5, 14.2, 7.5},
                    {2.7, 2.7, 3.8, 3.8}, {11.2, 11.2, 12.3, 12.3},
                    {2.7, 12.3, 3.8, 11.2}, {11.2, 3.8, 12.3, 2.7}
                };
                for (int i = 0; i < rays.GetLength(0); i++)
                {
                    Line l = new Line();
                    l.X1 = rays[i, 0]; l.Y1 = rays[i, 1]; l.X2 = rays[i, 2]; l.Y2 = rays[i, 3];
                    l.Stroke = stroke; l.StrokeThickness = 1.5;
                    l.StrokeStartLineCap = PenLineCap.Round; l.StrokeEndLineCap = PenLineCap.Round;
                    c.Children.Add(l);
                }
            }
            else
            {
                Path moon = new Path();
                moon.Data = Geometry.Parse("M 12.5,8.6 A 5.4,5.4 0 1 1 6.4,2.5 A 4.2,4.2 0 0 0 12.5,8.6 Z");
                moon.Stroke = stroke;
                moon.StrokeThickness = 1.6;
                moon.StrokeLineJoin = PenLineJoin.Round;
                c.Children.Add(moon);
            }
            return c;
        }

        private static UIElement BuildMinVectorIcon(System.Windows.Media.Brush stroke)
        {
            Canvas c = new Canvas();
            c.Width = 12;
            c.Height = 12;
            Line l = new Line();
            l.X1 = 1.5; l.Y1 = 6; l.X2 = 10.5; l.Y2 = 6;
            l.Stroke = stroke; l.StrokeThickness = 1.7;
            l.StrokeStartLineCap = PenLineCap.Round; l.StrokeEndLineCap = PenLineCap.Round;
            c.Children.Add(l);
            return c;
        }

        private static UIElement BuildCloseVectorIcon(System.Windows.Media.Brush stroke)
        {
            Canvas c = new Canvas();
            c.Width = 12;
            c.Height = 12;
            Line l1 = new Line();
            l1.X1 = 2.2; l1.Y1 = 2.2; l1.X2 = 9.8; l1.Y2 = 9.8;
            l1.Stroke = stroke; l1.StrokeThickness = 1.7;
            l1.StrokeStartLineCap = PenLineCap.Round; l1.StrokeEndLineCap = PenLineCap.Round;
            c.Children.Add(l1);

            Line l2 = new Line();
            l2.X1 = 9.8; l2.Y1 = 2.2; l2.X2 = 2.2; l2.Y2 = 9.8;
            l2.Stroke = stroke; l2.StrokeThickness = 1.7;
            l2.StrokeStartLineCap = PenLineCap.Round; l2.StrokeEndLineCap = PenLineCap.Round;
            c.Children.Add(l2);
            return c;
        }

        private static Button CreateTabButton(string text)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Height = 30;
            btn.FontFamily = Theme.MainFont;
            btn.FontSize = 12.5;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private Border CreateCard(double padX, double padY)
        {
            Border card = new Border();
            card.CornerRadius = new CornerRadius(14);
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(padX, padY, padX, padY);
            _cards.Add(card);
            return card;
        }

        private Border CreateMetricCard(string label, string initialValue, out TextBlock valueBlock, out TextBlock labelBlock)
        {
            Border card = CreateCard(12, 10);
            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = HorizontalAlignment.Center;

            valueBlock = new TextBlock();
            valueBlock.Text = initialValue;
            valueBlock.FontSize = 17;
            valueBlock.FontWeight = FontWeights.Bold;
            valueBlock.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(valueBlock);

            labelBlock = new TextBlock();
            labelBlock.Text = label;
            labelBlock.FontSize = 11.5;
            labelBlock.HorizontalAlignment = HorizontalAlignment.Center;
            labelBlock.Margin = new Thickness(0, 2, 0, 0);
            _mutedTexts.Add(labelBlock);
            sp.Children.Add(labelBlock);

            card.Child = sp;
            return card;
        }

        private TextBox AddNumberRow(StackPanel parent, string defaultVal, out TextBlock lbl, out TextBlock sub, out TextBlock unitLbl)
        {
            DockPanel row = new DockPanel();
            row.Margin = new Thickness(0, 0, 0, 10);

            StackPanel rightBox = new StackPanel();
            rightBox.Orientation = Orientation.Horizontal;
            rightBox.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(rightBox, Dock.Right);

            TextBox tb = new TextBox();
            tb.Text = defaultVal;
            tb.Width = 56;
            tb.Height = 28;
            tb.FontFamily = Theme.MainFont;
            tb.FontSize = 13;
            tb.TextAlignment = TextAlignment.Center;
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            _numberInputs.Add(tb);
            rightBox.Children.Add(tb);

            unitLbl = new TextBlock();
            unitLbl.FontSize = 12;
            unitLbl.VerticalAlignment = VerticalAlignment.Center;
            unitLbl.Margin = new Thickness(6, 0, 0, 0);
            _secondaryTexts.Add(unitLbl);
            rightBox.Children.Add(unitLbl);

            row.Children.Add(rightBox);

            StackPanel leftText = new StackPanel();
            lbl = new TextBlock();
            lbl.FontSize = 13;
            lbl.FontWeight = FontWeights.Medium;
            _primaryTexts.Add(lbl);
            leftText.Children.Add(lbl);

            sub = new TextBlock();
            sub.FontSize = 11;
            _mutedTexts.Add(sub);
            leftText.Children.Add(sub);

            row.Children.Add(leftText);
            parent.Children.Add(row);
            return tb;
        }

        private CheckBox CreateStyledCheckBox()
        {
            CheckBox cb = new CheckBox();
            cb.FontFamily = Theme.MainFont;
            cb.FontSize = 12.5;
            cb.Margin = new Thickness(0, 5, 0, 5);
            cb.VerticalContentAlignment = VerticalAlignment.Center;
            cb.Cursor = Cursors.Hand;
            _checkBoxes.Add(cb);
            return cb;
        }

        private static int ParseInt(string text, int fallback)
        {
            int val;
            return int.TryParse(text != null ? text.Trim() : "", out val) ? val : fallback;
        }
    }
}
