using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WinBins.Interop;
using WinBins.Services;

namespace WinBins.Views
{
    /// <summary>
    /// Sleek Windows 11 Fluent first-run language selection dialog (defaults to English).
    /// </summary>
    public sealed class LanguagePickerDialogWindow : Window
    {
        private sealed class LangChoice
        {
            public string Code;
            public string NativeName;
            public string EnglishName;
            public string WelcomeTitle;
            public string Subtitle;
            public string ContinueLabel;
        }

        private static readonly LangChoice[] Choices =
        {
            new LangChoice { Code = "en", NativeName = "English",  EnglishName = "Default",  WelcomeTitle = "Welcome to Bins",      Subtitle = "Choose your preferred language to get started.", ContinueLabel = "Continue" },
            new LangChoice { Code = "es", NativeName = "Español",  EnglishName = "Spanish",  WelcomeTitle = "Bienvenido a Bins",    Subtitle = "Elige tu idioma preferido para comenzar.",       ContinueLabel = "Continuar" },
            new LangChoice { Code = "fr", NativeName = "Français", EnglishName = "French",   WelcomeTitle = "Bienvenue dans Bins",  Subtitle = "Choisissez votre langue pour commencer.",        ContinueLabel = "Continuer" },
            new LangChoice { Code = "de", NativeName = "Deutsch",  EnglishName = "German",   WelcomeTitle = "Willkommen bei Bins",  Subtitle = "Wähle deine bevorzugte Sprache aus.",            ContinueLabel = "Weiter" },
            new LangChoice { Code = "pl", NativeName = "Polski",   EnglishName = "Polish",   WelcomeTitle = "Witamy w Bins",        Subtitle = "Wybierz preferowany język, aby rozpocząć.",      ContinueLabel = "Kontynuuj" },
            new LangChoice { Code = "ja", NativeName = "日本語",    EnglishName = "Japanese", WelcomeTitle = "Bins へようこそ",        Subtitle = "使用する言語を選択してください。",                   ContinueLabel = "続行" },
            new LangChoice { Code = "ko", NativeName = "한국어",    EnglishName = "Korean",   WelcomeTitle = "Bins에 오신 것을 환영합니다", Subtitle = "시작할 언어를 선택하세요.",                    ContinueLabel = "계속" },
            new LangChoice { Code = "zh", NativeName = "中文",      EnglishName = "Chinese",  WelcomeTitle = "欢迎使用 Bins",          Subtitle = "请选择您的首选显示语言。",                          ContinueLabel = "继续" },
            new LangChoice { Code = "hi", NativeName = "हिन्दी",     EnglishName = "Hindi",    WelcomeTitle = "Bins में आपका स्वागत है", Subtitle = "शुरू करने के लिए अपनी पसंदीदा भाषा चुनें।",           ContinueLabel = "जारी रखें" }
        };

        private readonly List<Tuple<LangChoice, Border, TextBlock>> _cardRefs = new List<Tuple<LangChoice, Border, TextBlock>>();
        private readonly TextBlock _titleText;
        private readonly TextBlock _subtitleText;
        private readonly Button _continueBtn;

        public string SelectedLanguageCode { get; private set; } = "en";

        public LanguagePickerDialogWindow(string initialCode = "en")
        {
            if (!string.IsNullOrWhiteSpace(initialCode) &&
                !string.Equals(initialCode, "auto", StringComparison.OrdinalIgnoreCase))
            {
                SelectedLanguageCode = initialCode.Trim().ToLowerInvariant();
            }

            Title = "Bins";
            Icon = IconService.GetAppIconBitmapSource();
            Width = 460;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = true;
            Background = FluentTheme.LayerBg;
            Foreground = FluentTheme.TextPrimary;
            FontFamily = FluentTheme.BodyFont;
            FluentTheme.ApplyGlobalResources(Resources);

            SourceInitialized += (_, __) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    Win32Interop.ApplyWindows11WindowStyling(
                        hwnd,
                        useMica: false,
                        captionColorRef: FluentTheme.ActiveCaptionColorRef,
                        forceDarkMode: !FluentTheme.IsLightThemeActive);
                }
            };

            var root = new StackPanel
            {
                Margin = new Thickness(24, 20, 24, 22)
            };

            // Header with app icon + welcome copy
            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 18)
            };

            var iconBox = new Border
            {
                Width = 44,
                Height = 44,
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7),
                Margin = new Thickness(0, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var iconImg = new Image { Source = IconService.GetAppIconBitmapSource() };
            RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
            iconBox.Child = iconImg;
            headerRow.Children.Add(iconBox);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _titleText = new TextBlock
            {
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary
            };
            _subtitleText = new TextBlock
            {
                FontSize = 12.5,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            titleStack.Children.Add(_titleText);
            titleStack.Children.Add(_subtitleText);
            headerRow.Children.Add(titleStack);
            root.Children.Add(headerRow);

            // 2-column language card grid
            var grid = new UniformGrid
            {
                Columns = 2,
                Margin = new Thickness(-4, 0, -4, 18)
            };

            foreach (LangChoice choice in Choices)
            {
                LangChoice captured = choice;
                var card = new Border
                {
                    Background = FluentTheme.CardBg,
                    BorderBrush = FluentTheme.CardBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(13, 10, 12, 10),
                    Margin = new Thickness(4),
                    Cursor = Cursors.Hand
                };

                var cardGrid = new Grid();
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textCol.Children.Add(new TextBlock
                {
                    Text = captured.NativeName,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = FluentTheme.TextPrimary
                });
                textCol.Children.Add(new TextBlock
                {
                    Text = captured.EnglishName,
                    FontSize = 11,
                    Foreground = FluentTheme.TextMuted,
                    Margin = new Thickness(0, 1, 0, 0)
                });
                Grid.SetColumn(textCol, 0);
                cardGrid.Children.Add(textCol);

                var checkGlyph = new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = FluentTheme.IconFont,
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = FluentTheme.AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                Grid.SetColumn(checkGlyph, 1);
                cardGrid.Children.Add(checkGlyph);

                card.Child = cardGrid;

                card.MouseEnter += (_, __) =>
                {
                    if (!string.Equals(SelectedLanguageCode, captured.Code, StringComparison.OrdinalIgnoreCase))
                    {
                        card.Background = FluentTheme.CardHoverBg;
                    }
                };
                card.MouseLeave += (_, __) =>
                {
                    if (!string.Equals(SelectedLanguageCode, captured.Code, StringComparison.OrdinalIgnoreCase))
                    {
                        card.Background = FluentTheme.CardBg;
                    }
                };
                card.MouseLeftButtonDown += (_, e) =>
                {
                    SelectChoice(captured.Code);
                    if (e.ClickCount >= 2)
                    {
                        DialogResult = true;
                        Close();
                    }
                };

                _cardRefs.Add(Tuple.Create(captured, card, checkGlyph));
                grid.Children.Add(card);
            }

            root.Children.Add(grid);

            // Footer with primary Continue button
            var footer = new DockPanel();
            _continueBtn = FluentTheme.CreateButton("Continue", isPrimary: true, padding: new Thickness(20, 8, 20, 8));
            _continueBtn.IsDefault = true;
            _continueBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _continueBtn.Click += (_, __) =>
            {
                DialogResult = true;
                Close();
            };
            DockPanel.SetDock(_continueBtn, Dock.Right);
            footer.Children.Add(_continueBtn);
            root.Children.Add(footer);

            Content = root;
            SelectChoice(SelectedLanguageCode);
        }

        private void SelectChoice(string code)
        {
            LangChoice active = Choices[0];
            foreach (LangChoice c in Choices)
            {
                if (string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase))
                {
                    active = c;
                    break;
                }
            }

            SelectedLanguageCode = active.Code;
            _titleText.Text = active.WelcomeTitle;
            _subtitleText.Text = active.Subtitle;
            _continueBtn.Content = active.ContinueLabel;

            foreach (var entry in _cardRefs)
            {
                bool isSelected = string.Equals(entry.Item1.Code, active.Code, StringComparison.OrdinalIgnoreCase);
                entry.Item2.Background = isSelected ? FluentTheme.CardSelectedBg : FluentTheme.CardBg;
                entry.Item2.BorderBrush = isSelected ? FluentTheme.AccentBrush : FluentTheme.CardBorder;
                entry.Item3.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }
}
