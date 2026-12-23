// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

public sealed class StylePage : PageBase
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    /// <summary>
    /// The page's one list of words (WO-179; the vocabulary and "Learned" were two lists of the same words): a field that
    /// adds and finds at the top, a row for each word, newest first, the count with Import and Export, and the two ways
    /// spelling is picked up last (<see cref="RenderTerms"/>).
    /// </summary>
    private readonly CardSection _vocabulary = new()
    {
        Title = L("词汇表", "Vocabulary"),
        Help = L("用逗号或换行分隔，比如人名、产品名、项目名。支持的语音模型会把它们当作拼写提示，整理时也会按这里的写法纠正识别错误。写成「TypeList → Typeless」，以后识别出左边的词就一律换成右边的写法。",
                 "Comma- or line-separated: names, products, projects. Speech-to-text models that take them get these as spelling hints, and clean-up uses these spellings to fix recognition errors. Write “TypeList → Typeless” to always replace what was heard with your spelling.") + "\n\n"
            + L($"语音模型大约只收 100 个提示。给最重要的词点上星标（「总要写对这个词」），它们就排在最前面，最多 {WordList.StarLimit} 个。",
                $"Speech models take about a hundred hints. Star the words that matter most (“Always get this right”) to put them first, up to {WordList.StarLimit}."),
    };
    private readonly TextBox _addTerm = new() { PlaceholderText = L("添加或查找词…", "Add or find a word…") };
    /// <summary>
    /// The field across the first row, as macOS' addField: a + and <see cref="_addTerm"/> on the sheet's control fill, an
    /// accent edge while it has the focus; what couldn't go in, and the segments, under it.
    /// </summary>
    private readonly Border _addField = new();
    private StackPanel? _addRow;
    /// <summary>How many terms the vocabulary holds, with Import and Export, under the list.</summary>
    private CardRow? _countRow;
    /// <summary>
    /// The words, newest first, bounded (WO-51; up to about twelve rows, since the page has one such list now) and
    /// filtered by what's typed in the field.
    /// </summary>
    private readonly BoundedList _terms = new(null, BoundedList.TallMaxHeight) { Resources = StarResources() };
    /// <summary>The words of the page as last drawn, all segments' (<see cref="WordList.Rows"/>).</summary>
    private List<WordList.Row> _words = [];
    /// <summary>All, Learned and Replacements, from <see cref="WordList.SegmentsFrom"/> words on.</summary>
    private readonly Border _segments = new() { HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
    private WordFilter _filter = WordFilter.All;
    /// <summary>What the list says when it shows no row (<see cref="FilterTerms"/>).</summary>
    private readonly TextBlock _nothing = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly Grid _nothingRow = new()
    {
        MinHeight = Sheet.RowMinHeight, Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding), // spacing-exempt: the sheet's 5
        Visibility = Visibility.Collapsed,
    };
    /// <summary>What a term typed in couldn't go in for (too long, the vocabulary full), under the field.</summary>
    private readonly TextBlock _vocabularyMessage = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly DropDownButton _export = new();
    private readonly TextBlock _exportLabel = Ui.Text(L("导出", "Export"), TextRole.Body);
    /// <summary>A tray-out arrow, as macOS' square.and.arrow.up (round-9b judge: Glyphs.Export read as a Tab key).</summary>
    private readonly FontIcon _exportIcon = Ui.Icon(Glyphs.Upload, IconSize.Regular);
    private readonly CardSection _snippets = new()
    {
        Title = L("快捷短语", "Snippets"),
        Help = L("说出触发词，插入时会换成你写好的内容，一字不改，句子中间说也行。触发词会作为词汇提示交给语音识别和整理，让它原样保留。最好选一个平时不会说的说法，免得误替换。",
                 "Say a trigger and the text you wrote goes in instead, word for word, even mid-sentence. Triggers go to speech-to-text and clean-up as vocabulary, so they come through intact. Pick a phrase you wouldn't otherwise say, so it isn't replaced by accident."),
    };
    /// <summary>The snippet open in the editor; a new one isn't in the list until it's saved.</summary>
    private Snippet? _editing;
    /// <summary>What the editor holds, kept apart from its text boxes so a redraw of the list doesn't lose it.</summary>
    private string _draftTrigger = "", _draftExpansion = "";
    /// <summary>The variables an expansion can hold (WO-94), listed under the editor's text while open.</summary>
    private bool _showsVariables;


    /// <summary>
    /// Learning how the user writes: the switch, the note (learned, or edited by hand), and Learn now and Clear. Why a run
    /// gave no new note shows under the section until the next one.
    /// </summary>
    private readonly CardSection _style = new() { Title = L("写作风格", "Writing style") };
    private readonly TextBox _styleNote;
    /// <summary>The note and its buttons, under the switch and set in to its title, shown while learning is on.</summary>
    private readonly StackPanel _styleDetails;
    private readonly Button _learnNow = new() { Content = L("立即学习", "Learn now") };
    private readonly Button _clearStyle = new() { Content = L("清除", "Clear") };
    private readonly ProgressRing _learning = new() { IsActive = true, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>
    /// The page's Undo for its removals (WO-68, WO-78), in the foot of the list the term, learned term or snippet left. It
    /// outlives the page: leaving it doesn't end an Undo, only its time does (<see cref="UndoFootModel"/>). The snapshot's
    /// sample is a model of its own, so nothing real is shown or undone.
    /// </summary>
    private readonly UndoFootModel _undo = UISnapshots.UndoSample is null ? UndoFootModel.Style : new UndoFootModel();
    private readonly UndoFoot _vocabularyFoot, _snippetsFoot;
    /// <summary>The lists of the page that offer Undo, by the name their foot is given.</summary>
    private const string VocabularyUndoList = "vocabulary", SnippetsList = "snippets";

    /// <summary>
    /// Where the focus goes once a list is drawn again after a removal (its display index) or an Undo (the restored row's
    /// key), so it doesn't fall back to the sidebar (WO-83, <see cref="UndoFoot.RefocusAfterRemoval"/>).
    /// </summary>
    /// <param name="Star">The word's star rather than its ✕ (WO-200, <see cref="WordList.StarAt"/>).</param>
    private sealed record Refocus(string List, int Index, string? Key, FocusState How, bool Star = false);
    private Refocus? _refocus;
    /// <summary>The snippets' ✕ buttons made so far (WO-208, as the words'), by the snippet's ID.</summary>
    private readonly Dictionary<string, Control> _snippetRemoves = new(StringComparer.Ordinal);
    /// <summary>The snippets drawn as rows, not as the open editor, top to bottom, by their IDs.</summary>
    private readonly List<string> _snippetRows = [];
    /// <summary>The words' ✕ buttons made so far (WO-190: a long list makes its rows as they come near), by the row's ID.</summary>
    private readonly Dictionary<string, Control> _termRemoves = new(StringComparer.Ordinal);
    /// <summary>Their stars (WO-200), likewise; none for a word the vocabulary doesn't hold.</summary>
    private readonly Dictionary<string, Control> _termStars = new(StringComparer.Ordinal);
    /// <summary>The rows of the list of words in sight, top to bottom: the segment's that are like what's typed.</summary>
    private List<string> _shownTerms = [];
    /// <summary>What the list of words was last drawn from, so a settings change that would draw the same rows doesn't (and the focus stays on its button).</summary>
    private string? _drawnTerms;

    /// <param name="window">The settings window.</param>
    /// <param name="part">
    /// Which of the two pages Vocabulary &amp; Style became (WO-100): <see cref="SettingsPage.Words"/> (Vocabulary with
    /// what it learned, Snippets) or <see cref="SettingsPage.Style"/> (the strength in a row that opens its home, About me, Writing style,
    /// Clean-up preferences). Each is one column (WO-101), its bounded lists at full width.
    /// </param>
    public StylePage(SettingsWindow window, SettingsPage part) : base(part)
    {
        _window = window;
        _vocabularyFoot = new UndoFoot(_undo, VocabularyUndoList);
        _snippetsFoot = new UndoFoot(_undo, SnippetsList);
        // The crowded-<lang>-style-undo.png snapshot shows the foot after one removal.
        if (UISnapshots.UndoSample is { } sample) _undo.ShowSample(UndoNotes.Removed(sample.Name), sample.List);
        // style-snippets-<lang>.png (WO-94) shows its sample open in the editor, with the variables listed.
        if (UISnapshots.SnippetEditing is { } snippetSample)
        {
            _editing = snippetSample;
            _draftTrigger = snippetSample.Trigger;
            _draftExpansion = snippetSample.Expansion;
            _showsVariables = true;
        }
        // The removals' Undo keys where the lists are.
        if (part == SettingsPage.Words) _undo.AttachKeys(this);
        _undo.Undone += OnUndone;

        _countRow = new CardRow { Glyph = Glyphs.Dictionary, Title = TermCount(0), Trailing = TransferButtons() };
        VocabularyEditor();
        _nothing.VerticalAlignment = VerticalAlignment.Center;
        _nothingRow.Children.Add(_nothing);
        foreach (var row in new UIElement[] { _addRow!, _terms, _nothingRow, _vocabularyFoot, _countRow, CursorContextRow(), LearnRow() })
            _vocabulary.Body.Add(row);
        RenderTerms();

        var preferences = new CardSection { Title = L("整理偏好（可选）", "Clean-up preferences (optional)") };
        // The field on the sheet's control fill (round 11; round 9 drew it as a sheet of paper on its card), short while
        // it's empty and not being typed in, with examples under it as chips that add their line. As on macOS.
        var instructions = Editor(_settings.ExtraInstructions, 120,
                                  L("你自己的整理规则，每行一条", "Your own rules for clean-up, one per line"),
                                  text => _settings.ExtraInstructions = text, collapsedHeight: 40);
        preferences.Body.Add(new StackPanel
        {
            Spacing = Space.M, Padding = new Thickness(0, Space.M, 0, Space.M),
            Children = { instructions, InstructionExamples(instructions) },
        });

        // Writing style: the note and its buttons show while the switch is on.
        var learnStyle = new ToggleSwitch { IsOn = _settings.LearnStyle, OnContent = "", OffContent = "", MinWidth = 0 };
        learnStyle.Toggled += (_, _) =>
        {
            _settings.LearnStyle = learnStyle.IsOn;
            if (!learnStyle.IsOn) StyleLearner.Shared.SwitchedOff();
            UpdateStyle();
        };
        var learnRow = new CardRow
        {
            // A pen, not "Aa" (round-9 judge: the type metaphors read as font settings); macOS: pencil.and.scribble.
            Glyph = Glyphs.Edit, Title = L("学习我的写作风格", "Learn my writing style"),
            Help = L("根据历史记录里最近的听写和你粘贴后自己改过的文字，总结你的标点、大小写、中英混排、数字格式和语气习惯，写成几行说明，整理时照着做。每听写 50 次自动更新一次，也可以随时点「立即学习」。只学写法，不学内容。这些文字只发给你自己设置的文字整理服务商，费用计入花费。你手动改过的说明不会被自动更新覆盖。关闭后不再学习也不再使用，为此保存的修改记录会删除；说明会保留，点「清除」才会清空。",
                     "Your recent dictations in History, and the changes you make after a paste, are summed up in a few lines about your punctuation, capitalisation, mixing of languages, number formats and tone, and clean-up follows them. It's updated every 50 dictations, or whenever you press Learn Now. Only how you write is learned, never what you write about. The texts go only to your own clean-up provider, and the request counts toward your spend. A note you've edited isn't replaced automatically. Turned off, nothing is learned or used and the changes kept for it are deleted; the note stays until you press Clear."),
            Trailing = learnStyle,
        };
        _styleNote = Editor(_settings.StyleNote, 120, L("学到的写作习惯会显示在这里，你也可以自己修改。",
                                                        "What's learned about how you write shows here. You can edit it too."),
                            text => _settings.StyleNote = text);
        _learnNow.Click += (_, _) => StyleLearner.Shared.LearnNow();
        _clearStyle.Click += (_, _) => StyleLearner.Shared.Clear();
        // The note and its buttons belong to the switch above them: no line between, set in by the sheet's fold indent
        // (round 11; round 9 set them in to the title, 48).
        _styleDetails = new StackPanel
        {
            Spacing = Space.S, Padding = new Thickness(Sheet.FoldIndent, 0, 0, Space.M),
            Children =
            {
                _styleNote,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { _learnNow, _clearStyle, _learning } },
            },
        };
        _style.Body.Add(new StackPanel { Children = { learnRow, _styleDetails } });
        UpdateStyle();

        RenderSnippets();

        // WO-100: the words (Vocabulary with its field, words, import and export and the two ways spelling is picked up;
        // Snippets), or how it's written (the clean-up strength in a row that opens Dictate's page (WO-194), About me (WO-186),
        // Writing style, Clean-up preferences), one under the other (WO-101). Translation is a mode, on Keys & modes. As on macOS.
        if (part == SettingsPage.Words)
        {
            Body.Children.Add(_vocabulary);
            Body.Children.Add(_snippets);
        }
        else
        {
            var strength = new CardSection { Title = UiLines.AiCleanUp };
            ShowStrength();
            strength.Body.Add(_strengthRow);
            Body.Children.Add(strength);
            Body.Children.Add(new AboutMeCard().Section);
            Body.Children.Add(_style);
            Body.Children.Add(preferences);
        }

        _settings.PropertyChanged += OnSettingsChanged;
        StyleLearner.Shared.Changed += OnStyleChanged;
    }

    /// <summary>Shows the note and its buttons while learning is on, what's under way, and why the last run gave no note.</summary>
    private void UpdateStyle()
    {
        var on = _settings.LearnStyle;
        var learner = StyleLearner.Shared;
        _styleDetails.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _learnNow.IsEnabled = !learner.IsLearning;
        _clearStyle.IsEnabled = !learner.IsLearning && _settings.StyleNote.Length > 0;
        _learning.Visibility = learner.IsLearning ? Visibility.Visible : Visibility.Collapsed;
        _style.Footer = on ? learner.Problem : null;
    }

    private void OnStyleChanged() => DispatcherQueue.TryEnqueue(UpdateStyle);



    protected override void OnClosed()
    {
        _undo.Undone -= OnUndone;
        _settings.PropertyChanged -= OnSettingsChanged;
        StyleLearner.Shared.Changed -= OnStyleChanged;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.StyleNote):
                // A note was learned (or cleared) while the page is open: show it, unless the user is typing.
                DispatcherQueue.TryEnqueue(() =>
                {
                    var note = _settings.StyleNote;
                    if (_styleNote.FocusState == FocusState.Unfocused && Normalize(_styleNote.Text) != note) _styleNote.Text = note;
                    UpdateStyle();
                });
                break;
            case nameof(AppSettings.PolishStrength):
                // The panel changes it too.
                DispatcherQueue.TryEnqueue(ShowStrength);
                break;
            case nameof(AppSettings.Vocabulary) or nameof(AppSettings.LearnedTerms) or nameof(AppSettings.StarredWords):
                // A term was added, removed, learned, forgotten or given a star: show the rows again (the add field keeps its text).
                // Not when they're drawn already (a removal here draws them at once): the focus stays where it went.
                DispatcherQueue.TryEnqueue(() => { if (TermsSignature() != _drawnTerms) RenderTerms(); });
                break;
        }
    }

    // MARK: Vocabulary rows

    /// <summary>
    /// The add field at the top of the vocabulary (round 11): a + and the box on the sheet's control fill across the row,
    /// adding what's typed on Enter or at a comma (a pasted list is split at commas, 、 and line breaks), what couldn't go
    /// in under it. The stored value stays the comma-separated string the prompts and VocabularyHints read; adding goes
    /// through ImportVocabulary, so duplicates and over-long terms are left out as an import leaves them out. The same as
    /// macOS' VocabularyList.
    /// </summary>
    private void VocabularyEditor()
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_addTerm, _addTerm.PlaceholderText);
        _addTerm.VerticalAlignment = VerticalAlignment.Center;
        // A bare box on the field's fill, so the fill is the field: no fill, edge or accent line of its own.
        _addTerm.MinHeight = 0;
        _addTerm.Padding = new Thickness(0, Space.XS, 0, Space.XS);
        _addTerm.BorderThickness = new Thickness(0);
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        foreach (var key in new[]
        {
            "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
            "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused",
        })
        {
            _addTerm.Resources[key] = clear;
        }
        var plus = Ui.Icon(Glyphs.Add, IconSize.Small, Sheet.SecondaryBrush);
        plus.VerticalAlignment = VerticalAlignment.Center;
        var inside = new Grid { ColumnSpacing = Space.S, VerticalAlignment = VerticalAlignment.Center };
        inside.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inside.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inside.Children.Add(plus);
        Grid.SetColumn(_addTerm, 1);
        inside.Children.Add(_addTerm);
        _addField.MinHeight = Sheet.ControlHeight;
        _addField.CornerRadius = new CornerRadius(Sheet.ControlRadius);
        _addField.Background = Sheet.ControlFillBrush;
        _addField.BorderThickness = new Thickness(1);
        _addField.BorderBrush = clear;
        _addField.Padding = new Thickness(Space.M, 0, Space.M, 0);
        _addField.Child = inside;
        // The accent's edge while it has the focus, none at rest.
        _addTerm.GotFocus += (_, _) => _addField.BorderBrush = Brand.Brush(Sheet.Accent, Brand.ThemeOf(_addField), 0.6);
        _addTerm.LostFocus += (_, _) => _addField.BorderBrush = clear;
        _addTerm.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape && _addTerm.Text.Length > 0)
            {
                e.Handled = true;
                _addTerm.Text = "";
            }
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            AddTyped(_addTerm.Text);
        };
        // Typing a separator ends the term, as a chip field does.
        _addTerm.TextChanged += (_, _) =>
        {
            if (_addTerm.Text.IndexOfAny(TermSeparators) >= 0) AddTyped(_addTerm.Text);
            // WO-51: what's typed finds the words like it (as macOS).
            else FilterTerms();
        };
        // A one-line box would keep only a pasted list's first line: take the clipboard's text whole.
        _addTerm.Paste += async (_, e) =>
        {
            e.Handled = true;
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (!content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) return;
            var pasted = await content.GetTextAsync();
            var start = Math.Min(_addTerm.SelectionStart, _addTerm.Text.Length);
            var length = Math.Min(_addTerm.SelectionLength, _addTerm.Text.Length - start);
            var combined = _addTerm.Text.Remove(start, length).Insert(start, pasted);
            if (combined.IndexOfAny(TermSeparators) >= 0)
            {
                AddTyped(combined);
            }
            else
            {
                _addTerm.Text = combined;
                _addTerm.SelectionStart = start + pasted.Length;
            }
        };
        _vocabularyMessage.Visibility = Visibility.Collapsed;
        _segments.Margin = new Thickness(0, Space.XS, 0, 0);
        // The first row: a sheet row's padding and height, the field across it.
        _addRow = new StackPanel
        {
            Spacing = Space.XS,
            Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding), // spacing-exempt: the sheet's 5
            MinHeight = Sheet.RowMinHeight,
            Children = { _addField, _vocabularyMessage, _segments },
        };
    }

    /// <summary>Where a typed or pasted list is split: the vocabulary's own separators plus the ideographic comma.</summary>
    private static readonly char[] TermSeparators = [',', '，', '、', '\n', '\r'];

    /// <summary>The terms in what was typed or pasted.</summary>
    private static List<string> TermsIn(string text) =>
        text.Split(TermSeparators).Select(term => term.Trim(' ', '\t')).Where(term => term.Length > 0).ToList();

    /// <summary>Adds what's in the field, and shows every word again, so the ones just added are in sight.</summary>
    private void AddTyped(string text)
    {
        var terms = TermsIn(text);
        _addTerm.Text = "";
        if (terms.Count == 0) return;
        _filter = WordFilter.All;
        AddTerms(terms);
    }

    /// <summary>Adds what was typed, or a learned word the vocabulary lost (Add back).</summary>
    private void AddTerms(List<string> terms)
    {
        _undo.Edited();
        var plan = _settings.ImportVocabulary(terms);
        // What couldn't go in is said under the field.
        var leftOut = plan with { Added = [], Known = 0 };
        _vocabularyMessage.Text = plan.TooLong + plan.OverLimit + plan.SameHeard > 0 ? ImportSummary(leftOut) : "";
        _vocabularyMessage.Visibility = _vocabularyMessage.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderTerms();
    }

    /// <summary>
    /// Removes the word from wherever it's kept (WO-179), with Undo in the list's foot (WO-68), which puts all of it back.
    /// The focus goes to the ✕ of the row that takes its place (WO-83).
    /// </summary>
    private void RemoveTerm(WordList.Row row, Control pressed)
    {
        var refocus = new Refocus(VocabularyUndoList, _shownTerms.IndexOf(row.Id), null, UndoFoot.HowFocused(pressed));
        if (_settings.RemoveWord(row) is not { } removal) return;
        _refocus = refocus;
        _vocabularyMessage.Visibility = Visibility.Collapsed;
        RenderTerms();
        // Only the data: the Undo may come from this page opened again later (WO-78), which redraws in OnUndone.
        var settings = _settings;
        _undo.Offer(UndoNotes.Removed(removal.Term), VocabularyUndoList, () => settings.RestoreWord(removal), row.Id);
    }

    /// <summary>
    /// The focus after a redraw of the words, if a removal or an Undo asked for it (WO-83), on a row that may not be made yet:
    /// the ✕ of the row now at the removed one's place (the last one's, past the end), or of the row an Undo brought back; the
    /// field when none is left.
    /// </summary>
    private void RefocusTerm()
    {
        if (_refocus is not { List: VocabularyUndoList } request) return;
        _refocus = null;
        if (request.Star && StarAt(request.Index) is { } starred)
        {
            _terms.Make(starred);
            UndoFoot.FocusWhenReady(_termStars.GetValueOrDefault(starred), request.How);
            return;
        }
        var id = request.Key ?? (_shownTerms.Count == 0 ? null : _shownTerms[Math.Clamp(request.Index, 0, _shownTerms.Count - 1)]);
        if (id != null) _terms.Make(id);
        UndoFoot.FocusWhenReady(id == null ? _addTerm : _termRemoves.GetValueOrDefault(id), request.How);
    }

    /// <summary>The word whose star takes the focus once one at <paramref name="place"/> was put on or taken off (WO-200).</summary>
    private string? StarAt(int place)
    {
        var inSight = _shownTerms.ToHashSet(StringComparer.Ordinal);
        return WordList.StarAt(place, _words.Where(row => inSight.Contains(row.Id)).ToList(), _words.Count(row => row.IsStarred) < WordList.StarLimit)?.Id;
    }

    private string TermsSignature() =>
        string.Join("\n", _settings.VocabularyList) + "\n\n" + string.Join("\n", _settings.StarredWords) + "\n\n"
        + string.Join("\n", _settings.LearnedTerms.Select(t => $"{t.Term}\t{string.Join("\t", t.HeardAs)}\t{t.Date.ToUnixTimeMilliseconds()}"));

    /// <summary>
    /// An Undo of the page's ran (WO-78), here or on this page as it was before it was left and opened again: the list it
    /// went back into is drawn again.
    /// </summary>
    private void OnUndone(string list)
    {
        // The focus goes to the row brought back (WO-83).
        if (_undo.LastUndoneKey is { } key) _refocus = new Refocus(list, 0, key, UndoFoot.HowFocused(null, XamlRoot));
        switch (list)
        {
            case VocabularyUndoList: RenderTerms(); break;
            case SnippetsList: RenderSnippets(); break;
        }
    }

    /// <summary>
    /// The words as they are now (<see cref="WordList.Rows"/>): a row for each in the segment chosen, newest first, the
    /// segments' counts and how many terms the vocabulary holds. The field keeps what's typed in it.
    /// </summary>
    private void RenderTerms()
    {
        if (_countRow == null) return;
        var vocabulary = _settings.VocabularyList;
        _drawnTerms = TermsSignature();
        _words = WordList.Rows(vocabulary, _settings.LearnedTerms, _settings.StarredWords);
        // The number the segment All says (WO-190: the vocabulary's own count left out a learned word it doesn't hold).
        var (count, notInUse) = WordList.Count(_words);
        _countRow.Title = TermCount(count);
        // With no words at all, what will stand here (WO-210).
        _countRow.Subtitle = count == 0 ? L("你添加的词，以及从你的修改里学到的词，都会列在这里。", "The words you add, and those learned from your corrections, are listed here.")
            : notInUse == 0 ? null : L($"{notInUse} 个没有在用", $"{notInUse} not in use");
        _export.IsEnabled = vocabulary.Count > 0;
        if (_words.Count >= WordList.SegmentsFrom)
        {
            var filters = Enum.GetValues<WordFilter>();
            _segments.Child = new SegmentedChoice(filters.Select(FilterLabel).ToList(), Array.IndexOf(filters, _filter), L("显示哪些词", "Words shown"))
            {
                SelectionChanged = index =>
                {
                    _filter = filters[index];
                    // The rows are there: the segment only says which show.
                    FilterTerms();
                },
            };
            _segments.Visibility = Visibility.Visible;
        }
        else
        {
            _filter = WordFilter.All;
            _segments.Child = null;
            _segments.Visibility = Visibility.Collapsed;
        }
        DrawTerms();
        RefocusTerm();
    }

    /// <summary>
    /// The rows of every segment, those of the one chosen that are like what's typed shown. A row whose word is as it was
    /// stays; the others are made as they come near what can be seen (<see cref="BoundedList.Set"/>, WO-190).
    /// </summary>
    private void DrawTerms()
    {
        var pairs = _settings.VocabularyReplacements
            .Select(pair => (pair.Heard.ToLowerInvariant(), pair.Corrected.ToLowerInvariant()))
            .ToHashSet();
        var hasStarRoom = _words.Count(row => row.IsStarred) < WordList.StarLimit;
        // What a learned word's row offers to replace depends on the pairs that write it.
        var replaced = pairs.ToLookup(pair => pair.Item2, pair => pair.Item1);
        _terms.Set(_words.Select(row => new BoundedList.LazyRow(
            row.Id,
            string.Join("\n", [row.Term, row.Replaces ?? "", TermLine(row) ?? "", row.IsMissing ? "missing" : "",
                               row.IsStarred ? "starred" : hasStarRoom ? "" : "no star left",
                               .. row.Learned == null ? [] : replaced[row.Term.ToLowerInvariant()]]),
            row.Replaces == null && row.Learned == null ? Sheet.RowMinHeight : TermHeightWithLine,
            () => TermRow(row, pairs, hasStarRoom))).ToList());
        FilterTerms();
    }

    /// <summary>About how tall a word's row is with a line under the word, until it's made.</summary>
    private const double TermHeightWithLine = 52;

    /// <summary>Shows the rows like what's typed, or says that there are none and what Enter does then. All a keystroke does: one search of the words, and which rows show.</summary>
    private void FilterTerms()
    {
        var query = WordList.Query(_addTerm.Text);
        _shownTerms = WordList.Shown(_words, _filter, query).Select(row => row.Id).ToList();
        _terms.Show(_shownTerms.ToHashSet(StringComparer.Ordinal));
        var any = _shownTerms.Count > 0;
        // Without a row the list leaves no line of its own behind.
        _terms.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        _nothing.Text = any ? "" : query.Length == 0 ? L("这里还没有词", "No words here yet")
            : WordList.Shown(_words, WordFilter.All, query).Count > 0 ? L("这里没有匹配的词", "No match here")
            : L($"没有匹配的词。按回车添加“{query}”", $"No match. Enter adds “{query}”");
        // Nothing with no words at all: the count under the list says so.
        _nothingRow.Visibility = any || (query.Length == 0 && _words.Count == 0) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// What a keystroke that leaves <paramref name="text"/> in the field does, all of it at once, for UIMeasure: WinUI says
    /// that the text changed only later (and then finds nothing left to do).
    /// </summary>
    internal void Type(string text)
    {
        _addTerm.Text = text;
        FilterTerms();
        UpdateLayout();
    }

    /// <summary>A segment: "Learned 14".</summary>
    private string FilterLabel(WordFilter filter)
    {
        var name = filter switch
        {
            WordFilter.Learned => L("学到的", "Learned"),
            WordFilter.Replacements => L("替换", "Replacements"),
            _ => L("全部", "All"),
        };
        return name + " " + UsageFormat.Count(_words.Count(row => filter.Keeps(row)));
    }

    /// <summary>A chip's height (round 9 §4.6): the clean-up examples' and a snippet's trigger; as macOS.</summary>
    private const double ChipHeight = 28;

    /// <summary>The count's title: how many terms the vocabulary holds.</summary>
    private static string TermCount(int count) => count switch
    {
        0 => L("还没有词", "No terms yet"),
        1 => L("1 个词", "1 term"),
        _ => L($"{count} 个词", $"{count} terms"),
    };

    /// <summary>
    /// A word as a sheet's row (WO-179, as macOS' WordRow): the word, under it what it replaces (WO-60) and when and from
    /// what it was learned, and at its end the offer to always replace a misheard form, Add back for a learned word the
    /// vocabulary lost, and ✕, the page's one <see cref="RemoveButton"/>. Every row starts with the star of a word to always
    /// get right (WO-196, WO-200; <see cref="Star"/>), so all words stand on one edge; the row's menu (the menu key's too) has it as well.
    /// </summary>
    private Grid TermRow(WordList.Row row, HashSet<(string, string)> pairs, bool hasStarRoom)
    {
        var name = new VocabularyEntry(row.Replaces, row.Term).Text;
        var remove = RemoveButton(L($"移除 {name}", $"Remove {name}"),
                                  row.Learned == null ? null : L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"));
        remove.Click += (_, _) => RemoveTerm(row, remove);
        _termRemoves[row.Id] = remove;
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S };
        if (Proposal(row, pairs) is { } proposal)
        {
            var label = L($"以后总把“{proposal.Heard}”换成 {proposal.Corrected}", $"Always replace “{proposal.Heard}” with {proposal.Corrected}");
            var replace = IconButton(Glyphs.ArrowRight, label);
            ToolTipService.SetToolTip(replace, label);
            replace.Click += (_, _) =>
            {
                _undo.Edited();
                _settings.AddReplacement(proposal.Heard, proposal.Corrected);
                RenderTerms();
            };
            trailing.Children.Add(replace);
        }
        if (row.IsMissing)
        {
            var back = new Button { Content = L("加回", "Add back"), VerticalAlignment = VerticalAlignment.Center };
            back.Click += (_, _) =>
            {
                // The focus stays on the word's row, which has no Add back any more.
                _refocus = new Refocus(VocabularyUndoList, 0, row.Id, UndoFoot.HowFocused(back));
                AddTerms([row.Term]);
            };
            trailing.Children.Add(back);
        }
        trailing.Children.Add(remove);
        var card = new CardRow { Title = row.Term, Subtitle = TermLine(row), Trailing = trailing };
        // A background, so that a right-click anywhere on the row opens its menu.
        var head = new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(IconSize.Medium) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
        };
        Grid.SetColumn(card, 1);
        // Not for a word the vocabulary doesn't hold, which the models aren't told: its column stays empty.
        _termStars.Remove(row.Id);
        if (!row.IsMissing)
        {
            var star = Star(row, name, head, WordList.CanStar(row, hasStarRoom));
            // The star centres on the word and its line, as a mode's glyph does.
            card.SizeChanged += (_, _) => ShortcutPage.CentreGlyph(star, card);
            head.Children.Add(star);
            head.ContextFlyout = StarMenu(row, hasStarRoom);
        }
        head.Children.Add(card);
        return head;
    }

    /// <summary>A star is its glyph alone, on or off (WO-200): the toggle's fills and edges are clear, for all of the list's.</summary>
    private static ResourceDictionary StarResources()
    {
        var resources = new ResourceDictionary();
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        foreach (var part in new[] { "Background", "BorderBrush" })
        {
            foreach (var state in new[] { "", "PointerOver", "Pressed", "Disabled", "Checked", "CheckedPointerOver", "CheckedPressed", "CheckedDisabled" })
                resources["ToggleButton" + part + state] = clear;
        }
        return resources;
    }

    /// <summary>"Always get “Mira” right": the star's name, and a kept version's of it.</summary>
    internal static string StarName(string word) => L($"总要写对“{word}”", $"Always get “{word}” right");

    /// <summary>
    /// A word's star (WO-196, WO-200), a toggle for the pointer, the keyboard and a screen reader: filled while it's on, an
    /// outline while the pointer is over its row (<paramref name="head"/>) or the keyboard on it, otherwise out of sight and
    /// there all the same. Off, with the reason in its tooltip, once every star is taken.
    /// </summary>
    private Grid Star(WordList.Row row, string name, Grid head, bool isEnabled)
    {
        var glyph = Ui.Icon(Glyphs.Star, IconSize.Regular,
                            row.IsStarred ? Brand.Theme("SheetAccentBrush", "AccentTextFillColorPrimaryBrush") : Sheet.SecondaryBrush,
                            filled: row.IsStarred);
        var star = new ToggleButton
        {
            Content = glyph,
            IsChecked = row.IsStarred,
            IsEnabled = isEnabled,
            // The glyph stands at the text's edge, not its padding.
            Padding = new Thickness(0, Space.XS, 0, Space.XS),
            MinWidth = 0,
            MinHeight = 0,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(star, StarName(name));
        // A button that's off shows no tooltip: its place does.
        var slot = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { star } };
        if (isEnabled)
        {
            ToolTipService.SetToolTip(star, row.IsStarred ? L("总要写对这个词：已开启。点一下关闭", "Always get this right: on. Click to turn it off")
                                                          : L("总要写对这个词", "Always get this right"));
        }
        else
        {
            ToolTipService.SetToolTip(slot, NoStarLeft);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(star, NoStarLeft);
        }

        var over = false;
        void Show()
        {
            var shows = row.IsStarred || over || star.FocusState == FocusState.Keyboard || UISnapshots.FocusedStar == row.Id;
            glyph.Opacity = !shows ? 0 : isEnabled ? 1 : 0.4;
        }
        head.PointerEntered += (_, _) =>
        {
            over = true;
            Show();
        };
        head.PointerExited += (_, _) =>
        {
            over = false;
            Show();
        };
        star.GotFocus += (_, _) => Show();
        star.LostFocus += (_, _) => Show();
        Show();
        // Checked and Unchecked, which a screen reader's toggle raises too; the rows are drawn again once the button is done.
        void Toggled(object sender, RoutedEventArgs e) => DispatcherQueue.TryEnqueue(() => StarTerm(row, !row.IsStarred, star));
        star.Checked += Toggled;
        star.Unchecked += Toggled;
        _termStars[row.Id] = star;
        return slot;
    }

    /// <summary>Why a star can't be put on, in its tooltip and in the row's menu.</summary>
    private static string NoStarLeft => L($"最多 {WordList.StarLimit} 个词，先去掉一个的星标", $"{WordList.StarLimit} words at most: take a star off one first");

    /// <summary>The row's menu: Always get this right, checked while the word has its star.</summary>
    private MenuFlyout StarMenu(WordList.Row row, bool hasStarRoom)
    {
        // A star can always be taken off, and put on while there's room.
        var item = new ToggleMenuFlyoutItem
        {
            Text = L("总要写对这个词", "Always get this right"), IsChecked = row.IsStarred, IsEnabled = WordList.CanStar(row, hasStarRoom),
        };
        item.Click += (_, _) => StarTerm(row, !row.IsStarred, null);
        var menu = new MenuFlyout { Items = { item } };
        if (!item.IsEnabled)
        {
            menu.Items.Add(new MenuFlyoutItem
            {
                Text = NoStarLeft,
                IsEnabled = false,
            });
        }
        return menu;
    }

    /// <summary>
    /// Puts a word's star on or takes it off. The word goes to its new place and the list stays scrolled as it is; so does
    /// the focus, on the star of the row that's now at that place (<see cref="WordList.StarAt"/>), not away with the word.
    /// </summary>
    private void StarTerm(WordList.Row row, bool on, Control? pressed)
    {
        _refocus = new Refocus(VocabularyUndoList, _shownTerms.IndexOf(row.Id), null, UndoFoot.HowFocused(pressed, XamlRoot), Star: true);
        _undo.Edited();
        _settings.Star(row, on);
        RenderTerms();
    }

    /// <summary>"replaces “TypeList”", "learned Dec 10 · heard as “storybook one”"; null for a word the user added.</summary>
    private static string? TermLine(WordList.Row row)
    {
        var parts = new List<string>();
        if (row.Replaces is { } replaces) parts.Add(L($"替换“{replaces}”", $"replaces “{replaces}”"));
        if (row.Learned is { } learned)
        {
            var day = Day(learned.Date);
            parts.Add(row.IsMissing ? L("不在词汇表里", "not in the vocabulary") : L($"{day}学到", $"learned {day}"));
            if (learned.HeardAs.Count > 0)
                parts.Add(L("听成了 ", "heard as ") + string.Join(L("、", ", "), learned.HeardAs.Select(heard => $"“{heard}”")));
        }
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>"Dec 10", with the year when it isn't this one's.</summary>
    private static string Day(DateTimeOffset date)
    {
        var culture = Formatting.DateCulture;
        var local = date.ToLocalTime();
        return local.Year == DateTime.Today.Year
            ? local.ToString(culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal), culture)
            : local.ToString("d", culture);
    }

    /// <summary>
    /// The newest of a learned word's misheard forms that could always be replaced by it (WO-60), unless the vocabulary
    /// already has that pair (<paramref name="pairs"/>).
    /// </summary>
    private static Correction? Proposal(WordList.Row row, HashSet<(string, string)> pairs) =>
        row.Learned is not { } learned || row.IsMissing ? null
            : Enumerable.Reverse(learned.HeardAs)
                .Select(heard => CorrectionLearner.ProposedPair(heard, learned.Term, OpenTypeless.Native.SpellChecker.IsCommonWord))
                .FirstOrDefault(pair => pair != null && !pairs.Contains((pair.Heard.ToLowerInvariant(), pair.Corrected.ToLowerInvariant())));

    // MARK: Import and export

    private StackPanel TransferButtons()
    {
        // A menu, as Export's: a word list, or what another dictation app exported (WO-62).
        var import = new DropDownButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.XS,
                // A tray-in arrow, as macOS' square.and.arrow.down (round-9b judge: Glyphs.Import read as a Tab key).
                Children = { Ui.Icon(Glyphs.Download, IconSize.Regular), Ui.Text(L("导入", "Import"), TextRole.Body) },
            },
        };
        ToolTipService.SetToolTip(import, L("从词表文件，或 Wispr Flow、VoiceInk、Aqua Voice 导出的文件添加词汇和快捷短语。保存前会先列出哪些是新的、哪些已经有了、哪些没有导入。Typeless 没有导出功能：为它准备的词表 CSV 可以当作词表文件导入。",
                                            "Add terms and snippets from a word list, or from what Wispr Flow, VoiceInk or Aqua Voice export. Before anything is saved, you see what's new, what you already have and what's left out. Typeless has no export: a word-list CSV made for it imports as a word list."));
        var wordList = new MenuFlyoutItem { Text = L("词表（CSV 或文本）…", "Word list (CSV or text)…") };
        wordList.Click += async (_, _) => await ImportVocabulary();
        var importMenu = new MenuFlyout { Items = { wordList, new MenuFlyoutSeparator() } };
        foreach (var source in Enum.GetValues<AppImport.Source>())
        {
            var name = AppImport.Name(source);
            var fromApp = new MenuFlyoutItem { Text = L($"从 {name} 导入…", $"From {name}…") };
            fromApp.Click += async (_, _) => await ImportFromApp(source);
            importMenu.Items.Add(fromApp);
        }
        import.Flyout = importMenu;

        var asCsv = new MenuFlyoutItem { Text = L("CSV（含学到的误听写法）…", "CSV (with how learned terms were misheard)…") };
        asCsv.Click += async (_, _) => await ExportVocabulary(csv: true);
        var asText = new MenuFlyoutItem { Text = L("纯文本（每行一个词）…", "Plain text (one term per line)…") };
        asText.Click += async (_, _) => await ExportVocabulary(csv: false);
        _export.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { _exportIcon, _exportLabel } };
        _export.Flyout = new MenuFlyout { Items = { asCsv, asText } };
        _export.IsEnabled = _settings.VocabularyList.Count > 0;

        // At the end of the vocabulary's first row.
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { import, _export } };
    }

    /// <summary>Reads the file, then asks before adding what's new to the vocabulary.</summary>
    private async Task ImportVocabulary()
    {
        var path = await Exports.ChooseFile(this, _window.Hwnd, VocabularyTransfer.ImportExtensions);
        if (path == null) return;
        var (terms, failure) = await Exports.ReadVocabulary(path);
        if (terms == null)
        {
            await Exports.ShowDialog(XamlRoot, L("无法导入", "Couldn't import"), failure ?? "");
            return;
        }
        if (terms.Count == 0)
        {
            await Exports.ShowDialog(XamlRoot, L("文件里没有词", "No terms in this file"),
                                     L("每行一个词，或用逗号分隔；CSV 文件取第一列。",
                                       "Put one term per line or separate them with commas; from a CSV file, the first column is used."));
            return;
        }
        var plan = VocabularyTransfer.Plan(terms, _settings.VocabularyList);
        if (plan.Added.Count == 0)
        {
            // Nothing to add, but importing still means the user wants these terms (see AppSettings.ImportVocabulary).
            _settings.ImportVocabulary(terms);
            var message = plan.TooLong + plan.OverLimit + plan.SameHeard > 0 ? ImportSummary(plan)
                : plan.Known == 1 ? L("文件里的词已经在词汇表里了。", "The term in the file is already in your vocabulary.")
                : L($"文件里的 {plan.Known} 个词都已经在词汇表里了。", $"All {plan.Known} terms in the file are already in your vocabulary.");
            await Exports.ShowDialog(XamlRoot, L("没有新词可导入", "Nothing new to import"), message);
            return;
        }
        var count = plan.Added.Count;
        var title = count == 1 ? L("导入 1 个新词？", "Import 1 new term?") : L($"导入 {count} 个新词？", $"Import {count} new terms?");
        if (await Exports.ShowDialog(XamlRoot, title, ImportSummary(plan), primary: L("导入", "Import"))) _settings.ImportVocabulary(terms);
    }

    /// <summary>
    /// Reads another app's export (WO-62), then shows what it adds to the vocabulary and the snippets, what's already
    /// there and what's left out, and saves only when the user says Import. The same as macOS' importFromApp.
    /// </summary>
    private async Task ImportFromApp(AppImport.Source source)
    {
        var path = await Exports.ChooseFile(this, _window.Hwnd, AppImport.Extensions(source));
        if (path == null) return;
        var (file, failure) = await Exports.ReadAppImport(path, source);
        if (file == null)
        {
            await Exports.ShowDialog(XamlRoot, L("无法导入", "Couldn't import"), failure ?? "");
            return;
        }
        if (file.IsEmpty)
        {
            await Exports.ShowDialog(XamlRoot, L("文件里没有可导入的内容", "Nothing to import in this file"), Exports.AppImportHint(source));
            return;
        }
        var terms = VocabularyTransfer.Plan(file.Entries, _settings.VocabularyList);
        var snippets = AppImport.PlanSnippets(file.Snippets, _settings.Snippets);
        var summary = AppImportSummary(file, terms, snippets);
        if (terms.Added.Count == 0 && snippets.Added.Count == 0)
        {
            // Nothing to add, but importing still means the user wants these terms (see AppSettings.ImportVocabulary).
            if (file.Entries.Count > 0) _settings.ImportVocabulary(file.Entries);
            await Exports.ShowDialog(XamlRoot, L("没有新词可导入", "Nothing new to import"), summary);
            return;
        }
        var name = AppImport.Name(source);
        if (!await Exports.ShowDialog(XamlRoot, L($"从 {name} 导入？", $"Import from {name}?"), summary, primary: L("导入", "Import"))) return;
        if (file.Entries.Count > 0) _settings.ImportVocabulary(file.Entries);
        if (file.Snippets.Count > 0)
        {
            _settings.ImportSnippets(file.Snippets);
            RenderSnippets();
        }
    }

    /// <summary>
    /// The preview of another app's export: the new terms (the first few) and what's left out of the vocabulary, the new
    /// snippets and what's left out of them, and the entries the file held that couldn't be taken. As macOS' appImportSummary.
    /// </summary>
    private static string AppImportSummary(AppImport.File file, VocabularyTransfer.ImportPlan terms, AppImport.SnippetPlan snippets)
    {
        var parts = new List<string>();
        if (file.Entries.Count > 0)
        {
            parts.Add(L($"词汇表：{terms.Added.Count} 个新词条", $"Vocabulary: {terms.Added.Count} new"));
            if (ImportSummary(terms) is { Length: > 0 } vocabulary) parts.Add(vocabulary);
        }
        if (file.Snippets.Count > 0)
        {
            parts.Add(L($"快捷短语：{snippets.Added.Count} 个新的", $"Snippets: {snippets.Added.Count} new"));
            if (snippets.Added.Count > 0)
            {
                parts.Add(string.Join(L("、", ", "), snippets.Added.Take(10).Select(s => "“" + s.Trigger + "”")) + (snippets.Added.Count > 10 ? "…" : ""));
            }
            if (snippets.Known > 0) parts.Add(L($"已经有的快捷短语：{snippets.Known}", $"Already in your snippets: {snippets.Known}"));
            if (snippets.Conflicting > 0)
            {
                parts.Add(L($"触发词和你已有的快捷短语相同，保留你的，没有导入：{snippets.Conflicting}",
                            $"Left out, a snippet of yours has the same trigger (yours is kept): {snippets.Conflicting}"));
            }
            if (snippets.TooLong > 0)
            {
                const int trigger = SnippetExpander.MaxTriggerLength, text = SnippetExpander.MaxExpansionLength;
                parts.Add(L($"触发词超过 {trigger} 个字符或内容超过 {text} 个字符，没有导入：{snippets.TooLong}",
                            $"Left out, a trigger over {trigger} or a text over {text} characters: {snippets.TooLong}"));
            }
        }
        if (file.Unusable > 0)
        {
            parts.Add(L($"含逗号、换行或箭头，词汇表放不下，没有导入：{file.Unusable}",
                        $"Left out, holding a comma, line break or arrow, which the vocabulary can't keep: {file.Unusable}"));
        }
        if (file.Unreadable > 0) parts.Add(L($"无法读取，没有导入：{file.Unreadable}", $"Left out, couldn't be read: {file.Unreadable}"));
        return string.Join("\n\n", parts);
    }

    /// <summary>The first few new terms, what's left out and why, and how many of the file's terms are already in the vocabulary.</summary>
    private static string ImportSummary(VocabularyTransfer.ImportPlan plan)
    {
        var parts = new List<string>();
        if (plan.Added.Count > 0) parts.Add(string.Join(L("、", ", "), plan.Added.Take(10)) + (plan.Added.Count > 10 ? "…" : ""));
        const int length = VocabularyTransfer.MaxTermLength, limit = VocabularyTransfer.MaxTerms;
        if (plan.TooLong == 1)
        {
            parts.Add(L($"有 1 个条目超过 {length} 个字符，没有导入。", $"1 entry longer than {length} characters is left out."));
        }
        else if (plan.TooLong > 1)
        {
            parts.Add(L($"有 {plan.TooLong} 个条目超过 {length} 个字符，没有导入。", $"{plan.TooLong} entries longer than {length} characters are left out."));
        }
        if (plan.OverLimit == 1)
        {
            parts.Add(L($"词汇表最多 {limit} 个词，另有 1 个没有导入。", $"The vocabulary holds up to {limit} terms, so 1 more is left out."));
        }
        else if (plan.OverLimit > 1)
        {
            parts.Add(L($"词汇表最多 {limit} 个词，另有 {plan.OverLimit} 个没有导入。", $"The vocabulary holds up to {limit} terms, so {plan.OverLimit} more are left out."));
        }
        if (plan.SameHeard > 0)
        {
            parts.Add(L($"同一个听到的说法已经有纠正，保留你的，没有导入：{plan.SameHeard}",
                        $"Left out, the same heard form is already corrected (yours is kept): {plan.SameHeard}"));
        }
        if (plan.Known == 1)
        {
            parts.Add(L("另有 1 个已经在词汇表里。", "1 more is already in your vocabulary."));
        }
        else if (plan.Known > 1)
        {
            parts.Add(L($"另有 {plan.Known} 个已经在词汇表里。", $"{plan.Known} more are already in your vocabulary."));
        }
        return string.Join("\n\n", parts);
    }

    private async Task ExportVocabulary(bool csv)
    {
        var terms = _settings.VocabularyForExport;
        var saved = await Exports.Save(this, _window.Hwnd, L("OpenTypeless 词汇表", "OpenTypeless Vocabulary"),
                                       csv ? "CSV (UTF-8)" : L("纯文本", "Plain text"), csv ? "csv" : "txt",
                                       () => VocabularyTransfer.Data(terms, csv), L("导出失败", "Couldn't export"));
        if (!saved) return;
        _exportLabel.Text = L("已导出", "Exported");
        Ui.SetGlyph(_exportIcon, Glyphs.CheckMark);
        await Task.Delay(1500);
        _exportLabel.Text = L("导出", "Export");
        Ui.SetGlyph(_exportIcon, Glyphs.Upload);
    }

    /// <summary>The first of the two ways spelling is picked up besides the list (WO-179: the card's last rows; a Spelling section before).</summary>
    private CardRow CursorContextRow()
    {
        var context = new ToggleSwitch { IsOn = _settings.UseCursorContext, OnContent = "", OffContent = "", MinWidth = 0 };
        context.Toggled += (_, _) => _settings.UseCursorContext = context.IsOn;
        return new CardRow
        {
            Glyph = Glyphs.ScanText, Title = L("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"),
            Help = L("开始录音时，读取你正在输入的文本框里光标前后最多 1500 个字符，连同转写一起发给文字整理模型，只用来把你说到的名字和术语拼成那里的写法，不会把其中的内容抄进你的文字。密码框永远不会读取，这些文字也不会保存在历史记录里。",
                     "When recording starts, up to 1,500 characters around your cursor in the field you're dictating into are read and sent with the transcript to your clean-up models, only so that the names and terms you say are spelled the way they appear there. Nothing from it is copied into your text. Password fields are never read, and the text isn't kept in History."),
            Trailing = context,
        };
    }

    /// <summary>The second: corrections made after a paste.</summary>
    private CardRow LearnRow()
    {
        var toggle = new ToggleSwitch { IsOn = _settings.LearnFromEdits, OnContent = "", OffContent = "", MinWidth = 0 };
        toggle.Toggled += (_, _) => _settings.LearnFromEdits = toggle.IsOn;
        return new CardRow
        {
            Glyph = Glyphs.Lightbulb, Title = L("从我的修改中学习", "Learn from my corrections"),
            Help = L("粘贴后如果你改了某个识别错的词（比如把 TypeList 改成 Typeless），离开输入框或发送后会自动把它加进词汇表。能读取的输入框直接比较前后内容；读不到的会跟随你粘贴后的按键，但用中文、日文、韩文输入法打的字跟随不了。只学发音相近的改动，不学改写、改数字和普通词替换。一切都在本机完成。",
                     "If you fix a misrecognised word after pasting (say TypeList → Typeless), it's added to the vocabulary once you leave the field or send. Where the field can be read, its text is compared; where it can't, the keys you press after the paste are followed, though not text typed with a Chinese, Japanese or Korean input method. Only sound-alike fixes are learned, never rewrites, changed numbers or ordinary word swaps. All of it stays on this PC."),
            Trailing = toggle,
        };
    }

    // MARK: Clean-up strength

    /// <summary>
    /// Where the strengths were until WO-194: the one chosen, on a button that opens them on Dictate's page, which comes back
    /// here. As macOS' <c>strengthSection</c>.
    /// </summary>
    private void ShowStrength()
    {
        var title = UiLines.StrengthTitle;
        _strengthRow.Title = title;
        _strengthRow.Trailing = ModePage.SetElsewhere(title, _settings.PolishStrength.DisplayName(), UiLines.StrengthHome,
            () => _window.Land(UiLines.StrengthAnchor, returningTo: new SettingsAnchor(SettingsPage.Style, UiLines.AiCleanUp, title)));
    }

    private readonly CardRow _strengthRow = new();

    // MARK: Snippets

    /// <summary>
    /// The snippets: a first row with how many there are and Add Snippet, then a row for each, opening into an editor in
    /// place, and a new one's editor at the end (WO-34), as on macOS.
    /// </summary>
    private void RenderSnippets()
    {
        _snippets.Body.Clear();
        var snippets = _settings.Snippets;
        var addingNew = _editing is { } open && snippets.All(s => s.Id != open.Id);
        var add = new Button { Content = L("添加快捷短语", "Add snippet"), IsEnabled = !addingNew };
        _snippetRemoves.Clear();
        _snippetRows.Clear();
        add.Click += (_, _) =>
        {
            _undo.Edited();
            Edit(new Snippet());
        };
        _snippets.Body.Add(new CardRow
        {
            Glyph = Glyphs.TextExpand, Title = SnippetCount(snippets.Count),
            Subtitle = snippets.Count == 0 ? L("例如：说「我的邮箱」，插入 name@example.com", "For example, say “my email” to insert name@example.com") : null,
            Trailing = add,
        });
        // WO-51: the snippets in a list that scrolls inside the panel past a few rows, with room for one open editor and a
        // search field over it once there are enough (as macOS).
        var list = new BoundedList(L("搜索快捷短语", "Search snippets"), BoundedList.TallMaxHeight);
        // WO-208: a long list's rows are made as they come near what can be seen, as the words' are.
        var lazily = snippets.Count > BoundedList.LazyFrom;
        foreach (var snippet in snippets)
        {
            var key = $"{snippet.Trigger} {snippet.Expansion}";
            if (_editing?.Id == snippet.Id)
            {
                // An editor is a panel of its own, not a row: the section's line above it starts at the rows' inset.
                var editor = SnippetEditor(snippet, snippets);
                list.Add(editor, key);
                list.Reveal(editor);
                continue;
            }
            _snippetRows.Add(snippet.Id);
            if (lazily) list.Add(new BoundedList.LazyRow(snippet.Id, "", Sheet.RowMinHeight, () => SnippetRow(snippet)), key);
            else list.Add(SnippetRow(snippet), key);
        }
        _snippets.Body.Add(list);
        _snippets.Body.Add(_snippetsFoot);
        if (addingNew && _editing is { } editing) _snippets.Body.Add(SnippetEditor(editing, snippets));
        RefocusSnippet(list, add);
    }

    /// <summary>
    /// The focus after a redraw of the snippets, if a removal or an Undo asked for it (WO-83): the ✕ of the row now at the
    /// removed one's place (the last one's, past the end), or of the row an Undo brought back; Add snippet when none is left.
    /// </summary>
    private void RefocusSnippet(BoundedList list, Control add)
    {
        if (_refocus is not { List: SnippetsList } request) return;
        _refocus = null;
        var id = request.Key ?? (_snippetRows.Count == 0 ? null : _snippetRows[Math.Clamp(request.Index, 0, _snippetRows.Count - 1)]);
        // The row may not be made yet.
        if (id != null) list.Make(id);
        UndoFoot.FocusWhenReady(id == null ? add : _snippetRemoves.GetValueOrDefault(id), request.How);
    }

    /// <summary>The first row's title.</summary>
    private static string SnippetCount(int count) => count switch
    {
        0 => L("还没有快捷短语", "No snippets yet"),
        1 => L("1 个快捷短语", "1 snippet"),
        _ => L($"{count} 个快捷短语", $"{count} snippets"),
    };

    private void Edit(Snippet snippet)
    {
        _editing = snippet;
        _draftTrigger = snippet.Trigger;
        _draftExpansion = snippet.Expansion;
        RenderSnippets();
    }

    /// <summary>
    /// A snippet as a row (round 9 §4.6): its trigger as a chip, an arrow, then what it inserts on one line, cut at the end,
    /// and Edit and Delete. The same as macOS' SnippetRow.
    /// </summary>
    private Grid SnippetRow(Snippet snippet)
    {
        var edit = IconButton(Glyphs.Edit, L("编辑快捷短语", "Edit snippet"));
        edit.Click += (_, _) => Edit(snippet);
        var delete = RemoveButton(L("删除", "Delete"));
        delete.Click += (_, _) =>
        {
            if (_editing?.Id == snippet.Id) _editing = null;
            // The focus goes to the ✕ of the row that takes its place (WO-83).
            _refocus = new Refocus(SnippetsList, _snippetRows.IndexOf(snippet.Id), null, UndoFoot.HowFocused(delete));
            var removal = _settings.DeleteSnippet(snippet);
            RenderSnippets();
            // WO-68: back with Undo, at its place.
            if (removal is not { } taken) return;
            var settings = _settings;
            _undo.Offer(UndoNotes.Removed(snippet.Trigger), SnippetsList, () => settings.RestoreSnippet(taken), snippet.Id);
        };
        _snippetRemoves[snippet.Id] = delete;
        var trigger = Ui.Text(snippet.Trigger, TextRole.Body);
        trigger.VerticalAlignment = VerticalAlignment.Center;
        trigger.TextTrimming = TextTrimming.CharacterEllipsis;
        trigger.MaxLines = 1;
        trigger.MaxWidth = 240; // a long trigger is cut with an ellipsis, leaving the expansion room
        // The trigger on the sheet's control fill (round 11), as its buttons and fields.
        var chip = new Border
        {
            Background = Sheet.ControlFillBrush,
            CornerRadius = new CornerRadius(ChipHeight / 2),
            Height = ChipHeight,
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = trigger,
        };
        var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Tertiary);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        // A one-line preview by design (WO-84): its cut is expected, not one of the trims nobody meant. Its variables
        // (WO-94) as tokens.
        var line = PreviewLine(snippet.Expansion);
        var expansion = TrimAudit.Expected(Ui.Text(SnippetVariables.PreviewText(line), TextRole.Body, Ui.Secondary));
        if (SnippetVariables.HasVariables(line)) PreviewInlines(expansion, line);
        expansion.VerticalAlignment = VerticalAlignment.Center;
        expansion.TextTrimming = TextTrimming.CharacterEllipsis;
        expansion.MaxLines = 1;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.M, 0, 0, 0),
            Children = { edit, delete },
        };
        // A sheet's row (round 11): on the column's edges, the sheet's padding and height.
        var row = new Grid
        {
            Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding), // spacing-exempt: the sheet's 5
            MinHeight = Sheet.RowMinHeight,
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(arrow, 1);
        Grid.SetColumn(expansion, 2);
        Grid.SetColumn(buttons, 3);
        row.Children.Add(chip);
        row.Children.Add(arrow);
        row.Children.Add(expansion);
        row.Children.Add(buttons);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, snippet.Trigger);
        return row;
    }

    /// <summary>
    /// The expansion on one line (its line breaks as ↵); its preview is cut after 60 characters, so a long one doesn't fill
    /// the row, and the cut falls before a variable, never inside it (WO-97, <see cref="SnippetVariables.PreviewSegments"/>).
    /// </summary>
    private static string PreviewLine(string expansion) =>
        string.Join(" ↵ ", expansion.Split('\n', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The monospaced face of a variable's token (WO-94), as the Ask card's command lines.</summary>
    private const string TokenFamily = "Cascadia Mono, Consolas";

    /// <summary>
    /// The preview with its variables (WO-94) as small tokens, as typed and not put in: monospaced, in ink. As macOS'
    /// previewText (whose tokens also sit on the control fill, which a run can't have).
    /// </summary>
    private static void PreviewInlines(TextBlock block, string line)
    {
        block.Text = "";
        block.Inlines.Clear();
        foreach (var (text, isVariable) in SnippetVariables.PreviewSegments(line))
        {
            var run = new Microsoft.UI.Xaml.Documents.Run { Text = text };
            if (isVariable)
            {
                run.FontFamily = new FontFamily(TokenFamily);
                run.Foreground = Brand.InkBrush;
            }
            block.Inlines.Add(run);
        }
    }

    /// <summary>The variables a snippet's text can hold, as typed, and what each puts in. As macOS' SnippetVariablesList.entries.</summary>
    private static (string Token, string Meaning)[] VariableEntries() =>
    [
        ("{date}", L("今天的日期", "today's date")),
        ("{time}", L("现在的时间", "the time")),
        ("{weekday}", L("星期几", "the day of the week")),
        ("{date:yyyy-MM-dd}", L("按格式写的日期，可用 yyyy MM dd HH mm", "the date your way, with yyyy MM dd HH mm")),
        ("{clipboard}", L("剪贴板里的文字", "the text on your clipboard")),
        ("{cursor}", L("插入后光标停在这里", "where the cursor is left")),
        ("{{", L("写出一个 {", "a { as it is")),
    ];

    /// <summary>
    /// The variables a snippet's text can hold (WO-94, <see cref="SnippetVariables"/>): each as typed, and what it puts in.
    /// Under the editor's text while its All variables is open. A click on one puts it in at the caret (WO-97,
    /// <paramref name="insert"/>). As macOS' SnippetVariablesList.
    /// </summary>
    private static Border SnippetVariablesList(Action<string> insert)
    {
        var entries = VariableEntries();
        var grid = new Grid { ColumnSpacing = Space.M, RowSpacing = Space.XS };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var index = 0; index < entries.Length; index++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var text = Ui.Text(entries[index].Token, TextRole.Caption, Brand.InkBrush);
            text.FontFamily = new FontFamily(TokenFamily);
            // A link that puts it in at the caret (WO-97): no padding, so the list looks as it did.
            var typed = entries[index].Token;
            var token = new HyperlinkButton
            {
                Content = text, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0,
                VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(token, L($"插入 {typed}", $"Insert {typed}"));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(token, entries[index].Meaning);
            ToolTipService.SetToolTip(token, L($"插入 {typed}", $"Insert {typed}"));
            token.Click += (_, _) => insert(typed);
            var meaning = Ui.Text(entries[index].Meaning, TextRole.Caption, Ui.Secondary, wrap: true);
            Grid.SetRow(token, index);
            Grid.SetRow(meaning, index);
            Grid.SetColumn(meaning, 1);
            grid.Children.Add(token);
            grid.Children.Add(meaning);
        }
        var box = new Border
        {
            Background = Sheet.ControlFillBrush,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.M),
            Child = grid,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, L("可以写在内容里的变量", "Variables you can use in the text"));
        return box;
    }

    /// <summary>A snippet being written: its trigger, its expansion (several lines if need be), and why it can't be saved yet.</summary>
    private FrameworkElement SnippetEditor(Snippet original, List<Snippet> snippets)
    {
        var trigger = new TextBox
        {
            Text = _draftTrigger,
            PlaceholderText = L("比如：我的邮箱", "e.g. my email"),
            MaxLength = SnippetExpander.MaxTriggerLength,
        };
        var expansion = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = _draftExpansion,
            PlaceholderText = L("替换成的内容，可以多行", "What goes in instead (can be several lines)"),
            MaxLength = SnippetExpander.MaxExpansionLength,
            Height = 100,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
        };
        ScrollViewer.SetVerticalScrollBarVisibility(expansion, ScrollBarVisibility.Auto);
        var taken = Ui.Text(L("已经有这个触发词了", "That trigger is already in use"), TextRole.Caption, Palette.Brush(Tint.Orange));
        taken.VerticalAlignment = VerticalAlignment.Center;
        taken.TextWrapping = TextWrapping.WrapWholeWords;
        var cancel = new Button { Content = L("取消", "Cancel") };
        var save = Sheet.Prominent(L("保存", "Save"));
        var triggerTitle = L("当我说", "When I say");
        var expansionTitle = L("插入", "Insert");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(trigger, triggerTitle);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(expansion, expansionTitle);

        // WO-180: what the text would put in now, on one line, as the saved snippet's row points at it. The clipboard is a
        // word here and isn't read (SnippetVariables.Preview).
        var preview = Ui.Text(" ", TextRole.Body, Sheet.SecondaryBrush);
        preview.TextTrimming = TextTrimming.CharacterEllipsis;
        var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Tertiary);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(arrow, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var previewRow = new Grid { ColumnSpacing = Space.S };
        previewRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        previewRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(preview, 1);
        previewRow.Children.Add(arrow);
        previewRow.Children.Add(preview);
        void Preview()
        {
            var text = SnippetVariables.Preview(_draftExpansion, SnippetVariables.Moment.Of(DateTime.Now),
                                                Localization.Resolved.RawValue(), L("剪贴板内容", "clipboard"));
            // The line keeps its height while the text is empty.
            preview.Text = text.Length > 0 ? text : " ";
            previewRow.Opacity = text.Length > 0 ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(preview, L($"现在会插入：{text}", $"Goes in now: {text}"));
        }

        // Another snippet already has this trigger (compared the way dictations are searched for it).
        void Update()
        {
            var key = SnippetExpander.Key(_draftTrigger);
            var isTaken = key.Length > 0 && snippets.Any(s => s.Id != original.Id && SnippetExpander.Key(s.Trigger) == key);
            taken.Visibility = isTaken ? Visibility.Visible : Visibility.Collapsed;
            save.IsEnabled = key.Length > 0 && _draftExpansion.Trim().Length > 0 && !isTaken;
        }
        trigger.TextChanged += (_, _) =>
        {
            _draftTrigger = trigger.Text;
            Update();
        };
        expansion.TextChanged += (_, _) =>
        {
            _draftExpansion = Normalize(expansion.Text);
            Update();
            Preview();
        };
        cancel.Click += (_, _) =>
        {
            _editing = null;
            RenderSnippets();
        };
        save.Click += (_, _) =>
        {
            _editing = null;
            _undo.Edited();
            // The expansion exactly as written, indentation and final line break included.
            _settings.SaveSnippet(original with { Trigger = _draftTrigger.Trim(), Expansion = _draftExpansion });
            RenderSnippets();
        };
        Update();
        Preview();

        // WO-97: a variable clicked in the list goes in at the caret, over the selection if there is one (at the end
        // when the text was never clicked into), and the caret goes after it. As macOS.
        var clickedInto = false;
        expansion.GotFocus += (_, _) => clickedInto = true;
        void InsertVariable(string token)
        {
            var current = expansion.Text;
            var start = clickedInto ? Math.Clamp(expansion.SelectionStart, 0, current.Length) : current.Length;
            var length = clickedInto ? Math.Clamp(expansion.SelectionLength, 0, current.Length - start) : 0;
            if (current.Length - length + token.Length > expansion.MaxLength) return;
            expansion.Text = current.Remove(start, length).Insert(start, token);
            expansion.Focus(FocusState.Programmatic);
            expansion.Select(start + token.Length, 0);
        }

        // WO-180: the variables as chips under the text; every one, with the custom formats and "{{", from All variables.
        var chips = new ChipPanel();
        foreach (var (token, meaning) in VariableEntries().Where(entry => !entry.Token.Contains(':') && entry.Token != "{{"))
        {
            chips.Children.Add(VariableChip(token, meaning, InsertVariable));
        }
        var variablesList = SnippetVariablesList(InsertVariable);
        var variablesLabel = L("可以写在内容里的变量", "Variables you can use in the text");
        // Right while closed, down while open, as a fold's (FoldGroup).
        var turn = new RotateTransform();
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Sheet.SecondaryBrush);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.RenderTransform = turn;
        var variables = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.XS,
                Children = { Ui.Text(L("全部变量", "All variables"), TextRole.Detail, Sheet.SecondaryBrush), chevron },
            },
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(Space.XS),
            Margin = new Thickness(-Space.XS, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(variables, variablesLabel);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(variables, L("全部变量", "All variables"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(variables, variablesLabel);
        void ShowVariables()
        {
            variablesList.Visibility = _showsVariables ? Visibility.Visible : Visibility.Collapsed;
            turn.Angle = _showsVariables ? 90 : 0;
        }
        ShowVariables();
        variables.Click += (_, _) =>
        {
            _showsVariables = !_showsVariables;
            ShowVariables();
        };

        // All variables, then why it can't be saved (in the room left, so it's never pushed out of sight), then the buttons.
        var footer = new Grid { ColumnSpacing = 8 };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(variables);
        Grid.SetColumn(taken, 1);
        footer.Children.Add(taken);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } };
        Grid.SetColumn(buttons, 2);
        footer.Children.Add(buttons);
        // On the column's edges, as the rows (round 11).
        var expansionLabel = Ui.Text(expansionTitle, TextRole.Detail, Sheet.SecondaryBrush);
        expansionLabel.Margin = new Thickness(0, Space.XS, 0, 0);
        return new StackPanel
        {
            Spacing = 8, Padding = new Thickness(0, Space.M, 0, Space.M),
            Children =
            {
                Ui.Text(triggerTitle, TextRole.Detail, Sheet.SecondaryBrush), SheetBox(trigger), expansionLabel, expansion,
                chips, previewRow, variablesList, footer,
            },
        };
    }

    /// <summary>
    /// One variable under a snippet's text (WO-180): a click puts it in at the caret, the tooltip says what it writes. As
    /// macOS' SnippetVariableChip.
    /// </summary>
    private static Button VariableChip(string token, string meaning, Action<string> insert)
    {
        var text = Ui.Text(token, TextRole.Caption, Sheet.PrimaryBrush);
        text.FontFamily = new FontFamily(TokenFamily);
        var chip = new Button { Content = text };
        Sheet.Shape(chip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, L($"插入 {token}", $"Insert {token}"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chip, meaning);
        ToolTipService.SetToolTip(chip, meaning);
        chip.Click += (_, _) => insert(token);
        return chip;
    }

    /// <summary>
    /// The page's one ✕ button (WO-68): the same on every list, in the sheet's secondary glyph colour at rest (4.5:1 on the
    /// sheet) and its primary one while the pointer is over it or it has the focus. Named and with a tooltip, which is
    /// <paramref name="help"/> where that says more. As macOS' RemoveButton.
    /// </summary>
    internal static Button RemoveButton(string label, string? help = null)
    {
        var glyph = Ui.Icon(Glyphs.Cancel, IconSize.Small, Sheet.SecondaryBrush);
        var button = IconButton(Glyphs.Cancel, label);
        button.Content = glyph;
        ToolTipService.SetToolTip(button, help ?? label);
        var hovering = false;
        void Paint() => glyph.Foreground = hovering || button.FocusState == FocusState.Keyboard ? Sheet.PrimaryBrush : Sheet.SecondaryBrush;
        button.PointerEntered += (_, _) =>
        {
            hovering = true;
            Paint();
        };
        button.PointerExited += (_, _) =>
        {
            hovering = false;
            Paint();
        };
        button.GotFocus += (_, _) => Paint();
        button.LostFocus += (_, _) => Paint();
        return button;
    }

    /// <summary>A borderless button showing only a glyph, named for Narrator.</summary>
    private static Button IconButton(string glyph, string label)
    {
        var button = new Button
        {
            Content = Ui.Icon(glyph, IconSize.Small, Ui.Secondary),
            Padding = new Thickness(Space.S),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Ui.Label(button, label);
        return button;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// A one-line box on a sheet (round 11 §2, as macOS' sheetField): the sheet's control fill (Sheet.PageResources), 26
    /// tall, the control's corners, no border.
    /// </summary>
    internal static TextBox SheetBox(TextBox box)
    {
        box.MinHeight = Sheet.ControlHeight;
        box.CornerRadius = new CornerRadius(Sheet.ControlRadius);
        box.Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS);
        box.VerticalAlignment = VerticalAlignment.Center;
        return box;
    }

    /// <summary>
    /// A field of several lines in a card, in the TextBox's own look, as macOS' NoteEditor draws a field (WO-34). Its place
    /// in the card is the caller's: the rows' inset all round when it's alone in a card, the rows' text inset under the
    /// row it belongs to. As <paramref name="paper"/> (round 9 §4.6, the clean-up preferences), it has no field of its
    /// own: the card is the sheet, the text in the reading size, with no fill or edge; the caret shows the focus. As on
    /// macOS' NoteEditor.
    /// </summary>
    /// <param name="collapsedHeight">The height while the field is empty and not being typed in, if it's shorter then
    /// (round-9b judge: the clean-up preferences' empty sheet was a tall blank card); it grows to <paramref name="height"/>
    /// as it takes the focus. As macOS' NoteEditor.</param>
    private static TextBox Editor(string text, double height, string placeholder, Action<string> save, bool paper = false,
                                  double? collapsedHeight = null)
    {
        var editor = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = text,
            PlaceholderText = placeholder,
            Height = height,
            // The sheet's control corners (round 11); its fill is the sheet's control fill (Sheet.PageResources).
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
        };
        if (paper)
        {
            // A TextBox has no line height to set, so the reading role's size only (as Home's Try-it box).
            var sample = new TextBlock();
            Ui.Style(sample, TextRole.Reading);
            editor.FontSize = sample.FontSize;
            editor.Padding = new Thickness(0);
            editor.BorderThickness = new Thickness(0);
            var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            // The template's own states fill and edge the box; set before it's drawn, these keep it bare in each.
            foreach (var key in new[]
            {
                "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused",
            })
            {
                editor.Resources[key] = transparent;
            }
        }
        ScrollViewer.SetVerticalScrollBarVisibility(editor, ScrollBarVisibility.Auto);
        // The box's own first TextChanged, as it loads, carries the text it was given back (WO-131): nothing is saved
        // until the text really changes.
        var saved = Normalize(text);
        editor.TextChanged += (_, _) =>
        {
            var now = Normalize(editor.Text);
            if (now == saved) return;
            saved = now;
            save(now);
        };
        if (collapsedHeight is { } shortHeight)
        {
            void Fit() => editor.Height = editor.Text.Length == 0 && editor.FocusState == FocusState.Unfocused ? shortHeight : height;
            editor.GotFocus += (_, _) => Fit();
            editor.LostFocus += (_, _) => Fit();
            editor.TextChanged += (_, _) => Fit();
            Fit();
        }
        return editor;
    }

    /// <summary>
    /// Examples of clean-up preferences under the field, as chips: clicking one adds its line to the text (on a line of its
    /// own after what's there). One already in the text isn't offered. The same as macOS' InstructionExamples.
    /// </summary>
    private static ChipPanel InstructionExamples(TextBox editor)
    {
        string[] examples =
        [
            L("不要使用列表", "Never use bullet lists"),
            L("保留我的口语语气", "Keep my casual tone"),
            L("英文术语保持小写", "Keep technical terms lowercase"),
        ];
        var panel = new ChipPanel();
        var chips = new List<(string Example, Button Chip)>();
        foreach (var example in examples)
        {
            var label = Ui.Text(example, TextRole.Body);
            label.VerticalAlignment = VerticalAlignment.Center;
            var plus = Ui.Icon(Glyphs.Add, IconSize.Small, Ui.Secondary);
            plus.VerticalAlignment = VerticalAlignment.Center;
            var chip = new Button
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { plus, label } },
                Height = ChipHeight,
                MinHeight = 0,
                Padding = new Thickness(Space.M, 0, Space.M, 0),
                CornerRadius = new CornerRadius(ChipHeight / 2),
                BorderThickness = new Thickness(0),
            };
            // The sheet's control fill (round 11), as its buttons and fields.
            chip.Background = Sheet.ControlFillBrush;
            Ui.Label(chip, L($"添加「{example}」", $"Add “{example}”"));
            chip.Click += (_, _) =>
            {
                var kept = Normalize(editor.Text).Trim();
                editor.Text = kept.Length == 0 ? example : kept + "\n" + example;
                editor.SelectionStart = editor.Text.Length;
            };
            chips.Add((example, chip));
            panel.Children.Add(chip);
        }
        void Offer()
        {
            var text = Normalize(editor.Text);
            foreach (var (example, chip) in chips) chip.Visibility = text.Contains(example) ? Visibility.Collapsed : Visibility.Visible;
        }
        editor.TextChanged += (_, _) => Offer();
        Offer();
        return panel;
    }
}
