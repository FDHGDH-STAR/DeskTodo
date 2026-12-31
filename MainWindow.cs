using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeskTodo
{
    public class MainWindow : Window
    {
        private readonly TaskStore _store;
        private readonly DesktopHost _desktopHost;
        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _boundsSaveTimer;

        private string _currentDayKey;
        private string _lastClockText;
        private bool _isSuppressingBoundsSave;
        private bool _addAsDaily;
        private bool _showCompleted;

        private Point _dragStartPoint;
        private bool _dragArmed;

        // UI refs
        private Border _windowCard;
        private TextBlock _clockTimeText;
        private TextBlock _clockDateText;
        private Button _completedBtn;
        private Path _completedIconPath;
        private Button _lockBtn;
        private Path _lockIconPath;
        private Button _refreshBtn;
        private RotateTransform _refreshSpin;
        private Button _addBtn;
        private Border _inlineAddPanel;
        private TextBox _inlineInput;
        private TextBlock _inlinePlaceholder;
        private Button _inlineDailyBtn;
        private StackPanel _taskListPanel;
        private TextBlock _emptyText;
        private Border _completedSection;
        private TextBlock _completedHeaderText;
        private Button _clearCompletedBtn;
        private StackPanel _completedListPanel;

        private static readonly Brush BrushTextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xF6, 0xF8, 0xFB)));
        private static readonly Brush BrushTextMuted = Freeze(new SolidColorBrush(Color.FromArgb(0xB8, 0xDC, 0xE3, 0xEE)));
        private static readonly Brush BrushTextDim = Freeze(new SolidColorBrush(Color.FromArgb(0x8E, 0xC8, 0xD2, 0xE0)));
        private static readonly Brush BrushAccent = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF)));
        private static readonly Brush BrushAccentSoft = Freeze(new SolidColorBrush(Color.FromArgb(0x28, 0x60, 0xCD, 0xFF)));
        private static readonly Brush BrushAccentBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x78, 0x60, 0xCD, 0xFF)));
        private static readonly Brush BrushHitTransparent = Freeze(new SolidColorBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)));
        private static readonly Brush BrushCheckRing = Freeze(new SolidColorBrush(Color.FromArgb(0xD8, 0xE8, 0xEE, 0xF5)));
        private static readonly Brush BrushCheckTickDark = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x15, 0x20)));
        private static readonly Brush BrushDivider = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush BrushInputBg = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0x0A, 0x0E, 0x16)));
        private static readonly Brush BrushInputBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush BrushEditBg = Freeze(new SolidColorBrush(Color.FromArgb(0xB8, 0x14, 0x19, 0x22)));
        private static readonly Brush BrushMenuBg = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x24, 0x2E)));
        private static readonly Brush BrushMenuBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush BrushMenuHover = Freeze(new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush BrushDanger = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A)));

        private static readonly DropShadowEffect TextLegibilityShadow = Freeze(new DropShadowEffect
        {
            Color = Colors.Black,
            Direction = 270,
            ShadowDepth = 1,
            BlurRadius = 5,
            Opacity = 0.78
        });

        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        private static readonly FontFamily ClockFont = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");

        public DesktopHost Host
        {
            get { return _desktopHost; }
        }

        public bool IsLocked
        {
            get { return _store.Data.Settings.IsLocked; }
        }

        public double BackgroundOpacity
        {
            get { return _store.Data.Settings.BackgroundOpacity; }
        }

        public MainWindow(TaskStore store)
        {
            _store = store;
            _currentDayKey = TaskStore.TodayKey(DateTime.Now);
            _store.PerformDailyMaintenance(DateTime.Now);

            Title = "DeskTodo";
            ShowInTaskbar = false;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            FocusVisualStyle = null;
            FontFamily = UiFont;
            Foreground = BrushTextPrimary;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 620;

            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            _desktopHost = new DesktopHost(this);

            ApplyInitialWindowBounds();
            BuildUi();
            RefreshTasks();

            SourceInitialized += OnSourceInitialized;
            LocationChanged += OnBoundsChanged;
            Deactivated += delegate
            {
                CollapseInlineAdd();
                _desktopHost.SendToDesktopLayer();
            };
            StateChanged += OnStateChanged;
            Closing += OnWindowClosing;

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += delegate
            {
                UpdateClockAndCheckDay();
                _desktopHost.SendToDesktopLayer();
            };
            _clockTimer.Start();

            _boundsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _boundsSaveTimer.Tick += delegate
            {
                _boundsSaveTimer.Stop();
                PersistWindowBounds();
            };

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.TimeChanged += OnSystemTimeChanged;
        }

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _desktopHost.Attach();
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (WindowState != WindowState.Normal)
            {
                WindowState = WindowState.Normal;
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                Dispatcher.BeginInvoke(new Action(CheckDayRollover));
            }
        }

        private void OnSystemTimeChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(CheckDayRollover));
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _clockTimer.Stop();
            _boundsSaveTimer.Stop();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.TimeChanged -= OnSystemTimeChanged;
            PersistWindowBounds();
            _desktopHost.Dispose();
        }

        private void ApplyInitialWindowBounds()
        {
            _isSuppressingBoundsSave = true;
            try
            {
                WidgetSettings s = _store.Data.Settings;
                Width = s.Width;

                if (s.HasSavedPosition)
                {
                    Left = s.Left;
                    Top = s.Top;
                    ClampToVirtualScreen();
                }
                else
                {
                    ResetPositionToTopRight(false);
                }
            }
            finally
            {
                _isSuppressingBoundsSave = false;
            }
        }

        private void ClampToVirtualScreen()
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            if (Left + Width < vLeft + 60 || Left > vRight - 60 || Top < vTop - 20 || Top > vBottom - 40)
            {
                ResetPositionToTopRight(false);
            }
        }

        public void ResetPositionToTopRight(bool save)
        {
            _isSuppressingBoundsSave = true;
            try
            {
                Rect work = SystemParameters.WorkArea;
                Width = 310;
                Left = work.Right - Width - 28;
                Top = work.Top + 28;
            }
            finally
            {
                _isSuppressingBoundsSave = false;
            }

            if (save)
            {
                PersistWindowBounds();
            }
        }

        private void OnBoundsChanged(object sender, EventArgs e)
        {
            if (_isSuppressingBoundsSave || !IsLoaded) return;
            _boundsSaveTimer.Stop();
            _boundsSaveTimer.Start();
        }

        private void PersistWindowBounds()
        {
            if (double.IsNaN(Left) || double.IsNaN(Top) || Width < 100) return;
            WidgetSettings s = _store.Data.Settings;
            s.Left = Math.Round(Left);
            s.Top = Math.Round(Top);
            s.Width = Math.Round(Width);
            s.HasSavedPosition = true;
            _store.Save();
        }

        public void ToggleLock()
        {
            _store.Data.Settings.IsLocked = !_store.Data.Settings.IsLocked;
            _store.Save();
            ApplyWindowSurface();
        }

        public void SetBackgroundOpacity(double opacity)
        {
            if (opacity < 0.0) opacity = 0.0;
            if (opacity > 0.85) opacity = 0.85;
            _store.Data.Settings.BackgroundOpacity = opacity;
            _store.Save();
            RefreshTasks();
        }

        public void TriggerRefresh(bool forceResetDaily)
        {
            PlayRefreshSpin();
            if (forceResetDaily)
            {
                _store.ResetAllDailyTasks();
            }
            else
            {
                _store.Reload();
                _store.PerformDailyMaintenance(DateTime.Now);
                _currentDayKey = TaskStore.TodayKey(DateTime.Now);
            }
            RefreshTasks();
            _desktopHost.SendToDesktopLayer();
        }

        public bool IsCompletedPanelOpen
        {
            get { return _showCompleted; }
        }

        public void ToggleCompletedPanel()
        {
            SetCompletedPanelOpen(!_showCompleted);
        }

        public void SetCompletedPanelOpen(bool open)
        {
            _showCompleted = open;
            UpdateCompletedIconVisual();
            RefreshCompletedPanel();
        }

        public void ClearCompletedHistory()
        {
            _store.ClearCompletedHistory();
            RefreshCompletedPanel();
        }

        public void OpenInlineAdd()
        {
            _inlineAddPanel.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                _inlineInput.Focus();
                Keyboard.Focus(_inlineInput);
            }));
        }

        private void CollapseInlineAdd()
        {
            if (_inlineAddPanel == null || _inlineAddPanel.Visibility != Visibility.Visible) return;
            _inlineAddPanel.Visibility = Visibility.Collapsed;
            _inlineInput.Clear();
            if (_addAsDaily)
            {
                _addAsDaily = false;
                UpdateInlineDailyVisual();
            }
        }

        private void UpdateClockAndCheckDay()
        {
            DateTime now = DateTime.Now;
            string timeStr = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (timeStr != _lastClockText && _clockTimeText != null)
            {
                _lastClockText = timeStr;
                _clockTimeText.Text = timeStr;
                string[] weekdays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                _clockDateText.Text = string.Format(
                    CultureInfo.InvariantCulture, "{0}月{1}日 {2}", now.Month, now.Day, weekdays[(int)now.DayOfWeek]);
            }
            CheckDayRollover();
        }

        private void CheckDayRollover()
        {
            DateTime now = DateTime.Now;
            string today = TaskStore.TodayKey(now);
            if (today != _currentDayKey)
            {
                _currentDayKey = today;
                _lastClockText = null;
                _store.PerformDailyMaintenance(now);
                UpdateClockAndCheckDay();
                RefreshTasks();
            }
        }

        private void BuildUi()
        {
            // Single unified translucent rounded window matching user's exact glass look.
            _windowCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 8, 12, 10),
                Margin = new Thickness(2)
            };
            AttachWindowDragHandlers(_windowCard);

            var rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0 Top-right buttons
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1 Collapsible inline add
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2 Task list
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3 Collapsible completed list

            // --- Row 0: Minimal top bar (Left: Clock + Date, Right: Refresh + Add) ---
            var topBar = new DockPanel
            {
                LastChildFill = true,
                Margin = new Thickness(0, 0, 0, 6)
            };

            var btnGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(btnGroup, Dock.Right);

            // Completed history toggle icon button
            _completedIconPath = new Path
            {
                Width = 13,
                Height = 13,
                Stretch = Stretch.Uniform,
                Stroke = BrushTextMuted,
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse("M11.6,6.5 A5.1,5.1 0 1 1 9.4,2.3 M4.3,6.6 L6.1,8.4 L11.0,3.1")
            };
            _completedBtn = CreateMinimalIconButton(_completedIconPath, "查看已完成任务");
            _completedBtn.Click += delegate { ToggleCompletedPanel(); };
            btnGroup.Children.Add(_completedBtn);

            // Lock/Unlock icon button (closed padlock when locked, open shackle when unlocked)
            _lockIconPath = new Path
            {
                Width = 13,
                Height = 13,
                Stretch = Stretch.Uniform,
                Stroke = BrushTextMuted,
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            _lockBtn = CreateMinimalIconButton(_lockIconPath, "锁定/解锁桌面位置");
            _lockBtn.Margin = new Thickness(3, 0, 0, 0);
            _lockBtn.Click += delegate { ToggleLock(); };
            btnGroup.Children.Add(_lockBtn);

            // Refresh icon button
            _refreshSpin = new RotateTransform(0, 6.5, 6.5);
            var refreshPath = new Path
            {
                Width = 13,
                Height = 13,
                Stretch = Stretch.Uniform,
                Stroke = BrushTextMuted,
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                RenderTransform = _refreshSpin,
                Data = Geometry.Parse("M11.2,4.5 A5,5 0 1 0 11.4,8.2 M11.4,1.6 V4.8 H8.2")
            };
            _refreshBtn = CreateMinimalIconButton(refreshPath, "刷新列表（右键可重置重复任务）");
            _refreshBtn.Margin = new Thickness(3, 0, 0, 0);
            _refreshBtn.Click += delegate { TriggerRefresh(false); };
            _refreshBtn.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs me)
            {
                me.Handled = true;
                TriggerRefresh(true);
            };
            btnGroup.Children.Add(_refreshBtn);

            // Add (+) icon button
            var addPath = new Path
            {
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                Stroke = BrushTextMuted,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = Geometry.Parse("M6,1 V11 M1,6 H11")
            };
            _addBtn = CreateMinimalIconButton(addPath, "添加新任务");
            _addBtn.Margin = new Thickness(3, 0, 0, 0);
            _addBtn.Click += delegate
            {
                if (_inlineAddPanel.Visibility == Visibility.Visible)
                {
                    CollapseInlineAdd();
                }
                else
                {
                    OpenInlineAdd();
                }
            };
            btnGroup.Children.Add(_addBtn);

            topBar.Children.Add(btnGroup);

            // Minimal top-left clock + date (balances the top-right actions cleanly)
            var clockPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0)
            };
            _clockTimeText = new TextBlock
            {
                FontFamily = ClockFont,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushTextPrimary,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            _clockDateText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = BrushTextMuted,
                Margin = new Thickness(8, 0, 0, 2),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            clockPanel.Children.Add(_clockTimeText);
            clockPanel.Children.Add(_clockDateText);
            UpdateClockAndCheckDay();
            topBar.Children.Add(clockPanel);

            Grid.SetRow(topBar, 0);
            rootGrid.Children.Add(topBar);

            // --- Row 1: Inline Add Bar (hidden until '+' clicked) ---
            _inlineAddPanel = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = BrushInputBg,
                BorderBrush = BrushInputBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 5, 6, 5),
                Margin = new Thickness(0, 4, 2, 8)
            };
            var addGrid = new Grid();
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var inputHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _inlinePlaceholder = new TextBlock
            {
                Text = "输入任务，回车添加...",
                FontSize = 13,
                Foreground = BrushTextDim,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0)
            };
            _inlineInput = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = BrushTextPrimary,
                CaretBrush = BrushAccent,
                SelectionBrush = BrushAccentSoft,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 1, 6, 1)
            };
            _inlineInput.TextChanged += delegate
            {
                _inlinePlaceholder.Visibility = string.IsNullOrEmpty(_inlineInput.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _inlineInput.KeyDown += OnInlineInputKeyDown;

            inputHost.Children.Add(_inlinePlaceholder);
            inputHost.Children.Add(_inlineInput);
            addGrid.Children.Add(inputHost);

            _inlineDailyBtn = new Button
            {
                Content = "↻ 每日",
                FontSize = 11,
                Padding = new Thickness(7, 2.5, 7, 2.5),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "开启后为每日重复任务：当天勾完消失，次日自动恢复",
                Template = CreateFlatButtonTemplate(new CornerRadius(6))
            };
            _inlineDailyBtn.Click += delegate
            {
                _addAsDaily = !_addAsDaily;
                UpdateInlineDailyVisual();
                _inlineInput.Focus();
            };
            Grid.SetColumn(_inlineDailyBtn, 1);
            addGrid.Children.Add(_inlineDailyBtn);
            UpdateInlineDailyVisual();

            _inlineAddPanel.Child = addGrid;
            Grid.SetRow(_inlineAddPanel, 1);
            rootGrid.Children.Add(_inlineAddPanel);

            // --- Row 2: Scrollable Task List ---
            var scroll = new ScrollViewer
            {
                Background = Brushes.Transparent,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
                MaxHeight = 540
            };
            ApplySlimScrollViewerStyle(scroll);

            var listHost = new StackPanel { Orientation = Orientation.Vertical };
            _taskListPanel = new StackPanel { Orientation = Orientation.Vertical };
            listHost.Children.Add(_taskListPanel);

            _emptyText = new TextBlock
            {
                Text = "今日任务已清空",
                FontSize = 13,
                Foreground = BrushTextDim,
                Margin = new Thickness(4, 6, 4, 8),
                Visibility = Visibility.Collapsed
            };
            listHost.Children.Add(_emptyText);

            scroll.Content = listHost;
            Grid.SetRow(scroll, 2);
            rootGrid.Children.Add(scroll);

            // --- Row 3: Collapsible Completed History + Clear ---
            _completedSection = new Border
            {
                Visibility = Visibility.Collapsed,
                BorderBrush = BrushDivider,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 8, 0, 2),
                Margin = new Thickness(0, 6, 0, 0)
            };
            var compStack = new StackPanel();
            var compTop = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };

            var compActions = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(compActions, Dock.Right);

            _clearCompletedBtn = new Button
            {
                Content = "清理",
                FontSize = 11.5,
                Foreground = BrushDanger,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Padding = new Thickness(4, 0, 4, 0),
                Focusable = false,
                ToolTip = "清空全部已完成记录（不影响重复任务次日恢复）",
                Template = CreateFlatButtonTemplate(new CornerRadius(4))
            };
            _clearCompletedBtn.Click += delegate { ClearCompletedHistory(); };
            compActions.Children.Add(_clearCompletedBtn);

            var hideCompBtn = new Button
            {
                Content = "收起",
                FontSize = 11.5,
                Foreground = BrushTextMuted,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Padding = new Thickness(4, 0, 2, 0),
                Margin = new Thickness(6, 0, 0, 0),
                Focusable = false,
                Template = CreateFlatButtonTemplate(new CornerRadius(4))
            };
            hideCompBtn.Click += delegate { SetCompletedPanelOpen(false); };
            compActions.Children.Add(hideCompBtn);

            compTop.Children.Add(compActions);

            _completedHeaderText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = BrushTextMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            compTop.Children.Add(_completedHeaderText);
            compStack.Children.Add(compTop);

            var compScroll = new ScrollViewer
            {
                MaxHeight = 165,
                Background = Brushes.Transparent,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            ApplySlimScrollViewerStyle(compScroll);
            _completedListPanel = new StackPanel { Orientation = Orientation.Vertical };
            compScroll.Content = _completedListPanel;
            compStack.Children.Add(compScroll);

            _completedSection.Child = compStack;
            Grid.SetRow(_completedSection, 3);
            rootGrid.Children.Add(_completedSection);

            _windowCard.Child = rootGrid;
            Content = _windowCard;
            ApplyWindowSurface();
            UpdateCompletedIconVisual();
        }

        private void ApplyWindowSurface()
        {
            if (_windowCard == null) return;
            double op = _store.Data.Settings.BackgroundOpacity;
            bool isZero = (op <= 0.005);

            if (isZero)
            {
                _windowCard.Background = BrushHitTransparent;
                _windowCard.BorderBrush = Brushes.Transparent;
                _windowCard.BorderThickness = new Thickness(0);
            }
            else
            {
                byte bgAlpha = (byte)Math.Round(op * 255.0);
                var bg = new SolidColorBrush(Color.FromArgb(bgAlpha, 0x10, 0x14, 0x1C));
                bg.Freeze();

                byte bdAlpha = (byte)Math.Min(48, Math.Round(op * 70.0) + 12);
                var bd = new SolidColorBrush(Color.FromArgb(bdAlpha, 0xFF, 0xFF, 0xFF));
                bd.Freeze();

                _windowCard.Background = bg;
                _windowCard.BorderBrush = bd;
                _windowCard.BorderThickness = new Thickness(1);
            }

            bool locked = _store.Data.Settings.IsLocked;
            _windowCard.Cursor = locked ? Cursors.Arrow : Cursors.SizeAll;
            UpdateLockIconVisual(locked);
        }

        private void UpdateLockIconVisual(bool locked)
        {
            if (_lockIconPath == null || _lockBtn == null) return;
            // Stroke-based Fluent padlock matching Refresh and Add stroke weight:
            // closed shackle when locked, clearly lifted open shackle when unlocked.
            _lockIconPath.Data = Geometry.Parse(locked
                ? "M3,6.5 H10 A1,1 0 0 1 11,7.5 V11.5 A1,1 0 0 1 10,12.5 H3 A1,1 0 0 1 2,11.5 V7.5 A1,1 0 0 1 3,6.5 Z M4.2,6.5 V4.2 A2.3,2.3 0 0 1 8.8,4.2 V6.5"
                : "M3,6.5 H10 A1,1 0 0 1 11,7.5 V11.5 A1,1 0 0 1 10,12.5 H3 A1,1 0 0 1 2,11.5 V7.5 A1,1 0 0 1 3,6.5 Z M4.2,6.5 V4.2 A2.3,2.3 0 0 1 8.6,2.8");
            _lockIconPath.Stroke = locked ? BrushAccent : BrushTextMuted;
            _lockBtn.Opacity = locked ? 0.92 : 0.72;
            _lockBtn.ToolTip = locked ? "位置已固定（点击解锁拖动）" : "位置未固定（点击锁定）";
        }

        private void UpdateCompletedIconVisual()
        {
            if (_completedIconPath == null || _completedBtn == null) return;
            _completedIconPath.Stroke = _showCompleted ? BrushAccent : BrushTextMuted;
            _completedBtn.Opacity = _showCompleted ? 0.92 : 0.72;
            _completedBtn.ToolTip = _showCompleted ? "收起已完成任务" : "查看已完成任务";
        }

        private void PlayRefreshSpin()
        {
            if (_refreshSpin == null) return;
            var anim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(360)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            _refreshSpin.BeginAnimation(RotateTransform.AngleProperty, anim);
        }

        private void OnInlineInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                TodoItem added = _store.AddTask(_inlineInput.Text, _addAsDaily, DateTime.Now);
                if (added != null)
                {
                    _inlineInput.Clear();
                    if (_addAsDaily)
                    {
                        _addAsDaily = false;
                        UpdateInlineDailyVisual();
                    }
                    RefreshTasks();
                }
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CollapseInlineAdd();
            }
        }

        private void UpdateInlineDailyVisual()
        {
            if (_inlineDailyBtn == null) return;
            _inlineDailyBtn.Background = _addAsDaily ? BrushAccentSoft : Brushes.Transparent;
            _inlineDailyBtn.BorderBrush = _addAsDaily ? BrushAccentBorder : BrushInputBorder;
            _inlineDailyBtn.Foreground = _addAsDaily ? BrushAccent : BrushTextMuted;
        }

        public void RefreshTasks()
        {
            ApplyWindowSurface();

            DateTime now = DateTime.Now;
            List<TodoItem> active = _store.GetActiveTasks(now);
            bool useShadow = (_store.Data.Settings.BackgroundOpacity <= 0.05);

            if (_clockTimeText != null) _clockTimeText.Effect = useShadow ? TextLegibilityShadow : null;
            if (_clockDateText != null) _clockDateText.Effect = useShadow ? TextLegibilityShadow : null;

            _taskListPanel.Children.Clear();
            for (int i = 0; i < active.Count; i++)
            {
                bool showDivider = (i < active.Count - 1);
                _taskListPanel.Children.Add(BuildTaskRow(active[i], showDivider, useShadow));
            }

            if (active.Count == 0)
            {
                _emptyText.Effect = useShadow ? TextLegibilityShadow : null;
                _emptyText.Visibility = Visibility.Visible;
            }
            else
            {
                _emptyText.Visibility = Visibility.Collapsed;
            }

            RefreshCompletedPanel();
        }

        private void RefreshCompletedPanel()
        {
            if (_completedSection == null) return;
            if (!_showCompleted)
            {
                _completedSection.Visibility = Visibility.Collapsed;
                return;
            }

            List<CompletedEntry> history = _store.GetCompletedHistory();
            bool useShadow = (_store.Data.Settings.BackgroundOpacity <= 0.05);

            _completedSection.Visibility = Visibility.Visible;
            _completedHeaderText.Text = string.Format(CultureInfo.InvariantCulture, "已完成 ({0})", history.Count);
            _completedHeaderText.Effect = useShadow ? TextLegibilityShadow : null;
            _clearCompletedBtn.Visibility = history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            _completedListPanel.Children.Clear();
            if (history.Count == 0)
            {
                _completedListPanel.Children.Add(new TextBlock
                {
                    Text = "暂无已完成任务",
                    FontSize = 12,
                    Foreground = BrushTextDim,
                    Margin = new Thickness(4, 4, 4, 4),
                    Effect = useShadow ? TextLegibilityShadow : null
                });
                return;
            }

            for (int i = 0; i < history.Count; i++)
            {
                CompletedEntry entry = history[i];
                _completedListPanel.Children.Add(BuildCompletedRow(entry, useShadow));
            }
        }

        private UIElement BuildCompletedRow(CompletedEntry entry, bool useShadow)
        {
            var row = new Border
            {
                Background = BrushHitTransparent,
                Padding = new Thickness(2, 5, 2, 5),
                Cursor = Cursors.Hand,
                ToolTip = "点击恢复到待办，右键可删除记录"
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tick = new TextBlock
            {
                Text = "✓",
                FontSize = 12,
                Foreground = BrushAccent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0),
                Effect = useShadow ? TextLegibilityShadow : null
            };
            grid.Children.Add(tick);

            var title = new TextBlock
            {
                Text = entry.Title,
                FontSize = 12.5,
                Foreground = BrushTextDim,
                TextDecorations = TextDecorations.Strikethrough,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = useShadow ? TextLegibilityShadow : null
            };
            Grid.SetColumn(title, 1);
            grid.Children.Add(title);

            string shortDate = FormatShortDate(entry.CompletedDate);
            string metaText = entry.IsDaily ? ("↻ " + shortDate) : shortDate;
            var meta = new TextBlock
            {
                Text = metaText,
                FontSize = 11,
                Foreground = BrushTextDim,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 2, 0),
                Effect = useShadow ? TextLegibilityShadow : null
            };
            Grid.SetColumn(meta, 2);
            grid.Children.Add(meta);

            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs me)
            {
                me.Handled = true;
                _store.RestoreCompletedEntry(entry.Id, DateTime.Now);
                RefreshTasks();
            };

            row.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs me)
            {
                me.Handled = true;
                ContextMenu cm = BuildDarkContextMenu();

                MenuItem restoreMi = CreateDarkMenuItem("恢复到待办");
                restoreMi.Click += delegate
                {
                    _store.RestoreCompletedEntry(entry.Id, DateTime.Now);
                    RefreshTasks();
                };
                cm.Items.Add(restoreMi);

                MenuItem delMi = CreateDarkMenuItem("删除记录");
                delMi.Foreground = BrushDanger;
                delMi.Click += delegate
                {
                    _store.DeleteCompletedEntry(entry.Id);
                    RefreshCompletedPanel();
                };
                cm.Items.Add(delMi);

                cm.PlacementTarget = row;
                cm.IsOpen = true;
            };

            row.Child = grid;
            return row;
        }

        private static string FormatShortDate(string isoDate)
        {
            if (!string.IsNullOrEmpty(isoDate) && isoDate.Length >= 10)
            {
                return isoDate.Substring(5, 5).Replace('-', '/');
            }
            return isoDate ?? "";
        }

        private void AttachWindowDragHandlers(UIElement el)
        {
            el.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_store.Data.Settings.IsLocked) return;
                if (IsInsideInteractiveChild(e.OriginalSource as DependencyObject)) return;
                _dragStartPoint = e.GetPosition(this);
                _dragArmed = true;
            };

            el.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!_dragArmed || _store.Data.Settings.IsLocked) return;
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    _dragArmed = false;
                    return;
                }
                Point cur = e.GetPosition(this);
                if (Math.Abs(cur.X - _dragStartPoint.X) > 4 || Math.Abs(cur.Y - _dragStartPoint.Y) > 4)
                {
                    _dragArmed = false;
                    try { DragMove(); } catch { }
                }
            };

            el.PreviewMouseLeftButtonUp += delegate
            {
                _dragArmed = false;
            };
        }

        private static bool IsInsideInteractiveChild(DependencyObject source)
        {
            DependencyObject cur = source;
            while (cur != null)
            {
                if (cur is TextBox || cur is Button) return true;
                var fe = cur as FrameworkElement;
                if (fe != null && string.Equals(fe.Tag as string, "CheckCircle", StringComparison.Ordinal))
                {
                    return true;
                }
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private UIElement BuildTaskRow(TodoItem item, bool showBottomDivider, bool useShadow)
        {
            // Clean row inside the unified window: NO nested card box, NO hover/click color shift!
            var rowHost = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = showBottomDivider ? BrushDivider : Brushes.Transparent,
                BorderThickness = showBottomDivider ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                Padding = new Thickness(2, 8, 2, 8),
                RenderTransform = new TranslateTransform(0, 0)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var checkCircle = new Border
            {
                Tag = "CheckCircle",
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                BorderBrush = BrushCheckRing,
                BorderThickness = new Thickness(1.6),
                Background = BrushHitTransparent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 10, 0),
                Cursor = Cursors.Hand,
                Effect = useShadow ? TextLegibilityShadow : null
            };
            var checkMark = new Path
            {
                Width = 10,
                Height = 10,
                Stretch = Stretch.Uniform,
                Stroke = BrushCheckTickDark,
                StrokeThickness = 2.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.0,
                Data = Geometry.Parse("M1,5.5 L4.2,8.8 L9.5,2")
            };
            checkCircle.Child = checkMark;

            bool isCompleting = false;

            var titleHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(titleHost, 1);

            var titleText = new TextBlock
            {
                Text = item.Title,
                FontSize = 14,
                Foreground = BrushTextPrimary,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 20,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = useShadow ? TextLegibilityShadow : null
            };
            titleHost.Children.Add(titleText);

            Action beginInlineEdit = delegate
            {
                var editBox = new TextBox
                {
                    Text = item.Title,
                    FontSize = 14,
                    Foreground = BrushTextPrimary,
                    Background = BrushEditBg,
                    BorderBrush = BrushAccentBorder,
                    BorderThickness = new Thickness(1),
                    CaretBrush = BrushAccent,
                    Padding = new Thickness(5, 2, 5, 2),
                    AcceptsReturn = false
                };
                bool committed = false;
                Action finish = delegate
                {
                    if (committed) return;
                    committed = true;
                    string updated = editBox.Text;
                    if (!string.IsNullOrEmpty((updated ?? "").Trim()))
                    {
                        _store.UpdateTitle(item.Id, updated);
                    }
                    RefreshTasks();
                };
                editBox.KeyDown += delegate(object s, KeyEventArgs ke)
                {
                    if (ke.Key == Key.Enter)
                    {
                        ke.Handled = true;
                        finish();
                    }
                    else if (ke.Key == Key.Escape)
                    {
                        committed = true;
                        ke.Handled = true;
                        RefreshTasks();
                    }
                };
                editBox.LostKeyboardFocus += delegate { finish(); };

                titleHost.Children.Clear();
                titleHost.Children.Add(editBox);
                editBox.Focus();
                editBox.SelectAll();
            };

            titleText.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs me)
            {
                if (me.ClickCount == 2)
                {
                    _dragArmed = false;
                    me.Handled = true;
                    beginInlineEdit();
                }
            };

            checkCircle.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs me)
            {
                me.Handled = true;
                if (isCompleting) return;
                isCompleting = true;

                checkCircle.Background = BrushAccent;
                checkCircle.BorderBrush = BrushAccent;
                checkMark.Opacity = 1.0;
                titleText.TextDecorations = TextDecorations.Strikethrough;
                titleText.Foreground = BrushTextDim;

                AnimateRowVanish(rowHost, delegate
                {
                    _store.CompleteTask(item.Id, DateTime.Now);
                    RefreshTasks();
                });
            };

            grid.Children.Add(checkCircle);
            grid.Children.Add(titleHost);

            if (item.IsDaily)
            {
                var badge = new Border
                {
                    Background = useShadow ? Brushes.Transparent : BrushAccentSoft,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = "↻ 每日",
                        FontSize = 11,
                        Foreground = BrushAccent,
                        Effect = useShadow ? TextLegibilityShadow : null
                    }
                };
                Grid.SetColumn(badge, 2);
                grid.Children.Add(badge);
            }

            rowHost.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs me)
            {
                me.Handled = true;
                ContextMenu cm = BuildDarkContextMenu();

                MenuItem dailyMi = CreateDarkMenuItem(item.IsDaily ? "✓ 重复任务" : "重复任务");
                dailyMi.Click += delegate
                {
                    _store.ToggleDaily(item.Id);
                    RefreshTasks();
                };
                cm.Items.Add(dailyMi);

                MenuItem editMi = CreateDarkMenuItem("编辑任务");
                editMi.Click += delegate { beginInlineEdit(); };
                cm.Items.Add(editMi);

                MenuItem delMi = CreateDarkMenuItem("删除任务");
                delMi.Foreground = BrushDanger;
                delMi.Click += delegate
                {
                    int idx;
                    _store.DeleteTask(item.Id, out idx);
                    RefreshTasks();
                };
                cm.Items.Add(delMi);

                cm.PlacementTarget = rowHost;
                cm.IsOpen = true;
            };

            rowHost.Child = grid;
            return rowHost;
        }

        private void AnimateRowVanish(Border row, Action onDone)
        {
            var pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            pause.Tick += delegate
            {
                pause.Stop();
                var fade = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(170)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var slide = new DoubleAnimation(0.0, 16.0, new Duration(TimeSpan.FromMilliseconds(170)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fade.Completed += delegate { onDone(); };
                row.BeginAnimation(UIElement.OpacityProperty, fade);
                var tt = row.RenderTransform as TranslateTransform;
                if (tt != null)
                {
                    tt.BeginAnimation(TranslateTransform.XProperty, slide);
                }
            };
            pause.Start();
        }

        private Button CreateMinimalIconButton(Path icon, string tooltip)
        {
            var btn = new Button
            {
                Width = 24,
                Height = 24,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Opacity = 0.72,
                ToolTip = tooltip,
                Content = icon,
                Focusable = false,
                Template = CreateFlatButtonTemplate(new CornerRadius(6))
            };
            btn.MouseEnter += delegate { btn.Opacity = 1.0; };
            btn.MouseLeave += delegate
            {
                if ((btn == _lockBtn && _store.Data.Settings.IsLocked) || (btn == _completedBtn && _showCompleted))
                {
                    btn.Opacity = 0.92;
                }
                else
                {
                    btn.Opacity = 0.72;
                }
            };
            return btn;
        }

        private static ControlTemplate CreateFlatButtonTemplate(CornerRadius radius)
        {
            var tpl = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, radius);
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;
            return tpl;
        }

        private ContextMenu BuildDarkContextMenu()
        {
            var cm = new ContextMenu
            {
                Background = BrushMenuBg,
                BorderBrush = BrushMenuBorder,
                BorderThickness = new Thickness(1),
                Foreground = BrushTextPrimary,
                FontFamily = UiFont,
                HasDropShadow = true
            };

            var tpl = new ControlTemplate(typeof(ContextMenu));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, BrushMenuBg);
            border.SetValue(Border.BorderBrushProperty, BrushMenuBorder);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new Thickness(4));

            var stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(StackPanel.IsItemsHostProperty, true);
            border.AppendChild(stack);
            tpl.VisualTree = border;
            cm.Template = tpl;
            return cm;
        }

        private MenuItem CreateDarkMenuItem(string header)
        {
            var mi = new MenuItem
            {
                Header = header,
                Foreground = BrushTextPrimary,
                FontSize = 12.5,
                Cursor = Cursors.Hand
            };

            var tpl = new ControlTemplate(typeof(MenuItem));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetValue(Border.PaddingProperty, new Thickness(10, 6, 14, 6));

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            var hoverTrigger = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, BrushMenuHover, "Bd"));
            tpl.Triggers.Add(hoverTrigger);

            mi.Template = tpl;
            return mi;
        }

        private static void ApplySlimScrollViewerStyle(ScrollViewer sv)
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>" +
                "  <Setter Property='Width' Value='5'/>" +
                "  <Setter Property='MinWidth' Value='5'/>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollBar'>" +
                "        <Track Name='PART_Track' IsDirectionReversed='True'>" +
                "          <Track.Thumb>" +
                "            <Thumb>" +
                "              <Thumb.Template>" +
                "                <ControlTemplate TargetType='Thumb'>" +
                "                  <Border CornerRadius='2.5' Background='#38FFFFFF'/>" +
                "                </ControlTemplate>" +
                "              </Thumb.Template>" +
                "            </Thumb>" +
                "          </Track.Thumb>" +
                "        </Track>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            var sbStyle = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            sv.Resources.Add(typeof(ScrollBar), sbStyle);
        }
    }
}
