using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;

namespace DeskTodo
{
    public sealed class QuickAddWindow : Window
    {
        private readonly TaskStore _store;
        private readonly Action _onTaskAdded;
        private readonly TextBox _inputBox;
        private readonly TextBlock _placeholder;
        private readonly Button _dailyBtn;
        private readonly TextBlock _hintText;
        private readonly DispatcherTimer _hintTimer;
        private bool _addAsDaily;
        private bool _isClosing;

        private static readonly WpfBrush BgCard = Freeze(new SolidColorBrush(WpfColor.FromArgb(0xEE, 0x1A, 0x1F, 0x2A)));
        private static readonly WpfBrush BorderCard = Freeze(new SolidColorBrush(WpfColor.FromArgb(0x3C, 0xFF, 0xFF, 0xFF)));
        private static readonly WpfBrush TextPrimary = Freeze(new SolidColorBrush(WpfColor.FromRgb(0xF3, 0xF6, 0xFA)));
        private static readonly WpfBrush TextMuted = Freeze(new SolidColorBrush(WpfColor.FromArgb(0xA8, 0xC6, 0xD0, 0xDF)));
        private static readonly WpfBrush Accent = Freeze(new SolidColorBrush(WpfColor.FromRgb(0x60, 0xCD, 0xFF)));
        private static readonly WpfBrush AccentSoft = Freeze(new SolidColorBrush(WpfColor.FromArgb(0x30, 0x60, 0xCD, 0xFF)));
        private static readonly WpfBrush AccentBorder = Freeze(new SolidColorBrush(WpfColor.FromArgb(0x88, 0x60, 0xCD, 0xFF)));
        private static readonly WpfBrush SubtleBorder = Freeze(new SolidColorBrush(WpfColor.FromArgb(0x28, 0xFF, 0xFF, 0xFF)));

        public QuickAddWindow(TaskStore store, Action onTaskAdded)
        {
            _store = store;
            _onTaskAdded = onTaskAdded;

            Title = "添加任务";
            Width = 356;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = WpfBrushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new WpfFontFamily("Microsoft YaHei UI, Segoe UI");

            Rect work = SystemParameters.WorkArea;
            Left = work.Right - Width - 16;
            Top = work.Bottom - 92;

            var card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderCard,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10, 10, 8),
                Margin = new Thickness(6)
            };

            var stack = new StackPanel();

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var plus = new System.Windows.Shapes.Path
            {
                Width = 13,
                Height = 13,
                Stretch = Stretch.Uniform,
                Stroke = Accent,
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0),
                Data = Geometry.Parse("M6.5,1 V12 M1,6.5 H12")
            };
            row.Children.Add(plus);

            var textHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(textHost, 1);

            _placeholder = new TextBlock
            {
                Text = "输入新任务，回车添加到桌面...",
                FontSize = 13.5,
                Foreground = TextMuted,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0)
            };

            _inputBox = new TextBox
            {
                Background = WpfBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TextPrimary,
                CaretBrush = Accent,
                SelectionBrush = AccentSoft,
                FontSize = 13.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 2, 6, 2)
            };
            _inputBox.TextChanged += delegate
            {
                _placeholder.Visibility = string.IsNullOrEmpty(_inputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _inputBox.KeyDown += OnInputKeyDown;

            textHost.Children.Add(_placeholder);
            textHost.Children.Add(_inputBox);
            row.Children.Add(textHost);

            _dailyBtn = new Button
            {
                Content = "↻ 每日",
                FontSize = 11.5,
                Padding = new Thickness(8, 4, 8, 4),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "开启后为每日重复任务：当天勾完消失，次日自动恢复",
                Template = BuildPillTemplate()
            };
            _dailyBtn.Click += delegate
            {
                _addAsDaily = !_addAsDaily;
                UpdateDailyVisual();
                _inputBox.Focus();
            };
            Grid.SetColumn(_dailyBtn, 2);
            row.Children.Add(_dailyBtn);
            UpdateDailyVisual();

            stack.Children.Add(row);

            _hintText = new TextBlock
            {
                Text = "Enter 添加 · Esc 或点空白处关闭",
                FontSize = 11,
                Foreground = TextMuted,
                Margin = new Thickness(22, 6, 0, 0)
            };
            stack.Children.Add(_hintText);

            card.Child = stack;
            Content = card;

            _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
            _hintTimer.Tick += delegate
            {
                _hintTimer.Stop();
                _hintText.Text = "Enter 添加 · Esc 或点空白处关闭";
                _hintText.Foreground = TextMuted;
            };

            Loaded += delegate
            {
                Activate();
                _inputBox.Focus();
            };
            Deactivated += delegate { SafeClose(); };
        }

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        private void UpdateDailyVisual()
        {
            _dailyBtn.Background = _addAsDaily ? AccentSoft : WpfBrushes.Transparent;
            _dailyBtn.BorderBrush = _addAsDaily ? AccentBorder : SubtleBorder;
            _dailyBtn.Foreground = _addAsDaily ? Accent : TextMuted;
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                TodoItem added = _store.AddTask(_inputBox.Text, _addAsDaily, DateTime.Now);
                if (added != null)
                {
                    _inputBox.Clear();
                    if (_addAsDaily)
                    {
                        _addAsDaily = false;
                        UpdateDailyVisual();
                    }
                    if (_onTaskAdded != null) _onTaskAdded();
                    _hintText.Text = added.IsDaily ? "✓ 已添加每日重复任务" : "✓ 已添加到桌面";
                    _hintText.Foreground = Accent;
                    _hintTimer.Stop();
                    _hintTimer.Start();
                }
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                SafeClose();
            }
        }

        public void SafeClose()
        {
            if (_isClosing) return;
            _isClosing = true;
            _hintTimer.Stop();
            try { Close(); } catch { }
        }

        private static ControlTemplate BuildPillTemplate()
        {
            var tpl = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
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
    }

    public static class Program
    {
        private const string MutexName = "Global\\DeskTodo_SingleInstance_Mutex_v1";
        private const string WakeEventName = "Global\\DeskTodo_WakeExisting_Event_v1";

        private static QuickAddWindow _activeQuickAdd;

        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
                {
                    return RunSelfTests();
                }
                if (string.Equals(args[0], "--smoke-gui", StringComparison.OrdinalIgnoreCase))
                {
                    string previewPng = args.Length > 1 ? args[1] : null;
                    double opacityOverride = args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : -1.0;
                    bool showDone = args.Length > 3 && string.Equals(args[3], "show-done", StringComparison.OrdinalIgnoreCase);
                    return RunGuiSmokeTest(previewPng, opacityOverride, showDone);
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExistingInstance();
                    return 0;
                }

                EventWaitHandle wakeEvent = null;
                try
                {
                    wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
                }
                catch { }

                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                var store = new TaskStore(null);
                var window = new MainWindow(store);

                Action openQuickAdd = delegate
                {
                    ShowQuickAdd(store, window);
                };

                Forms.NotifyIcon tray = CreateTrayIcon(store, window, app, openQuickAdd);

                if (wakeEvent != null)
                {
                    StartWakeListener(wakeEvent, window, openQuickAdd);
                }

                window.Show();
                app.Run();

                if (wakeEvent != null) wakeEvent.Dispose();
                tray.Dispose();
                return 0;
            }
        }

        private static void ShowQuickAdd(TaskStore store, MainWindow window)
        {
            if (_activeQuickAdd != null)
            {
                _activeQuickAdd.SafeClose();
                _activeQuickAdd = null;
            }
            var popup = new QuickAddWindow(store, delegate { window.RefreshTasks(); });
            popup.Closed += delegate
            {
                if (_activeQuickAdd == popup) _activeQuickAdd = null;
            };
            _activeQuickAdd = popup;
            popup.Show();
            popup.Activate();
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(WakeEventName))
                {
                    ev.Set();
                }
            }
            catch { }
        }

        private static void StartWakeListener(EventWaitHandle wakeEvent, MainWindow window, Action openQuickAdd)
        {
            var t = new Thread(delegate()
            {
                try
                {
                    while (true)
                    {
                        wakeEvent.WaitOne();
                        window.Dispatcher.BeginInvoke(openQuickAdd);
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static Forms.NotifyIcon CreateTrayIcon(TaskStore store, MainWindow window, Application app, Action openQuickAdd)
        {
            var tray = new Forms.NotifyIcon();
            tray.Text = "DeskTodo · 左键添加任务 / 右键设置";
            tray.Icon = BuildCheckmarkIcon();
            tray.Visible = true;

            var menu = new Forms.ContextMenuStrip();

            var addItem = new Forms.ToolStripMenuItem("添加任务...");
            addItem.Font = new Font(addItem.Font, System.Drawing.FontStyle.Bold);
            addItem.Click += delegate
            {
                window.Dispatcher.BeginInvoke(openQuickAdd);
            };

            var completedMenu = new Forms.ToolStripMenuItem("已完成任务 (0)");

            var resetDailyItem = new Forms.ToolStripMenuItem("立即重置重复任务");
            resetDailyItem.Click += delegate
            {
                window.Dispatcher.BeginInvoke(new Action(delegate { window.TriggerRefresh(true); }));
            };

            var opacityMenu = new Forms.ToolStripMenuItem("背景透明度");
            var opacityPresets = new KeyValuePair<string, double>[]
            {
                new KeyValuePair<string, double>("完全透明 (0%)", 0.0),
                new KeyValuePair<string, double>("极轻半透 (20%)", 0.20),
                new KeyValuePair<string, double>("柔和半透 (40%)", 0.40),
                new KeyValuePair<string, double>("清晰半透 (65%)", 0.65)
            };
            var opacityItems = new List<Forms.ToolStripMenuItem>();
            for (int i = 0; i < opacityPresets.Length; i++)
            {
                double val = opacityPresets[i].Value;
                var mi = new Forms.ToolStripMenuItem(opacityPresets[i].Key);
                mi.Tag = val;
                mi.Click += delegate
                {
                    window.Dispatcher.BeginInvoke(new Action(delegate { window.SetBackgroundOpacity(val); }));
                };
                opacityItems.Add(mi);
                opacityMenu.DropDownItems.Add(mi);
            }

            var lockItem = new Forms.ToolStripMenuItem("锁定桌面位置");
            lockItem.Click += delegate
            {
                window.Dispatcher.BeginInvoke(new Action(delegate { window.ToggleLock(); }));
            };

            var resetItem = new Forms.ToolStripMenuItem("重置位置到右上角");
            resetItem.Click += delegate
            {
                window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    window.ResetPositionToTopRight(true);
                    window.Host.SendToDesktopLayer();
                }));
            };

            var autoStartItem = new Forms.ToolStripMenuItem("开机自动启动");
            autoStartItem.Click += delegate
            {
                bool next = !DesktopHost.IsAutoStartEnabled();
                if (DesktopHost.SetAutoStart(next))
                {
                    autoStartItem.Checked = next;
                }
            };

            var exitItem = new Forms.ToolStripMenuItem("退出 DeskTodo");
            exitItem.Click += delegate
            {
                window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    CleanupAndExit(tray, window, app);
                }));
            };

            menu.Items.Add(addItem);
            menu.Items.Add(completedMenu);
            menu.Items.Add(resetDailyItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(opacityMenu);
            menu.Items.Add(lockItem);
            menu.Items.Add(resetItem);
            menu.Items.Add(autoStartItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            menu.Opening += delegate
            {
                lockItem.Checked = window.IsLocked;
                autoStartItem.Checked = DesktopHost.IsAutoStartEnabled();

                double curOp = window.BackgroundOpacity;
                for (int i = 0; i < opacityItems.Count; i++)
                {
                    double presetVal = (double)opacityItems[i].Tag;
                    opacityItems[i].Checked = Math.Abs(curOp - presetVal) < 0.05;
                }

                // Populate completed history submenu with panel toggle, clear action, and 1-click restore.
                List<CompletedEntry> done = store.GetCompletedHistory();
                completedMenu.Text = string.Format(CultureInfo.InvariantCulture, "已完成任务 ({0})", done.Count);
                completedMenu.DropDownItems.Clear();

                var togglePanelMi = new Forms.ToolStripMenuItem(window.IsCompletedPanelOpen ? "收起桌面已完成列表" : "在桌面展开已完成列表");
                togglePanelMi.Click += delegate
                {
                    window.Dispatcher.BeginInvoke(new Action(delegate { window.ToggleCompletedPanel(); }));
                };
                completedMenu.DropDownItems.Add(togglePanelMi);

                var clearAllMi = new Forms.ToolStripMenuItem("清理全部已完成记录");
                clearAllMi.Enabled = done.Count > 0;
                clearAllMi.Click += delegate
                {
                    window.Dispatcher.BeginInvoke(new Action(delegate { window.ClearCompletedHistory(); }));
                };
                completedMenu.DropDownItems.Add(clearAllMi);
                completedMenu.DropDownItems.Add(new Forms.ToolStripSeparator());

                if (done.Count == 0)
                {
                    var none = new Forms.ToolStripMenuItem("暂无已完成任务");
                    none.Enabled = false;
                    completedMenu.DropDownItems.Add(none);
                }
                else
                {
                    int limit = Math.Min(done.Count, 15);
                    for (int i = 0; i < limit; i++)
                    {
                        CompletedEntry entry = done[i];
                        string shortDate = (!string.IsNullOrEmpty(entry.CompletedDate) && entry.CompletedDate.Length >= 10)
                            ? entry.CompletedDate.Substring(5, 5).Replace('-', '/')
                            : "";
                        string prefix = (entry.IsDaily ? "[重复] " : "") + (shortDate.Length > 0 ? ("[" + shortDate + "] ") : "");
                        var mi = new Forms.ToolStripMenuItem(prefix + entry.Title + "（点击恢复）");
                        mi.Click += delegate
                        {
                            window.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                store.RestoreCompletedEntry(entry.Id, DateTime.Now);
                                window.RefreshTasks();
                            }));
                        };
                        completedMenu.DropDownItems.Add(mi);
                    }
                }
            };

            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left)
                {
                    window.Dispatcher.BeginInvoke(openQuickAdd);
                }
            };

            return tray;
        }

        private static void CleanupAndExit(Forms.NotifyIcon tray, MainWindow window, Application app)
        {
            if (_activeQuickAdd != null) _activeQuickAdd.SafeClose();
            try { tray.Visible = false; } catch { }
            try { window.Close(); } catch { }
            app.Shutdown();
        }

        private static Icon BuildCheckmarkIcon()
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                string externalIco = System.IO.Path.Combine(dir, "DeskTodo_todo.ico");
                if (File.Exists(externalIco)) return new Icon(externalIco);
                Icon embedded = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
                if (embedded != null) return embedded;
            }
            catch { }

            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);
                using (var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 48, 152, 224)))
                {
                    g.FillEllipse(bgBrush, 2, 2, 28, 28);
                }
                using (var pen = new System.Drawing.Pen(System.Drawing.Color.White, 3.2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(9.5f, 16.5f),
                        new PointF(14.2f, 21.2f),
                        new PointF(23.0f, 11.2f)
                    });
                }
                IntPtr hIcon = bmp.GetHicon();
                Icon cloned = (Icon)Icon.FromHandle(hIcon).Clone();
                DestroyIcon(hIcon);
                return cloned;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        private static int RunSelfTests()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DeskTodo_SelfTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string jsonPath = Path.Combine(tempDir, "test-data.json");

            try
            {
                DateTime day1 = new DateTime(2026, 12, 11, 10, 0, 0);
                DateTime day2 = new DateTime(2026, 12, 12, 8, 30, 0);

                var store = new TaskStore(jsonPath);
                Assert(Math.Abs(store.Data.Settings.BackgroundOpacity - 0.20) < 0.001, "Default opacity must be 0.20 (translucent glass)");

                TodoItem oneOff = store.AddTask("发周报", false, day1);
                TodoItem daily = store.AddTask("背单词 30 分钟", true, day1);
                TodoItem stayActive = store.AddTask("买咖啡豆", false, day1);

                Assert(store.GetActiveTasks(day1).Count == 3, "Expected 3 active tasks on day1");

                store.CompleteTask(oneOff.Id, day1);
                store.CompleteTask(daily.Id, day1);

                List<TodoItem> activeDay1 = store.GetActiveTasks(day1);
                Assert(activeDay1.Count == 1 && activeDay1[0].Id == stayActive.Id, "Completed tasks must vanish today");
                List<CompletedEntry> historyDay1 = store.GetCompletedHistory();
                Assert(historyDay1.Count == 2, "Expected 2 completed history entries");

                // Restore one-off entry from completed history -> moves back to active list
                CompletedEntry oneOffEntry = historyDay1.Find(delegate(CompletedEntry e) { return !e.IsDaily; });
                Assert(oneOffEntry != null && store.RestoreCompletedEntry(oneOffEntry.Id, day1), "Restore one-off failed");
                Assert(store.GetActiveTasks(day1).Count == 2 && store.GetCompletedHistory().Count == 1, "Restored one-off must return to active");
                store.CompleteTask(store.GetActiveTasks(day1)[0].Id, day1);

                // Manual ResetAllDailyTasks restores daily task immediately on same day
                int resetCount = store.ResetAllDailyTasks();
                Assert(resetCount == 1 && store.GetActiveTasks(day1).Count == 2, "ResetAllDailyTasks must restore daily task");
                store.CompleteTask(daily.Id, day1);

                var reloaded = new TaskStore(jsonPath);
                Assert(reloaded.GetActiveTasks(day1).Count == 1, "Reloaded store must keep day1 state");
                Assert(reloaded.GetCompletedHistory().Count == 2, "Reloaded store must preserve completed history");
                reloaded.Reload();
                Assert(reloaded.GetActiveTasks(day1).Count == 1, "Explicit Reload() must succeed");

                // Next day rollover: daily task reappears while completed history remains viewable until cleared
                reloaded.PerformDailyMaintenance(day2);
                List<TodoItem> activeDay2 = reloaded.GetActiveTasks(day2);
                Assert(activeDay2.Count == 2, "Expected daily task restored + unfinished one-off on day2");
                Assert(reloaded.FindById(daily.Id).CompletedDate == null, "Daily task must be reset on day2");
                Assert(reloaded.GetCompletedHistory().Count == 2, "Completed history must persist across days until cleared");

                // Clear completed history must wipe history WITHOUT deleting recurring daily task definition
                int cleared = reloaded.ClearCompletedHistory();
                Assert(cleared == 2 && reloaded.GetCompletedHistory().Count == 0, "ClearCompletedHistory failed");
                Assert(reloaded.FindById(daily.Id) != null && reloaded.GetActiveTasks(day2).Count == 2, "Clearing history must keep active & recurring tasks");

                Assert(reloaded.UpdateTitle(daily.Id, "背单词 45 分钟"), "UpdateTitle failed");
                Assert(reloaded.FindById(daily.Id).Title == "背单词 45 分钟", "Title mismatch after edit");

                // Legacy completed one-off items migrate into CompletedHistory cleanly
                File.WriteAllText(jsonPath, "{\"Settings\":{\"BackgroundOpacity\":0.0,\"SettingsVersion\":2,\"Width\":300},\"Items\":[{\"Id\":\"a\",\"Title\":\"旧任务\",\"IsDaily\":false},{\"Id\":\"b\",\"Title\":\"旧已完成\",\"IsDaily\":false,\"CompletedDate\":\"2026-12-10\"}]}");
                var migrated = new TaskStore(jsonPath);
                Assert(migrated.Data.Items.Count == 1 && migrated.Data.Items[0].Title == "旧任务", "Migration must keep active tasks");
                Assert(migrated.GetCompletedHistory().Count == 1 && migrated.GetCompletedHistory()[0].Title == "旧已完成", "Legacy completed one-off must migrate to history");
                Assert(Math.Abs(migrated.Data.Settings.BackgroundOpacity - 0.20) < 0.001, "v3 migration must set opacity to 0.20");

                // Corrupted JSON resilience
                File.WriteAllText(jsonPath, "{ broken json");
                var recovered = new TaskStore(jsonPath);
                Assert(recovered.Data.Items.Count == 0, "Corrupted JSON should recover to empty state");
                Assert(Directory.GetFiles(tempDir, "*.bak-*").Length == 1, "Corrupted JSON should be backed up");

                Console.WriteLine("SELF_TEST_OK: all 20 assertions passed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELF_TEST_FAIL: " + ex.Message);
                return 1;
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static int RunGuiSmokeTest(string previewPngPath, double opacityOverride, bool showDone)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DeskTodo_GuiSmoke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string jsonPath = Path.Combine(tempDir, "smoke.json");

            try
            {
                var app = new Application();
                var store = new TaskStore(jsonPath);
                if (opacityOverride >= 0.0)
                {
                    store.Data.Settings.BackgroundOpacity = opacityOverride;
                }
                store.AddTask("毒理学论文", false, DateTime.Now);
                store.AddTask("背单词 30 分钟", true, DateTime.Now);
                TodoItem done1 = store.AddTask("提交实验周报", false, DateTime.Now);
                TodoItem done2 = store.AddTask("晨间英语听力", true, DateTime.Now);
                store.CompleteTask(done1.Id, DateTime.Now);
                store.CompleteTask(done2.Id, DateTime.Now);

                var window = new MainWindow(store);
                if (showDone)
                {
                    window.SetCompletedPanelOpen(true);
                }
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                timer.Tick += delegate
                {
                    timer.Stop();
                    Process proc = Process.GetCurrentProcess();
                    long wsMb = proc.WorkingSet64 / (1024 * 1024);
                    long privMb = proc.PrivateMemorySize64 / (1024 * 1024);
                    if (!string.IsNullOrEmpty(previewPngPath))
                    {
                        SaveVisualPreview(window, previewPngPath);
                    }
                    Console.WriteLine(string.Format(
                        "GUI_SMOKE_OK: AllowsTransparency={0}, Opacity={1:0.00}, DesktopOwnerAttached={2}, WorkingSetMB={3}, PrivateMB={4}, Size={5}x{6}",
                        window.AllowsTransparency,
                        window.BackgroundOpacity,
                        window.Host.DesktopOwnerAttached,
                        wsMb,
                        privMb,
                        Math.Round(window.ActualWidth),
                        Math.Round(window.ActualHeight)));
                    window.Close();
                    app.Shutdown();
                };
                window.Loaded += delegate { timer.Start(); };
                window.Show();
                app.Run();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("GUI_SMOKE_FAIL: " + ex.ToString());
                return 1;
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void SaveVisualPreview(MainWindow window, string outputPath)
        {
            double pad = 20;
            double totalW = window.ActualWidth + pad * 2;
            double totalH = window.ActualHeight + pad * 2;
            int pw = Math.Max(1, (int)Math.Round(totalW * 2));
            int ph = Math.Max(1, (int)Math.Round(totalH * 2));
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pw, ph, 192, 192, PixelFormats.Pbgra32);

            // Composite over a sample Win11 wallpaper gradient to verify true per-pixel transparency & zero box artifact.
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = new System.Windows.Media.LinearGradientBrush(
                    WpfColor.FromRgb(0x1E, 0x3C, 0x72),
                    WpfColor.FromRgb(0x2A, 0x52, 0x98),
                    35);
                dc.DrawRectangle(bg, null, new Rect(0, 0, totalW, totalH));
                var vb = new VisualBrush(window.Content as Visual);
                dc.DrawRectangle(vb, null, new Rect(pad, pad, window.ActualWidth, window.ActualHeight));
            }
            rtb.Render(dv);

            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using (var fs = File.Create(outputPath))
            {
                enc.Save(fs);
            }
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }
    }
}
