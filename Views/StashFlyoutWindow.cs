using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using WinBins.Interop;
using WinBins.Models;
using WinBins.Services;

namespace WinBins.Views
{
    /// <summary>
    /// Fluent flyout panel for the Stash taskbar drop tray.
    /// Allows dropping files/folders, pasting clipboard files/screenshots, and dragging items out to any app or Bin.
    /// </summary>
    public sealed class StashFlyoutWindow : Window
    {
        private readonly ConfigService _configService;
        private readonly IconService _iconService;
        private readonly StashService _stashService;
        private readonly Action<BinGroup, string> _onAddToBin;
        private readonly Action _onOpenSettings;

        private readonly Border _rootBorder;
        private readonly Border _dragOverlayBorder;
        private readonly TextBlock _countBadgeText;
        private readonly Border _countBadge;
        private readonly Button _dragAllButton;
        private readonly Button _clearButton;
        private readonly StackPanel _itemsPanel;
        private readonly ScrollViewer _itemsScroll;
        private readonly Border _emptyDropZone;

        private bool _isDraggingOut;
        private bool _isShowingMenu;
        private DateTime _lastClosedUtc = DateTime.MinValue;
        private readonly Action _themeChangedHandler;
        private readonly Action _stashChangedHandler;

        public bool WasRecentlyClosed => (DateTime.UtcNow - _lastClosedUtc).TotalMilliseconds < 220;

        public StashFlyoutWindow(
            ConfigService configService,
            IconService iconService,
            StashService stashService,
            Action<BinGroup, string> onAddToBin,
            Action onOpenSettings)
        {
            _configService = configService ?? throw new ArgumentNullException(nameof(configService));
            _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
            _stashService = stashService ?? throw new ArgumentNullException(nameof(stashService));
            _onAddToBin = onAddToBin;
            _onOpenSettings = onOpenSettings;

            Title = L.T("stash.title");
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Background = Brushes.Transparent;
            Foreground = FluentTheme.TextPrimary;
            FontFamily = FluentTheme.BodyFont;
            AllowDrop = true;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0)
            });

            _rootBorder = new Border
            {
                Width = 336,
                CornerRadius = new CornerRadius(12),
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                Padding = new Thickness(12, 10, 12, 12)
            };

            var outerGrid = new Grid();

            var mainStack = new StackPanel();

            // Header
            var headerDock = new DockPanel { Margin = new Thickness(2, 0, 0, 8) };

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "\uE896",
                FontFamily = FluentTheme.IconFont,
                FontSize = 14,
                Foreground = FluentTheme.AccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = L.T("stash.title"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            _countBadgeText = new TextBlock
            {
                Text = "0",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _countBadge = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                MinWidth = 18,
                Height = 18,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = _countBadgeText
            };
            titleStack.Children.Add(_countBadge);
            DockPanel.SetDock(titleStack, Dock.Left);
            headerDock.Children.Add(titleStack);

            var headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            _dragAllButton = FluentTheme.CreateButton(
                L.T("stash.dragAll"),
                isPrimary: false,
                isSubtle: false,
                padding: new Thickness(8, 3, 9, 3),
                iconGlyph: "\uE7C2");
            _dragAllButton.FontSize = 11.5;
            _dragAllButton.Margin = new Thickness(0, 0, 4, 0);
            _dragAllButton.ToolTip = L.T("stash.dragAllTooltip");
            _dragAllButton.PreviewMouseLeftButtonDown += DragAllButton_PreviewMouseLeftButtonDown;
            _dragAllButton.PreviewMouseMove += DragAllButton_PreviewMouseMove;
            headerActions.Children.Add(_dragAllButton);

            var pasteBtn = FluentTheme.CreateIconButton("\uE77F", L.T("stash.pasteTooltip"), size: 26, iconSize: 12);
            pasteBtn.Margin = new Thickness(0, 0, 2, 0);
            pasteBtn.Click += (_, __) => _stashService.TryPasteFromClipboard();
            headerActions.Children.Add(pasteBtn);

            _clearButton = FluentTheme.CreateIconButton("\uE74D", L.T("stash.clearTooltip"), size: 26, iconSize: 12);
            _clearButton.Margin = new Thickness(0, 0, 2, 0);
            _clearButton.Click += (_, __) => _stashService.Clear();
            headerActions.Children.Add(_clearButton);

            var settingsBtn = FluentTheme.CreateIconButton("\uE713", L.T("nav.settings"), size: 26, iconSize: 12);
            settingsBtn.Click += (_, __) =>
            {
                HideFlyout();
                _onOpenSettings?.Invoke();
            };
            headerActions.Children.Add(settingsBtn);

            DockPanel.SetDock(headerActions, Dock.Right);
            headerDock.Children.Add(headerActions);
            mainStack.Children.Add(headerDock);

            mainStack.Children.Add(new Border
            {
                Height = 1,
                Background = FluentTheme.DividerBrush,
                Margin = new Thickness(0, 0, 0, 10)
            });

            // Empty Drop Zone
            _emptyDropZone = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 22, 16, 22),
                AllowDrop = true
            };
            var emptyStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            emptyStack.Children.Add(new TextBlock
            {
                Text = "\uE8F1",
                FontFamily = FluentTheme.IconFont,
                FontSize = 26,
                Foreground = FluentTheme.AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            });
            emptyStack.Children.Add(new TextBlock
            {
                Text = L.T("stash.emptyTitle"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            emptyStack.Children.Add(new TextBlock
            {
                Text = L.T("stash.emptySubtitle"),
                FontSize = 11.5,
                Foreground = FluentTheme.TextMuted,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            _emptyDropZone.Child = emptyStack;
            mainStack.Children.Add(_emptyDropZone);

            // Items List
            _itemsPanel = new StackPanel();
            _itemsScroll = new ScrollViewer
            {
                MaxHeight = 320,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _itemsPanel,
                Visibility = Visibility.Collapsed
            };
            mainStack.Children.Add(_itemsScroll);

            outerGrid.Children.Add(mainStack);

            // Drag-over visual highlight overlay
            _dragOverlayBorder = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderBrush = FluentTheme.AccentBrush,
                BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Color.FromArgb(26, 96, 205, 255)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            outerGrid.Children.Add(_dragOverlayBorder);

            _rootBorder.Child = outerGrid;
            Content = _rootBorder;

            SourceInitialized += (_, __) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                ApplyDwmStyling(hwnd);
                int one = 1;
                Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_DISALLOW_PEEK, ref one, sizeof(int));
                Win32Interop.DwmSetWindowAttribute(hwnd, Win32Interop.DWMWA_EXCLUDED_FROM_PEEK, ref one, sizeof(int));
            };

            Deactivated += (_, __) =>
            {
                if (!_isDraggingOut && !_isShowingMenu)
                {
                    HideFlyout();
                }
            };

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    HideFlyout();
                    e.Handled = true;
                }
                else if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    _stashService.TryPasteFromClipboard();
                    e.Handled = true;
                }
            };

            DragEnter += OnWindowDragEnterOrOver;
            DragOver += OnWindowDragEnterOrOver;
            DragLeave += (_, __) => _dragOverlayBorder.Visibility = Visibility.Collapsed;
            Drop += OnWindowDrop;

            _themeChangedHandler = () => Dispatcher.BeginInvoke(new Action(() =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                    ApplyDwmStyling(hwnd);
                RebuildItems();
            }));
            FluentTheme.ThemeChanged += _themeChangedHandler;

            _stashChangedHandler = () => Dispatcher.BeginInvoke(new Action(() =>
            {
                RebuildItems();
                if (IsVisible)
                    RepositionAboveAnchorIfNeeded();
            }));
            _stashService.StashChanged += _stashChangedHandler;

            Closed += (_, __) =>
            {
                FluentTheme.ThemeChanged -= _themeChangedHandler;
                _stashService.StashChanged -= _stashChangedHandler;
            };
        }

        private System.Drawing.Rectangle _lastAnchorRectPx;
        private bool _hasAnchorRect;

        public void ShowAboveTaskbarRect(System.Drawing.Rectangle anchorRectPx)
        {
            _lastAnchorRectPx = anchorRectPx;
            _hasAnchorRect = true;

            RebuildItems();
            ApplyDwmStyling(new WindowInteropHelper(this).Handle);

            // Measure offscreen-safe first
            Opacity = 0;
            Show();
            UpdateLayout();
            PositionAboveAnchor(anchorRectPx);
            Activate();

            var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, anim);
        }

        public void HideFlyout()
        {
            if (!IsVisible)
                return;

            _dragOverlayBorder.Visibility = Visibility.Collapsed;
            _lastClosedUtc = DateTime.UtcNow;
            Hide();
        }

        private void RepositionAboveAnchorIfNeeded()
        {
            if (_hasAnchorRect && IsVisible)
            {
                UpdateLayout();
                PositionAboveAnchor(_lastAnchorRectPx);
            }
        }

        private void PositionAboveAnchor(System.Drawing.Rectangle anchorRectPx)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            double dpiScale = 1.0;
            if (hwnd != IntPtr.Zero)
            {
                uint dpi = Win32Interop.GetDpiForWindow(hwnd);
                if (dpi > 0)
                    dpiScale = dpi / 96.0;
            }

            var screen = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point(anchorRectPx.Left + anchorRectPx.Width / 2, anchorRectPx.Top + anchorRectPx.Height / 2));
            var workArea = screen.WorkingArea;

            double widthPx = ActualWidth * dpiScale;
            double heightPx = ActualHeight * dpiScale;

            double leftPx = anchorRectPx.Left;
            if (leftPx + widthPx > workArea.Right - 8)
                leftPx = workArea.Right - widthPx - 8;
            if (leftPx < workArea.Left + 8)
                leftPx = workArea.Left + 8;

            double topPx = anchorRectPx.Top - heightPx - 10;
            if (topPx < workArea.Top + 8)
                topPx = workArea.Top + 8;

            Left = leftPx / dpiScale;
            Top = topPx / dpiScale;
        }

        private void ApplyDwmStyling(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return;

            BinBackdropStyle backdrop = _configService.Current?.FlyoutBackdrop ?? BinBackdropStyle.Acrylic;
            int opacity = _configService.Current?.FlyoutOpacityPercent ?? 82;
            Win32Interop.ApplyFlyoutBackdropAndOpacity(
                hwnd,
                (int)backdrop,
                opacity,
                FluentTheme.IsLightThemeActive);
        }

        private void RebuildItems()
        {
            List<StashEntry> entries = _stashService.GetEntries();
            _itemsPanel.Children.Clear();

            int count = entries.Count;
            _countBadgeText.Text = count.ToString();
            _countBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _dragAllButton.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
            _clearButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _emptyDropZone.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _itemsScroll.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (StashEntry entry in entries)
            {
                _itemsPanel.Children.Add(CreateEntryRow(entry));
            }
        }

        private UIElement CreateEntryRow(StashEntry entry)
        {
            var rowBorder = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 6, 6),
                Margin = new Thickness(0, 0, 0, 5),
                Tag = entry
            };

            var dock = new DockPanel();

            var actionsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };

            var moreBtn = FluentTheme.CreateIconButton("\uE712", null, size: 26, iconSize: 12);
            moreBtn.Click += (_, e) =>
            {
                e.Handled = true;
                ShowEntryMoreMenu(moreBtn, entry);
            };
            actionsPanel.Children.Add(moreBtn);

            DockPanel.SetDock(actionsPanel, Dock.Right);
            dock.Children.Add(actionsPanel);

            var img = new System.Windows.Controls.Image
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Source = _iconService.GetPathImageSource(entry.Path)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            DockPanel.SetDock(img, Dock.Left);
            dock.Children.Add(img);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = entry.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = FluentTheme.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            string meta = entry.IsDirectory
                ? $"{entry.ParentFolderName} · {L.T("stash.folderLabel")}"
                : $"{entry.ParentFolderName} · {FormatBytes(entry.SizeBytes)}";
            textStack.Children.Add(new TextBlock
            {
                Text = meta.Trim(' ', '·'),
                FontSize = 11,
                Foreground = FluentTheme.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            dock.Children.Add(textStack);
            rowBorder.Child = dock;

            rowBorder.MouseEnter += (_, __) =>
            {
                rowBorder.Background = FluentTheme.CardHoverBg;
                actionsPanel.Visibility = Visibility.Visible;
            };
            rowBorder.MouseLeave += (_, __) =>
            {
                rowBorder.Background = FluentTheme.CardBg;
                actionsPanel.Visibility = Visibility.Collapsed;
            };

            rowBorder.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                ShowEntryMoreMenu(rowBorder, entry);
            };

            Point dragStart = default;
            bool mouseDown = false;

            rowBorder.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (IsClickInsideButton(e.OriginalSource as DependencyObject))
                    return;

                if (e.ClickCount == 2)
                {
                    mouseDown = false;
                    OpenPath(entry.Path);
                    e.Handled = true;
                    return;
                }

                mouseDown = true;
                dragStart = e.GetPosition(rowBorder);
            };

            rowBorder.PreviewMouseLeftButtonUp += (_, __) => mouseDown = false;

            rowBorder.PreviewMouseMove += (_, e) =>
            {
                if (!mouseDown || e.LeftButton != MouseButtonState.Pressed)
                    return;

                Point pos = e.GetPosition(rowBorder);
                if (Math.Abs(pos.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(pos.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
                {
                    return;
                }

                mouseDown = false;
                BeginFileDrag(rowBorder, new[] { entry.Path });
            };

            return rowBorder;
        }

        private Point _dragAllStart;
        private bool _dragAllMouseDown;

        private void DragAllButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragAllMouseDown = true;
            _dragAllStart = e.GetPosition(_dragAllButton);
        }

        private void DragAllButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragAllMouseDown || e.LeftButton != MouseButtonState.Pressed)
                return;

            Point pos = e.GetPosition(_dragAllButton);
            if (Math.Abs(pos.X - _dragAllStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - _dragAllStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            _dragAllMouseDown = false;
            List<string> paths = _stashService.GetExistingPaths();
            if (paths.Count > 0)
            {
                BeginFileDrag(_dragAllButton, paths.ToArray());
            }
        }

        private void BeginFileDrag(DependencyObject source, string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;

            _isDraggingOut = true;
            try
            {
                var data = new DataObject(DataFormats.FileDrop, paths);
                DragDropEffects result = DragDrop.DoDragDrop(source, data, DragDropEffects.Copy | DragDropEffects.Move);
                bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                if (result != DragDropEffects.None &&
                    !ctrlHeld &&
                    (_configService.Current?.StashClearOnDragOut ?? true))
                {
                    _stashService.RemoveMany(paths);
                }
            }
            catch
            {
            }
            finally
            {
                _isDraggingOut = false;
            }
        }

        private void ShowEntryMoreMenu(UIElement target, StashEntry entry)
        {
            if (entry == null)
                return;

            var menu = FluentTheme.CreateDarkContextMenu();

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.open"), () =>
            {
                OpenPath(entry.Path);
            }, iconGlyph: "\uE8A7"));

            if (!entry.IsDirectory && File.Exists(entry.Path))
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.openFileLocation"), () =>
                {
                    try
                    {
                        System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{entry.Path}\"");
                    }
                    catch
                    {
                    }
                }, iconGlyph: "\uE8B7"));
            }

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("stash.copyPathTooltip"), () =>
            {
                try { Clipboard.SetText(entry.Path); } catch { }
            }, iconGlyph: "\uE8C8"));

            List<BinGroup> bins = _configService.Current?.Bins;
            if (_onAddToBin != null && bins != null && bins.Count > 0)
            {
                var addToBinSub = new MenuItem
                {
                    Header = L.T("stash.addToBinTooltip"),
                    Style = FluentTheme.CreateWin11MenuItemStyle(),
                    Icon = FluentTheme.CreateFluentIcon("\uE710", 13.5, FluentTheme.TextSecondary)
                };
                foreach (BinGroup bin in bins)
                {
                    if (bin == null) continue;
                    BinGroup captured = bin;
                    addToBinSub.Items.Add(FluentTheme.CreateMenuItem(captured.Name ?? "Bin", () =>
                    {
                        _onAddToBin?.Invoke(captured, entry.Path);
                    }, iconGlyph: "\uE8B7"));
                }
                menu.Items.Add(addToBinSub);
            }

            menu.Items.Add(FluentTheme.CreateMenuSeparator());

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("stash.removeTooltip"), () =>
            {
                _stashService.Remove(entry.Path);
            }, isDanger: true, iconGlyph: "\uE74D"));

            menu.Closed += (_, __) =>
            {
                _isShowingMenu = false;
            };

            _isShowingMenu = true;
            menu.PlacementTarget = target;
            menu.IsOpen = true;
        }

        private void OnWindowDragEnterOrOver(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dragOverlayBorder.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void OnWindowDrop(object sender, DragEventArgs e)
        {
            _dragOverlayBorder.Visibility = Visibility.Collapsed;
            if (_isDraggingOut)
                return;

            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    _stashService.AddPaths(files);
                }
            }
            e.Handled = true;
        }

        private static bool IsClickInsideButton(DependencyObject source)
        {
            DependencyObject cur = source;
            while (cur != null)
            {
                if (cur is Button)
                    return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private static void OpenPath(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch
            {
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
            if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):0.#} MB";
            return $"{bytes / (1024.0 * 1024.0 * 1024.0):0.##} GB";
        }
    }
}
