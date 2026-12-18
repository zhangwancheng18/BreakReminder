using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using BreakReminder.Services;

namespace BreakReminder.UI
{
    public class ReminderWindow : Window
    {
        private enum PopupMode
        {
            Reminding,
            Resting,
            Completed
        }

        private PopupMode _mode;
        private ThemePalette _palette;
        private bool _isEn;
        private bool _isPreviewMode;
        private int _lastFocusedMinutes;
        private HealthTip _currentTip;
        private readonly DispatcherTimer _autoCloseTimer;

        // Core styled containers
        private Border _card;
        private Border _accentBar;
        private Border _badgeBorder;
        private TextBlock _badgeText;
        private TextBlock _brandLabel;
        private TextBlock _titleText;
        private Border _tipCard;
        private Border _catBadge;
        private TextBlock _tipCategoryText;
        private Button _swapTipBtn;
        private TextBlock _tipTitleText;
        private TextBlock _tipDetailText;

        // Mode panels
        private StackPanel _remindingPanel;
        private StackPanel _restingPanel;
        private StackPanel _completedPanel;

        // Buttons
        private Button _startBreakBtn;
        private Button _snoozeBtn;
        private Button _skipBtn;
        private Button _endEarlyBtn;
        private TextBlock _autoHint;

        // Rest ring
        private Ellipse _restBgRing;
        private Path _restProgressArc;
        private TextBlock _restTimeText;
        private TextBlock _restSubText;
        private TextBlock _completedDetailText;

        public event Action StartBreakClicked;
        public event Action SnoozeClicked;
        public event Action SkipClicked;
        public event Action EndBreakEarlyClicked;

        public ReminderWindow(string initialThemeMode, string initialLang)
        {
            _palette = Theme.Get(initialThemeMode);
            _isEn = string.Equals(initialLang, "en", StringComparison.OrdinalIgnoreCase);

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Width = 480;
            SizeToContent = SizeToContent.Height;
            FontFamily = Theme.MainFont;

            _autoCloseTimer = new DispatcherTimer();
            _autoCloseTimer.Interval = TimeSpan.FromMilliseconds(2800);
            _autoCloseTimer.Tick += delegate
            {
                _autoCloseTimer.Stop();
                HideSmooth();
            };

            BuildUi();
            ApplyTheme(_palette);
            ApplyLanguageText();
            _currentTip = TipsProvider.GetNextTip();
            RenderTip();
        }

        public void SetThemeMode(string themeMode)
        {
            _palette = Theme.Get(themeMode);
            ApplyTheme(_palette);
        }

        public void SetLanguage(string lang)
        {
            _isEn = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
            ApplyLanguageText();
            RenderTip();
            if (IsVisible && _mode == PopupMode.Reminding && !_isPreviewMode)
            {
                UpdateRemindingBadgeText(_lastFocusedMinutes > 0 ? _lastFocusedMinutes : 30);
                _titleText.Text = _isEn ? "Time to stand up and move" : "该起来走走了，活动一下吧";
            }
        }

        private void ApplyLanguageText()
        {
            _brandLabel.Text = _isEn ? "BreakReminder" : "轻息 · BreakReminder";
            _swapTipBtn.Content = _isEn ? "Next tip ↻" : "换一条建议 ↻";
            _skipBtn.Content = _isEn ? "Skip" : "跳过本次";
            _endEarlyBtn.Content = _isEn ? "End break early" : "提前结束休息";
            _restSubText.Text = _isEn ? "Step away & relax" : "离开屏幕放松一下";
            _autoHint.Text = _isEn
                ? "Tip: Stepping away for the full break also completes check-in automatically"
                : "提示：直接起身离开电脑，满休息时长后也会自动完成打卡";
        }

        private void BuildUi()
        {
            Border outerPad = new Border();
            outerPad.Padding = new Thickness(20);
            outerPad.Background = Brushes.Transparent;

            _card = new Border();
            _card.CornerRadius = new CornerRadius(18);
            _card.BorderThickness = new Thickness(1);

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.Opacity = 0.42;
            shadow.BlurRadius = 32;
            shadow.ShadowDepth = 10;
            shadow.Direction = 270;
            _card.Effect = shadow;

            _card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            StackPanel root = new StackPanel();

            _accentBar = new Border();
            _accentBar.Height = 5;
            _accentBar.CornerRadius = new CornerRadius(18, 18, 0, 0);
            root.Children.Add(_accentBar);

            StackPanel body = new StackPanel();
            body.Margin = new Thickness(26, 22, 26, 24);

            // Header badge row
            DockPanel headerRow = new DockPanel();
            headerRow.Margin = new Thickness(0, 0, 0, 12);

            _badgeBorder = new Border();
            _badgeBorder.CornerRadius = new CornerRadius(99);
            _badgeBorder.Padding = new Thickness(12, 4, 12, 4);
            _badgeBorder.HorizontalAlignment = HorizontalAlignment.Left;

            _badgeText = new TextBlock();
            _badgeText.Text = "该休息一下了";
            _badgeText.FontSize = 12;
            _badgeText.FontWeight = FontWeights.SemiBold;
            _badgeBorder.Child = _badgeText;

            DockPanel.SetDock(_badgeBorder, Dock.Left);
            headerRow.Children.Add(_badgeBorder);

            _brandLabel = new TextBlock();
            _brandLabel.Text = "轻息 · BreakReminder";
            _brandLabel.FontSize = 11.5;
            _brandLabel.VerticalAlignment = VerticalAlignment.Center;
            _brandLabel.HorizontalAlignment = HorizontalAlignment.Right;
            headerRow.Children.Add(_brandLabel);

            body.Children.Add(headerRow);

            // Main Title
            _titleText = new TextBlock();
            _titleText.Text = "起来走走，活动一下吧";
            _titleText.FontSize = 21;
            _titleText.FontWeight = FontWeights.Bold;
            _titleText.Margin = new Thickness(0, 0, 0, 16);
            body.Children.Add(_titleText);

            // Resting countdown ring
            _restingPanel = new StackPanel();
            _restingPanel.Visibility = Visibility.Collapsed;
            _restingPanel.Margin = new Thickness(0, 2, 0, 16);

            Grid ringGrid = new Grid();
            ringGrid.Width = 166;
            ringGrid.Height = 166;
            ringGrid.HorizontalAlignment = HorizontalAlignment.Center;

            _restBgRing = new Ellipse();
            _restBgRing.Width = 150;
            _restBgRing.Height = 150;
            _restBgRing.StrokeThickness = 10;
            ringGrid.Children.Add(_restBgRing);

            _restProgressArc = new Path();
            _restProgressArc.StrokeThickness = 10;
            _restProgressArc.StrokeStartLineCap = PenLineCap.Round;
            _restProgressArc.StrokeEndLineCap = PenLineCap.Round;
            ringGrid.Children.Add(_restProgressArc);

            StackPanel centerRingText = new StackPanel();
            centerRingText.VerticalAlignment = VerticalAlignment.Center;
            centerRingText.HorizontalAlignment = HorizontalAlignment.Center;

            _restTimeText = new TextBlock();
            _restTimeText.Text = "03:00";
            _restTimeText.FontSize = 34;
            _restTimeText.FontWeight = FontWeights.Bold;
            _restTimeText.HorizontalAlignment = HorizontalAlignment.Center;
            centerRingText.Children.Add(_restTimeText);

            _restSubText = new TextBlock();
            _restSubText.Text = "离开屏幕放松一下";
            _restSubText.FontSize = 11.5;
            _restSubText.HorizontalAlignment = HorizontalAlignment.Center;
            _restSubText.Margin = new Thickness(0, 2, 0, 0);
            centerRingText.Children.Add(_restSubText);

            ringGrid.Children.Add(centerRingText);
            _restingPanel.Children.Add(ringGrid);
            body.Children.Add(_restingPanel);

            // Tip Card
            _tipCard = new Border();
            _tipCard.CornerRadius = new CornerRadius(12);
            _tipCard.BorderThickness = new Thickness(1);
            _tipCard.Padding = new Thickness(15, 13, 15, 13);
            _tipCard.Margin = new Thickness(0, 0, 0, 18);

            StackPanel tipStack = new StackPanel();

            DockPanel tipHeader = new DockPanel();
            tipHeader.Margin = new Thickness(0, 0, 0, 7);

            _catBadge = new Border();
            _catBadge.CornerRadius = new CornerRadius(99);
            _catBadge.Padding = new Thickness(9, 2, 9, 2);
            _tipCategoryText = new TextBlock();
            _tipCategoryText.FontSize = 11;
            _tipCategoryText.FontWeight = FontWeights.SemiBold;
            _catBadge.Child = _tipCategoryText;
            DockPanel.SetDock(_catBadge, Dock.Left);
            tipHeader.Children.Add(_catBadge);

            _swapTipBtn = new Button();
            _swapTipBtn.Content = "换一条建议 ↻";
            _swapTipBtn.Background = Brushes.Transparent;
            _swapTipBtn.BorderThickness = new Thickness(0);
            _swapTipBtn.FontSize = 11.5;
            _swapTipBtn.FontFamily = Theme.MainFont;
            _swapTipBtn.Cursor = Cursors.Hand;
            _swapTipBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _swapTipBtn.Click += delegate
            {
                _currentTip = TipsProvider.GetNextTip();
                RenderTip();
            };
            tipHeader.Children.Add(_swapTipBtn);
            tipStack.Children.Add(tipHeader);

            _tipTitleText = new TextBlock();
            _tipTitleText.FontSize = 14.5;
            _tipTitleText.FontWeight = FontWeights.SemiBold;
            _tipTitleText.Margin = new Thickness(0, 0, 0, 4);
            tipStack.Children.Add(_tipTitleText);

            _tipDetailText = new TextBlock();
            _tipDetailText.FontSize = 12.5;
            _tipDetailText.TextWrapping = TextWrapping.Wrap;
            _tipDetailText.LineHeight = 19;
            tipStack.Children.Add(_tipDetailText);

            _tipCard.Child = tipStack;
            body.Children.Add(_tipCard);

            // Reminding Action Buttons
            _remindingPanel = new StackPanel();

            _startBreakBtn = Theme.CreatePillButton("开始休息（3 分钟）", _palette.PrimaryGradient, Brushes.White, _palette.AccentHover, 44, 14.5, 20, 10);
            _startBreakBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            _startBreakBtn.Click += delegate
            {
                if (_isPreviewMode) { HideSmooth(); return; }
                if (StartBreakClicked != null) StartBreakClicked();
            };
            _remindingPanel.Children.Add(_startBreakBtn);

            Grid secondaryRow = new Grid();
            secondaryRow.Margin = new Thickness(0, 10, 0, 0);
            secondaryRow.ColumnDefinitions.Add(new ColumnDefinition());
            secondaryRow.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(10) });
            secondaryRow.ColumnDefinitions.Add(new ColumnDefinition());

            _snoozeBtn = Theme.CreatePillButton("推迟 5 分钟", _palette.BgSubtle, _palette.TextPrimary, _palette.BgHover, 38, 13, 12, 9);
            _snoozeBtn.Click += delegate
            {
                if (_isPreviewMode) { HideSmooth(); return; }
                if (SnoozeClicked != null) SnoozeClicked();
            };
            Grid.SetColumn(_snoozeBtn, 0);
            secondaryRow.Children.Add(_snoozeBtn);

            _skipBtn = Theme.CreatePillButton("跳过本次", _palette.BgSubtle, _palette.TextSecondary, _palette.BgHover, 38, 13, 12, 9);
            _skipBtn.Click += delegate
            {
                if (_isPreviewMode) { HideSmooth(); return; }
                if (SkipClicked != null) SkipClicked();
            };
            Grid.SetColumn(_skipBtn, 2);
            secondaryRow.Children.Add(_skipBtn);

            _remindingPanel.Children.Add(secondaryRow);

            _autoHint = new TextBlock();
            _autoHint.Text = "提示：直接起身离开电脑，满休息时长后也会自动完成打卡";
            _autoHint.FontSize = 11;
            _autoHint.HorizontalAlignment = HorizontalAlignment.Center;
            _autoHint.Margin = new Thickness(0, 12, 0, 0);
            _remindingPanel.Children.Add(_autoHint);

            body.Children.Add(_remindingPanel);

            // Resting bottom button
            _endEarlyBtn = Theme.CreatePillButton("提前结束休息", _palette.BgSubtle, _palette.TextSecondary, _palette.BgHover, 38, 13, 20, 9);
            _endEarlyBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _endEarlyBtn.Margin = new Thickness(0, 6, 0, 0);
            _endEarlyBtn.Click += delegate { if (EndBreakEarlyClicked != null) EndBreakEarlyClicked(); };
            _restingPanel.Children.Add(_endEarlyBtn);

            // Completed panel
            _completedPanel = new StackPanel();
            _completedPanel.Visibility = Visibility.Collapsed;
            _completedPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _completedPanel.Margin = new Thickness(0, 4, 0, 6);

            _completedDetailText = new TextBlock();
            _completedDetailText.Text = "今日已完成 1 次健康休息，开启新一轮专注！";
            _completedDetailText.FontSize = 13.5;
            _completedDetailText.HorizontalAlignment = HorizontalAlignment.Center;
            _completedPanel.Children.Add(_completedDetailText);

            body.Children.Add(_completedPanel);

            root.Children.Add(body);
            _card.Child = root;
            outerPad.Child = _card;
            Content = outerPad;
        }

        private void ApplyTheme(ThemePalette p)
        {
            _card.Background = p.BgCard;
            _card.BorderBrush = p.BorderStrong;
            _brandLabel.Foreground = p.TextMuted;
            _titleText.Foreground = p.TextPrimary;

            _tipCard.Background = p.BgSubtle;
            _tipCard.BorderBrush = p.Border;
            _catBadge.Background = p.AccentSoft;
            _tipCategoryText.Foreground = p.Accent;
            _swapTipBtn.Foreground = p.TextMuted;
            _tipTitleText.Foreground = p.TextPrimary;
            _tipDetailText.Foreground = p.TextSecondary;

            _restBgRing.Stroke = p.RingTrack;
            _restProgressArc.Stroke = p.RestGradient;
            _restTimeText.Foreground = p.TextPrimary;
            _restSubText.Foreground = p.TextSecondary;
            _completedDetailText.Foreground = p.TextSecondary;
            _autoHint.Foreground = p.TextMuted;

            _startBreakBtn.Background = p.PrimaryGradient;
            _startBreakBtn.Foreground = Brushes.White;
            Theme.ApplyButtonTemplate(_startBreakBtn, p.AccentHover, 10, null);

            _snoozeBtn.Background = p.BgSubtle;
            _snoozeBtn.Foreground = p.TextPrimary;
            Theme.ApplyButtonTemplate(_snoozeBtn, p.BgHover, 9, p.Border);

            _skipBtn.Background = p.BgSubtle;
            _skipBtn.Foreground = p.TextSecondary;
            Theme.ApplyButtonTemplate(_skipBtn, p.BgHover, 9, p.Border);

            _endEarlyBtn.Background = p.BgSubtle;
            _endEarlyBtn.Foreground = p.TextSecondary;
            Theme.ApplyButtonTemplate(_endEarlyBtn, p.BgHover, 9, p.Border);

            ApplyModeAccents();
        }

        private void ApplyModeAccents()
        {
            if (_mode == PopupMode.Resting)
            {
                _accentBar.Background = _palette.RestGradient;
                _badgeBorder.Background = _palette.CyanSoft;
                _badgeText.Foreground = _palette.Cyan;
            }
            else if (_mode == PopupMode.Completed)
            {
                _accentBar.Background = _palette.SuccessGradient;
                _badgeBorder.Background = _palette.EmeraldSoft;
                _badgeText.Foreground = _palette.Emerald;
            }
            else
            {
                _accentBar.Background = _palette.RemindGradient;
                _badgeBorder.Background = _palette.AmberSoft;
                _badgeText.Foreground = _palette.Amber;
            }
        }

        private void RenderTip()
        {
            if (_currentTip == null) return;
            _tipCategoryText.Text = _currentTip.GetCategory(_isEn);
            _tipTitleText.Text = _currentTip.GetTitle(_isEn);
            _tipDetailText.Text = _currentTip.GetDetail(_isEn);
        }

        public void ShowPreview(int workMinutes, int breakMinutes, int snoozeMinutes, HealthTip tip)
        {
            _autoCloseTimer.Stop();
            _isPreviewMode = true;
            _mode = PopupMode.Reminding;
            _currentTip = tip != null ? tip : TipsProvider.GetNextTip();
            RenderTip();
            ApplyModeAccents();
            ApplyLanguageText();

            _badgeText.Text = _isEn
                ? string.Format("Preview · Every {0} min focus", workMinutes)
                : string.Format("预览模式 · 每专注 {0} 分钟提醒", workMinutes);
            _titleText.Text = _isEn ? "Time to stand up and move" : "该起来走走了，活动一下吧";
            _startBreakBtn.Content = _isEn
                ? string.Format("Close Preview (Break: {0} min)", breakMinutes)
                : string.Format("关闭预览（休息时长 {0} 分钟）", breakMinutes);
            _snoozeBtn.Content = _isEn
                ? string.Format("Snooze {0} min", snoozeMinutes)
                : string.Format("推迟 {0} 分钟", snoozeMinutes);
            _autoHint.Text = _isEn
                ? "Preview mode: clicking any button closes this card without affecting your timer or stats"
                : "预览模式：点击任意按钮仅关闭预览，不会影响当前专注计时与统计";

            _remindingPanel.Visibility = Visibility.Visible;
            _restingPanel.Visibility = Visibility.Collapsed;
            _completedPanel.Visibility = Visibility.Collapsed;
            _tipCard.Visibility = Visibility.Visible;

            ShowCenteredNoActivate();
        }

        public void ShowReminder(int focusedMinutes, int breakMinutes, int snoozeMinutes, HealthTip tip)
        {
            _autoCloseTimer.Stop();
            _isPreviewMode = false;
            _mode = PopupMode.Reminding;
            _lastFocusedMinutes = focusedMinutes;
            _currentTip = tip != null ? tip : TipsProvider.GetNextTip();
            RenderTip();
            ApplyModeAccents();
            ApplyLanguageText();

            UpdateRemindingBadgeText(focusedMinutes);
            _titleText.Text = _isEn ? "Time to stand up and move" : "该起来走走了，活动一下吧";
            _startBreakBtn.Content = _isEn
                ? string.Format("Start Break ({0} min)", breakMinutes)
                : string.Format("开始休息（{0} 分钟）", breakMinutes);
            _snoozeBtn.Content = _isEn
                ? string.Format("Snooze {0} min", snoozeMinutes)
                : string.Format("推迟 {0} 分钟", snoozeMinutes);

            _remindingPanel.Visibility = Visibility.Visible;
            _restingPanel.Visibility = Visibility.Collapsed;
            _completedPanel.Visibility = Visibility.Collapsed;
            _tipCard.Visibility = Visibility.Visible;

            ShowCenteredNoActivate();
        }

        public void UpdateRemindingMinutes(int focusedMinutes)
        {
            if (!IsVisible || _isPreviewMode || _mode != PopupMode.Reminding) return;
            if (focusedMinutes == _lastFocusedMinutes) return;
            _lastFocusedMinutes = focusedMinutes;
            UpdateRemindingBadgeText(focusedMinutes);
        }

        private void UpdateRemindingBadgeText(int focusedMinutes)
        {
            _badgeText.Text = _isEn
                ? string.Format("Focused {0} min · Time for a break", focusedMinutes)
                : string.Format("已专注 {0} 分钟 · 休息时刻", focusedMinutes);
        }

        public void ShowResting(EngineSnapshot snap, HealthTip tip)
        {
            _autoCloseTimer.Stop();
            _isPreviewMode = false;
            bool wasResting = (_mode == PopupMode.Resting && IsVisible);
            _mode = PopupMode.Resting;
            ApplyModeAccents();
            ApplyLanguageText();

            if (!wasResting)
            {
                _currentTip = tip != null ? tip : TipsProvider.GetNextTip();
                RenderTip();
            }

            _badgeText.Text = _isEn ? "Break Countdown" : "休息倒计时";
            _titleText.Text = _isEn ? "Resting — look away from the screen" : "正在休息中，离开屏幕走动一下";

            _remindingPanel.Visibility = Visibility.Collapsed;
            _restingPanel.Visibility = Visibility.Visible;
            _completedPanel.Visibility = Visibility.Collapsed;
            _tipCard.Visibility = Visibility.Visible;

            UpdateRestCountdown(snap);

            if (!IsVisible)
            {
                ShowCenteredNoActivate();
            }
        }

        public void UpdateRestCountdown(EngineSnapshot snap)
        {
            if (snap == null) return;
            _restTimeText.Text = Theme.FormatMmSs(snap.RestRemainingSeconds);
            _restProgressArc.Data = Theme.BuildArcGeometry(83, 83, 75, snap.ProgressRatio);
        }

        public void ShowBreakCompleted(int completedToday)
        {
            _isPreviewMode = false;
            _mode = PopupMode.Completed;
            ApplyModeAccents();
            ApplyLanguageText();

            _badgeText.Text = _isEn ? "✓ Break Complete" : "✓ 休息完成";
            _titleText.Text = _isEn ? "Refreshed and ready to go!" : "元气满满，欢迎回来！";
            _completedDetailText.Text = _isEn
                ? string.Format("Completed {0} break(s) today. Starting your next focus cycle.", completedToday)
                : string.Format("今日已完成 {0} 次健康休息，已为您开启新一轮专注计时。", completedToday);

            _remindingPanel.Visibility = Visibility.Collapsed;
            _restingPanel.Visibility = Visibility.Collapsed;
            _completedPanel.Visibility = Visibility.Visible;
            _tipCard.Visibility = Visibility.Collapsed;

            if (!IsVisible)
            {
                ShowCenteredNoActivate();
            }
            else
            {
                CenterOnActiveMonitor();
            }

            _autoCloseTimer.Stop();
            _autoCloseTimer.Start();
        }

        public void HideSmooth()
        {
            _autoCloseTimer.Stop();
            if (!IsVisible) return;
            Hide();
        }

        public void HideIfStale()
        {
            if (!IsVisible) return;
            if (_isPreviewMode) return;
            if (_mode == PopupMode.Completed) return;
            HideSmooth();
        }

        private void ShowCenteredNoActivate()
        {
            Opacity = 0.0;
            ShowActivated = false;
            Show();
            UpdateLayout();
            CenterOnActiveMonitor();

            DoubleAnimation fade = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(220)));
            fade.EasingFunction = new QuadraticEase() { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, fade);
        }

        private void CenterOnActiveMonitor()
        {
            try
            {
                System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
                System.Windows.Forms.Screen screen = System.Windows.Forms.Screen.FromPoint(cursor);
                System.Drawing.Rectangle area = screen.WorkingArea;

                double scaleX = 1.0;
                double scaleY = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformFromDevice;
                    scaleX = m.M11;
                    scaleY = m.M22;
                }

                double areaLeft = area.Left * scaleX;
                double areaTop = area.Top * scaleY;
                double areaW = area.Width * scaleX;
                double areaH = area.Height * scaleY;

                double winW = ActualWidth > 0 ? ActualWidth : Width;
                double winH = ActualHeight > 0 ? ActualHeight : 360;

                Left = areaLeft + (areaW - winW) / 2.0;
                Top = areaTop + (areaH - winH) / 2.0;
            }
            catch
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }
    }
}
