// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Picks a model (WO-171: AI providers' steps and a mode's editor share it; round 9b's chip picker before): what stands
/// over the models (<c>header</c>: the provider's drop-down, or a mode's "Same as clean-up"), a field that searches the
/// models or takes any model ID, and the list, bounded, the current model selected; "Use '…'" at its end, or Enter, takes
/// what's typed as it is. As macOS' <c>ModelPicker</c>.
/// </summary>
internal sealed class ModelPicker : StackPanel
{
    /// <summary>How wide it is.</summary>
    public const double PickerWidth = 360;
    private const double ListHeight = 280;

    private readonly TextBox _query = new() { PlaceholderText = L("搜索或输入模型 ID", "Search or type a model ID") };
    private readonly ListView _list = new()
    {
        SelectionMode = ListViewSelectionMode.Single,
        IsItemClickEnabled = true,
        MaxHeight = ListHeight,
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
    private bool _setting;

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
            Use(_query.Text.Trim());
        };
        _list.ItemClick += (_, e) =>
        {
            if (e.ClickedItem is string id) Use(id);
        };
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
    public void Open(string model)
    {
        _model = model;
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
        if (IsLoaded) Filter();
    }

    private void Filter()
    {
        var typed = _query.Text.Trim();
        var all = _models.Select(m => m.Id).ToList();
        var shown = typed.Length == 0 || typed == _model
            ? all
            : all.Where(id => id.Contains(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        _list.ItemsSource = shown;
        _list.SelectedIndex = shown.IndexOf(_model);
        _list.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = _models.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // What's typed, when it isn't the current model or one listed, taken as it is.
        var custom = typed.Length > 0 && typed != _model && !all.Contains(typed);
        _use.Content = L($"使用「{typed}」", $"Use “{typed}”");
        _use.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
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

    /// <summary>What the pictures list in place of a provider's models (<c>keys-mode-model-picker-en.png</c>); null otherwise.</summary>
    internal static IReadOnlyList<ModelInfo>? Sample { get; set; }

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
