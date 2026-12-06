using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using WinBins.Interop;
using WinBins.Services;

namespace WinBins.Views
{
    /// <summary>
    /// Windows 11 Fluent modal dialog for 1-click downloading, verifying, and installing Bins updates.
    /// </summary>
    public sealed class UpdateProgressDialogWindow : Window
    {
        private readonly UpdateCheckResult _update;
        private readonly ConfigService _configService;
        private readonly Action _onRequestCleanExit;
        private readonly bool _autoStart;

        private CancellationTokenSource _cts;
        private bool _isDownloading;

        private readonly StackPanel _progressPanel;
        private readonly Border _progressTrack;
        private readonly Border _progressFill;
        private readonly TextBlock _statusText;
        private readonly TextBlock _bytesText;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;
        private readonly Button _primaryBtn;
        private readonly Button _githubBtn;
        private readonly Button _cancelBtn;

        public UpdateProgressDialogWindow(
            Window owner,
            UpdateCheckResult update,
            ConfigService configService,
            Action onRequestCleanExit,
            bool autoStart = false)
        {
            _update = update ?? throw new ArgumentNullException(nameof(update));
            _configService = configService;
            _onRequestCleanExit = onRequestCleanExit;
            _autoStart = autoStart;

            if (owner != null && owner.IsVisible)
            {
                Owner = owner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            Title = L.T("update.dialogTitle");
            Width = 440;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            ShowInTaskbar = false;
            Background = FluentTheme.LayerBg;
            Foreground = FluentTheme.TextPrimary;
            FontFamily = FluentTheme.BodyFont;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0)
            });

            SourceInitialized += (_, __) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Win32Interop.ApplyWindows11WindowStyling(hwnd, forceDarkMode: !FluentTheme.IsLightThemeActive);
            };

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    HandleCancelOrClose();
                    e.Handled = true;
                }
            };

            Closing += (_, __) =>
            {
                try { _cts?.Cancel(); } catch { }
            };

            var outerBorder = new Border
            {
                Background = FluentTheme.LayerBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8)
            };

            var rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // --- Body ---
            var body = new StackPanel
            {
                Margin = new Thickness(24, 22, 24, 20),
                Background = Brushes.Transparent
            };
            body.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            var headerRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var glyph = FluentTheme.CreateFluentIcon("\uE896", 18, FluentTheme.AccentBrush);
            glyph.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            headerRow.Children.Add(glyph);

            headerRow.Children.Add(new TextBlock
            {
                Text = L.T("update.dialogTitle"),
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            body.Children.Add(headerRow);

            // Version summary line
            var versionLine = new TextBlock
            {
                Text = L.T("update.dialogSummary", _update.LatestVersion, _update.CurrentVersion),
                FontSize = 13,
                Foreground = FluentTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            body.Children.Add(versionLine);

            // Optional release notes preview
            if (!string.IsNullOrWhiteSpace(_update.ReleaseNotes))
            {
                string trimmedNotes = _update.ReleaseNotes.Trim();
                if (trimmedNotes.Length > 1800)
                {
                    trimmedNotes = trimmedNotes.Substring(0, 1800).TrimEnd() + "\n…";
                }

                var notesCard = new Border
                {
                    Background = FluentTheme.CardBg,
                    BorderBrush = FluentTheme.SubtleBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 14, 0, 0)
                };

                var notesScroll = new ScrollViewer
                {
                    MaxHeight = 132,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                };
                notesScroll.Content = new TextBlock
                {
                    Text = trimmedNotes,
                    FontSize = 12,
                    Foreground = FluentTheme.TextSecondary,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18
                };
                notesCard.Child = notesScroll;
                body.Children.Add(notesCard);
            }

            // Live download progress area
            _progressPanel = new StackPanel
            {
                Margin = new Thickness(0, 16, 0, 0),
                Visibility = Visibility.Collapsed
            };

            var statusRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusText = new TextBlock
            {
                Text = L.T("update.status.downloading", _update.LatestVersion),
                FontSize = 12.5,
                Foreground = FluentTheme.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_statusText, 0);
            statusRow.Children.Add(_statusText);

            _bytesText = new TextBlock
            {
                Text = "0%",
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(_bytesText, 1);
            statusRow.Children.Add(_bytesText);
            _progressPanel.Children.Add(statusRow);

            _progressTrack = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = FluentTheme.CardBg,
                ClipToBounds = true
            };
            _progressFill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = FluentTheme.AccentBrush
            };
            _progressTrack.Child = _progressFill;
            _progressPanel.Children.Add(_progressTrack);
            body.Children.Add(_progressPanel);

            // Inline error banner
            _errorBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(28, 255, 92, 108)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 92, 108)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 14, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _errorText = new TextBlock
            {
                FontSize = 12,
                Foreground = FluentTheme.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            };
            _errorBanner.Child = _errorText;
            body.Children.Add(_errorBanner);

            Grid.SetRow(body, 0);
            rootGrid.Children.Add(body);

            // --- Command Bar Footer ---
            var footerBorder = new Border
            {
                Background = FluentTheme.ShellBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0, 0, 8, 8),
                Padding = new Thickness(24, 14, 24, 14)
            };

            var footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _githubBtn = FluentTheme.CreateButton(L.T("update.viewOnGitHub"), padding: new Thickness(12, 6, 12, 6));
            _githubBtn.Click += (_, __) =>
            {
                OpenReleasePage();
            };
            Grid.SetColumn(_githubBtn, 0);
            footerGrid.Children.Add(_githubBtn);

            bool canDirect = AutoUpdaterService.CanDirectUpdate(_update);
            _primaryBtn = FluentTheme.CreateButton(
                canDirect ? L.T("update.updateAndRestart") : L.T("update.viewOnGitHub"),
                isPrimary: true,
                padding: new Thickness(14, 6, 14, 6),
                iconGlyph: canDirect ? "\uE896" : "\uE8A7");
            _primaryBtn.Margin = new Thickness(0, 0, 8, 0);
            _primaryBtn.Click += async (_, __) =>
            {
                if (canDirect)
                {
                    await StartDownloadAndInstallAsync();
                }
                else
                {
                    OpenReleasePage();
                    Close();
                }
            };
            if (!canDirect)
            {
                _githubBtn.Visibility = Visibility.Collapsed;
            }
            Grid.SetColumn(_primaryBtn, 2);
            footerGrid.Children.Add(_primaryBtn);

            _cancelBtn = FluentTheme.CreateButton(L.T("update.later"), padding: new Thickness(12, 6, 12, 6));
            _cancelBtn.Click += (_, __) => HandleCancelOrClose();
            Grid.SetColumn(_cancelBtn, 3);
            footerGrid.Children.Add(_cancelBtn);

            footerBorder.Child = footerGrid;
            Grid.SetRow(footerBorder, 1);
            rootGrid.Children.Add(footerBorder);

            outerBorder.Child = rootGrid;
            Content = outerBorder;

            Loaded += async (_, __) =>
            {
                if (_autoStart && AutoUpdaterService.CanDirectUpdate(_update))
                {
                    await StartDownloadAndInstallAsync();
                }
            };
        }

        private void HandleCancelOrClose()
        {
            if (_isDownloading)
            {
                try { _cts?.Cancel(); } catch { }
            }
            else
            {
                Close();
            }
        }

        private async Task StartDownloadAndInstallAsync()
        {
            if (_isDownloading)
                return;

            _isDownloading = true;
            _errorBanner.Visibility = Visibility.Collapsed;
            _progressPanel.Visibility = Visibility.Visible;
            _progressFill.Width = 0;
            _statusText.Text = L.T("update.status.downloading", _update.LatestVersion);
            _bytesText.Text = "0%";
            _primaryBtn.IsEnabled = false;
            _githubBtn.IsEnabled = false;
            _cancelBtn.Content = L.T("common.cancel");

            _cts = new CancellationTokenSource();
            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                if (p == null)
                    return;

                _statusText.Text = p.StatusText ?? L.T("update.status.downloading", _update.LatestVersion);
                double trackWidth = _progressTrack.ActualWidth > 0 ? _progressTrack.ActualWidth : 390;
                int clampedPct = Math.Max(0, Math.Min(100, p.Percent));
                _progressFill.Width = trackWidth * (clampedPct / 100.0);

                if (p.TotalBytes > 0)
                {
                    _bytesText.Text = $"{FormatMegabytes(p.BytesReceived)} / {FormatMegabytes(p.TotalBytes)}  •  {clampedPct}%";
                }
                else if (p.BytesReceived > 0)
                {
                    _bytesText.Text = FormatMegabytes(p.BytesReceived);
                }
                else
                {
                    _bytesText.Text = $"{clampedPct}%";
                }
            });

            UpdateInstallResult result = await AutoUpdaterService.DownloadAndInstallAsync(
                _update,
                _configService,
                () => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _isDownloading = false;
                    try { Close(); } catch { }
                    _onRequestCleanExit?.Invoke();
                })),
                progress,
                _cts.Token);

            if (!result.Success)
            {
                _isDownloading = false;
                _primaryBtn.IsEnabled = true;
                _githubBtn.IsEnabled = true;
                _cancelBtn.Content = L.T("update.later");

                if (result.WasCancelled)
                {
                    _progressPanel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    _errorText.Text = L.T("update.status.failed", result.ErrorMessage ?? "Unknown error");
                    _errorBanner.Visibility = Visibility.Visible;
                }
            }
        }

        private void OpenReleasePage()
        {
            if (string.IsNullOrWhiteSpace(_update.ReleaseUrl))
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _update.ReleaseUrl,
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }

        private static string FormatMegabytes(long bytes)
        {
            double mb = bytes / (1024.0 * 1024.0);
            return $"{mb:0.0} MB";
        }
    }
}
