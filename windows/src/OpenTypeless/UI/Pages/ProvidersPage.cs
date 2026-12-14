// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The providers that are set up (in use, or with a key or address of their own), then the rest under their groups (what
/// they do), a card each with its mark and Add, as Windows Settings lists what you could add; Add provider at the end of
/// the title has the same, for a long page.
/// </summary>
public sealed class ProvidersPage : PageBase
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly List<ProviderCard> _cards = new();
    /// <summary>The providers set up, a card each, closer together than the sections under them: one group (WO-35).</summary>
    private readonly StackPanel _stack = new() { Spacing = Space.M };
    /// <summary>The providers not set up yet, a section for each group, each with Add.</summary>
    private readonly StackPanel _others = new();
    private readonly HashSet<ProviderId> _expanded;
    /// <summary>Shown since the page opened, so a provider whose key was just cleared doesn't vanish under the pointer.</summary>
    private readonly HashSet<ProviderId> _shown;

    public ProvidersPage() : base(SettingsPage.Providers, help: L("填写 API Key。语音转文字和文字整理可以使用不同的服务商。",
                                                                  "Add API keys. Speech-to-text and clean-up can use different providers.")
                                                                + "\n\n" + L("上面的卡片是已经设置的服务商：点开可以填写 Key 和接口地址、测试或移除。下面按用途列出其他服务商，点「添加」即可加入，也可以用顶部的「添加服务商」。",
                                                                             "The cards are the providers you've set up: open one to enter its key and address, test it or remove it. The others are listed under them by what they do: Add puts one on the page, as does Add provider at the top.")
                                                                + "\n\n" + L("Key 只保存在这台电脑上，存放在 Windows 凭据管理器里。",
                                                                             "Keys stay on this PC, in Windows Credential Manager."))
    {
        // The groups as far apart as the page's own sections.
        _others.Spacing = Body.Spacing;
        _expanded = [_settings.SttProvider, _settings.PolishProvider];
        _shown = ProviderIdExtensions.All.Where(_settings.IsSetUp).ToHashSet();
        Body.Children.Add(_stack);
        Body.Children.Add(_others);
        Render();
        _settings.PropertyChanged += OnSettingsChanged;
    }

    protected override void OnClosed() => _settings.PropertyChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e) =>
        DispatcherQueue.TryEnqueue(() => _cards.ForEach(c => c.RefreshHeader()));

    private void Render()
    {
        _stack.Children.Clear();
        _cards.Clear();
        foreach (var id in ProviderIdExtensions.All.Where(p => _shown.Contains(p) || _settings.IsSetUp(p)))
        {
            var card = new ProviderCard(id, _expanded.Contains(id),
                expanded =>
                {
                    if (expanded) _expanded.Add(id); else _expanded.Remove(id);
                },
                () =>
                {
                    _shown.Remove(id);
                    _expanded.Remove(id);
                    Render();
                });
            _cards.Add(card);
            _stack.Children.Add(card);
        }
        // The providers not on the page yet, in the Add menu's order: by what they do, then as listed.
        var available = Enum.GetValues<ProviderGroup>()
            .SelectMany(group => ProviderIdExtensions.All.Where(p => p.Group() == group && !_cards.Any(c => c.Id == p)))
            .ToList();
        Accessory = available.Count == 0 ? null : AddMenu(available);
        _others.Children.Clear();
        // Under the ones set up: a section for each group with any left, in the Add menu's order, under the group's title
        // (which says what they do), a row each with the provider's mark and Add.
        foreach (var group in Enum.GetValues<ProviderGroup>())
        {
            var ids = available.Where(p => p.Group() == group).ToList();
            if (ids.Count == 0) continue;
            var section = new CardSection { Title = GroupTitle(group) };
            section.Body.Add(AddRows(ids));
            _others.Children.Add(section);
        }
    }

    /// <summary>
    /// A group's rows on its section's card, a hairline between them from where their text starts (past the mark), as the
    /// section draws its own between <see cref="CardRow"/>s.
    /// </summary>
    private StackPanel AddRows(List<ProviderId> ids)
    {
        var rows = new StackPanel();
        foreach (var id in ids)
        {
            if (rows.Children.Count > 0) rows.Children.Add(new CardDivider { Inset = CardRow.TextInsetWithIcon });
            rows.Children.Add(AddRow(id));
        }
        return rows;
    }

    /// <summary>
    /// A provider not set up yet, as a settings row (WO-35: <see cref="CardRow"/>'s padding, tile and height): its mark, its
    /// name (with a line for the local ones, which need no key: the group says what the others do) and Add.
    /// </summary>
    private Grid AddRow(ProviderId id)
    {
        var name = new StackPanel
        {
            Spacing = 1, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(id.DisplayName(), TextRole.Body, wrap: true) },
        };
        if (id.IsLocal())
            name.Children.Add(Ui.Text(L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed"), TextRole.Caption, Ui.Secondary, wrap: true));
        var add = new Button { Content = L("添加", "Add"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Space.L, 0, 0, 0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(add, L($"添加 {id.DisplayName()}", $"Add {id.DisplayName()}"));
        add.Click += (_, _) => Add(id);
        var mark = Mark(id);
        var row = new Grid
        {
            Padding = new Thickness(CardRow.Inset, Space.S, CardRow.Inset, Space.S),
            // CardRow's own heights: 48, and 56 with a line under the title.
            MinHeight = id.IsLocal() ? 56 : 48,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        row.Children.Add(mark);
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        Grid.SetColumn(add, 2);
        row.Children.Add(add);
        return row;
    }

    /// <summary>Add provider, at the end of the page's title: every provider not set up yet, grouped by what it does.</summary>
    private DropDownButton AddMenu(List<ProviderId> available)
    {
        var label = L("添加服务商", "Add provider");
        var add = new DropDownButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { Ui.Icon(Glyphs.Add, IconSize.Regular), new TextBlock { Text = label } },
            },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(add, label);
        var flyout = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (var group in Enum.GetValues<ProviderGroup>())
        {
            var ids = available.Where(p => p.Group() == group).ToList();
            if (ids.Count == 0) continue;
            var sub = new MenuFlyoutSubItem { Text = GroupTitle(group) };
            foreach (var id in ids)
            {
                var item = new MenuFlyoutItem { Text = id.DisplayName() };
                item.Click += (_, _) => Add(id);
                sub.Items.Add(item);
            }
            flyout.Items.Add(sub);
        }
        add.Flyout = flyout;
        return add;
    }

    private void Add(ProviderId id)
    {
        _settings.AddProvider(id);
        _shown.Add(id);
        _expanded.Add(id);
        Render();
    }

    /// <summary>
    /// A provider's mark (WO-35): the name's first character on a neutral <see cref="Monogram"/> the size of a row's glyph
    /// frame, the letter in the secondary text colour as a row's glyph is, with the glyph's gap after it, so a provider's
    /// card and row line up with every other settings row. Narrator skips it: the name is beside it.
    /// </summary>
    internal static Border Mark(ProviderId id)
    {
        var tile = Monogram.Make(Monogram.Letters(id.DisplayName()));
        tile.Margin = new Thickness(0, 0, CardRow.GlyphGap, 0);
        tile.VerticalAlignment = VerticalAlignment.Center;
        return tile;
    }

    /// <summary>The heading of the providers of this group, in the Add menu and over their cards on the page.</summary>
    internal static string GroupTitle(ProviderGroup group) => group switch
    {
        ProviderGroup.Both => L("语音转文字和文字整理", "Speech-to-text and clean-up"),
        ProviderGroup.Chat => L("文字整理", "Clean-up"),
        ProviderGroup.Speech => L("语音转文字", "Speech to text"),
        _ => L("本机或自建服务", "On this computer or your own server"),
    };
}

/// <summary>
/// A provider that's set up (WO-35): its header row (the mark on its tile, the name, what it's used for, a pill while it
/// has no key, the chevron) and, open, its fields on one label column under the name, then a footer row with the link to
/// its keys and Remove and Test, a hairline from the text's edge between the three.
/// </summary>
internal sealed class ProviderCard : UserControl
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly ProviderId _id;
    /// <summary>The line under the name: what the provider is used for now, or else what it can do here.</summary>
    private readonly TextBlock _usage = Ui.Text("", TextRole.Caption, Ui.Secondary);
    private readonly StatusPill _status = new() { Margin = new Thickness(0, 0, Space.M, 0) };
    /// <summary>The fold's chevron, as the Models page's groups draw theirs.</summary>
    private readonly FontIcon _chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular);
    private readonly Button _toggle = new();
    private readonly CardDivider _divider = new() { Inset = CardRow.TextInsetWithIcon };
    private readonly StackPanel _details = new()
    {
        Spacing = Space.M,
        Padding = new Thickness(CardRow.TextInsetWithIcon, Space.M, CardRow.Inset, Space.M),
    };
    private readonly CardDivider _footerDivider = new() { Inset = CardRow.TextInsetWithIcon };
    /// <summary>The link to the provider's keys (or what it needs instead), the test's result, Remove and Test.</summary>
    private readonly Grid _footer = new()
    {
        Padding = new Thickness(CardRow.TextInsetWithIcon, Space.S, CardRow.Inset, Space.S),
        MinHeight = 48, // CardRow's own height
        ColumnSpacing = Space.M,
        ColumnDefinitions =
        {
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            new ColumnDefinition { Width = GridLength.Auto },
            new ColumnDefinition { Width = GridLength.Auto },
            new ColumnDefinition { Width = GridLength.Auto },
        },
    };
    private readonly Button _reset = new();
    private readonly Button _test = new();
    private readonly Button _remove = new();
    private readonly Action<bool> _onExpanded;
    private readonly StackPanel _testResult = new() { Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center };
    /// <summary>Shown while Credential Manager refuses the key, which then only lasts until the app quits.</summary>
    private readonly TextBlock _keyError = Ui.Text(L("无法保存到 Windows 凭据管理器，应用退出后需要重新填写这个 Key",
                                                     "Couldn't save to Windows Credential Manager; you'll need to enter this key again after the app quits"),
                                                   12, foreground: Palette.Brush(Tint.Red), wrap: true);
    private bool _expanded;
    private bool _testing;

    public ProviderId Id => _id;

    /// <param name="onExpanded">Told when the card is opened or closed, so the page keeps it that way when it's rebuilt.</param>
    /// <param name="onRemoved">Called once Remove has taken the provider off the page.</param>
    public ProviderCard(ProviderId id, bool expanded, Action<bool> onExpanded, Action onRemoved)
    {
        _id = id;
        _expanded = expanded;
        _onExpanded = onExpanded;

        // Header (the whole row toggles the card), a settings row's padding and height.
        var name = new StackPanel
        {
            Spacing = 1, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(id.DisplayName(), TextRole.Headline), _usage },
        };
        var header = new Grid
        {
            MinHeight = 40, // with the button's padding, CardRow's 56 for a row with a line under its title
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        _chevron.Foreground = Ui.Secondary;
        _chevron.VerticalAlignment = VerticalAlignment.Center;
        _chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        _status.VerticalAlignment = VerticalAlignment.Center;
        // The provider's mark on a row's tile (Narrator skips it: the button has the name).
        AddTo(header, ProvidersPage.Mark(id), 0);
        AddTo(header, name, 1);
        AddTo(header, _status, 2);
        AddTo(header, _chevron, 3);
        _toggle.Content = header;
        _toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        _toggle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _toggle.Padding = new Thickness(CardRow.Inset, Space.S, CardRow.Inset, Space.S);
        _toggle.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _toggle.BorderThickness = new Thickness(0);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_toggle, id.DisplayName());
        _toggle.Click += (_, _) =>
        {
            _expanded = !_expanded;
            _onExpanded(_expanded);
            UpdateExpansion();
        };

        BuildRemove(onRemoved);
        BuildDetails();
        Content = Card.Make(new StackPanel { Children = { _toggle, _divider, _details, _footerDivider, _footer } });
        RefreshHeader();
        UpdateExpansion();
    }

    private static void AddTo(Grid grid, FrameworkElement element, int column)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private void UpdateExpansion()
    {
        _divider.Visibility = _details.Visibility = _footerDivider.Visibility = _footer.Visibility =
            _expanded ? Visibility.Visible : Visibility.Collapsed;
        _chevron.RenderTransform = new RotateTransform { Angle = _expanded ? 90 : 0 };
        // The header's hover and press fill the inside of the card's corners: all four while it's the whole card, the top
        // two while the fields are open under it.
        var inside = LandingHighlight.Inside(Card.LargeRadius);
        _toggle.CornerRadius = _expanded ? new CornerRadius(inside.TopLeft, inside.TopRight, 0, 0) : inside;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_toggle, _expanded ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
    }

    public void RefreshHeader()
    {
        _usage.Text = UsageLine();
        // Nothing to say once the provider works; only a missing key gets a pill.
        _status.Text = L("未配置", "Not set");
        _status.Tint = Tint.Secondary;
        _status.Visibility = _settings.IsConfigured(_id) ? Visibility.Collapsed : Visibility.Visible;
        _reset.Visibility = _id != ProviderId.Custom && _settings.BaseUrl(_id) != _id.DefaultBaseUrl() ? Visibility.Visible : Visibility.Collapsed;
        _test.IsEnabled = !_testing && _settings.Endpoint(_id) != null;
        // A provider a step uses stays: switch the step to another one first.
        var inUse = _settings.IsInUse(_id);
        _remove.IsEnabled = !inUse;
        ToolTipService.SetToolTip(_remove, inUse
            ? L("正在使用，先在「模型」里换成别的服务商", "In use: choose another provider under Models first")
            : L("移除这个服务商和它的 API Key", "Removes this provider and its API key"));
    }

    /// <summary>Remove, beside Test at the end of the card.</summary>
    private void BuildRemove(Action onRemoved)
    {
        _remove.Content = L("移除", "Remove");
        _remove.Click += (_, _) =>
        {
            if (_settings.IsInUse(_id)) return;
            _settings.RemoveProvider(_id);
            onRemoved();
        };
    }

    private string UsageLine()
    {
        var stt = _settings.SttProvider == _id;
        var chat = _settings.PolishEnabled && _settings.PolishProvider == _id;
        if (stt && chat) return L("用于语音转文字和文字整理", "Used for speech-to-text and clean-up");
        if (stt) return L("用于语音转文字", "Used for speech-to-text");
        if (chat) return L("用于文字整理", "Used for clean-up");
        if (_id.SupportsStt() && _id.SupportsChat()) return L("可用于语音转文字和文字整理", "Can do speech-to-text and clean-up");
        return _id.SupportsStt() ? L("仅语音转文字", "Speech-to-text only") : L("仅文字整理", "Clean-up only");
    }

    private void BuildDetails()
    {
        // API key: the saved one, so OPENROUTER_API_KEY (used in its place when set) is never shown or saved here.
        var key = new PasswordBox { PlaceholderText = _id.KeyPlaceholder(), Password = _settings.SavedApiKey(_id) };
        key.PasswordChanged += (_, _) => ShowKeySaved(_settings.SetApiKey(key.Password, _id));
        var paste = new Button { Content = L("粘贴", "Paste") };
        paste.Click += async (_, _) =>
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
            {
                // PasswordChanged saves it (and shows whether that worked).
                key.Password = (await content.GetTextAsync()).Trim();
            }
        };
        _details.Children.Add(FieldRow(KeyLabel, key, paste));
        if (_id == ProviderId.OpenRouter && AppSettings.OpenRouterKeyFromEnvironment != null)
        {
            var note = Ui.Text(L("正在使用环境变量 OPENROUTER_API_KEY 中的 Key；没有设置这个变量时才用这里保存的 Key",
                                 "Using the key in the OPENROUTER_API_KEY environment variable; the key saved here is used when it isn't set"),
                               TextRole.Caption, Ui.Secondary, wrap: true);
            // A quiet caption under the key's field, where the field starts.
            note.Margin = new Thickness(LabelColumn() + FieldGap, 0, 0, 0);
            _details.Children.Add(note);
        }
        _keyError.Margin = new Thickness(LabelColumn() + FieldGap, 0, 0, 0);
        _keyError.Visibility = Visibility.Collapsed;
        _details.Children.Add(_keyError);

        // Base URL
        var url = new TextBox
        {
            PlaceholderText = _id == ProviderId.Custom ? "http://localhost:8000/v1" : _id.DefaultBaseUrl(),
            Text = _settings.BaseUrl(_id),
            FontFamily = new FontFamily("Cascadia Mono,Consolas"),
        };
        url.TextChanged += (_, _) => _settings.SetBaseUrl(url.Text, _id);
        _reset.Content = L("恢复默认", "Reset");
        _reset.Click += (_, _) =>
        {
            _settings.SetBaseUrl(_id.DefaultBaseUrl(), _id);
            url.Text = _settings.BaseUrl(_id);
        };
        _details.Children.Add(FieldRow(UrlLabel, url, _reset));

        // The footer: link or hint, the test's result, Remove, Test.
        var bottom = _footer;
        if (_id.KeysUrl() is { } keysUrl)
        {
            var link = new HyperlinkButton
            {
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Space.XS,
                    Children = { Ui.Text(L("获取 API Key", "Get an API key"), TextRole.Body), Ui.Icon(Glyphs.OpenInNew, IconSize.Small) },
                },
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, L("获取 API Key", "Get an API key"));
            link.Click += (_, _) => Process.Start(new ProcessStartInfo(keysUrl) { UseShellExecute = true });
            bottom.Children.Add(link);
        }
        else
        {
            var hint = Ui.Text(_id.IsLocal()
                                   ? L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed")
                                   : L("任何兼容 OpenAI 接口的服务：/audio/transcriptions 与 /chat/completions",
                                       "Any OpenAI-compatible server: /audio/transcriptions and /chat/completions"),
                               TextRole.Caption, Ui.Secondary, wrap: true);
            hint.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(hint);
        }
        _testResult.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_testResult, 1);
        bottom.Children.Add(_testResult);
        _test.Content = L("测试连接", "Test");
        _test.Click += (_, _) => Test();
        ToolTipService.SetToolTip(_test, L("检查 API Key，并测三次往返延迟取中位数", "Checks the API key and times three round trips (median)"));
        _remove.VerticalAlignment = _test.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_remove, 2);
        bottom.Children.Add(_remove);
        Grid.SetColumn(_test, 3);
        bottom.Children.Add(_test);
    }

    private void ShowKeySaved(bool saved) => _keyError.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;

    private static string KeyLabel => L("API Key", "API Key");
    private static string UrlLabel => L("接口地址", "Base URL");
    /// <summary>The narrowest the labels' column gets, and the gap between it and the fields.</summary>
    private const double MinLabelColumn = 96, FieldGap = 8;

    /// <summary>A field's label, in the body size and the secondary colour (WO-35), as macOS sets it.</summary>
    private static TextBlock FieldLabel(string label) => Ui.Text(label, TextRole.Body, Ui.Secondary);

    /// <summary>
    /// The labels' column: as wide as the longer of the two labels in the current language (ru "Базовый URL" is near
    /// 96), never narrower than 96, so the fields under each other start at the same place and no label is cut.
    /// </summary>
    private static double LabelColumn()
    {
        var widest = MinLabelColumn;
        foreach (var label in new[] { KeyLabel, UrlLabel })
        {
            var text = FieldLabel(label);
            text.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, Math.Ceiling(text.DesiredSize.Width));
        }
        return widest;
    }

    private static Grid FieldRow(string label, FrameworkElement field, Button button)
    {
        var grid = new Grid
        {
            ColumnSpacing = FieldGap,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(LabelColumn()) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        var text = FieldLabel(label);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        grid.Children.Add(text);
        Grid.SetColumn(field, 1);
        grid.Children.Add(field);
        Grid.SetColumn(button, 2);
        grid.Children.Add(button);
        return grid;
    }

    private async void Test()
    {
        if (_settings.Endpoint(_id) is not { } endpoint) return;
        _testing = true;
        _test.Content = L("测试中…", "Testing…");
        _testResult.Children.Clear();
        RefreshHeader();
        (bool Ok, string Text, Tint Tint) result;
        try
        {
            // Three round trips; the median latency shows how quickly this provider answers from here.
            var check = await new ApiClient(endpoint).CheckConnection();
            result = (true, check.Summary, check.Speed switch
            {
                ConnectionCheck.SpeedRating.Fast => Tint.Green,
                ConnectionCheck.SpeedRating.Fine => Tint.Orange,
                _ => Tint.Red,
            });
        }
        catch (Exception error)
        {
            result = (false, ApiException.From(error).Message, Tint.Red);
        }
        _testing = false;
        _test.Content = L("测试连接", "Test");
        var tint = result.Tint;
        var text = Ui.Text(result.Text, TextRole.Caption, Palette.Brush(tint));
        text.MaxLines = 2;
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxWidth = 320;
        ToolTipService.SetToolTip(text, result.Text);
        _testResult.Children.Add(Ui.Icon(result.Ok ? Glyphs.Completed : Glyphs.ErrorBadge, IconSize.Regular, Palette.Brush(tint), filled: true));
        _testResult.Children.Add(text);
        RefreshHeader();
    }
}

/// <summary>
/// A provider's mark (round 9 §4.8): two letters on one of the eight monogram hues, a fixed table so OpenRouter, OpenAI
/// and Ollama no longer look alike, the same as macOS' <c>ProviderMark</c>. Not logos: no trademark is drawn. Custom has
/// no hue (the neutral tile).
/// </summary>
internal static class ProviderMark
{
    public static string Letters(ProviderId id) => id switch
    {
        ProviderId.OpenRouter => "OR",
        ProviderId.OpenAI => "OA",
        ProviderId.Groq => "Gq",
        ProviderId.SiliconFlow => "SF",
        ProviderId.DeepSeek => "DS",
        ProviderId.Gemini => "Gm",
        ProviderId.Anthropic => "An",
        ProviderId.Mistral => "Mi",
        ProviderId.XAI => "xA",
        ProviderId.DashScope => "Qw",
        ProviderId.Zhipu => "Zh",
        ProviderId.Moonshot => "Ki",
        ProviderId.Volcengine => "Db",
        ProviderId.Deepgram => "Dg",
        ProviderId.ElevenLabs => "EL",
        ProviderId.Ollama => "Ol",
        ProviderId.LMStudio => "LM",
        _ => "C",
    };

    /// <summary>The provider's hue (<see cref="Hue.Monograms"/>), null for Custom.</summary>
    public static uint? HueOf(ProviderId id)
    {
        int index = id switch
        {
            ProviderId.OpenRouter => 0,
            ProviderId.OpenAI => 2,
            ProviderId.Groq => 5,
            ProviderId.SiliconFlow => 1,
            ProviderId.DeepSeek => 7,
            ProviderId.Gemini => 3,
            ProviderId.Anthropic => 6,
            ProviderId.Mistral => 4,
            ProviderId.XAI => 1,
            ProviderId.DashScope => 5,
            ProviderId.Zhipu => 7,
            ProviderId.Moonshot => 6,
            ProviderId.Volcengine => 0,
            ProviderId.Deepgram => 4,
            ProviderId.ElevenLabs => 3,
            ProviderId.Ollama => 6,
            ProviderId.LMStudio => 1,
            _ => -1,
        };
        return index < 0 ? null : OpenTypeless.UI.Hue.Monograms[index];
    }

    public static Border Make(ProviderId id, double size) => Monogram.Make(Letters(id), HueOf(id), size);
}
