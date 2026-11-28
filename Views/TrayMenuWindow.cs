using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using WinBins.Interop;
using WinBins.Models;
using WinBins.Services;

namespace WinBins.Views
{
    /// <summary>
    /// Modern Windows 11 Fluent system-tray flyout menu with header status pill,
    /// colored-dot profile/bin selector with active checkmark, icon action rows with hints,
    /// nested Bin submenu, and bold Open / red Exit footer actions.
    /// </summary>
    public sealed class TrayMenuWindow : Window
    {
        private static readonly string[] ProfileDotPalette =
        {
            "#3B82F6", // Blue
            "#22C55E", // Green
            "#F59E0B", // Amber
            "#EF4444", // Red
            "#A855F7", // Purple
            "#06B6D4"  // Cyan
        };

        private readonly ConfigService _configService;
        private readonly UpdateCheckResult _availableUpdate;
        private readonly Action<BinGroup, System.Drawing.Point> _onOpenBin;
        private readonly Action<string> _onSwitchProfile;
        private readonly Action _onOpenShelf;
        private readonly Action _onOpenSearch;
        private readonly Action _onOpenManager;
        private readonly Action _onExit;
        private readonly Action<string> _onOpenReleaseUrl;

        private readonly TranslateTransform _slideTransform = new TranslateTransform(0, 6);
        private Window _subMenuWindow;
        private bool _closing;

        public TrayMenuWindow(
            ConfigService configService,
            UpdateCheckResult availableUpdate,
            Action<BinGroup, System.Drawing.Point> onOpenBin,
            Action<string> onSwitchProfile,
            Action onOpenShelf,
            Action onOpenSearch,
            Action onOpenManager,
            Action onExit,
            Action<string> onOpenReleaseUrl)
        {
            _configService = configService;
            _availableUpdate = availableUpdate;
            _onOpenBin = onOpenBin;
            _onSwitchProfile = onSwitchProfile;
            _onOpenShelf = onOpenShelf;
            _onOpenSearch = onOpenSearch;
            _onOpenManager = onOpenManager;
            _onExit = onExit;
            _onOpenReleaseUrl = onOpenReleaseUrl;

            Title = "Bins Tray Menu";
            Width = 286;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ShowInTaskbar = false;
            Topmost = true;
            Background = FluentTheme.FlyoutBg;
            Foreground = FluentTheme.TextPrimary;
            FontFamily = FluentTheme.BodyFont;
            FluentTheme.ApplyGlobalResources(Resources);

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0)
            });

            SourceInitialized += (_, __) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    Win32Interop.ApplyWindows11WindowStyling(
                        hwnd,
                        forceDarkMode: !FluentTheme.IsLightThemeActive);
                }
            };

            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    CloseAll();
                }
            };

            Deactivated += (_, __) =>
            {
                if (_closing)
                    return;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_closing)
                        return;

                    bool subActive = _subMenuWindow != null && _subMenuWindow.IsActive;
                    if (!IsActive && !subActive)
                    {
                        CloseAll();
                    }
                }));
            };

            Closed += (_, __) => CloseSubMenu();

            Content = BuildMenuContent();
        }

        public void ShowAtCursor(System.Drawing.Point physicalCursorPt)
        {
            Opacity = 0;
            Show();
            UpdateLayout();

            PositionNearCursor(physicalCursorPt);

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                Win32Interop.SetForegroundWindow(hwnd);
            }
            Activate();
            Focus();

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var slide = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(135))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, fade);
            _slideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        public void CloseAll()
        {
            if (_closing)
                return;

            _closing = true;
            CloseSubMenu();
            try { Close(); } catch { }
        }

        private void CloseSubMenu()
        {
            if (_subMenuWindow != null)
            {
                Window sub = _subMenuWindow;
                _subMenuWindow = null;
                try { sub.Close(); } catch { }
            }
        }

        private UIElement BuildMenuContent()
        {
            var outer = new Border
            {
                Background = FluentTheme.FlyoutBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(0, 10, 0, 8),
                RenderTransform = _slideTransform
            };

            var stack = new StackPanel();

            // 1. Header row: [App Icon] Bins       [● Active]
            stack.Children.Add(BuildHeaderRow());
            stack.Children.Add(BuildDivider(topMargin: 10, bottomMargin: 10));

            // Optional Update Banner row when an update is available
            if (_availableUpdate != null && _availableUpdate.IsUpdateAvailable)
            {
                string releaseUrl = _availableUpdate.ReleaseUrl;
                var updateRow = BuildIconActionRow(
                    iconGlyph: "\uE896",
                    label: L.T("update.trayLabel", _availableUpdate.LatestVersion),
                    rightHint: L.T("update.newBadge"),
                    showChevron: false,
                    accentForeground: true,
                    onClick: () =>
                    {
                        CloseAll();
                        if (!string.IsNullOrWhiteSpace(releaseUrl))
                            _onOpenReleaseUrl?.Invoke(releaseUrl);
                    });
                stack.Children.Add(updateRow);
                stack.Children.Add(BuildDivider(topMargin: 6, bottomMargin: 8));
            }

            var bins = _configService?.Current?.Bins?.Where(b => b != null).ToList() ?? new List<BinGroup>();
            var profiles = _configService?.Current?.Profiles?.Where(p => p != null).ToList() ?? new List<BinProfile>();
            string activeProfileId = _configService?.Current?.ActiveProfileId ?? string.Empty;

            // 2. Primary colored-dot section (Profiles if configured, otherwise Bins)
            if (profiles.Count > 0)
            {
                stack.Children.Add(BuildSectionLabel(L.T("tray.section.profile")));

                stack.Children.Add(BuildDotRow(
                    dotHex: ProfileDotPalette[0],
                    label: L.T("tray.allBins"),
                    isChecked: string.IsNullOrWhiteSpace(activeProfileId),
                    onClick: () =>
                    {
                        CloseAll();
                        _onSwitchProfile?.Invoke("all");
                    }));

                for (int i = 0; i < profiles.Count; i++)
                {
                    BinProfile captured = profiles[i];
                    string colorHex = ProfileDotPalette[(i + 1) % ProfileDotPalette.Length];
                    bool isActive = string.Equals(activeProfileId, captured.Id, StringComparison.OrdinalIgnoreCase);

                    stack.Children.Add(BuildDotRow(
                        dotHex: colorHex,
                        label: captured.Name,
                        isChecked: isActive,
                        onClick: () =>
                        {
                            CloseAll();
                            _onSwitchProfile?.Invoke(captured.Id);
                        }));
                }

                stack.Children.Add(BuildDivider(topMargin: 8, bottomMargin: 6));
            }
            else if (bins.Count > 0)
            {
                stack.Children.Add(BuildSectionLabel(L.T("tray.section.yourBins")));

                var binsHost = new StackPanel();
                for (int i = 0; i < bins.Count; i++)
                {
                    BinGroup captured = bins[i];
                    string dotHex = !string.IsNullOrWhiteSpace(captured.AccentColorHex)
                        ? captured.AccentColorHex
                        : ProfileDotPalette[i % ProfileDotPalette.Length];

                    binsHost.Children.Add(BuildDotRow(
                        dotHex: dotHex,
                        label: captured.Name,
                        isChecked: false,
                        onClick: () =>
                        {
                            Win32Interop.GetCursorPos(out Win32Interop.POINT pt);
                            CloseAll();
                            _onOpenBin?.Invoke(captured, new System.Drawing.Point(pt.X, pt.Y));
                        }));
                }

                if (bins.Count > 6)
                {
                    stack.Children.Add(new ScrollViewer
                    {
                        Content = binsHost,
                        MaxHeight = 216,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                    });
                }
                else
                {
                    stack.Children.Add(binsHost);
                }

                stack.Children.Add(BuildDivider(topMargin: 8, bottomMargin: 6));
            }

            // 3. Action rows with outline icons and muted right-side hints
            if (profiles.Count > 0 && bins.Count > 0)
            {
                Border openBinRow = null;
                openBinRow = BuildIconActionRow(
                    iconGlyph: "\uF0E2",
                    label: L.T("tray.openBin"),
                    rightHint: bins.Count == 1
                        ? L.T("tray.binCountSingle", bins.Count)
                        : L.T("tray.binCountPlural", bins.Count),
                    showChevron: true,
                    onClick: () => ShowBinsSubMenu(openBinRow, bins));
                openBinRow.MouseEnter += (_, __) => ShowBinsSubMenu(openBinRow, bins);
                stack.Children.Add(openBinRow);
            }

            string searchHotkey = (_configService?.Current?.GlobalSearchHotkey ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(searchHotkey))
                searchHotkey = "Ctrl+Alt+Space";

            var shelfRow = BuildIconActionRow(
                iconGlyph: "\uE74C",
                label: L.T("tray.openShelf"),
                rightHint: null,
                showChevron: false,
                onClick: () =>
                {
                    CloseAll();
                    _onOpenShelf?.Invoke();
                });
            shelfRow.MouseEnter += (_, __) => CloseSubMenu();
            stack.Children.Add(shelfRow);

            var searchRow = BuildIconActionRow(
                iconGlyph: "\uE721",
                label: L.T("tray.searchAllBins"),
                rightHint: searchHotkey,
                showChevron: false,
                onClick: () =>
                {
                    CloseAll();
                    _onOpenSearch?.Invoke();
                });
            searchRow.MouseEnter += (_, __) => CloseSubMenu();
            stack.Children.Add(searchRow);

            stack.Children.Add(BuildDivider(topMargin: 6, bottomMargin: 6));

            // 4. Footer: Bold "Open Bins" + Red "Exit Bins"
            var openManagerRow = BuildIconActionRow(
                iconGlyph: "\uE80F",
                label: L.T("tray.openManager"),
                rightHint: null,
                showChevron: false,
                isBold: true,
                onClick: () =>
                {
                    CloseAll();
                    _onOpenManager?.Invoke();
                });
            openManagerRow.MouseEnter += (_, __) => CloseSubMenu();
            stack.Children.Add(openManagerRow);

            var exitRow = BuildIconActionRow(
                iconGlyph: "\uE7E8",
                label: L.T("tray.exit"),
                rightHint: null,
                showChevron: false,
                isDanger: true,
                onClick: () =>
                {
                    CloseAll();
                    _onExit?.Invoke();
                });
            exitRow.MouseEnter += (_, __) => CloseSubMenu();
            stack.Children.Add(exitRow);

            outer.Child = stack;
            return outer;
        }

        private UIElement BuildHeaderRow()
        {
            var dock = new DockPanel
            {
                Margin = new Thickness(16, 2, 14, 0),
                LastChildFill = true
            };

            // Status pill on the right: [● Active]
            var pillBg = FluentTheme.IsLightThemeActive
                ? FluentTheme.BrushFromHex("#0F000000")
                : FluentTheme.BrushFromHex("#14FFFFFF");

            var pill = new Border
            {
                Background = pillBg,
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 3, 10, 3),
                VerticalAlignment = VerticalAlignment.Center
            };

            var pillRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = FluentTheme.BrushFromHex("#22C55E"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            pillRow.Children.Add(new TextBlock
            {
                Text = L.T("common.active"),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            });
            pill.Child = pillRow;
            DockPanel.SetDock(pill, Dock.Right);
            dock.Children.Add(pill);

            // Brand icon + title on the left
            var brandRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var iconImg = new Image
            {
                Width = 20,
                Height = 20,
                Source = IconService.GetAppIconBitmapSource(),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
            brandRow.Children.Add(iconImg);

            brandRow.Children.Add(new TextBlock
            {
                Text = "Bins",
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            dock.Children.Add(brandRow);
            return dock;
        }

        private UIElement BuildSectionLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(16, 0, 16, 6)
            };
        }

        private Border BuildDivider(double topMargin, double bottomMargin)
        {
            return new Border
            {
                Height = 1,
                Background = FluentTheme.DividerBrush,
                Margin = new Thickness(12, topMargin, 12, bottomMargin)
            };
        }

        private Border BuildDotRow(string dotHex, string label, bool isChecked, Action onClick)
        {
            var row = CreateHoverRowBorder(onClick);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Brush dotBrush;
            try
            {
                string clean = dotHex.StartsWith("#", StringComparison.Ordinal) ? dotHex : "#" + dotHex;
                dotBrush = FluentTheme.BrushFromHex(clean);
            }
            catch
            {
                dotBrush = FluentTheme.AccentBrush;
            }

            var dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = dotBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            var text = new TextBlock
            {
                Text = label ?? string.Empty,
                FontSize = 13.5,
                FontWeight = FontWeights.Normal,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0, 8, 0)
            };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            if (isChecked)
            {
                var check = new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = FluentTheme.IconFont,
                    FontSize = 12,
                    Foreground = FluentTheme.AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 2, 0)
                };
                Grid.SetColumn(check, 2);
                grid.Children.Add(check);
            }

            row.Child = grid;
            return row;
        }

        private Border BuildIconActionRow(
            string iconGlyph,
            string label,
            string rightHint,
            bool showChevron,
            Action onClick,
            bool isBold = false,
            bool isDanger = false,
            bool accentForeground = false)
        {
            var row = CreateHoverRowBorder(onClick);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Brush fg;
            Brush iconFg;
            if (isDanger)
            {
                fg = FluentTheme.IsLightThemeActive
                    ? FluentTheme.BrushFromHex("#DC2626")
                    : FluentTheme.BrushFromHex("#F04452");
                iconFg = fg;
            }
            else if (accentForeground)
            {
                fg = FluentTheme.AccentBrush;
                iconFg = FluentTheme.AccentBrush;
            }
            else
            {
                fg = FluentTheme.TextPrimary;
                iconFg = FluentTheme.TextSecondary;
            }

            var icon = new TextBlock
            {
                Text = iconGlyph,
                FontFamily = FluentTheme.IconFont,
                FontSize = 14,
                Foreground = iconFg,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var text = new TextBlock
            {
                Text = label ?? string.Empty,
                FontSize = 13.5,
                FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0, 8, 0)
            };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            if (!string.IsNullOrWhiteSpace(rightHint) || showChevron)
            {
                var rightStack = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (!string.IsNullOrWhiteSpace(rightHint))
                {
                    rightStack.Children.Add(new TextBlock
                    {
                        Text = rightHint,
                        FontSize = 12,
                        Foreground = accentForeground ? FluentTheme.AccentBrush : FluentTheme.TextMuted,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, showChevron ? 8 : 0, 0)
                    });
                }
                if (showChevron)
                {
                    rightStack.Children.Add(new TextBlock
                    {
                        Text = "\uE76C",
                        FontFamily = FluentTheme.IconFont,
                        FontSize = 10,
                        Foreground = FluentTheme.TextMuted,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                Grid.SetColumn(rightStack, 2);
                grid.Children.Add(rightStack);
            }

            row.Child = grid;
            return row;
        }

        private Border CreateHoverRowBorder(Action onClick)
        {
            var row = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(6, 1, 6, 1),
                Cursor = Cursors.Hand
            };

            row.MouseEnter += (_, __) => row.Background = FluentTheme.SubtleHoverBg;
            row.MouseLeave += (_, __) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                onClick?.Invoke();
            };

            return row;
        }

        private void ShowBinsSubMenu(FrameworkElement anchorRow, List<BinGroup> bins)
        {
            if (_closing || anchorRow == null || bins == null || bins.Count == 0)
                return;

            if (_subMenuWindow != null)
                return;

            var sub = new Window
            {
                Title = "Bins Submenu",
                Width = 224,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = false,
                ShowInTaskbar = false,
                Topmost = true,
                Background = FluentTheme.FlyoutBg,
                Foreground = FluentTheme.TextPrimary,
                FontFamily = FluentTheme.BodyFont
            };
            FluentTheme.ApplyGlobalResources(sub.Resources);

            WindowChrome.SetWindowChrome(sub, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0)
            });

            sub.SourceInitialized += (_, __) =>
            {
                IntPtr hwnd = new WindowInteropHelper(sub).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    Win32Interop.ApplyWindows11WindowStyling(
                        hwnd,
                        forceDarkMode: !FluentTheme.IsLightThemeActive);
                }
            };

            sub.Deactivated += (_, __) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_closing)
                        return;
                    if (!IsActive && !sub.IsActive)
                    {
                        CloseAll();
                    }
                }));
            };

            var stack = new StackPanel();
            stack.Children.Add(BuildSectionLabel(L.T("tray.section.openBin")));

            var listHost = new StackPanel();
            for (int i = 0; i < bins.Count; i++)
            {
                BinGroup captured = bins[i];
                string dotHex = !string.IsNullOrWhiteSpace(captured.AccentColorHex)
                    ? captured.AccentColorHex
                    : ProfileDotPalette[i % ProfileDotPalette.Length];

                listHost.Children.Add(BuildDotRow(
                    dotHex: dotHex,
                    label: captured.Name,
                    isChecked: false,
                    onClick: () =>
                    {
                        Win32Interop.GetCursorPos(out Win32Interop.POINT pt);
                        CloseAll();
                        _onOpenBin?.Invoke(captured, new System.Drawing.Point(pt.X, pt.Y));
                    }));
            }

            if (bins.Count > 8)
            {
                stack.Children.Add(new ScrollViewer
                {
                    Content = listHost,
                    MaxHeight = 290,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                });
            }
            else
            {
                stack.Children.Add(listHost);
            }

            sub.Content = new Border
            {
                Background = FluentTheme.FlyoutBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(0, 10, 0, 8),
                Child = stack
            };

            _subMenuWindow = sub;
            sub.Show();
            sub.UpdateLayout();

            // Position to the left of the tray menu (or right if near the left monitor edge)
            Point rowScreenPx = anchorRow.PointToScreen(new Point(0, 0));
            var source = PresentationSource.FromVisual(this);
            Matrix toDip = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            Point rowDip = toDip.Transform(rowScreenPx);

            var screen = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)rowScreenPx.X, (int)rowScreenPx.Y));
            Point waTopLeft = toDip.Transform(new Point(screen.WorkingArea.Left, screen.WorkingArea.Top));
            Point waBotRight = toDip.Transform(new Point(screen.WorkingArea.Right, screen.WorkingArea.Bottom));

            double desiredLeft = Left - sub.ActualWidth - 6;
            if (desiredLeft < waTopLeft.X + 8)
            {
                desiredLeft = Left + ActualWidth + 6;
            }
            double desiredTop = rowDip.Y - 10;
            if (desiredTop + sub.ActualHeight > waBotRight.Y - 8)
            {
                desiredTop = waBotRight.Y - sub.ActualHeight - 8;
            }
            if (desiredTop < waTopLeft.Y + 8)
            {
                desiredTop = waTopLeft.Y + 8;
            }

            sub.Left = desiredLeft;
            sub.Top = desiredTop;
        }

        private void PositionNearCursor(System.Drawing.Point physicalCursorPt)
        {
            var source = PresentationSource.FromVisual(this);
            Matrix toDip = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;

            Point cursorDip = toDip.Transform(new Point(physicalCursorPt.X, physicalCursorPt.Y));
            var screen = System.Windows.Forms.Screen.FromPoint(physicalCursorPt);
            Point waTopLeft = toDip.Transform(new Point(screen.WorkingArea.Left, screen.WorkingArea.Top));
            Point waBotRight = toDip.Transform(new Point(screen.WorkingArea.Right, screen.WorkingArea.Bottom));

            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : 320;
            const double edgePad = 10;

            double left = cursorDip.X - w + 24;
            double top = cursorDip.Y - h - 10;

            if (left + w > waBotRight.X - edgePad)
                left = waBotRight.X - w - edgePad;
            if (left < waTopLeft.X + edgePad)
                left = waTopLeft.X + edgePad;

            if (top + h > waBotRight.Y - edgePad)
                top = waBotRight.Y - h - edgePad;
            if (top < waTopLeft.Y + edgePad)
                top = waTopLeft.Y + edgePad;

            Left = Math.Round(left);
            Top = Math.Round(top);
        }
    }
}
