// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Picks a model (WO-171: AI providers' steps and a mode's editor share it; round 9b's chip picker before): what stands
/// over the models (<c>header</c>: the provider's drop-down, or a mode's "Same as clean-up"), a field that searches the
/// models or takes any model ID, and the list, bounded, the current model selected; Enter takes the model that's meant
/// (<see cref="ModelChoices.Entered"/>), and "Use '…'" at the list's end what's typed as it is. WO-189: the clean-up models used lately stand over the others, and a row says the model's short
/// name, its maker's mark and its price; the whole ID is in its tooltip. As macOS' <c>ModelPicker</c>.
/// </summary>
internal sealed class ModelPicker : StackPanel
{
    /// <summary>How wide it is: room for a long short name beside its price.</summary>
    public const double PickerWidth = 400;
    private const double ListHeight = 280;
    private const double RowHeight = 32;
    /// <summary>A maker's mark in a row; its room is kept where there's none, so the names line up.</summary>
    private const double MarkSide = 20;

    /// <summary>A line of the list: a model by its ID, or a heading, with what the prices are of at its end.</summary>
    private sealed record Line(string? Id, string Title = "", string? Note = null);

    private readonly TextBox _query = new() { PlaceholderText = L("搜索或输入模型 ID", "Search or type a model ID") };
    private readonly ListView _list = new()
    {
        SelectionMode = ListViewSelectionMode.Single,
        IsItemClickEnabled = true,
        MaxHeight = ListHeight,
        // An empty holder; each row's content is filled in when it comes on screen (OnContainerContentChanging).
        ItemTemplate = (DataTemplate)XamlReader.Load(
            "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Border/></DataTemplate>"),
    };
    private readonly TextBlock _empty = Ui.Text(NoModels, TextRole.Caption, Ui.Secondary);
    private readonly Button _use = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Left,
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        BorderThickness = new Thickness(0),
    };
    private IReadOnlyList<ModelInfo> _models = [];
    private string _model = "";
    /// <summary>The clean-up's provider, for its models' prices and those used lately; null for a speech step, which has neither.</summary>
    private ProviderId? _provider;
    /// <summary>The models used lately, newest first, and the short names that don't tell two of the models apart: worked out as the picker opens and when the models come in.</summary>
    private List<string> _recent = [];
    private HashSet<string> _sharedNames = [];
    private bool _setting;
    /// <summary>What the list shows now.</summary>
    private ObservableCollection<Line> _lines = [];

    /// <summary>Told the model ID picked or typed, the current one included; what holds the picker closes it.</summary>
    public Action<string>? Chosen;

    /// <summary>What the list says while it has no models to list.</summary>
    public static string NoModels => L("填写 API Key 后可浏览模型", "Add an API key to browse models");

    /// <param name="header">What stands over the field; it goes nowhere else (an element has one parent).</param>
    public ModelPicker(UIElement header)
    {
        Width = PickerWidth;
        Spacing = Space.S;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_query, L("搜索或输入模型 ID", "Search or type a model ID"));
        _query.TextChanged += (_, _) =>
        {
            if (!_setting) Filter();
        };
        _query.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            Use(ModelChoices.Entered(_query.Text.Trim(), _model, _models, _recent));
        };
        _list.ItemClick += (_, e) =>
        {
            if (e.ClickedItem is Line { Id: { } id }) Use(id);
        };
        _list.ContainerContentChanging += OnContainerContentChanging;
        // Prices follow a refresh while it's open.
        Loaded += (_, _) => PriceStore.Shared.Changed += Reprice;
        Unloaded += (_, _) => PriceStore.Shared.Changed -= Reprice;
        _use.Click += (_, _) => Use(_query.Text.Trim());
        Children.Add(header);
        Children.Add(_query);
        Children.Add(_empty);
        Children.Add(_list);
        Children.Add(_use);
    }

    /// <summary>
    /// As the picker opens: the field holds <paramref name="model"/>, the current one ("" for none), all of it selected to
    /// type over, and the list is whole.
    /// </summary>
    /// <param name="model">The current model's ID.</param>
    /// <param name="provider">The clean-up's provider, for its models' prices and those used lately; null for a speech step.</param>
    public void Open(string model, ProviderId? provider)
    {
        _model = model;
        _provider = provider;
        Learn();
        _setting = true;
        _query.Text = model;
        _setting = false;
        Filter();
        // A picture draws no caret in the field, which would blink from one run to the next.
        if (UISnapshots.Active) return;
        _query.Focus(FocusState.Programmatic);
        _query.SelectAll();
    }

    /// <summary>The models to list: all of them while it opens, then those matching what's typed.</summary>
    /// <param name="models">The models.</param>
    /// <param name="emptyNote">What the list says while there are none; null for <see cref="NoModels"/>.</param>
    public void SetModels(IReadOnlyList<ModelInfo> models, string? emptyNote = null)
    {
        _models = models;
        _empty.Text = emptyNote ?? NoModels;
        // Closed, it lists them as it opens.
        if (!IsLoaded) return;
        Learn();
        Filter();
    }

    /// <summary>
    /// The history keeps the model each dictation's clean-up used, a mode's own included, but not the provider: of those,
    /// the ones this provider lists. A backup that stepped in isn't a model that was chosen.
    /// </summary>
    private void Learn()
    {
        _sharedNames = ModelChoices.SharedNames(_models);
        _recent = _provider == null ? []
            : ModelLists.Sample != null ? [.. ModelLists.SampleRecent]
            : ModelChoices.Recent(HistoryStore.Shared.Records.Take(ModelChoices.RecordsRead)
                .Select(record => record.Timing is { UsedBackup: not true } timing ? timing.PolishModel : null), _models);
    }

    /// <summary>The provider's price for a model, as AI providers says it; null when it isn't known.</summary>
    private ModelPrice? Price(string id) =>
        _provider is not { } provider ? null : ModelLists.Sample != null ? ModelLists.SamplePrice(id) : PriceStore.Shared.Price(provider, id);

    /// <summary>What the list shows for what's typed.</summary>
    private List<Line> Lines(string typed)
    {
        var shown = ModelChoices.Of(_models, _recent, typed == _model ? "" : typed);
        // What a price is of, at the end of the first heading.
        var note = _models.Any(m => Price(m.Id) != null) ? L("输入 / 输出，每百万 token", "In / out per 1M tokens") : null;
        List<Line> lines = [];
        if (shown.Recent.Count > 0) lines.Add(new Line(null, L("最近用过", "Used lately"), note));
        lines.AddRange(shown.Recent.Select(id => new Line(id)));
        if (shown.Others.Count > 0 && shown.Recent.Count > 0) lines.Add(new Line(null, L("其他模型", "Other models")));
        else if (shown.Others.Count > 0 && note != null) lines.Add(new Line(null, L("模型列表", "Models"), note));
        lines.AddRange(shown.Others.Select(id => new Line(id)));
        return lines;
    }

    private void Filter()
    {
        var typed = _query.Text.Trim();
        var lines = Lines(typed);
        _lines = new ObservableCollection<Line>(lines);
        _list.ItemsSource = _lines;
        _list.SelectedIndex = _model.Length == 0 ? -1 : lines.FindIndex(line => line.Id == _model);
        _list.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = _models.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // What's typed, when it isn't the current model or one listed, taken as it is.
        var custom = typed.Length > 0 && typed != _model && _models.All(m => m.Id != typed);
        _use.Content = L($"使用「{typed}」", $"Use “{typed}”");
        _use.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// New prices came in: the rows on screen say them, and the list stays where it was scrolled to (WO-204). The lines are
    /// the same but for the first heading, which comes with the first price and says what it is of.
    /// </summary>
    private void Reprice()
    {
        var lines = Lines(_query.Text.Trim());
        var same = 0;
        while (same < lines.Count && same < _lines.Count && lines[^(same + 1)] == _lines[^(same + 1)]) same++;
        while (_lines.Count > same) _lines.RemoveAt(0);
        for (var i = lines.Count - same - 1; i >= 0; i--) _lines.Insert(0, lines[i]);
        for (var i = 0; i < _lines.Count; i++)
        {
            if (_list.ContainerFromIndex(i) is ListViewItem { ContentTemplateRoot: Border holder } container) Fill(container, holder, _lines[i]);
        }
    }

    /// <summary>Fills a row in as it comes on screen: only then is its mark looked up and its price worked out.</summary>
    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not Line line || args.ItemContainer.ContentTemplateRoot is not Border holder) return;
        Fill(args.ItemContainer, holder, line);
        args.Handled = true;
    }

    private void Fill(SelectorItem container, Border holder, Line line)
    {
        container.MinHeight = RowHeight;
        container.Padding = new Thickness(Space.M, 0, Space.S, 0);
        container.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        // Containers are used again: what one kind of line sets, the other clears.
        if (line.Id is { } id)
        {
            container.ClearValue(IsHitTestVisibleProperty);
            container.ClearValue(Control.IsTabStopProperty);
            var name = ModelChoices.RowName(id, _sharedNames);
            var price = Price(id);
            var cost = ModelChoices.PriceLine(price);
            holder.Child = ModelRow(id, name, ModelChoices.Price(price));
            ToolTipService.SetToolTip(container, cost == null ? id : id + "\n" + cost);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(container, name == id ? id : $"{name}, {id}");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(container, cost ?? "");
        }
        else
        {
            // A heading can't be picked or focused.
            container.IsHitTestVisible = false;
            container.IsTabStop = false;
            holder.Child = Heading(line);
            ToolTipService.SetToolTip(container, null);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(container, line.Title);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(container, line.Note ?? "");
        }
    }

    private static Grid ModelRow(string id, string name, string? price)
    {
        var title = Ui.Text(name, TextRole.Body);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        var row = new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(MarkSide) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { title },
        };
        if (ModelLogo.ForModel(id) is { } logo)
        {
            var mark = ProviderMark.LogoTile(logo, MarkSide);
            mark.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(mark);
        }
        if (price == null) return row;
        var cost = Ui.Text(price, TextRole.Caption, Ui.Secondary);
        cost.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(cost, 2);
        row.Children.Add(cost);
        return row;
    }

    private static Grid Heading(Line line)
    {
        var title = Ui.Text(line.Title, TextRole.Detail, Ui.Secondary);
        title.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        var note = Ui.Text(line.Note ?? "", TextRole.Caption, Ui.Secondary);
        note.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(note, 1);
        return new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { title, note },
        };
    }

    private void Use(string id)
    {
        if (id.Length > 0) Chosen?.Invoke(id);
    }
}

/// <summary>
/// The clean-up providers' models as a mode's picker lists them (WO-171): fetched when the picker opens, not with the
/// editor, and kept while Settings is open (<c>SettingsWindow.Hide</c> forgets them). A list that came back empty (no key,
/// no network) is asked for again the next time. As macOS' <c>ModelLists</c>.
/// </summary>
internal sealed class ModelLists
{
    private readonly Dictionary<string, List<ModelInfo>> _lists = [];
    private readonly Dictionary<string, Task<List<ModelInfo>>> _loading = [];
    /// <summary>How often the lists were forgotten: one asked for before that isn't kept when it comes (WO-177).</summary>
    private int _forgotten;

    /// <summary>What the pictures list in place of a provider's models (<c>modes-mode-model-picker-en.png</c>); null otherwise.</summary>
    internal static IReadOnlyList<ModelInfo>? Sample { get; set; }

    /// <summary>With <see cref="Sample"/>: those used lately.</summary>
    internal static readonly string[] SampleRecent = ["google/gemini-sample-1-flash-lite", "anthropic/claude-sample-2", "openai/gpt-sample-3-mini"];

    /// <summary>With <see cref="Sample"/>: what one costs. OpenAI's have none, as a model whose price isn't known.</summary>
    internal static ModelPrice? SamplePrice(string id) =>
        id.StartsWith("google/", StringComparison.Ordinal) ? new ModelPrice(0.25, 1.5)
        : id.StartsWith("anthropic/", StringComparison.Ordinal) ? new ModelPrice(3, 15) : null;

    /// <summary>A provider as it's set up: its name, where it is and whether it has a key, never the key.</summary>
    private static string Key(ProviderId provider, AppSettings settings) =>
        $"{provider.RawValue()}|{settings.BaseUrl(provider)}|{settings.ApiKey(provider).Length}";

    /// <summary>The models kept for <paramref name="provider"/>; none while they aren't in.</summary>
    public IReadOnlyList<ModelInfo> Of(ProviderId provider, AppSettings settings) =>
        Sample ?? (_lists.TryGetValue(Key(provider, settings), out var models) ? models : []);

    /// <summary>Asks for <paramref name="provider"/>'s models unless they're here, or being asked for.</summary>
    public async Task<IReadOnlyList<ModelInfo>> Load(ProviderId provider, AppSettings settings)
    {
        if (Of(provider, settings) is { Count: > 0 } known) return known;
        var key = Key(provider, settings);
        if (!_loading.TryGetValue(key, out var task)) _loading[key] = task = ModelsPage.LoadModels(settings, provider, false);
        var asked = _forgotten;
        var models = await task;
        if (asked != _forgotten) return models;
        _loading.Remove(key);
        if (models.Count > 0) _lists[key] = models;
        return models;
    }

    public void Forget()
    {
        _forgotten++;
        _lists.Clear();
        _loading.Clear();
    }
}
