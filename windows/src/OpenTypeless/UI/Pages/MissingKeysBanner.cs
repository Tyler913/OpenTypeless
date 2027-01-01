// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>The providers the steps use, and which of them have no key yet (WO-181). As macOS' <c>MissingKeys</c>.</summary>
internal static class MissingKeys
{
    /// <summary>
    /// The providers a step uses, or either's backup while it's on, each once, speech to text's first. On-device
    /// recognition uses none for speech.
    /// </summary>
    public static List<ProviderId> Used(AppSettings settings)
    {
        var ids = new List<ProviderId>();
        void Need(ProviderId id, bool used)
        {
            if (used && !ids.Contains(id)) ids.Add(id);
        }
        var speech = settings.SpeechEngine == SpeechEngine.Provider;
        Need(settings.SttProvider, speech);
        Need(settings.SttBackupProvider, speech && settings.SttBackupEnabled);
        Need(settings.PolishProvider, settings.PolishEnabled);
        Need(settings.PolishBackupProvider, settings.PolishEnabled && settings.PolishBackupEnabled);
        return ids;
    }

    public static List<ProviderId> Current(AppSettings settings) => Used(settings).Where(id => !settings.IsConfigured(id)).ToList();
}

/// <summary>
/// Above the steps while a provider they use has no key: where the key is pasted (WO-181). A line for each, "OpenRouter
/// needs a key to work" with the field, Paste and "Get a key ↗", on one row where the page has room and on two where it
/// hasn't. A key pasted (or typed, then Enter) is saved and checked as the provider's Test does: "OpenRouter works" for
/// a moment and the line goes, or what went wrong, the field staying to paste another. A Fix (Home, the panel, the
/// launch) lands here, the field taking the focus (<see cref="LandOn"/>); the provider's own row stays closed. The key is
/// never drawn or logged. The page keeps one banner for its life, so its fields keep their text and focus while the page
/// around it is drawn again. As macOS' <c>MissingKeysBanner</c>.
/// </summary>
internal sealed class MissingKeysBanner : UserControl
{
    /// <summary>This many characters at once are a paste, not typing.</summary>
    private const int PasteLength = 8;
    /// <summary>The narrowest the field gets on one row; under that the line takes two.</summary>
    private const double FieldWidth = 160;
    /// <summary>How long "OpenRouter works" stays.</summary>
    private static readonly TimeSpan WorksTime = TimeSpan.FromSeconds(1.6);
    private static string KeyTitle => L("API Key", "API Key");

    private enum State { Missing, Checking, Works, Failed }

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly List<Line> _lines = [];
    private readonly StackPanel _rows = new();
    private readonly Border _border;
    private double _width;

    public MissingKeysBanner()
    {
        IsTabStop = false;
        _border = new Border
        {
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = new Thickness(Space.M, Space.S, Space.M, Space.S),
            BorderThickness = new Thickness(1),
            // The panel's fill, so the field reads as one.
            Background = Sheet.PanelBrush,
            Child = _rows,
        };
        Content = _border;
        SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.NewSize.Width - _width) < 0.5) return;
            _width = e.NewSize.Width;
            LayOut();
        };
        ActualThemeChanged += (_, _) => Paint();
        Refresh();
    }

    /// <summary>
    /// The lines for the keys missing now, and those whose key is being checked, just worked or didn't; the others' go.
    /// A line that stays keeps its field, what's typed in it and its focus.
    /// </summary>
    public void Refresh()
    {
        foreach (var line in _lines) line.ForgetOldAnswer();
        var ids = MissingKeys.Used(_settings)
            .Where(id => !_settings.IsConfigured(id) || _lines.Any(line => line.Id == id && line.State != State.Missing))
            .ToList();
        foreach (var line in _lines.Where(line => !ids.Contains(line.Id)).ToList())
        {
            _lines.Remove(line);
            _rows.Children.Remove(line);
        }
        for (var i = 0; i < ids.Count; i++)
        {
            if (_lines.Any(line => line.Id == ids[i])) continue;
            var line = new Line(this, ids[i]);
            _lines.Insert(Math.Min(i, _lines.Count), line);
            _rows.Children.Insert(_lines.IndexOf(line), line);
        }
        Visibility = _lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Paint();
        LayOut();
    }

    /// <summary>
    /// A landing on <paramref name="provider"/> by name (a Fix) while its key is asked for here: its line comes into view
    /// and its field takes the focus, ready to paste into. False when the banner doesn't ask for it.
    /// </summary>
    public bool LandOn(string provider)
    {
        if (_lines.FirstOrDefault(line => line.Id.DisplayName() == provider) is not { } line) return false;
        if (!UISnapshots.Active && !line.FocusField()) PageBase.Announce(this, line.Text);
        line.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0.5,
            AnimationDesired = !Motion.Reduced && !UISnapshots.Active,
        });
        return true;
    }

    /// <summary>The edge in the warning's colour, or the calm green once every key here works.</summary>
    private void Paint()
    {
        var works = _lines.Count > 0 && _lines.All(line => line.State == State.Works);
        _border.BorderBrush = (works ? AccentBrush : Brand.WarningFillBrush) is SolidColorBrush solid
            ? new SolidColorBrush(solid.Color) { Opacity = works ? 0.45 : 0.7 }
            : Sheet.HairlineBrush;
    }

    private static Brush AccentBrush => Brand.Theme("SheetAccentBrush", "AccentFillColorDefaultBrush");

    /// <summary>Every line on one row, the fields in one column, where they all fit; else every line on two.</summary>
    private void LayOut()
    {
        if (_lines.Count == 0) return;
        // Before the first layout: one row, as it is at the size the window opens at.
        var room = _width > 0 ? _width - _border.Padding.Left - _border.Padding.Right - 2 : double.PositiveInfinity;
        var message = _lines.Max(line => line.MessageWidth);
        var oneRow = message + FieldWidth + _lines.Max(line => line.ControlsWidth) <= room;
        _rows.Spacing = oneRow ? Space.S : Space.M;
        foreach (var line in _lines) line.LayOut(oneRow ? message : null);
    }

    /// <summary>One provider's line: what's wrong or how the check stands, the key's field, Paste, and where to get a key.</summary>
    private sealed class Line : Grid
    {
        private readonly MissingKeysBanner _banner;
        private readonly FontIcon _icon = Ui.Icon(Glyphs.Warning, IconSize.Medium, filled: true);
        private readonly TextBlock _text = Ui.Text("", TextRole.Body, Sheet.PrimaryBrush, wrap: true);
        private readonly Grid _message;
        private readonly PasswordBox _key;
        private readonly Button _paste = new() { Content = L("粘贴", "Paste") };
        private readonly Button? _link;
        private readonly TextBlock? _linkText;
        /// <summary>How long the field's text was, so a paste is told from typing.</summary>
        private int _length;
        /// <summary>Which check is the newest: an older one's answer is dropped.</summary>
        private int _serial;
        /// <summary>The key the last check was about.</summary>
        private string _checked = "";

        public ProviderId Id { get; }
        public State State { get; private set; }
        public string Text => _text.Text;

        public Line(MissingKeysBanner banner, ProviderId id)
        {
            _banner = banner;
            Id = id;
            ColumnSpacing = Sheet.ControlGap;
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _icon.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAccessibilityView(_icon, AccessibilityView.Raw);
            _text.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(_text, 1);
            _message = new Grid
            {
                ColumnSpacing = Sheet.ControlGap,
                VerticalAlignment = VerticalAlignment.Center,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                Children = { _icon, _text },
            };
            Children.Add(_message);

            _key = new PasswordBox { PlaceholderText = id.KeyPlaceholder(), VerticalAlignment = VerticalAlignment.Center };
            ProviderRow.ShapeField(_key);
            AutomationProperties.SetName(_key, $"{id.DisplayName()}, {KeyTitle}");
            _key.PasswordChanged += (_, _) =>
            {
                // Ctrl+V into the field is a paste as the button is.
                var pasted = _key.Password.Length - _length >= PasteLength;
                _length = _key.Password.Length;
                if (pasted) Check(again: true);
            };
            _key.KeyDown += (_, e) =>
            {
                if (e.Key != Windows.System.VirtualKey.Enter) return;
                e.Handled = true;
                Check(again: true);
            };
            // Typed and left without Enter: saved and checked too, unless it's left for the line's own buttons.
            _key.LostFocus += (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                if (XamlRoot is { } root && FocusManager.GetFocusedElement(root) is { } now
                    && (ReferenceEquals(now, _key) || ReferenceEquals(now, _paste) || ReferenceEquals(now, _link))) return;
                Check(again: false);
            });
            Children.Add(_key);

            Sheet.Shape(_paste);
            // On two rows its column is wider than its word (the link over it shares the column): it fills it, so it ends
            // where the link does.
            _paste.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetHelpText(_paste, id.DisplayName());
            _paste.Click += (_, _) => Paste();
            Children.Add(_paste);

            if (id.KeysUrl() is { } url)
            {
                _link = Sheet.Link(L("获取 Key", "Get a key"), () => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));
                AutomationProperties.SetName(_link, $"{L("获取 Key", "Get a key")}, {id.DisplayName()}");
                // "Get a key ↗": it opens the browser.
                if (_link.Content is TextBlock label)
                {
                    _linkText = label;
                    label.VerticalAlignment = VerticalAlignment.Center;
                    var arrow = Ui.Icon(Glyphs.OpenInNew, IconSize.Small, Sheet.SecondaryBrush);
                    arrow.VerticalAlignment = VerticalAlignment.Center;
                    _link.Content = null;
                    _link.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { label, arrow } };
                }
                ToolTipService.SetToolTip(_link, url);
                Children.Add(_link);
            }
            Show(State.Missing);
        }

        /// <summary>The message on one line, its icon and the gap after it included.</summary>
        public double MessageWidth => Math.Ceiling(TextFit.Width(_text, _text.Text)) + IconSize.Medium + Sheet.ControlGap + 2;

        /// <summary>What Paste and the link take at the line's end, and the gaps before the field, Paste and the link.</summary>
        public double ControlsWidth
        {
            get
            {
                var paste = TextFit.Width(Ui.Text("", TextRole.RowTitle), L("粘贴", "Paste")) + 2 * Space.M + 2;
                var link = _linkText is { } label ? TextFit.Width(label, label.Text) + Space.XS + IconSize.Small + Sheet.ControlGap : 0;
                return Math.Ceiling(paste + link) + 2 * Sheet.ControlGap;
            }
        }

        /// <summary>
        /// On one row with the message <paramref name="messageWidth"/> wide, or (null) on two: the message with the link,
        /// then the field with Paste. The controls stay in the grid, so the field keeps its focus.
        /// </summary>
        public void LayOut(double? messageWidth)
        {
            var one = messageWidth != null;
            RowSpacing = one ? 0 : Space.S;
            ColumnDefinitions[0].Width = messageWidth is { } width ? new GridLength(width) : GridLength.Auto;
            Place(_message, 0, 0, one ? 1 : 2);
            Place(_key, one ? 0 : 1, one ? 1 : 0, one ? 1 : 3);
            Place(_paste, one ? 0 : 1, one ? 2 : 3, 1);
            if (_link == null) return;
            Place(_link, 0, one ? 3 : 2, one ? 1 : 2);
            _link.HorizontalAlignment = HorizontalAlignment.Right;
        }

        private static void Place(FrameworkElement element, int row, int column, int span)
        {
            SetRow(element, row);
            SetColumn(element, column);
            SetColumnSpan(element, span);
        }

        /// <summary>A key that failed and has been changed in the provider's own row since: what was wrong no longer says anything.</summary>
        public void ForgetOldAnswer()
        {
            if (State == State.Failed && _banner._settings.SavedApiKey(Id) != _checked) Show(State.Missing);
        }

        public bool FocusField() => _key.IsEnabled && _key.Focus(FocusState.Programmatic);

        private void Show(State state, string? reason = null)
        {
            State = state;
            var name = Id.DisplayName();
            var (glyph, brush, text) = state switch
            {
                State.Checking => (Glyphs.Sync, Sheet.SecondaryBrush, L($"正在检查 {name} 的 Key…", $"Checking the {name} key…")),
                State.Works => (Glyphs.Completed, AccentBrush, L($"{name} 可以用了", $"{name} works")),
                State.Failed => (Glyphs.ErrorBadge, Palette.Brush(Tint.Red), $"{name}: {reason}"),
                _ => (Glyphs.Warning, Brand.WarningFillBrush, L($"{name} 需要 Key 才能用", $"{name} needs a key to work")),
            };
            Ui.SetGlyph(_icon, glyph, filled: state != State.Checking);
            _icon.Foreground = brush;
            _text.Text = text;
            // While it says the key works, the controls are unseen, their room kept so the banner doesn't jump.
            foreach (var control in new Control?[] { _key, _paste, _link })
            {
                if (control == null) continue;
                control.Opacity = state == State.Works ? 0 : 1;
                control.IsEnabled = state != State.Works;
            }
        }

        private async void Paste()
        {
            string text;
            try
            {
                var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
                if (!content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) return;
                text = (await content.GetTextAsync()).Trim();
            }
            catch (Exception error)
            {
                // Another program had the clipboard open. What's on it is never logged.
                AppLog.Debug("settings", $"the clipboard could not be read: {error.GetType().Name}");
                return;
            }
            if (text.Length == 0) return;
            // Not a second paste for the field's own check.
            _length = text.Length;
            _key.Password = text;
            Check(again: true);
        }

        /// <summary>
        /// Saves what's in the field and checks it, as the provider's Test does. <paramref name="again"/>: also a key
        /// already checked (Enter on one that failed, say for the network).
        /// </summary>
        private async void Check(bool again)
        {
            var key = _key.Password.Trim();
            if (key.Length == 0 || UISnapshots.Active || State == State.Works) return;
            if (State != State.Missing && key == _banner._settings.SavedApiKey(Id) && (!again || State == State.Checking)) return;
            var serial = ++_serial;
            _checked = key;
            // Before the key is saved: the line stays for the check's answer.
            Update(State.Checking);
            var saved = _banner._settings.SetApiKey(key, Id);
            if (_banner._settings.Endpoint(Id) is not { } endpoint)
            {
                Update(State.Missing);
                return;
            }
            string? problem = null;
            try
            {
                await new ApiClient(endpoint).CheckConnection();
                // It works, but only until the app quits: said, so the key can be pasted again.
                if (!saved) problem = ProviderRow.KeyNotSaved;
            }
            catch (Exception error)
            {
                problem = ApiException.From(error).Message;
            }
            if (serial != _serial) return;
            // Changed or cleared in the provider's row meanwhile: this answer isn't about the key there is.
            if (_banner._settings.SavedApiKey(Id) != key)
            {
                Update(State.Missing);
                return;
            }
            Update(problem == null ? State.Works : State.Failed, problem);
            PageBase.Announce(_banner, Text);
            if (problem != null) return;
            await Task.Delay(WorksTime);
            if (serial == _serial) Update(State.Missing);
        }

        /// <summary>The line in a new state, and the banner around it (a line whose key works goes).</summary>
        private void Update(State state, string? reason = null)
        {
            Show(state, reason);
            _banner.Refresh();
        }
    }
}
