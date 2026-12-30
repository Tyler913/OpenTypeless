// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// What teaches a mode besides its instruction (WO-195), under it in the mode's pane: a link at the end of the instruction's line
/// (<see cref="Link"/>, WO-216), "Add an example" while it has none and "Examples (2) ›" once it has, which opens a card under it.
/// In it each pair is what's said and what's wanted for it, saved with the mode as it's typed (<see cref="ModeExamples"/>), and a ✕
/// with Undo. "Use as example" in a trial (<see cref="TryIt"/>) adds one, which opens the card and takes the keyboard to what's
/// wanted, to correct it. As macOS' <c>ModeExamplesSection</c>.
/// </summary>
internal sealed class ModeExamplesSection : UserControl
{
    /// <summary>The pictures show the fold open (<c>modes-mode-examples-en.png</c>).</summary>
    internal static bool OpensInSnapshots { get; set; }

    /// <summary>The pair a trial's result was just made into, for the section to open it. In memory only.</summary>
    private static ModeExample? s_used;

    /// <summary>A line of a box's 14 px text, as WinUI sets it.</summary>
    private const double LineDips = 20;
    /// <summary>A box is as tall as its text, from two lines to six, with its padding and its 1 px edges, then scrolls.</summary>
    private const double BoxMin = 2 * LineDips + 2 * Space.S + 2;
    private const double BoxMax = 6 * LineDips + 2 * Space.S + 2;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly string _modeId;
    private readonly List<Pair> _pairs;
    /// <summary>The card with the pairs, while it's open.</summary>
    private readonly Border _holder = new()
    {
        Background = Sheet.PanelBrush,
        BorderBrush = Sheet.PanelBorderBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(Sheet.PanelRadius),
        Padding = new Thickness(Sheet.PanelInset, Space.M, Sheet.PanelInset, Space.M),
        Margin = new Thickness(0, Space.S, 0, 0),
    };
    /// <summary>The pairs' own panel, emptied before it's drawn again: an element has one parent.</summary>
    private StackPanel? _list;
    private Button? _add;

    /// <summary>"Examples (2) ›" or "Add an example", for the end of the instruction's line.</summary>
    public Button Link { get; }
    private bool _open = UISnapshots.Active && OpensInSnapshots;

    public static string Title => L("示例", "Examples");

    /// <summary>"Examples (3)".</summary>
    private static string ExamplesHeading(string number) => L($"示例（{number}）", $"Examples ({number})");

    private static string Help =>
        L("示例比指令更直观：原话是什么，应该写成什么。最多 3 个。两栏都填写的示例会随指令发给整理服务商，用来示范格式和语气。",
          "An example shows what an instruction can only describe: what was said, and what should be written for it. Up to 3. Those with both fields filled go to the clean-up provider with the instruction, to show the form and the tone.");

    /// <summary>The list its Undo is offered in, one a mode.</summary>
    private string UndoList => "examples-" + _modeId;

    public ModeExamplesSection(string modeId)
    {
        _modeId = modeId;
        IsTabStop = false;
        _pairs = Kept.Select(NewPair).ToList();
        var undo = new UndoFoot(UndoFootModel.Keys, UndoList) { Margin = new Thickness(Sheet.PanelInset, 0, Sheet.PanelInset, 0) };
        Link = Sheet.Link("", () =>
        {
            if (_pairs.Count == 0)
            {
                Add();
                return;
            }
            _open = !_open;
            Draw();
        });
        Content = new StackPanel { Children = { _holder, undo } };
        Draw();
        Loaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnSettingsChanged;
            _settings.PropertyChanged += OnSettingsChanged;
            Follow();
        };
        Unloaded += (_, _) => _settings.PropertyChanged -= OnSettingsChanged;
    }

    /// <summary>The mode's examples as they're kept now.</summary>
    private List<ModeExample> Kept => ModeExamples.Kept(_settings.CustomModeById(_modeId)?.Examples);

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.CustomModes)) DispatcherQueue.TryEnqueue(Follow);
    }

    // MARK: What it shows

    /// <summary>Draws the link and, open, the card with the pairs, whose boxes stay the same ones.</summary>
    private void Draw()
    {
        _list?.Children.Clear();
        _list = null;
        _add = null;
        _holder.Child = null;
        var label = _pairs.Count == 0 ? L("添加示例", "Add an example") : ExamplesHeading(LocalNumbers.Current.Count(_pairs.Count));
        ((TextBlock)Link.Content).Text = label + (_open && _pairs.Count > 0 ? "" : " ›");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Link, label);
        ToolTipService.SetToolTip(Link, _pairs.Count == 0 ? Help : null);
        _holder.Visibility = _open && _pairs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!_open || _pairs.Count == 0) return;
        var list = _list = new StackPanel { Spacing = Space.L };
        foreach (var pair in _pairs) list.Children.Add(pair.View);
        if (_pairs.Count < ModeExamples.Limit) list.Children.Add(AddRow());
        _holder.Child = list;
    }

    private StackPanel AddRow()
    {
        var link = _add = Sheet.Link(L("添加示例", "Add an example"), Add);
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { link, new HelpTip(Help, Title) } };
    }

    private void Add()
    {
        if (_pairs.Count >= ModeExamples.Limit) return;
        var pair = NewPair(new ModeExample());
        _pairs.Add(pair);
        _open = true;
        Draw();
        ForgetRemovalWithoutRoom();
        UndoFoot.FocusWhenReady(pair.Said, FocusState.Programmatic);
    }

    /// <summary>A pair on the page: its two boxes, and all of it as it's drawn. A blank one isn't kept until something is typed in it.</summary>
    private sealed record Pair(StackPanel View, TextBox Said, TextBox Wanted, Button Remove)
    {
        public ModeExample Example => new(Text(Said), Text(Wanted));
        private static string Text(TextBox box) => box.Text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private static string NameOf(ExampleField field) => field == ExampleField.Said ? L("原话", "As said") : L("写成", "Written");

    private static string UnusedUntil(string field) => L($"填好「{field}」后才会用到这个示例。", $"Not used until “{field}” is filled in too.");

    private Pair NewPair(ModeExample example)
    {
        var remove = StylePage.RemoveButton(L("移除示例", "Remove example"));
        var (saidHead, said) = Field(ExampleField.Said, example.Said, remove);
        var (wantedHead, wanted) = Field(ExampleField.Wanted, example.Wanted, null);
        wantedHead.Margin = new Thickness(0, Space.XS, 0, 0);
        // With one field filled, that it isn't used until the other is too (WO-203).
        var unused = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        var view = new StackPanel
        {
            Spacing = Space.XS,
            Children = { saidHead, EditorFade.Around(said), wantedHead, EditorFade.Around(wanted), unused },
        };
        var pair = new Pair(view, said, wanted, remove);
        void Hint() => ModePage.Show(unused, ModeExamples.Missing(pair.Example) is { } missing ? UnusedUntil(NameOf(missing)) : null);
        said.TextChanged += (_, _) => Hint();
        wanted.TextChanged += (_, _) => Hint();
        Hint();
        remove.Click += (_, _) => Remove(pair);
        return pair;
    }

    /// <summary>A box, and over it its name, a counter from three quarters of its limit and, at the first, the pair's ✕.</summary>
    private (Grid Head, TextBox Box) Field(ExampleField field, string text, Button? remove)
    {
        var box = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = text,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S),
            MinHeight = BoxMin,
            MaxHeight = BoxMax,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, NameOf(field));
        var name = Ui.Text(NameOf(field), TextRole.Detail, Sheet.SecondaryBrush);
        name.VerticalAlignment = VerticalAlignment.Center;
        var counter = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
        counter.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(counter, 1);
        var head = new Grid
        {
            ColumnSpacing = Sheet.ControlGap,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { name, counter },
        };
        if (remove is not null)
        {
            Grid.SetColumn(remove, 2);
            // The ✕ at the box's edge, its own room around it.
            remove.Margin = new Thickness(0, 0, -Space.S, 0);
            head.Children.Add(remove);
        }
        var limit = ModeExamples.LimitOf(field);
        void Count() => counter.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(box.Text), limit, limit * 3 / 4) ?? "";
        box.TextChanged += (_, _) =>
        {
            var typed = box.Text.Replace("\r\n", "\n").Replace('\r', '\n');
            var kept = ModeExamples.Typed(typed, field);
            if (kept != typed)
            {
                // Raises this again, with the text as it's kept, the caret where it was.
                var caret = box.SelectionStart;
                box.Text = kept;
                box.SelectionStart = Math.Min(caret, box.Text.Length);
                return;
            }
            Count();
            Save();
        };
        Count();
        return (head, box);
    }

    // MARK: Keeping them

    private void Save()
    {
        if (_settings.CustomModeById(_modeId) is not { } mode) return;
        var examples = ModeExamples.KeptList(_pairs.Select(pair => pair.Example));
        // The boxes' own first TextChanged, as they load, carries the kept texts back: nothing is written then.
        if (Equals(mode.Examples, examples)) return;
        _settings.UpdateCustomMode(mode with { Examples = examples });
    }

    private void Remove(Pair pair)
    {
        var index = _pairs.IndexOf(pair);
        if (index < 0) return;
        var how = UndoFoot.HowFocused(pair.Remove);
        // Where it stands among those that are kept, which a blank one isn't.
        var place = ModeExamples.Kept(_pairs.Take(index).Select(other => other.Example)).Count;
        var removed = ModeExamples.Kept([pair.Example]).FirstOrDefault();
        _pairs.RemoveAt(index);
        Draw();
        Save();
        UndoFoot.RefocusAfterRemoval(_pairs.Select(other => (Control)other.Remove).ToList(), index, _add ?? Link, how);
        if (removed is null) return;
        var (settings, id) = (_settings, _modeId);
        UndoFootModel.Keys.Offer(L("已移除示例", "Removed example"), UndoList, () =>
        {
            if (settings.CustomModeById(id) is { } mode && ModeExamples.Inserting(removed, place, mode.Examples) is { } back)
            {
                settings.UpdateCustomMode(mode with { Examples = new ExampleList(back) });
            }
        });
    }

    /// <summary>
    /// The mode's examples changed: by what was typed here, or by Undo, a trial or an import, which the page then shows. A
    /// pair that's still there keeps its boxes as they are, and a blank one stays while there's room.
    /// </summary>
    private void Follow()
    {
        var kept = Kept;
        var mine = ModeExamples.Kept(_pairs.Select(pair => pair.Example));
        if (mine.SequenceEqual(kept)) return;
        var old = _pairs.ToList();
        var next = new List<Pair>();
        foreach (var example in kept)
        {
            var same = old.FirstOrDefault(pair => ModeExamples.Kept([pair.Example]).FirstOrDefault() == example);
            if (same is not null) old.Remove(same);
            next.Add(same ?? NewPair(example));
        }
        next.AddRange(old.Where(pair => ModeExamples.Kept([pair.Example]).Count == 0).Take(ModeExamples.Limit - next.Count));
        _pairs.Clear();
        _pairs.AddRange(next);
        if (kept.Count > mine.Count) _open = true;
        Draw();
        ForgetRemovalWithoutRoom();
        if (s_used is { } used && next.LastOrDefault(pair => pair.Example == used) is { } fresh)
        {
            UndoFoot.FocusWhenReady(fresh.Wanted, FocusState.Programmatic);
        }
        s_used = null;
    }

    /// <summary>With three pairs there's no room for one removed before: Undo no longer offers what it couldn't do.</summary>
    private void ForgetRemovalWithoutRoom()
    {
        if (_pairs.Count >= ModeExamples.Limit && UndoFootModel.Keys.Message(UndoList) is not null) UndoFootModel.Keys.Edited();
    }

    /// <summary>Adds <paramref name="example"/>, a trial's, to the mode with this ID; the page's section opens it (<see cref="Follow"/>).</summary>
    internal static void Use(ModeExample example, string modeId)
    {
        var settings = AppSettings.Shared;
        if (settings.CustomModeById(modeId) is not { } mode || ModeExamples.Refusal(example, mode.Examples) is not null
            || ModeExamples.Kept([example]).FirstOrDefault() is not { } pair) return;
        s_used = pair;
        settings.UpdateCustomMode(mode with { Examples = new ExampleList([.. mode.Examples ?? new ExampleList([]), pair]) });
    }
}
