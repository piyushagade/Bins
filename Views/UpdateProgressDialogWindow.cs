using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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

            // Optional formatted release notes & VirusTotal badge
            if (!string.IsNullOrWhiteSpace(_update.ReleaseNotes))
            {
                ParsedReleaseNotes parsed = ParseReleaseNotes(_update.ReleaseNotes);

                if (parsed.Items.Count > 0)
                {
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
                        MaxHeight = 148,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                    };

                    var notesStack = new StackPanel();
                    for (int i = 0; i < parsed.Items.Count; i++)
                    {
                        ReleaseNoteItem item = parsed.Items[i];
                        if (item.IsHeading)
                        {
                            notesStack.Children.Add(new TextBlock
                            {
                                Text = item.Text,
                                FontSize = 12.5,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = FluentTheme.TextPrimary,
                                TextWrapping = TextWrapping.Wrap,
                                Margin = new Thickness(0, i == 0 ? 0 : 8, 0, 4)
                            });
                        }
                        else if (item.IsBullet)
                        {
                            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                            var bullet = new TextBlock
                            {
                                Text = "•",
                                FontSize = 12,
                                Foreground = FluentTheme.AccentBrush,
                                VerticalAlignment = VerticalAlignment.Top
                            };
                            Grid.SetColumn(bullet, 0);
                            row.Children.Add(bullet);

                            var text = new TextBlock
                            {
                                Text = item.Text,
                                FontSize = 12,
                                Foreground = FluentTheme.TextSecondary,
                                TextWrapping = TextWrapping.Wrap,
                                LineHeight = 17
                            };
                            Grid.SetColumn(text, 1);
                            row.Children.Add(text);

                            notesStack.Children.Add(row);
                        }
                        else
                        {
                            notesStack.Children.Add(new TextBlock
                            {
                                Text = item.Text,
                                FontSize = 12,
                                Foreground = FluentTheme.TextSecondary,
                                TextWrapping = TextWrapping.Wrap,
                                LineHeight = 17,
                                Margin = new Thickness(0, 0, 0, 5)
                            });
                        }
                    }

                    notesScroll.Content = notesStack;
                    notesCard.Child = notesScroll;
                    body.Children.Add(notesCard);
                }

                if (!string.IsNullOrWhiteSpace(parsed.VirusTotalSummary))
                {
                    bool isClean = parsed.VirusTotalSummary.StartsWith("0 /", StringComparison.OrdinalIgnoreCase)
                                || parsed.VirusTotalSummary.StartsWith("0/", StringComparison.OrdinalIgnoreCase);
                    Brush shieldBrush = isClean
                        ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99))
                        : FluentTheme.AccentBrush;

                    var vtCard = new Border
                    {
                        Background = FluentTheme.CardBg,
                        BorderBrush = FluentTheme.SubtleBorder,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(11, 7, 11, 7),
                        Margin = new Thickness(0, 10, 0, 0)
                    };

                    var vtGrid = new Grid();
                    vtGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    vtGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    vtGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var shieldIcon = FluentTheme.CreateFluentIcon("\uEA18", 13, shieldBrush);
                    shieldIcon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                    shieldIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
                    Grid.SetColumn(shieldIcon, 0);
                    vtGrid.Children.Add(shieldIcon);

                    var vtText = new TextBlock
                    {
                        Text = "VirusTotal: " + parsed.VirusTotalSummary,
                        FontSize = 12,
                        Foreground = FluentTheme.TextSecondary,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    Grid.SetColumn(vtText, 1);
                    vtGrid.Children.Add(vtText);

                    if (!string.IsNullOrWhiteSpace(parsed.VirusTotalReportUrl))
                    {
                        string reportUrl = parsed.VirusTotalReportUrl;
                        var linkBlock = new TextBlock
                        {
                            FontSize = 12,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(10, 0, 0, 0)
                        };
                        var link = new Hyperlink(new Run("View report"))
                        {
                            Foreground = FluentTheme.AccentBrush,
                            TextDecorations = null
                        };
                        link.Click += (_, __) => OpenExternalUrl(reportUrl);
                        linkBlock.Inlines.Add(link);
                        Grid.SetColumn(linkBlock, 2);
                        vtGrid.Children.Add(linkBlock);
                    }

                    vtCard.Child = vtGrid;
                    body.Children.Add(vtCard);
                }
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
            OpenExternalUrl(_update.ReleaseUrl);
        }

        private static void OpenExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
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

        private sealed class ReleaseNoteItem
        {
            public bool IsHeading { get; set; }
            public bool IsBullet { get; set; }
            public string Text { get; set; }
        }

        private sealed class ParsedReleaseNotes
        {
            public List<ReleaseNoteItem> Items { get; } = new List<ReleaseNoteItem>();
            public string VirusTotalSummary { get; set; }
            public string VirusTotalReportUrl { get; set; }
        }

        private static ParsedReleaseNotes ParseReleaseNotes(string raw)
        {
            var result = new ParsedReleaseNotes();
            if (string.IsNullOrWhiteSpace(raw))
                return result;

            string[] lines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            bool inSkippedSection = false;
            bool foundSetupVtRow = false;

            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();

                // Extract VirusTotal summary from markdown table rows before skipping them
                if (line.StartsWith("|", StringComparison.Ordinal) && line.EndsWith("|", StringComparison.Ordinal))
                {
                    string[] cols = line.Trim('|').Split('|');
                    if (cols.Length >= 4)
                    {
                        string fileCol = cols[0].Trim().Trim('`');
                        string resCol = cols[2].Trim();
                        string repCol = cols[3].Trim();

                        bool isVtResult = resCol.IndexOf("detection", StringComparison.OrdinalIgnoreCase) >= 0
                                       || resCol.IndexOf("pending", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isVtResult)
                        {
                            bool isSetupRow = fileCol.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!foundSetupVtRow || isSetupRow)
                            {
                                result.VirusTotalSummary = resCol;
                                Match urlMatch = Regex.Match(repCol, @"\((https?://[^)\s]+)\)");
                                if (urlMatch.Success)
                                    result.VirusTotalReportUrl = urlMatch.Groups[1].Value;
                                if (isSetupRow)
                                    foundSetupVtRow = true;
                            }
                        }
                    }
                    continue;
                }

                if (string.IsNullOrEmpty(line))
                    continue;

                // Heading detection
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    string headingText = line.TrimStart('#').Trim();
                    if (string.IsNullOrEmpty(headingText))
                        continue;

                    if (headingText.IndexOf("VirusTotal", StringComparison.OrdinalIgnoreCase) >= 0
                        || headingText.Equals("Verification", StringComparison.OrdinalIgnoreCase))
                    {
                        inSkippedSection = true;
                        continue;
                    }

                    inSkippedSection = false;
                    result.Items.Add(new ReleaseNoteItem
                    {
                        IsHeading = true,
                        Text = CleanMarkdownInline(headingText)
                    });
                    continue;
                }

                if (inSkippedSection)
                    continue;

                // Skip noisy auto-generated Full Changelog compare link (View on GitHub button covers it)
                if (Regex.IsMatch(line, @"^\*\*Full Changelog\*\*\s*:", RegexOptions.IgnoreCase)
                    || line.StartsWith("Full Changelog:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Bullet item
                if (line.StartsWith("- ", StringComparison.Ordinal)
                    || line.StartsWith("* ", StringComparison.Ordinal)
                    || line.StartsWith("• ", StringComparison.Ordinal))
                {
                    string cleaned = CleanMarkdownInline(line.Substring(2).Trim());
                    if (!string.IsNullOrWhiteSpace(cleaned))
                    {
                        result.Items.Add(new ReleaseNoteItem
                        {
                            IsBullet = true,
                            Text = cleaned
                        });
                    }
                    continue;
                }

                string paragraph = CleanMarkdownInline(line);
                if (!string.IsNullOrWhiteSpace(paragraph))
                {
                    result.Items.Add(new ReleaseNoteItem { Text = paragraph });
                }

                if (result.Items.Count >= 30)
                    break;
            }

            return result;
        }

        private static string CleanMarkdownInline(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            // [label](url) -> label
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]+\)", "$1");
            // Strip trailing GitHub PR metadata " by @user in https://..."
            text = Regex.Replace(text, @"\s+by\s+@\S+\s+in\s+https?://\S+$", "", RegexOptions.IgnoreCase);
            // Strip inline code backticks, bold, and italic markers
            text = text.Replace("`", "");
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
            text = Regex.Replace(text, @"__(.+?)__", "$1");
            text = Regex.Replace(text, @"(?<!\w)\*(.+?)\*(?!\w)", "$1");
            return text.Trim();
        }
    }
}
