using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WinBins.Interop;
using WinBins.Models;
using WinBins.Services;

namespace WinBins.Views
{
    /// <summary>
    /// Compact Fluent pill anchored on the left side of the Windows 11 taskbar (or next to the system tray)
    /// that acts as an always-available drop target for Stash.
    /// </summary>
    public sealed class StashTaskbarWidgetWindow : Window
    {
        private readonly ConfigService _configService;
        private readonly StashService _stashService;
        private readonly StashFlyoutWindow _flyoutWindow;
        private readonly Action _onOpenSettings;

        private readonly Border _pillBorder;
        private readonly TextBlock _iconText;
        private readonly TextBlock _labelText;
        private readonly Border _countBadge;
        private readonly TextBlock _countText;

        private readonly DispatcherTimer _layoutTimer;
        private readonly DispatcherTimer _zOrderTimer;
        private readonly Win32Interop.WinEventDelegate _fgWinEventDelegate;
        private readonly Win32Interop.WinEventDelegate _trayReorderWinEventDelegate;
        private IntPtr _fgHook = IntPtr.Zero;
        private IntPtr _trayReorderHook = IntPtr.Zero;
        private IntPtr _hwnd = IntPtr.Zero;
        private IntPtr _cachedTrayHwnd = IntPtr.Zero;
        private uint _cachedTrayPid;
        private readonly uint _selfPid = (uint)Process.GetCurrentProcess().Id;
        private int _cachedWidgetsRightPx;
        private int _lastWidgetsQueryTick;
        private bool _widgetsQueryInFlight;

        private bool _isDragHighlighted;
        private bool _isHovered;
        private bool _disposed;

        private readonly Action _themeChangedHandler;
        private readonly Action _stashChangedHandler;

        public StashTaskbarWidgetWindow(
            ConfigService configService,
            StashService stashService,
            StashFlyoutWindow flyoutWindow,
            Action onOpenSettings)
        {
            _configService = configService ?? throw new ArgumentNullException(nameof(configService));
            _stashService = stashService ?? throw new ArgumentNullException(nameof(stashService));
            _flyoutWindow = flyoutWindow ?? throw new ArgumentNullException(nameof(flyoutWindow));
            _onOpenSettings = onOpenSettings;

            Title = "Bins Stash";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            AllowsTransparency = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            MinWidth = 0;
            MinHeight = 0;
            Background = Brushes.Transparent;
            FontFamily = FluentTheme.BodyFont;
            AllowDrop = true;
            Cursor = Cursors.Hand;

            _iconText = new TextBlock
            {
                Text = "\uE896",
                FontFamily = FluentTheme.IconFont,
                FontSize = 14,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };

            _labelText = new TextBlock
            {
                Text = L.T("stash.title"),
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = FluentTheme.TextSecondary,
                Margin = new Thickness(6, 0, 0, 1),
                VerticalAlignment = VerticalAlignment.Center
            };

            _countText = new TextBlock
            {
                Text = "0",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.AccentInkBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _countBadge = new Border
            {
                Background = FluentTheme.AccentBrush,
                CornerRadius = new CornerRadius(8),
                MinWidth = 16,
                Height = 16,
                Padding = new Thickness(5, 0, 5, 0),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = _countText
            };

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(_iconText);
            stack.Children.Add(_labelText);
            stack.Children.Add(_countBadge);

            _pillBorder = new Border
            {
                Height = 36,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 0, 10, 0),
                Child = stack
            };

            Content = _pillBorder;

            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                if (_hwnd != IntPtr.Zero)
                {
                    long exStyle = Win32Interop.GetWindowLongPtrW(_hwnd, Win32Interop.GWL_EXSTYLE).ToInt64();
                    exStyle |= Win32Interop.WS_EX_NOACTIVATE | Win32Interop.WS_EX_TOOLWINDOW;
                    Win32Interop.SetWindowLongPtrW(_hwnd, Win32Interop.GWL_EXSTYLE, new IntPtr(exStyle));

                    int one = 1;
                    Win32Interop.DwmSetWindowAttribute(_hwnd, Win32Interop.DWMWA_DISALLOW_PEEK, ref one, sizeof(int));
                    Win32Interop.DwmSetWindowAttribute(_hwnd, Win32Interop.DWMWA_EXCLUDED_FROM_PEEK, ref one, sizeof(int));
                }
                UpdateVisualState();
            };

            MouseEnter += (_, __) =>
            {
                _isHovered = true;
                UpdateVisualState();
            };
            MouseLeave += (_, __) =>
            {
                _isHovered = false;
                UpdateVisualState();
            };

            MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_flyoutWindow.IsVisible)
                {
                    _flyoutWindow.HideFlyout();
                }
                else if (!_flyoutWindow.WasRecentlyClosed)
                {
                    _flyoutWindow.ShowAboveTaskbarRect(GetWidgetScreenRectPx());
                }
            };

            MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                ShowContextMenu();
            };

            DragEnter += OnDragEnterOrOver;
            DragOver += OnDragEnterOrOver;
            DragLeave += (_, __) =>
            {
                _isDragHighlighted = false;
                UpdateVisualState();
            };
            Drop += OnDropFiles;

            _fgWinEventDelegate = OnForegroundChanged;
            _trayReorderWinEventDelegate = OnTrayZOrderChanged;
            try
            {
                _fgHook = Win32Interop.SetWinEventHook(
                    Win32Interop.EVENT_SYSTEM_FOREGROUND,
                    Win32Interop.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _fgWinEventDelegate,
                    0,
                    0,
                    Win32Interop.WINEVENT_OUTOFCONTEXT | Win32Interop.WINEVENT_SKIPOWNPROCESS);
            }
            catch
            {
                _fgHook = IntPtr.Zero;
            }
            EnsureTrayReorderHook();

            _zOrderTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(75)
            };
            _zOrderTimer.Tick += (_, __) => EnsureAboveTaskbar();

            _layoutTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(150)
            };
            _layoutTimer.Tick += (_, __) => SyncPositionAndVisibility();

            _themeChangedHandler = () => Dispatcher.BeginInvoke(new Action(UpdateVisualState));
            FluentTheme.ThemeChanged += _themeChangedHandler;

            _stashChangedHandler = () => Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateVisualState();
                SyncPositionAndVisibility();
            }));
            _stashService.StashChanged += _stashChangedHandler;

            Closed += (_, __) => Cleanup();
        }

        public void SyncSettings()
        {
            if (_disposed)
                return;

            bool enabled = _configService.Current?.StashEnabled ?? true;
            if (enabled)
            {
                UpdateVisualState();
                SyncPositionAndVisibility();
                if (!_layoutTimer.IsEnabled) _layoutTimer.Start();
                if (!_zOrderTimer.IsEnabled) _zOrderTimer.Start();
            }
            else
            {
                _layoutTimer.Stop();
                _zOrderTimer.Stop();
                _flyoutWindow.HideFlyout();
                if (IsVisible) Hide();
            }
        }

        public System.Drawing.Rectangle GetWidgetScreenRectPx()
        {
            if (_hwnd != IntPtr.Zero && Win32Interop.GetWindowRect(_hwnd, out Win32Interop.RECT r))
            {
                return new System.Drawing.Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            }

            return new System.Drawing.Rectangle((int)Left, (int)Top, (int)ActualWidth, (int)ActualHeight);
        }

        private void SyncPositionAndVisibility()
        {
            if (_disposed)
                return;

            if (!(_configService.Current?.StashEnabled ?? true))
            {
                if (IsVisible) Hide();
                return;
            }

            IntPtr trayHwnd = _cachedTrayHwnd;
            if (trayHwnd == IntPtr.Zero || !Win32Interop.IsWindow(trayHwnd))
            {
                trayHwnd = Win32Interop.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
                _cachedTrayHwnd = trayHwnd;
            }

            if (trayHwnd == IntPtr.Zero || Win32Interop.IsTaskbarHiddenOrCoveredByFullscreen(trayHwnd))
            {
                if (IsVisible) Hide();
                return;
            }

            if (!Win32Interop.GetWindowRect(trayHwnd, out Win32Interop.RECT trayRect))
                return;

            double dpiScale = 1.0;
            uint dpi = Win32Interop.GetDpiForWindow(trayHwnd);
            if (dpi > 0)
                dpiScale = dpi / 96.0;

            if (!IsVisible)
            {
                Show();
                UpdateLayout();
            }

            double widthDip = ActualWidth > 10 ? ActualWidth : 78;
            double heightDip = ActualHeight > 10 ? ActualHeight : 34;
            int widthPx = (int)Math.Round(widthDip * dpiScale);
            int heightPx = (int)Math.Round(heightDip * dpiScale);

            ReadTaskbarPreferences(out bool isCentered, out bool widgetsEnabled);
            StashTaskbarPlacement placement = _configService.Current?.StashPlacement ?? StashTaskbarPlacement.Left;

            int leftPx;
            if (placement == StashTaskbarPlacement.Left && isCentered)
            {
                if (widgetsEnabled)
                    RefreshWidgetsButtonRightAsync(trayHwnd);

                leftPx = ComputeLeftPlacementPx(trayHwnd, trayRect, dpiScale, widgetsEnabled);
                int maxLeftPx = trayRect.Left + (int)((trayRect.Right - trayRect.Left) * 0.44) - widthPx;
                if (leftPx > maxLeftPx)
                {
                    leftPx = ComputeNextToTrayLeftPx(trayHwnd, trayRect, widthPx, dpiScale);
                }
            }
            else
            {
                leftPx = ComputeNextToTrayLeftPx(trayHwnd, trayRect, widthPx, dpiScale);
            }

            int trayHeightPx = trayRect.Bottom - trayRect.Top;
            int topPx = trayRect.Top + Math.Max(0, (trayHeightPx - heightPx) / 2);

            double targetLeft = leftPx / dpiScale;
            double targetTop = topPx / dpiScale;

            if (Math.Abs(Left - targetLeft) > 0.5) Left = targetLeft;
            if (Math.Abs(Top - targetTop) > 0.5) Top = targetTop;

            EnsureAboveTaskbar();
        }

        private int ComputeLeftPlacementPx(IntPtr trayHwnd, Win32Interop.RECT trayRect, double dpiScale, bool widgetsEnabled)
        {
            int gapPx = (int)Math.Round(8 * dpiScale);
            int occupiedRightPx = trayRect.Left + (int)Math.Round(12 * dpiScale);

            if (widgetsEnabled)
            {
                int fallbackWidgetsRight = trayRect.Left + (int)Math.Round(166 * dpiScale);
                occupiedRightPx = Math.Max(occupiedRightPx, _cachedWidgetsRightPx > trayRect.Left ? _cachedWidgetsRightPx + gapPx : fallbackWidgetsRight);
            }

            int trayWidth = trayRect.Right - trayRect.Left;
            int maxLeftZone = trayRect.Left + (int)(trayWidth * 0.42);

            try
            {
                Win32Interop.EnumWindows((h, _) =>
                {
                    if (h == IntPtr.Zero || h == _hwnd || h == trayHwnd)
                        return true;
                    if (!Win32Interop.IsWindowVisible(h) || Win32Interop.IsWindowCloaked(h))
                        return true;

                    Win32Interop.GetWindowThreadProcessId(h, out uint pid);
                    if (pid == _selfPid)
                        return true;

                    if (!Win32Interop.GetWindowRect(h, out Win32Interop.RECT r))
                        return true;

                    int w = r.Right - r.Left;
                    int hgt = r.Bottom - r.Top;
                    int trayHgt = trayRect.Bottom - trayRect.Top;

                    if (w > 12 && w < trayWidth / 2 &&
                        hgt > 12 && hgt <= trayHgt + 8 &&
                        r.Top >= trayRect.Top - 6 && r.Bottom <= trayRect.Bottom + 6 &&
                        r.Left >= trayRect.Left - 4 && r.Left < maxLeftZone)
                    {
                        occupiedRightPx = Math.Max(occupiedRightPx, r.Right + gapPx);
                    }

                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            return occupiedRightPx;
        }

        private static int ComputeNextToTrayLeftPx(IntPtr trayHwnd, Win32Interop.RECT trayRect, int widthPx, double dpiScale)
        {
            IntPtr notifyHwnd = Win32Interop.FindWindowExW(trayHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notifyHwnd != IntPtr.Zero && Win32Interop.GetWindowRect(notifyHwnd, out Win32Interop.RECT notifyRect))
            {
                return notifyRect.Left - widthPx - (int)Math.Round(8 * dpiScale);
            }
            return trayRect.Right - widthPx - (int)Math.Round(220 * dpiScale);
        }

        private void RefreshWidgetsButtonRightAsync(IntPtr trayHwnd)
        {
            int now = Environment.TickCount;
            if (_widgetsQueryInFlight || Math.Abs(now - _lastWidgetsQueryTick) < 1200)
                return;

            _widgetsQueryInFlight = true;
            _lastWidgetsQueryTick = now;

            Task.Run(() =>
            {
                int foundRight = 0;
                try
                {
                    AutomationElement trayEl = AutomationElement.FromHandle(trayHwnd);
                    if (trayEl != null)
                    {
                        var cond = new PropertyCondition(AutomationElement.AutomationIdProperty, "WidgetsButton");
                        AutomationElement widgetsBtn = trayEl.FindFirst(TreeScope.Descendants, cond);
                        if (widgetsBtn != null)
                        {
                            Rect rect = widgetsBtn.Current.BoundingRectangle;
                            if (!rect.IsEmpty && rect.Width > 0 && rect.Right > 0)
                            {
                                foundRight = (int)Math.Ceiling(rect.Right);
                            }
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    _cachedWidgetsRightPx = foundRight;
                    _widgetsQueryInFlight = false;
                }
            });
        }

        private static void ReadTaskbarPreferences(out bool isCentered, out bool widgetsEnabled)
        {
            isCentered = true;
            widgetsEnabled = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                {
                    if (key != null)
                    {
                        object al = key.GetValue("TaskbarAl");
                        if (al is int alInt)
                            isCentered = alInt != 0;

                        object da = key.GetValue("TaskbarDa");
                        if (da is int daInt)
                            widgetsEnabled = daInt != 0;
                    }
                }
            }
            catch
            {
            }
        }

        private void OnForegroundChanged(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_disposed)
                return;

            IntPtr trayHwnd = _cachedTrayHwnd;
            if (trayHwnd == IntPtr.Zero || !Win32Interop.IsWindow(trayHwnd))
            {
                trayHwnd = Win32Interop.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
                _cachedTrayHwnd = trayHwnd;
            }

            if (trayHwnd == IntPtr.Zero || Win32Interop.IsTaskbarHiddenOrCoveredByFullscreen(trayHwnd))
            {
                if (IsVisible)
                    Hide();
                return;
            }

            if (!IsVisible)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(SyncPositionAndVisibility));
                return;
            }

            ReassertTopmost();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (!_disposed && IsVisible)
                    EnsureAboveTaskbar();
            }));
            Task.Delay(140).ContinueWith(_ =>
            {
                if (!_disposed)
                    Dispatcher.BeginInvoke(new Action(EnsureAboveTaskbar));
            });
        }

        private void OnTrayZOrderChanged(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_disposed || !IsVisible)
                return;

            EnsureAboveTaskbar();
        }

        private void EnsureTrayReorderHook(IntPtr knownTrayHwnd = default)
        {
            IntPtr trayHwnd = knownTrayHwnd != IntPtr.Zero
                ? knownTrayHwnd
                : Win32Interop.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            if (trayHwnd == IntPtr.Zero)
                return;

            Win32Interop.GetWindowThreadProcessId(trayHwnd, out uint trayPid);
            if (trayPid == 0)
                return;

            _cachedTrayHwnd = trayHwnd;
            if (_trayReorderHook != IntPtr.Zero && _cachedTrayPid == trayPid)
                return;

            if (_trayReorderHook != IntPtr.Zero)
            {
                try { Win32Interop.UnhookWinEvent(_trayReorderHook); } catch { }
                _trayReorderHook = IntPtr.Zero;
            }

            _cachedTrayPid = trayPid;
            try
            {
                _trayReorderHook = Win32Interop.SetWinEventHook(
                    Win32Interop.EVENT_OBJECT_REORDER,
                    Win32Interop.EVENT_OBJECT_REORDER,
                    IntPtr.Zero,
                    _trayReorderWinEventDelegate,
                    trayPid,
                    0,
                    Win32Interop.WINEVENT_OUTOFCONTEXT | Win32Interop.WINEVENT_SKIPOWNPROCESS);
            }
            catch
            {
                _trayReorderHook = IntPtr.Zero;
            }
        }

        private void ReassertTopmost(bool forceCycle = false)
        {
            if (_disposed || !IsVisible || _hwnd == IntPtr.Zero || !Win32Interop.IsWindow(_hwnd))
                return;

            const uint flags = Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOACTIVATE | 0x0200;
            if (forceCycle)
            {
                Win32Interop.SetWindowPos(_hwnd, new IntPtr(-2) /* HWND_NOTOPMOST */, 0, 0, 0, 0, flags);
            }
            Win32Interop.SetWindowPos(_hwnd, Win32Interop.HWND_TOPMOST, 0, 0, 0, 0, flags);
        }

        private void EnsureAboveTaskbar()
        {
            if (_disposed || !IsVisible || _hwnd == IntPtr.Zero || !Win32Interop.IsWindow(_hwnd))
                return;

            IntPtr trayHwnd = _cachedTrayHwnd;
            if (trayHwnd == IntPtr.Zero || !Win32Interop.IsWindow(trayHwnd))
            {
                trayHwnd = Win32Interop.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
                if (trayHwnd == IntPtr.Zero)
                    return;
                EnsureTrayReorderHook(trayHwnd);
            }

            if (Win32Interop.IsTaskbarHiddenOrCoveredByFullscreen(trayHwnd))
            {
                if (IsVisible)
                    Hide();
                return;
            }

            if (IsWindowBelowTarget(_hwnd, trayHwnd))
            {
                ReassertTopmost(forceCycle: true);
            }
        }

        private static bool IsWindowBelowTarget(IntPtr hwnd, IntPtr targetHwnd)
        {
            IntPtr cur = Win32Interop.GetWindow(hwnd, Win32Interop.GW_HWNDPREV);
            int guard = 0;
            while (cur != IntPtr.Zero && guard++ < 128)
            {
                if (cur == targetHwnd)
                    return true;
                cur = Win32Interop.GetWindow(cur, Win32Interop.GW_HWNDPREV);
            }
            return false;
        }

        private void UpdateVisualState()
        {
            int count = _stashService.Count;
            _countText.Text = count.ToString();
            _countBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;

            bool light = FluentTheme.IsLightThemeActive;

            if (_isDragHighlighted)
            {
                _pillBorder.Background = new SolidColorBrush(light
                    ? Color.FromArgb(210, 224, 242, 254)
                    : Color.FromArgb(165, 24, 90, 132));
                _pillBorder.BorderBrush = FluentTheme.AccentBrush;
                _iconText.Foreground = light ? FluentTheme.AccentPressedBrush : Brushes.White;
                _labelText.Foreground = light ? FluentTheme.TextPrimary : Brushes.White;
            }
            else if (_isHovered)
            {
                // Native Windows 11 taskbar hover pill
                _pillBorder.Background = new SolidColorBrush(light
                    ? Color.FromArgb(150, 255, 255, 255)
                    : Color.FromArgb(24, 255, 255, 255));
                _pillBorder.BorderBrush = new SolidColorBrush(light
                    ? Color.FromArgb(26, 0, 0, 0)
                    : Color.FromArgb(24, 255, 255, 255));
                _iconText.Foreground = count > 0 ? FluentTheme.AccentBrush : FluentTheme.TextPrimary;
                _labelText.Foreground = FluentTheme.TextPrimary;
            }
            else if (count > 0)
            {
                // Subtle frosted surface only when holding items
                _pillBorder.Background = new SolidColorBrush(light
                    ? Color.FromArgb(115, 255, 255, 255)
                    : Color.FromArgb(16, 255, 255, 255));
                _pillBorder.BorderBrush = new SolidColorBrush(light
                    ? Color.FromArgb(22, 0, 0, 0)
                    : Color.FromArgb(18, 255, 255, 255));
                _iconText.Foreground = FluentTheme.AccentBrush;
                _labelText.Foreground = FluentTheme.TextPrimary;
            }
            else
            {
                // Clean, borderless ghost state when empty (matches native Win11 taskbar items)
                _pillBorder.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                _pillBorder.BorderBrush = Brushes.Transparent;
                _iconText.Foreground = FluentTheme.TextSecondary;
                _labelText.Foreground = FluentTheme.TextSecondary;
            }
        }

        private void OnDragEnterOrOver(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                if (!_isDragHighlighted)
                {
                    _isDragHighlighted = true;
                    UpdateVisualState();
                }
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void OnDropFiles(object sender, DragEventArgs e)
        {
            _isDragHighlighted = false;
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    _stashService.AddPaths(files);
                }
            }
            UpdateVisualState();
            e.Handled = true;
        }

        private void ShowContextMenu()
        {
            var menu = FluentTheme.CreateDarkContextMenu();

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("stash.menu.open"), () =>
            {
                _flyoutWindow.ShowAboveTaskbarRect(GetWidgetScreenRectPx());
            }, iconGlyph: "\uE8A7"));

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("stash.menu.paste"), () =>
            {
                _stashService.TryPasteFromClipboard();
            }, iconGlyph: "\uE77F"));

            if (_stashService.Count > 0)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("stash.menu.clear"), () =>
                {
                    _stashService.Clear();
                }, isDanger: true, iconGlyph: "\uE74D"));
            }

            menu.Items.Add(FluentTheme.CreateMenuSeparator());

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("stash.menu.settings"), () =>
            {
                _onOpenSettings?.Invoke();
            }, iconGlyph: "\uE713"));

            menu.PlacementTarget = _pillBorder;
            menu.IsOpen = true;
        }

        public void Cleanup()
        {
            if (_disposed)
                return;
            _disposed = true;

            _layoutTimer.Stop();
            _zOrderTimer.Stop();
            FluentTheme.ThemeChanged -= _themeChangedHandler;
            _stashService.StashChanged -= _stashChangedHandler;

            if (_fgHook != IntPtr.Zero)
            {
                try { Win32Interop.UnhookWinEvent(_fgHook); } catch { }
                _fgHook = IntPtr.Zero;
            }
            if (_trayReorderHook != IntPtr.Zero)
            {
                try { Win32Interop.UnhookWinEvent(_trayReorderHook); } catch { }
                _trayReorderHook = IntPtr.Zero;
            }
        }
    }
}
