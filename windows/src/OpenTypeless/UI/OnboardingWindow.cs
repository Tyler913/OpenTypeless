using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics;

namespace OpenTypeless.UI;

// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// The guide on the very first launch: welcome, an API key, a first dictation, done. It is shown once; whether it
/// was finished, skipped or closed, later launches start as usual.
/// </summary>
public static class Onboarding
{
    /// <summary>
    /// Whether this launch shows the guide. Someone updating from a version without it already has a working
    /// setup, so for them it's marked as seen instead.
    /// </summary>
    public static bool ShouldShow(AppSettings settings)
    {
        if (settings.DidShowOnboarding) return false;
        if (SpeechModel.SetupIssue(settings) == null)
        {
            settings.DidShowOnboarding = true;
            return false;
        }
        return true;
    }

    /// <summary>The providers offered, recommended first. Each of them does both steps; the rest are in Settings → AI providers.</summary>
    public static readonly ProviderId[] Providers = [ProviderId.OpenRouter, ProviderId.OpenAI, ProviderId.Groq, ProviderId.SiliconFlow];

    /// <summary>
    /// The provider's own defaults, the same ones Settings starts from (with an OpenRouter key: Microsoft
    /// MAI-Transcribe for speech-to-text, Gemini 3.1 Flash Lite for clean-up).
    /// </summary>
    public static (string Stt, string Chat) Models(ProviderId id) => (id.DefaultSttModel(), id.DefaultChatModel());

    /// <summary>
    /// Recognises speech on this PC, with no key at all, and starts downloading the model. Clean-up stays as it is: with
    /// no provider for it, the text goes in as spoken (see <see cref="SpeechSetup.CleansUp"/>).
    /// </summary>
    public static void UseOnDevice(AppSettings settings)
    {
        settings.SpeechEngine = SpeechEngine.OnDevice;
        _ = SpeechModel.Shared.Store.Download();
    }

    /// <summary>Uses this provider and key for both speech-to-text and clean-up.</summary>
    public static void Apply(ProviderId id, string key, AppSettings settings)
    {
        var (stt, chat) = Models(id);
        settings.SetApiKey(key, id);
        settings.SpeechEngine = SpeechEngine.Provider;
        settings.SttProvider = id;
        settings.SttModel = stt;
        settings.PolishProvider = id;
        settings.PolishModel = chat;
    }

    /// <summary>
    /// The shortcut as one large key: a combination's last key with the others under it ("Space" over "Alt +"), a
    /// one-sided modifier's key with its side under it ("Ctrl" over "Right"), or the key alone.
    /// </summary>
    public static (string Text, string? Detail) LargeKey(IReadOnlyList<string> caps)
    {
        if (caps.Count == 0) return ("?", null);
        var last = caps[caps.Count - 1];
        if (caps.Count > 1) return (last, string.Join(" ", caps.Take(caps.Count - 1)) + " +");
        foreach (var side in new[] { L("左 ", "Left "), L("右 ", "Right ") })
        {
            if (last.StartsWith(side, StringComparison.Ordinal) && last.Length > side.Length) return (last[side.Length..], side.Trim());
            // Where the language puts the side after the key (WO-112: German "Alt rechts", French "Alt droite", which
            // filled the cap edge to edge on one line): "Alt" over "rechts", as English's "Alt" over "Right".
            var word = " " + side.Trim();
            if (word.Length > 1 && last.Length > word.Length && last.EndsWith(word, StringComparison.OrdinalIgnoreCase))
            {
                return (last[..^word.Length], last[(last.Length - word.Length + 1)..]);
            }
        }
        return (last, null);
    }

    /// <summary>
    /// <see cref="LargeKey"/>, then, where the key's name is still wider than the cap less <see cref="Space.S"/> on each
    /// side and has a space, the name on two lines: its first word over the rest (WO-112). <paramref name="width"/> says
    /// how wide a text is in the cap's face.
    /// </summary>
    public static (string Text, string? Detail) LargeKey(IReadOnlyList<string> caps, Func<string, double> width)
    {
        var (text, detail) = LargeKey(caps);
        if (detail != null) return (text, detail);
        var space = text.IndexOf(' ');
        if (space <= 0 || space == text.Length - 1 || width(text) <= KeyCapLarge.KeyWidth - 2 * Space.S) return (text, null);
        return (text[..space], text[(space + 1)..]);
    }
}

public enum OnboardingStep { Welcome, Provider, TryIt, Done }

/// <summary>The guide's own window; closing it at any step ends the guide.</summary>
public sealed class OnboardingWindow : Window
{
    /// <summary>The shortest the window is made to fit a small screen, in DIPs: the dots, some of the step, and the footer.</summary>
    private const double MinimumHeight = 420;

    private readonly SessionController _controller;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly HistoryStore _history = HistoryStore.Shared;
    private readonly Action _onClose;
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = Space.S, HorizontalAlignment = HorizontalAlignment.Center };
    /// <summary>
    /// The stage behind every step (round 9): the amber wash at the top, clear by 45 % of the way down, from the window's
    /// top edge (it spans the title bar's row too). The mark's watermark that stood behind the top-right is gone (round 9b
    /// judge, must-fix 1): no size or place of it cleared the centred title, tagline and hints, and it stood out past the
    /// window's top edge, which the snapshots drew as a 16-px unwashed band above the wash (must-fix 10).
    /// </summary>
    private readonly Border _wash = new() { IsHitTestVisible = false };
    private readonly ContentControl _stepHost = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
        ContentTransitions = new TransitionCollection { new ContentThemeTransition { HorizontalOffset = 48 } },
    };
    private readonly Grid _footer = new() { Padding = new Thickness(StepSide, 0, StepSide, 24), Height = 76 };
    private readonly DispatcherQueueTimer _permissionTimer;
    private OnboardingStep _step;
    private bool _closingForExit;

    // Provider step
    private ProviderId _provider = ProviderId.OpenRouter;
    /// <summary>The on-device chip is chosen instead of a provider.</summary>
    private bool _onDevice;
    /// <summary>The choice was moved with the keyboard: the step drawn anew puts the focus back on the chosen tile.</summary>
    private bool _focusProviderChoice;
    private string _key = "";
    private Button? _continue;

    // Try step
    private string _tryText = "";
    private string? _tryError;
    private DateTimeOffset _tryStarted = DateTimeOffset.Now;
    private TextBox? _tryBox;
    private TextBlock? _tryStatus;
    /// <summary>The shortcut's large key, lit while it's held.</summary>
    private HeldKey? _tryKey;
    /// <summary>
    /// The try step dictates with the recognition on this PC, without a key and without changing the setting (WO-183).
    /// </summary>
    private bool _triesOnDevice;
    /// <summary>Snapshots only (<c>onboarding-en-3-permission.png</c>): the try step as it is while the microphone is missing.</summary>
    private readonly bool _permissionMissing;
    /// <summary>The on-device model's download, on the try step while it's under way.</summary>
    private NoticeBar? _modelNotice;
    private bool _micGranted = Permissions.MicrophoneGranted;

    public nint Hwnd { get; }

    public OnboardingWindow(SessionController controller, Action onClose, OnboardingStep step = OnboardingStep.Welcome,
                            bool permissionMissing = false)
    {
        _permissionMissing = permissionMissing;
        _controller = controller;
        _onClose = onClose;
        _step = step;
        Title = "OpenTypeless";
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }
        // 640 × 620, shorter on a screen whose work area can't hold it (every step scrolls; the footer stays).
        WindowHelpers.SizeToWorkArea(this, Hwnd, 640, 620, 640, MinimumHeight);

        var titleBar = new Grid { Height = 40, Background = new SolidColorBrush(Colors.Transparent) };
        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        Grid.SetRowSpan(_wash, 4);
        root.Children.Add(_wash);
        root.Children.Add(titleBar);
        foreach (var _ in Enum.GetValues<OnboardingStep>())
        {
            _dots.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center });
        }
        Grid.SetRow(_dots, 1);
        root.Children.Add(_dots);
        Grid.SetRow(_stepHost, 2);
        root.Children.Add(_stepHost);
        Grid.SetRow(_footer, 3);
        root.Children.Add(_footer);
        Content = root;
        SetTitleBar(titleBar);
        // The Brand brushes are resolved as they're drawn: drawn again when the theme changes.
        root.ActualThemeChanged += (_, _) => Render(animated: false);

        _permissionTimer = DispatcherQueue.CreateTimer();
        _permissionTimer.Interval = TimeSpan.FromSeconds(1.5);
        _permissionTimer.Tick += (_, _) =>
        {
            if (_step != OnboardingStep.TryIt || Permissions.MicrophoneGranted == _micGranted) return;
            _micGranted = Permissions.MicrophoneGranted;
            Render(animated: false);
        };
        _permissionTimer.Start();

        _controller.StateChanged += OnSessionChanged;
        _history.Changed += OnSessionChanged;
        SpeechModel.Shared.Store.Changed += OnModelChanged;
        Closed += (_, _) =>
        {
            _permissionTimer.Stop();
            _controller.TriesOnDevice = false;
            _controller.StateChanged -= OnSessionChanged;
            _history.Changed -= OnSessionChanged;
            SpeechModel.Shared.Store.Changed -= OnModelChanged;
            if (!_closingForExit) _onClose();
        };
        Render(animated: false);
    }

    public void Show()
    {
        AppWindow.Show();
        Activate();
        ForegroundHelper.Bring(Hwnd);
    }

    /// <summary>Closes without handing over to the rest of the app, when it quits.</summary>
    public void CloseForExit()
    {
        _closingForExit = true;
        Close();
    }

    private void Go(OnboardingStep step)
    {
        _controller.TriesOnDevice = _triesOnDevice = false;
        _step = step;
        if (step == OnboardingStep.TryIt) _tryStarted = DateTimeOffset.Now;
        Render(animated: true);
    }

    private void Render(bool animated)
    {
        RenderWash();
        // The current step an ink capsule, the others small dots.
        foreach (var step in Enum.GetValues<OnboardingStep>())
        {
            var current = step == _step;
            var dot = (Border)_dots.Children[(int)step];
            dot.Background = current ? Brand.InkBrush : Palette.Brush(Tint.Gray, 0.35);
            ResizeDot(dot, current ? 18 : 6, animated);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_dots,
            L($"第 {(int)_step + 1} 步，共 {Enum.GetValues<OnboardingStep>().Length} 步", $"Step {(int)_step + 1} of {Enum.GetValues<OnboardingStep>().Length}"));

        var transitions = _stepHost.ContentTransitions;
        if (!animated) _stepHost.ContentTransitions = null;
        // Every step scrolls, the footer (Continue) stays outside it: with Windows' Text size above 100 %, or a window
        // made shorter than 620 to fit a small screen, a step is taller than the room and would otherwise be clipped.
        _stepHost.Content = Scrolling(_step switch
        {
            OnboardingStep.Welcome => WelcomeStep(),
            OnboardingStep.Provider => ProviderStep(),
            OnboardingStep.TryIt => TryStep(),
            _ => DoneStep(),
        });
        if (!animated) _stepHost.ContentTransitions = transitions;
        RenderFooter();
    }

    /// <summary>
    /// The stage (round 9, "Ember Stage"): <see cref="Brand.StageTint"/> at the top, clear by 45 % of the way down the
    /// window. High contrast keeps the system's plain background.
    /// </summary>
    private void RenderWash()
    {
        if (Brand.HighContrast || Content is not FrameworkElement root)
        {
            _wash.Background = null;
            return;
        }
        var dark = Brand.ThemeOf(root) == ElementTheme.Dark;
        var tint = dark ? Brand.Rgb(Brand.StageTint.Dark, Brand.StageTint.DarkOpacity) : Brand.Rgb(Brand.StageTint.Light, Brand.StageTint.LightOpacity);
        _wash.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0.5, 0),
            EndPoint = new Windows.Foundation.Point(0.5, 1),
            GradientStops =
            {
                new GradientStop { Color = tint, Offset = 0 },
                new GradientStop { Color = Windows.UI.Color.FromArgb(0, tint.R, tint.G, tint.B), Offset = 0.45 },
            },
        };
    }

    /// <summary>A step dot's new width, animated (Motion.Standard, decelerating) unless animation effects are off.</summary>
    private static void ResizeDot(Border dot, double width, bool animated)
    {
        if (!animated || Motion.Reduced || dot.Width == width)
        {
            dot.Width = width;
            return;
        }
        var resize = new DoubleAnimation
        {
            To = width,
            Duration = Motion.Standard,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(resize, dot);
        Storyboard.SetTargetProperty(resize, "Width");
        var storyboard = new Storyboard { Children = { resize } };
        storyboard.Completed += (_, _) =>
        {
            // Hand the width back to the dot itself, so a later change starts from it.
            dot.Width = width;
            storyboard.Stop();
        };
        storyboard.Begin();
    }

    private void RenderFooter()
    {
        _footer.Children.Clear();
        _continue = null;
        switch (_step)
        {
            case OnboardingStep.Welcome:
                _footer.Children.Add(SkipButton(L("跳过引导", "Skip the tour"), Close));
                var next = PrimaryButton(L("继续", "Continue"), () => Go(OnboardingStep.Provider));
                next.Loaded += (_, _) => next.Focus(FocusState.Programmatic);
                _footer.Children.Add(next);
                break;
            case OnboardingStep.Provider:
                _footer.Children.Add(SkipButton(L("稍后设置", "Set up later"), () => Go(OnboardingStep.TryIt)));
                _continue = _onDevice
                    ? PrimaryButton(L("使用本机识别", "Use on-device recognition"), UseOnDevice)
                    : PrimaryButton(L("继续", "Continue"), SaveKey);
                _continue.IsEnabled = _onDevice || _key.Trim().Length > 0;
                _footer.Children.Add(_continue);
                break;
            case OnboardingStep.TryIt:
                // One way on (WO-193): a Skip beside it did the same.
                _footer.Children.Add(PrimaryButton(NeedsKey ? L("不试了，继续", "Continue without trying") : L("继续", "Continue"),
                                                   () => Go(OnboardingStep.Done)));
                break;
            default:
                _footer.Children.Add(PrimaryButton(L("开始使用", "Start dictating"), Close));
                break;
        }
    }

    private static Button SkipButton(string text, Action action)
    {
        var button = new Button
        {
            Content = Ui.Text(text, TextRole.Body, foreground: Ui.Secondary),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(Space.M, Space.XS, Space.M, Space.XS),
            // Its text, not its padding, at the steps' side, as far in as Continue is at the other (WO-193).
            Margin = new Thickness(-Space.M, 0, 0, 0),
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static Button PrimaryButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 120,
            Padding = new Thickness(20, 8, 20, 8),
        };
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>The room at each side of every step, and over every step's title (WO-183): the same on all four.</summary>
    private const double StepSide = 44;
    private const double TitleTop = 20;

    private static StackPanel Header(string title, string subtitle) => new()
    {
        Spacing = 8,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, TitleTop, 0, 0),
        Children =
        {
            Centered(Ui.Text(title, TextRole.Title)),
            Centered(Ui.Text(subtitle, TextRole.Body, foreground: Ui.Secondary, wrap: true), maxWidth: 520),
        },
    };

    private static TextBlock Centered(TextBlock text, double maxWidth = double.PositiveInfinity)
    {
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.TextAlignment = TextAlignment.Center;
        text.MaxWidth = maxWidth;
        return text;
    }

    /// <summary>A step that scrolls rather than clipping when a language's text makes it taller than the window.</summary>
    private static ScrollViewer Scrolling(FrameworkElement step) => new()
    {
        Content = step,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    private static StackPanel StepPanel(double spacing) => new()
    {
        Spacing = spacing,
        Padding = new Thickness(StepSide, 0, StepSide, 0),
        VerticalAlignment = VerticalAlignment.Top,
    };

    // MARK: Welcome

    /// <summary>
    /// The first step shows rather than tells (round 9 §4.11): the name with the app's tile beside it, at the height of
    /// every step's title (WO-183: over the name, the tile put it 110 lower than the next step's), the promise, then a
    /// dictation as it was said and as it lands, and three chips for what the app is.
    /// </summary>
    private FrameworkElement WelcomeStep()
    {
        var hero = StepPanel(0);
        hero.Padding = new Thickness(StepSide, 0, StepSide, Space.L);
        var name = Ui.Text("OpenTypeless", TextRole.Title);
        name.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(name, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        hero.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, TitleTop, 0, 0),
            Children = { new AppTile { TileSize = 32, VerticalAlignment = VerticalAlignment.Center }, name },
        });
        var tagline = Centered(Ui.Text(L("按住一个键说话，松开后整理好的文字就出现在光标处。", "Hold a key and speak. Let go, and clean text appears at your cursor."),
                                       TextRole.Title2, foreground: Ui.Secondary, wrap: true), maxWidth: BeforeAfter.CardWidth);
        tagline.Margin = new Thickness(0, Space.S, 0, 0);
        hero.Children.Add(tagline);
        var card = new BeforeAfter();
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.Margin = new Thickness(0, Space.XXXL, 0, 0);
        hero.Children.Add(card);
        hero.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, Space.XL, 0, 0),
            Children =
            {
                new MetaChip(L("按住说话", "Hold to talk"), Glyphs.Microphone),
                new MetaChip(UiLines.AiCleanUp, Glyphs.Sparkle),
                new MetaChip(UiLines.OpenSourceShort, Glyphs.Code),
            },
        });
        return hero;
    }

    // MARK: Provider

    private FrameworkElement ProviderStep()
    {
        _key = _settings.SavedApiKey(_provider);
        var panel = StepPanel(Space.L);
        panel.Children.Add(Header(L("连接服务商", "Connect a provider"),
            L("录音会用你自己的 API Key 发给你选的服务商转写和整理。推荐 OpenRouter：一个 Key 就能同时用于两步。",
              "Your recording goes to a provider you choose, with your own API key. OpenRouter is recommended: one key covers both transcription and clean-up.")));

        // The providers, recommended first, and last on-device recognition: no key at all. Five equal tiles; a name too
        // long for one line takes two, and the others grow with it. One choice of five, so a RadioButtons group: the
        // arrow keys move the choice, Tab enters and leaves the group once, and Narrator says "OpenRouter, Recommended,
        // selected, 1 of 5".
        var count = Onboarding.Providers.Length + 1;
        var tiles = new List<RadioButton>();
        for (var i = 0; i < Onboarding.Providers.Length; i++)
        {
            var id = Onboarding.Providers[i];
            tiles.Add(ProviderTile(id, id == ProviderId.SiliconFlow ? L("硅基流动", "SiliconFlow") : id.DisplayName(),
                                   id == ProviderId.OpenRouter ? L("推荐", "Recommended") : null,
                                   selected: !_onDevice && id == _provider, i, count));
        }
        tiles.Add(ProviderTile(null, L("本机", "On-device"), L("不用 Key", "No key"), selected: _onDevice, count - 1, count));
        var chosen = _onDevice ? count - 1 : Math.Max(0, Array.IndexOf(Onboarding.Providers, _provider));
        var choices = new RadioButtons { MaxColumns = count, HorizontalAlignment = HorizontalAlignment.Stretch };
        // No room for the empty header above the tiles.
        choices.Resources["RadioButtonsTopHeaderMargin"] = new Thickness(0);
        foreach (var tile in tiles) choices.Items.Add(tile);
        choices.SelectedIndex = chosen;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(choices, L("连接服务商", "Connect a provider"));
        // The group's own layout fills columns first and wraps a column that doesn't fit by a hair: in 2.9.0 that put
        // OpenAI on a row of its own, under OpenRouter (WO-18). TileRow lays the tiles out instead: one row, always, in
        // the order above, as wide as the key card.
        choices.Loaded += (_, _) => TileRow.Install(choices);
        // Choosing again with the keyboard keeps the focus on the group after the step is drawn anew.
        var focusChoice = _focusProviderChoice;
        _focusProviderChoice = false;
        if (focusChoice) tiles[chosen].Loaded += (_, _) => tiles[chosen].Focus(FocusState.Keyboard);
        choices.SelectionChanged += (_, _) =>
        {
            var index = choices.SelectedIndex;
            if (index < 0) return;
            _focusProviderChoice = tiles.Any(t => t.FocusState == FocusState.Keyboard);
            if (index == count - 1)
            {
                if (_onDevice) return;
                _onDevice = true;
            }
            else
            {
                var id = Onboarding.Providers[index];
                if (!_onDevice && _provider == id) return;
                _provider = id;
                _onDevice = false;
            }
            Render(animated: false);
        };
        panel.Children.Add(choices);
        if (_onDevice)
        {
            panel.Children.Add(OnDeviceCard());
            return panel;
        }

        // Key
        var key = new PasswordBox { PlaceholderText = _provider.KeyPlaceholder(), Password = _key };
        key.PasswordChanged += (_, _) =>
        {
            _key = key.Password;
            if (_continue != null) _continue.IsEnabled = _key.Trim().Length > 0;
        };
        key.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) SaveKey();
        };
        key.Loaded += (_, _) =>
        {
            // Not while the arrow keys are moving the provider choice: the focus stays on the tiles then.
            if (!focusChoice) key.Focus(FocusState.Programmatic);
        };
        var paste = new Button { Content = L("粘贴", "Paste") };
        paste.Click += async (_, _) =>
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
            {
                key.Password = (await content.GetTextAsync()).Trim();
            }
        };
        var keyRow = new Grid
        {
            ColumnSpacing = 8,
            Padding = new Thickness(Space.M),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        keyRow.Children.Add(key);
        Grid.SetColumn(paste, 1);
        keyRow.Children.Add(paste);
        var keyCard = new StackPanel { Children = { keyRow } };
        if (_provider.KeysUrl() is { } keysUrl)
        {
            var link = new HyperlinkButton
            {
                Padding = new Thickness(0),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Space.XS,
                    Children =
                    {
                        Ui.Text(L($"去 {_provider.DisplayName()} 创建一个", $"Create one at {_provider.DisplayName()}"), TextRole.Caption),
                        Ui.Icon(Glyphs.OpenInNew, IconSize.Small),
                    },
                },
            };
            // An ink link, recognisable by its ↗ glyph; hover and press keep the ink and add the button's own fill.
            foreach (var state in new[] { "", "PointerOver", "Pressed" })
            {
                link.Resources["HyperlinkButtonForeground" + state] = Brand.InkBrush;
            }
            link.Click += (_, _) => Process.Start(new ProcessStartInfo(keysUrl) { UseShellExecute = true });
            var hint = Ui.Text(L("还没有 Key？", "No key yet?"), TextRole.Caption, foreground: Ui.Secondary);
            hint.VerticalAlignment = VerticalAlignment.Center;
            keyCard.Children.Add(new CardDivider { Inset = 0 });
            keyCard.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Space.XS,
                Padding = new Thickness(Space.M, Space.S, Space.M, Space.S),
                Children = { hint, link },
            });
        }
        panel.Children.Add(Card.Make(keyCard));

        // Models
        var (stt, chat) = Onboarding.Models(_provider);
        var models = new StackPanel { Spacing = 8 };
        models.Children.Add(Card.Make(new StackPanel
        {
            Children =
            {
                ModelRow(Glyphs.Speech, L("语音转文字", "Speech to text"), stt, _provider),
                new CardDivider { Inset = CardRow.TextInsetWithIcon },
                ModelRow(Glyphs.Paragraph, L("文字整理", "Clean-up"), chat, _provider),
            },
        }));
        var note = Ui.Text(L("之后可以随时在「设置 → AI 服务商」里更换。", "You can change them any time in Settings → AI providers."), TextRole.Caption, foreground: Ui.Secondary, wrap: true);
        note.Margin = new Thickness(4, 0, 4, 0);
        models.Children.Add(note);
        panel.Children.Add(models);
        return panel;
    }

    /// <summary>
    /// A choice on the provider step (round 9 §4.11): the provider's monogram (32, on its hue; a shield on the neutral tile for
    /// On-device), the name and a line under it (a no-break space keeps the height when there's none), on the card's
    /// fill, about 104 × 72. Chosen, it gets a 2 px ink ring and its line turns ink; the fill stays. A radio button in a
    /// <see cref="RadioButtons"/> group, so Narrator hears a selection ("selected, 1 of 5"); it's re-templated to the bare
    /// card (no circle, no accent slab), and the look follows <paramref name="selected"/>, as the step is drawn anew on
    /// every choice.
    /// </summary>
    private static RadioButton ProviderTile(ProviderId? provider, string name, string? caption, bool selected, int index, int count)
    {
        FrameworkElement mark;
        if (provider is { } id)
        {
            mark = ProviderMark.Make(id, ProviderMarkSide);
        }
        else
        {
            var shield = Ui.Icon(Glyphs.Shield, IconSize.Medium, Ui.Secondary);
            shield.HorizontalAlignment = HorizontalAlignment.Center;
            shield.VerticalAlignment = VerticalAlignment.Center;
            var neutral = new Border
            {
                Width = ProviderMarkSide,
                Height = ProviderMarkSide,
                CornerRadius = new CornerRadius(Radius.Tile),
                Child = shield,
            };
            neutral.Loaded += (_, _) => neutral.Background = Brand.TileBrush(Brand.ThemeOf(neutral));
            neutral.ActualThemeChanged += (_, _) => neutral.Background = Brand.TileBrush(Brand.ThemeOf(neutral));
            mark = neutral;
        }
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 0, Space.XS);
        var title = Centered(Ui.Text(name, TextRole.Headline, wrap: true));
        title.MaxLines = 2;
        var line = Centered(Ui.Text(caption ?? "\u00A0", TextRole.Caption, foreground: selected ? Brand.InkBrush : Ui.Secondary));
        line.MaxLines = 1;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        var fill = Palette.Theme("CardBackgroundFillColorDefaultBrush");
        var hover = Palette.Theme("ControlFillColorSecondaryBrush");
        var ring = selected ? Brand.InkBrush : Palette.Theme("CardStrokeColorDefaultBrush");
        // The 2 px ring takes a pixel more of the edge, so the padding gives one back and the text doesn't move.
        var edge = selected ? 2 : 1;
        var tile = new RadioButton
        {
            Template = TileTemplate(),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(Space.XS + 1 - edge, Space.S + 1 - edge, Space.XS + 1 - edge, Space.S + 1 - edge),
            MinWidth = 0,
            MinHeight = ProviderTileMinHeight,
            CornerRadius = new CornerRadius(Radius.KeycapLarge),
            Background = fill,
            BorderBrush = ring,
            BorderThickness = new Thickness(edge),
            Foreground = Ui.Primary,
            Content = new StackPanel { Spacing = 2, Children = { mark, title, line } },
        };
        tile.PointerEntered += (_, _) => tile.Background = hover;
        tile.PointerExited += (_, _) => tile.Background = fill;
        tile.PointerCaptureLost += (_, _) => tile.Background = fill;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tile, caption == null ? name : $"{name}, {caption}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetPositionInSet(tile, index + 1);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetSizeOfSet(tile, count);
        return tile;
    }

    /// <summary>A provider tile's monogram, and the least a tile is tall (round 9 §4.11: 104 × 72).</summary>
    private const double ProviderMarkSide = 32;
    private const double ProviderTileMinHeight = 72;

    /// <summary>
    /// The tile's template: the border and the content, nothing else. A radio button's circle and checked glyph are
    /// left out; the focus rectangle is the system's, drawn outside the template.
    /// </summary>
    private static ControlTemplate TileTemplate() => (ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
        "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"RadioButton\">" +
        "<Border Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
        " BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"{TemplateBinding CornerRadius}\"" +
        " Padding=\"{TemplateBinding Padding}\">" +
        "<ContentPresenter Content=\"{TemplateBinding Content}\" Foreground=\"{TemplateBinding Foreground}\"" +
        " HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\"" +
        " VerticalAlignment=\"{TemplateBinding VerticalContentAlignment}\"/>" +
        "</Border></ControlTemplate>");

    /// <summary>What on-device recognition is, in place of the key and models when its chip is chosen.</summary>
    private static FrameworkElement OnDeviceCard()
    {
        var model = SpeechModel.Shared.Store.Model;
        var size = Formatting.Bytes(model.TotalBytes);
        return Card.Make(new StackPanel
        {
            Children =
            {
                new CardRow
                {
                    Glyph = Glyphs.Shield, Title = L("本机", "On-device"),
                    Subtitle = L("免费、离线，但不如云端模型准确。", "Free and offline; less accurate than cloud models."),
                    Help = L("语音在这台电脑上识别，录音不会离开电脑。文字整理仍然需要一个服务商；没有的话，文字会按原话插入。",
                             "Speech is recognised on this PC; your recordings never leave it. Clean-up still needs a provider; without one, your words go in as spoken."),
                },
                new CardDivider { Inset = CardRow.TextInsetWithIcon },
                ModelRow(Glyphs.Download, L("语音模型", "Speech model"), $"{model.DisplayName} · {size}"),
            },
        });
    }

    /// <summary>On-device recognition: no key, the model downloading while the user tries it out.</summary>
    private void UseOnDevice()
    {
        Onboarding.UseOnDevice(_settings);
        Go(OnboardingStep.TryIt);
    }

    /// <summary>A step and its model; with <paramref name="provider"/>, behind the mark of who makes it (3.0: its logo, <see cref="ProviderMark"/>).</summary>
    private static CardRow ModelRow(string glyph, string title, string model, ProviderId? provider = null)
    {
        var text = Ui.Text(model, TextRole.Caption, foreground: Ui.Secondary);
        text.IsTextSelectionEnabled = true;
        text.VerticalAlignment = VerticalAlignment.Center;
        if (provider is not { } maker) return new CardRow { Glyph = glyph, Title = title, Trailing = text };
        var mark = ProviderMark.Make(model, maker, CardRow.GlyphSide);
        mark.VerticalAlignment = VerticalAlignment.Center;
        return new CardRow
        {
            Glyph = glyph,
            Title = title,
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { mark, text } },
        };
    }

    private void SaveKey()
    {
        var key = _key.Trim();
        if (key.Length == 0) return;
        Onboarding.Apply(_provider, key, _settings);
        _controller.RefreshModelInfo();
        Go(OnboardingStep.TryIt);
    }

    // MARK: Try it

    /// <summary>Nothing to try with: no key, and the recognition on this PC isn't standing in for one.</summary>
    private bool NeedsKey => !_triesOnDevice && !_permissionMissing && _settings.SpeechEngine != SpeechEngine.OnDevice
                             && SpeechModel.SetupIssue(_settings) != null;

    /// <summary>
    /// The first dictation (WO-183): what stands in its way first (a missing permission, the model's download), then
    /// either the way to a key (with none, a key and a box would invite someone to try what can't work) over an example of
    /// what will come of it (WO-210), or the shortcut as one large key and the box the words land in.
    /// </summary>
    private FrameworkElement TryStep()
    {
        _modelNotice = null;
        _tryKey = null;
        _tryBox = null;
        _tryStatus = null;
        var hotkey = _settings.Hotkey;
        var needsKey = NeedsKey;
        var needsMicrophone = _permissionMissing || !_micGranted;
        var panel = StepPanel(Space.L);
        panel.Children.Add(Header(L("试一试", "Try it out"), needsKey
            ? L("先填写一个 API Key，就能在这里说一句话试试。", "Add an API key first, then say something here and watch it land.")
            : L($"点一下下面的框，按住 {hotkey.DisplayName} 说一句话，松开后文字就会出现在这里。",
                $"Click in the box below, hold {hotkey.DisplayName} and say something. Let go, and your words appear here.")));
        if (needsMicrophone)
        {
            var grant = new Button { Content = L("授权…", "Grant…") };
            grant.Click += (_, _) => Permissions.OpenMicrophoneSettings();
            panel.Children.Add(Card.Make(new CardRow
            {
                Glyph = Glyphs.Microphone, Title = L("麦克风", "Microphone"),
                Subtitle = L("用来录下你的语音", "To record your voice"), Trailing = grant,
            }));
        }
        else if (_settings.SpeechEngine == SpeechEngine.OnDevice && SpeechModel.SetupIssue(_settings) is { } issue)
        {
            var downloadFailed = SpeechModel.Shared.Store.State as ModelState.Failed;
            _modelNotice = new NoticeBar(Glyphs.Download, downloadFailed != null ? Tint.Orange : Tint.Blue,
                                         downloadFailed?.Message ?? issue.Message, ModelRetryButton());
            panel.Children.Add(_modelNotice);
        }
        if (needsKey)
        {
            panel.Children.Add(KeyNotice());
            panel.Children.Add(Example());
            return panel;
        }

        // The shortcut as one large key, lit amber while it's held (round 9 §4.11, as on Shortcut), and right under it,
        // centred, the one caveat about it.
        _tryKey = new HeldKey(hotkey.KeyCaps) { HorizontalAlignment = HorizontalAlignment.Center };
        var key = new StackPanel { Spacing = Space.S, HorizontalAlignment = HorizontalAlignment.Center, Children = { _tryKey } };
        // Only where a layout has AltGr (WO-67: it showed on a US layout, where it isn't true).
        if (hotkey.IsModifierOnly && hotkey.KeyCode == Hotkey.VK_RMENU && KeyboardLayouts.AnyHasAltGr())
        {
            key.Children.Add(Centered(Ui.Text(
                L("在德语、法语等键盘布局里，右 Alt 是 AltGr，用来输入 @、€ 等字符。如果你要用它打字，请换一个快捷键。",
                  "On keyboard layouts such as German or French, Right Alt is AltGr and types characters like @ and €. If you use it for typing, pick another shortcut."),
                TextRole.Caption, foreground: Ui.Secondary, wrap: true), maxWidth: BeforeAfter.CardWidth));
        }
        panel.Children.Add(key);

        // Where the first dictation lands. Body text (the TextBox's own 14 px).
        _tryBox = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = _tryText,
            PlaceholderText = L("你说的话会出现在这里…", "Your words will appear here…"),
            Height = needsMicrophone ? 88 : 120,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_tryBox, ScrollBarVisibility.Auto);
        var box = _tryBox;
        box.TextChanged += (_, _) =>
        {
            _tryText = box.Text;
            UpdateTryStatus();
        };
        box.Loaded += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectionStart = box.Text.Length;
        };
        panel.Children.Add(box);

        // Caption, in its medium weight: a weight variant of the role, never another size.
        _tryStatus = Ui.Text("", TextRole.Caption);
        _tryStatus.FontWeight = FontWeights.Medium;
        _tryStatus.HorizontalAlignment = HorizontalAlignment.Center;
        _tryStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        _tryStatus.MinHeight = 18;
        panel.Children.Add(_tryStatus);
        UpdateTryStatus();
        return panel;
    }

    /// <summary>
    /// In the box's place while there's no key: what's missing and the ways on (WO-183), the same as macOS'. The try on
    /// this PC is offered only once its model is there, and never in the snapshots, whose picture would depend on it.
    /// </summary>
    private Border KeyNotice()
    {
        var add = new Button { Content = L("填写 API Key", "Add a key"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        add.Click += (_, _) => Go(OnboardingStep.Provider);
        var ways = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { add } };
        if (!UISnapshots.Active && SpeechModel.Shared.IsReady)
        {
            var here = new Button { Content = L("在这台电脑上试试", "Try on this PC") };
            ToolTipService.SetToolTip(here, L("用这台电脑上的识别试一次，不改变任何设置", "Tries it with the recognition on this PC; no setting changes"));
            here.Click += (_, _) => TryOnDevice();
            ways.Children.Add(here);
        }
        return WarningNotice.Make(Glyphs.Key, L("还没有填写 API Key，听写暂时用不了。", "There's no API key yet, so dictation can't work."), ways, below: true);
    }

    /// <summary>
    /// Under the way to a key, what this page will do once there is one (WO-210): the clean-up's sample as a mode's page
    /// shows one, under a heading that says it's an example. As macOS'.
    /// </summary>
    private static Border Example()
    {
        var heading = Ui.Text(L("示例", "Example"), TextRole.SectionLabel, Sheet.SecondaryBrush);
        heading.Margin = new Thickness(0, Space.M, 0, 0);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        var sample = new FixedModeSample(framed: false);
        sample.Show(new ModeSample(UiLines.StrengthSampleRaw, UiLines.StrengthSampleStandard));
        var card = Card.Make(new StackPanel { Children = { heading, sample } });
        card.Padding = new Thickness(Space.L, 0, Space.L, 0);
        return card;
    }

    /// <summary>
    /// "Try on this PC" (WO-183): dictations made on this step are recognised here. Nothing is stored: it ends as the step
    /// is left or the guide closes.
    /// </summary>
    private void TryOnDevice()
    {
        _controller.TriesOnDevice = _triesOnDevice = true;
        Render(animated: false);
    }

    /// <summary>"Try again" for a download that failed or stopped; none while it runs.</summary>
    private static Button? ModelRetryButton()
    {
        var store = SpeechModel.Shared.Store;
        if (store.IsDownloading || store.IsReady) return null;
        var retry = new Button { Content = L("下载", "Download") };
        retry.Click += (_, _) => _ = store.Download();
        return retry;
    }

    /// <summary>The model's download moved on: the try step's notice follows it, and goes once the model is ready.</summary>
    private void OnModelChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_step != OnboardingStep.TryIt || _modelNotice == null) return;
        if (SpeechModel.SetupIssue(_settings) is not { } issue)
        {
            Render(animated: false);
            return;
        }
        _modelNotice.Text = issue.Message;
        _modelNotice.Tint = SpeechModel.Shared.Store.State is ModelState.Failed ? Tint.Orange : Tint.Blue;
        if (SpeechModel.Shared.Store.State is ModelState.Failed failed) _modelNotice.Text = failed.Message;
        _modelNotice.Trailing = ModelRetryButton();
    });

    private void OnSessionChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_step != OnboardingStep.TryIt) return;
        CheckLatest();
        UpdateTryStatus();
    });

    /// <summary>The paste normally lands in the box; if it didn't, the dictation is shown from History instead.</summary>
    private void CheckLatest()
    {
        if (_history.Records.FirstOrDefault() is not { } latest || latest.Date < _tryStarted) return;
        switch (latest.Status)
        {
            case DictationStatus.Done or DictationStatus.PolishFailed:
                _tryError = null;
                if (string.IsNullOrWhiteSpace(_tryText) && _tryBox != null) _tryBox.Text = latest.OutputText;
                break;
            case DictationStatus.Failed:
                _tryError = latest.Error;
                break;
        }
    }

    private void UpdateTryStatus()
    {
        if (_tryStatus == null) return;
        (string Text, Brush? Brush) status = _controller.State switch
        {
            SessionPhase.Recording => (L("正在听…", "Listening…"), Palette.Brush(Tint.Red)),
            SessionPhase.Processing => (L("正在整理…", "Writing…"), Ui.Secondary),
            _ when _tryError != null => (_tryError, Palette.Brush(Tint.Red)),
            _ when !string.IsNullOrWhiteSpace(_tryText) => (L("成功了！在任何能打字的地方都可以这样用。", "It works! Use it anywhere you can type."), Palette.Brush(Tint.Green)),
            _ => ("", null),
        };
        if (_tryKey != null) _tryKey.Held = _controller.State == SessionPhase.Recording;
        _tryStatus.Text = status.Text;
        if (status.Brush != null) _tryStatus.Foreground = status.Brush;
        ToolTipService.SetToolTip(_tryStatus, string.IsNullOrEmpty(status.Text) ? null : status.Text);
    }

    // MARK: Done

    /// <summary>
    /// The last step (round 9 §4.11): the title and where the app waits, then the three gestures of the dictation key as
    /// three rows of one card, the key at the left and what it does beside it (WO-183: as three cards side by side they
    /// needed more of the window than the other steps, and a German or French line still wrapped into a narrow column).
    /// Under them, one line that hands over to the other modes (WO-108): Ask, Translate and Edit selection, each by its
    /// glyph and name, then Your modes (WO-138), a link to Keys &amp; modes › Your modes, and a link to Keys &amp; modes'
    /// Modes.
    /// </summary>
    private FrameworkElement DoneStep()
    {
        var panel = StepPanel(Space.XL);
        panel.Children.Add(Header(L("一切就绪", "You're all set"),
            L($"OpenTypeless 在系统托盘里待命。在任何应用里按住 {_settings.Hotkey.DisplayName} 就能听写。",
              $"OpenTypeless waits in the system tray. Hold {_settings.Hotkey.DisplayName} in any app to dictate.")));
        var caps = _settings.Hotkey.KeyCaps;
        // Pressed once: the key in a 2-px ink ring at 30 %, where the held key has its amber one (round 9b judge: a hand
        // cursor above the cap read as a captured mouse pointer). Esc is the same component, so all three keys sit alike.
        panel.Children.Add(Card.Make(new StackPanel
        {
            Children =
            {
                GestureRow(new HeldKey(caps) { Held = true }, L("按住说话", "Hold to talk"),
                           L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert")),
                new CardDivider { Inset = GestureTextInset },
                GestureRow(new HeldKey(caps) { Tapped = true }, L("轻点一下：免手持", "Tap once: hands-free"),
                           L("适合长段口述，说完再按一次结束", "For long dictation — press again when done")),
                new CardDivider { Inset = GestureTextInset },
                GestureRow(new HeldKey(["Esc"]), L("Esc 取消", "Esc to cancel"),
                           L("录音或处理过程中随时取消", "Cancel any time while recording or processing")),
            },
        }));
        panel.Children.Add(MoreModes());
        return panel;
    }

    /// <summary>
    /// "More: Ask · Translate · Edit selection · Your modes — set them up in Keys &amp; modes ›" (WO-112, WO-138): one line
    /// where it fits; where a language makes it longer than the step's text width, it wraps, centred, between whole pieces
    /// ("More: Ask", "· Translate", "· Edit selection", "· Your modes —", the link), so it's never wider than the step
    /// (French clipped at both ends).
    /// The link is a link: the accent colour, underlined under the pointer, as macOS' <c>.link</c> button. It wraps inside
    /// itself only if it alone is wider than the step, and its "›" stays with its last word.
    /// </summary>
    private FrameworkElement MoreModes()
    {
        var line = new CenteredFlow { Spacing = Space.S, LineSpacing = Space.XS, HorizontalAlignment = HorizontalAlignment.Stretch };
        HomeMode[] modes = [HomeMode.Ask, HomeMode.Translate, HomeMode.EditSelection];
        for (var i = 0; i < modes.Length; i++)
        {
            var piece = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, VerticalAlignment = VerticalAlignment.Center };
            var lead = Ui.Text(i == 0 ? L("更多：", "More:") : "·", TextRole.Caption, foreground: Ui.Secondary);
            lead.VerticalAlignment = VerticalAlignment.Center;
            piece.Children.Add(lead);
            var glyph = Ui.Icon(modes[i].Glyph(), IconSize.Small, PageHue.Brush(modes[i].Page()));
            glyph.VerticalAlignment = VerticalAlignment.Center;
            var name = Ui.Text(modes[i].Title(), TextRole.Caption);
            name.VerticalAlignment = VerticalAlignment.Center;
            piece.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.XS,
                Children = { glyph, name },
            });
            line.Children.Add(piece);
        }
        line.Children.Add(YourModes());
        // A no-break space before "›", so it never starts a line on its own.
        var label = Ui.Text(L("在「按键与模式」中设置 ›", "Set them up in Keys & modes ›").Replace(" ›", "\u00A0›"), TextRole.Caption, wrap: true);
        label.TextAlignment = TextAlignment.Center;
        var link = new HyperlinkButton
        {
            Padding = new Thickness(0),
            MinHeight = 0,
            Content = label,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // WO-119: the app's accent is ink, so the template's own accent text ramp drew the link in the body's ink (RGB
        // 35,35,38, the same as "Ask" beside it). The link takes the system's link colour instead; the label inherits it.
        LinkColours(link);
        link.PointerEntered += (_, _) => label.TextDecorations = global::Windows.UI.Text.TextDecorations.Underline;
        link.PointerExited += (_, _) => label.TextDecorations = global::Windows.UI.Text.TextDecorations.None;
        link.PointerCaptureLost += (_, _) => label.TextDecorations = global::Windows.UI.Text.TextDecorations.None;
        link.Click += (_, _) =>
        {
            // The guide closes, as Start dictating closes it, and Settings opens on Keys & modes' Modes: after the window
            // that closing opens (Home, or the page with a setup issue), so it's the one shown.
            var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            Close();
            queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                             () => _controller.RequestSettingsLanding("keys", HomeModes.SectionTitle));
        };
        line.Children.Add(link);
        return line;
    }

    /// <summary>
    /// "· ✦ Your modes —" (WO-138): your own modes, by the sparkle of their rows, a link (the system's link colour, as the
    /// line's last link) that closes the guide and lands on Keys &amp; modes › Your modes, as the panel's tile lands.
    /// </summary>
    private StackPanel YourModes()
    {
        var piece = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, VerticalAlignment = VerticalAlignment.Center };
        var lead = Ui.Text("·", TextRole.Caption, foreground: Ui.Secondary);
        lead.VerticalAlignment = VerticalAlignment.Center;
        piece.Children.Add(lead);
        var title = L("你的模式", "Your modes");
        var glyph = Ui.Icon(Glyphs.Sparkle, IconSize.Small, PageHue.Brush(SettingsPage.Keys));
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var name = Ui.Text(title, TextRole.Caption);
        name.VerticalAlignment = VerticalAlignment.Center;
        var link = new HyperlinkButton
        {
            Padding = new Thickness(0),
            MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { glyph, name } },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, title);
        LinkColours(link);
        link.PointerEntered += (_, _) => name.TextDecorations = global::Windows.UI.Text.TextDecorations.Underline;
        link.PointerExited += (_, _) => name.TextDecorations = global::Windows.UI.Text.TextDecorations.None;
        link.PointerCaptureLost += (_, _) => name.TextDecorations = global::Windows.UI.Text.TextDecorations.None;
        link.Click += (_, _) =>
        {
            // As the line's last link: the guide closes, then Settings lands, after the window that closing opens.
            var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            Close();
            queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                             () => _controller.RequestSettingsLanding("keys", HomeModes.SectionTitle, L("你的模式", "Your modes")));
        };
        piece.Children.Add(link);
        var dash = Ui.Text("—", TextRole.Caption, foreground: Ui.Secondary);
        dash.VerticalAlignment = VerticalAlignment.Center;
        piece.Children.Add(dash);
        return piece;
    }

    /// <summary>
    /// Gives <paramref name="link"/> the system's link colour, as macOS' <c>.link</c> (WO-119): WinUI's
    /// AccentTextFillColorPrimaryBrush ramp (rest, pointer over, pressed), worked out from the system's own accent, as
    /// WinUI's default dictionaries do (Dark2, Dark3, Dark1 in light; Light3, Light3, Light2 in dark), because the app's
    /// dictionaries set that ramp to ink. An accent with no colour in it (a grey one) would still read as body text, so
    /// it falls back to Windows' default blue. Set per theme, so it follows a theme change; high contrast keeps the
    /// template's system colours.
    /// </summary>
    private static void LinkColours(HyperlinkButton link)
    {
        if (Brand.HighContrast) return;
        global::Windows.UI.Color[] ramp;
        try
        {
            var system = new global::Windows.UI.ViewManagement.UISettings();
            ramp =
            [
                system.GetColorValue(global::Windows.UI.ViewManagement.UIColorType.AccentDark1),
                system.GetColorValue(global::Windows.UI.ViewManagement.UIColorType.AccentDark2),
                system.GetColorValue(global::Windows.UI.ViewManagement.UIColorType.AccentDark3),
                system.GetColorValue(global::Windows.UI.ViewManagement.UIColorType.AccentLight2),
                system.GetColorValue(global::Windows.UI.ViewManagement.UIColorType.AccentLight3),
            ];
        }
        catch (Exception)
        {
            ramp = [];
        }
        if (ramp.Length != 5 || !ramp.All(HasColour)) ramp = DefaultLinkRamp;
        // [0] Dark1, [1] Dark2, [2] Dark3, [3] Light2, [4] Light3.
        (string Theme, global::Windows.UI.Color Normal, global::Windows.UI.Color Over, global::Windows.UI.Color Pressed)[] themes =
        [
            ("Light", ramp[1], ramp[2], ramp[0]),
            ("Dark", ramp[4], ramp[4], ramp[3]),
        ];
        foreach (var theme in themes)
        {
            var brushes = new ResourceDictionary
            {
                ["HyperlinkButtonForeground"] = new SolidColorBrush(theme.Normal),
                ["HyperlinkButtonForegroundPointerOver"] = new SolidColorBrush(theme.Over),
                ["HyperlinkButtonForegroundPressed"] = new SolidColorBrush(theme.Pressed),
            };
            link.Resources.ThemeDictionaries[theme.Theme] = brushes;
        }
    }

    /// <summary>Windows' default accent ramp (#0078D4): Dark1, Dark2, Dark3, Light2, Light3.</summary>
    private static readonly global::Windows.UI.Color[] DefaultLinkRamp =
    [
        global::Windows.UI.Color.FromArgb(255, 0x00, 0x5A, 0x9E),
        global::Windows.UI.Color.FromArgb(255, 0x00, 0x42, 0x75),
        global::Windows.UI.Color.FromArgb(255, 0x00, 0x26, 0x42),
        global::Windows.UI.Color.FromArgb(255, 0x76, 0xB9, 0xED),
        global::Windows.UI.Color.FromArgb(255, 0xA6, 0xD8, 0xFF),
    ];

    /// <summary>Whether <paramref name="colour"/> has some colour in it: its channels at least 24 apart.</summary>
    private static bool HasColour(global::Windows.UI.Color colour) =>
        Math.Max(colour.R, Math.Max(colour.G, colour.B)) - Math.Min(colour.R, Math.Min(colour.G, colour.B)) >= 24;

    /// <summary>
    /// The key's column in a gesture's row: a key, the room round it and its 2-px ring. Any narrower and WinUI cuts the
    /// key's right edge off.
    /// </summary>
    private const double GestureKeySide = KeyCapLarge.KeyWidth + 2 * (Space.XS + 2);
    /// <summary>Where a gesture's text, and the hairline over it, start.</summary>
    private const double GestureTextInset = Space.L + GestureKeySide + Space.L;

    /// <summary>
    /// One gesture of the dictation key (WO-183): the key as it's used, and its name with a line under it beside the key.
    /// The same as macOS' <c>GestureRow</c>.
    /// </summary>
    private static Grid GestureRow(HeldKey key, string title, string detail)
    {
        key.HorizontalAlignment = HorizontalAlignment.Center;
        key.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(key, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var words = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Ui.Text(title, TextRole.Headline, wrap: true),
                Ui.Text(detail, TextRole.Body, foreground: Ui.Secondary, wrap: true),
            },
        };
        var row = new Grid
        {
            ColumnSpacing = Space.L,
            Padding = new Thickness(Space.L, Space.XS, Space.L, Space.XS),
            MinHeight = KeyCapLarge.KeyHeight + 4 * Space.XS,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(GestureKeySide) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { key, words },
        };
        Grid.SetColumn(words, 1);
        return row;
    }
}

/// <summary>
/// The dictation shortcut as one <see cref="KeyCapLarge"/> (<see cref="Onboarding.LargeKey"/>). Held, the key sits down on
/// its lip inside an amber ring on the stage's amber: the voice colour, as the capsule shows it while recording. Tapped
/// ("pressed once"), the key stays up inside a 2-px ink ring at 30 %. The same key as macOS' <c>LargeKey</c>.
/// </summary>
internal sealed class HeldKey : UserControl
{
    private readonly KeyCapLarge _key;
    private readonly Border _ring;
    private bool _held;
    private bool _tapped;

    public HeldKey(IReadOnlyList<string> caps)
    {
        var face = Ui.Text("", TextRole.Title3);
        var (text, detail) = Onboarding.LargeKey(caps, label => TextFit.Width(face, label));
        _key = new KeyCapLarge(text, detail);
        _ring = new Border
        {
            CornerRadius = new CornerRadius(Radius.KeycapLarge + Space.XS),
            BorderThickness = new Thickness(2),
            Child = _key,
        };
        Content = _ring;
        IsTabStop = false;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, string.Join(" ", caps));
        // The stage's amber is the theme's: drawn again once the key knows its theme, and when it changes.
        Loaded += (_, _) => Render();
        ActualThemeChanged += (_, _) => Render();
        Render();
    }

    public bool Held
    {
        get => _held;
        set
        {
            if (_held == value) return;
            _held = value;
            Render();
        }
    }

    public bool Tapped
    {
        get => _tapped;
        set
        {
            if (_tapped == value) return;
            _tapped = value;
            Render();
        }
    }

    private void Render()
    {
        _key.State = _held ? KeyCapState.Pressed : KeyCapState.Idle;
        _ring.BorderBrush = _held ? Brand.VoiceFillBrush
            : _tapped ? (Brand.HighContrast ? Ui.Primary : Brand.Brush(Brand.Ink, Brand.ThemeOf(this), 0.3))
            : new SolidColorBrush(Colors.Transparent);
        _ring.Background = _held && !Brand.HighContrast ? Brand.StageTintBrush(Brand.ThemeOf(this)) : null;
    }
}

/// <summary>
/// The provider tiles' layout, in place of the <see cref="RadioButtons"/> group's own: every tile on one row, in order, the
/// row as wide as the group (the key card under it). The group keeps everything else: one tab stop, the arrow keys,
/// "selected, 1 of 5". Each tile is a whole number of physical pixels wide, and they differ by a pixel at most (see
/// <see cref="Widths"/>), so the row can neither run past the card's edge nor stop short of it. The tiles are all as tall
/// as the tallest, so a name that takes two lines makes the whole row grow.
/// </summary>
internal sealed class TileRow : NonVirtualizingLayout
{
    /// <summary>The gap between tiles.</summary>
    private const double Gap = Space.S;

    private readonly FrameworkElement _owner;
    private double[] _widths = [];
    private double _height;

    private TileRow(FrameworkElement owner) => _owner = owner;

    /// <summary>Lays <paramref name="group"/>'s items out on one row (its template's repeater, once it's loaded).</summary>
    public static void Install(RadioButtons group)
    {
        if (Repeater(group) is { } repeater && repeater.Layout is not TileRow) repeater.Layout = new TileRow(group);
    }

    private static ItemsRepeater? Repeater(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ItemsRepeater repeater) return repeater;
            if (Repeater(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// <paramref name="count"/> widths for a row <paramref name="width"/> DIPs wide with <see cref="Gap"/> between them, at
    /// <paramref name="scale"/> physical pixels per DIP. Each is floor((width − gaps) · scale / count) whole pixels; the
    /// pixels left over (fewer than <paramref name="count"/>) go one each to the last tiles, and the last tile also takes
    /// any part of a pixel, so the widths add up to the row exactly and differ by a pixel at most.
    /// </summary>
    internal static double[] Widths(double width, int count, double scale)
    {
        if (count <= 0) return [];
        var room = Math.Max(0, width - Gap * (count - 1));
        var pixels = room * scale;
        // A hair of tolerance, so 504 · 1.25 / 5 = 126 can't floor to 125 by rounding error.
        var each = Math.Floor(pixels / count + 1e-6);
        var extra = (int)Math.Clamp(Math.Floor(pixels - each * count + 1e-6), 0, count - 1);
        var widths = new double[count];
        for (var i = 0; i < count - 1; i++) widths[i] = (each + (i >= count - extra ? 1 : 0)) / scale;
        widths[count - 1] = Math.Max(0, room - widths.Take(count - 1).Sum());
        return widths;
    }

    protected override Windows.Foundation.Size MeasureOverride(NonVirtualizingLayoutContext context, Windows.Foundation.Size availableSize)
    {
        var children = context.Children;
        _height = 0;
        if (children.Count == 0)
        {
            _widths = [];
            return new Windows.Foundation.Size(0, 0);
        }
        if (double.IsInfinity(availableSize.Width))
        {
            // No width to fill (never so on the provider step): each tile as wide as it wants.
            foreach (var child in children) child.Measure(availableSize);
            _widths = children.Select(c => c.DesiredSize.Width).ToArray();
        }
        else
        {
            var scale = _owner.XamlRoot?.RasterizationScale ?? 1;
            _widths = Widths(availableSize.Width, children.Count, scale);
            for (var i = 0; i < children.Count; i++) children[i].Measure(new Windows.Foundation.Size(_widths[i], double.PositiveInfinity));
        }
        foreach (var child in children) _height = Math.Max(_height, child.DesiredSize.Height);
        return new Windows.Foundation.Size(_widths.Sum() + Gap * (children.Count - 1), _height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(NonVirtualizingLayoutContext context, Windows.Foundation.Size finalSize)
    {
        var children = context.Children;
        var x = 0.0;
        for (var i = 0; i < children.Count && i < _widths.Length; i++)
        {
            children[i].Arrange(new Windows.Foundation.Rect(x, 0, _widths[i], _height));
            x += _widths[i] + Gap;
        }
        return finalSize;
    }
}

/// <summary>
/// A dictation before and after clean-up, on one card (round 9 §4.11, the welcome step): what was said (the clean-up
/// strength sample's raw line), its fillers struck through one by one, 120 ms apart, and under it the cleaned line
/// sliding in, in the reading style. The strikes are <see cref="CleanupDiff"/>'s removed runs, as History draws them.
/// With animation effects off, and in the snapshots, it is drawn finished. The same card as macOS'
/// <c>BeforeAfterCard</c>.
/// </summary>
internal sealed class BeforeAfter : UserControl
{
    public const double CardWidth = 520;
    public const double CardHeight = 132;
    private static readonly TimeSpan StrikeInterval = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan FirstStrike = TimeSpan.FromMilliseconds(600);

    /// <summary>The raw line's runs, each with the step at which it's struck (0: never).</summary>
    private readonly List<(Microsoft.UI.Xaml.Documents.Run Run, int Step)> _runs = [];
    private readonly StackPanel _cleaned;
    private readonly TranslateTransform _slide = new();
    private readonly int _steps;
    private DispatcherQueueTimer? _timer;
    private int _struck;

    public BeforeAfter()
    {
        var raw = UiLines.StrengthSampleRaw;
        var cleaned = UiLines.StrengthSampleStandard;
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        Ui.Style(line, TextRole.Body);
        line.Foreground = Ui.Primary;
        // Each step strikes a removed run's words or mark; the whitespace round them stays plain (round 13a: "~~um so ~~I").
        var step = 0;
        void Add(string text, int at)
        {
            if (text.Length == 0) return;
            var run = new Microsoft.UI.Xaml.Documents.Run { Text = text };
            _runs.Add((run, at));
            line.Inlines.Add(run);
        }
        foreach (var segment in CleanupDiff.Diff(raw, cleaned) ?? new List<CleanupDiff.Segment> { new(CleanupDiff.Kind.Same, raw) })
        {
            if (segment.Kind == CleanupDiff.Kind.Added) continue;
            if (segment.Kind == CleanupDiff.Kind.Removed)
            {
                var (lead, body, trail) = CleanupDiff.StrikeParts(segment.Text);
                if (body.Length > 0) step++;
                Add(lead, 0);
                Add(body, step);
                Add(trail, 0);
            }
            else
            {
                Add(segment.Text, 0);
            }
        }
        _steps = step;

        var result = new TextBlock { Text = cleaned, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        Ui.Style(result, TextRole.Reading);
        result.Foreground = Ui.Primary;
        _cleaned = Row(Glyphs.Paragraph, Brand.CaretBrush, result);
        _cleaned.RenderTransform = _slide;

        var card = Card.Feature(new StackPanel { Spacing = Space.M, Children = { Row(Glyphs.Speech, Brand.VoiceFillBrush, line), _cleaned } });
        card.Width = CardWidth;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        // The card hugs its two lines (WO-54: a 132 minimum on the card left ~55 empty under them); the room stays round
        // it, the card centred in it, as macOS' frame does, so the step doesn't move as the cleaned line slides in.
        card.VerticalAlignment = VerticalAlignment.Center;
        MinHeight = CardHeight;
        Content = card;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, $"{raw} → {cleaned}");

        Loaded += (_, _) => Play();
        Unloaded += (_, _) => _timer?.Stop();
    }

    /// <summary>A line of the card: its glyph (the voice in amber, the text in crimson), then the text.</summary>
    private static StackPanel Row(string glyph, Brush brush, TextBlock text)
    {
        var icon = Ui.Icon(glyph, IconSize.Medium, brush);
        icon.Width = IconSize.Hero;
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 0, 0);
        text.MaxWidth = CardWidth - 2 * Card.FeaturePadding - IconSize.Hero - Space.M;
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.M, Children = { icon, text } };
    }

    private void Play()
    {
        _timer?.Stop();
        if (Motion.Reduced || UISnapshots.Active || _steps == 0)
        {
            Strike(_steps);
            _cleaned.Opacity = 1;
            _slide.Y = 0;
            return;
        }
        Strike(0);
        _cleaned.Opacity = 0;
        _slide.Y = Space.S;
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = FirstStrike;
        _timer.Tick += (timer, _) =>
        {
            timer.Interval = StrikeInterval;
            Strike(_struck + 1);
            if (_struck < _steps) return;
            timer.Stop();
            Reveal();
        };
        _timer.Start();
    }

    private void Strike(int struck)
    {
        _struck = struck;
        foreach (var (run, step) in _runs)
        {
            var isStruck = step > 0 && step <= struck;
            run.TextDecorations = isStruck ? global::Windows.UI.Text.TextDecorations.Strikethrough : global::Windows.UI.Text.TextDecorations.None;
            if (isStruck) run.Foreground = Ui.Secondary;
            else run.ClearValue(Microsoft.UI.Xaml.Documents.TextElement.ForegroundProperty);
        }
    }

    /// <summary>The cleaned line fades in and rises into place (Motion.Emphasized).</summary>
    private void Reveal()
    {
        var fade = new DoubleAnimation { To = 1, Duration = Motion.Emphasized, EnableDependentAnimation = true };
        Storyboard.SetTarget(fade, _cleaned);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var rise = new DoubleAnimation
        {
            To = 0,
            Duration = Motion.Emphasized,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(rise, _slide);
        Storyboard.SetTargetProperty(rise, "Y");
        var storyboard = new Storyboard { Children = { fade, rise } };
        storyboard.Completed += (_, _) =>
        {
            _cleaned.Opacity = 1;
            _slide.Y = 0;
        };
        storyboard.Begin();
    }
}

/// <summary>
/// Pieces laid out in rows, each row centred, a new row starting where the next piece doesn't fit (the onboarding's last
/// line, WO-112). A piece wider than the whole width is measured at that width, so a wrapping one wraps inside itself.
/// As macOS' <c>CenteredFlow</c> in Onboarding.swift.
/// </summary>
internal sealed class CenteredFlow : Panel
{
    public double Spacing { get; set; } = Space.S;
    public double LineSpacing { get; set; } = Space.XS;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        foreach (var child in Children) child.Measure(new Windows.Foundation.Size(availableSize.Width, double.PositiveInfinity));
        return Flow(availableSize.Width, place: false);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        Flow(finalSize.Width, place: true);
        return finalSize;
    }

    /// <summary>The size of the rows in <paramref name="width"/>, placing each child when <paramref name="place"/>.</summary>
    private Windows.Foundation.Size Flow(double width, bool place)
    {
        var rows = new List<List<UIElement>>();
        double x = 0;
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var childWidth = Math.Min(child.DesiredSize.Width, width);
            if (rows.Count == 0 || (x > 0 && x + childWidth > width))
            {
                rows.Add(new List<UIElement>());
                x = 0;
            }
            rows[rows.Count - 1].Add(child);
            x += childWidth + Spacing;
        }
        var rowWidths = rows.Select(row => row.Sum(child => Math.Min(child.DesiredSize.Width, width)) + Spacing * Math.Max(row.Count - 1, 0)).ToList();
        var widest = rowWidths.Count == 0 ? 0 : rowWidths.Max();
        var total = double.IsInfinity(width) ? widest : width;
        double y = 0;
        for (var r = 0; r < rows.Count; r++)
        {
            var height = rows[r].Max(child => child.DesiredSize.Height);
            var left = Math.Max(0, (total - rowWidths[r]) / 2);
            foreach (var child in rows[r])
            {
                var size = child.DesiredSize;
                var childWidth = Math.Min(size.Width, width);
                if (place) child.Arrange(new Windows.Foundation.Rect(left, y + (height - size.Height) / 2, childWidth, size.Height));
                left += childWidth + Spacing;
            }
            y += height + LineSpacing;
        }
        var tall = rows.Count == 0 ? 0 : y - LineSpacing;
        return new Windows.Foundation.Size(total, tall);
    }
}
