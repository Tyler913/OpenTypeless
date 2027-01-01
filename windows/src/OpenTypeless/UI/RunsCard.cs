// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "How it runs" (4.0, WO-218a): a card of settings rows, one under the other, a hairline between two of them. A hidden row is as
/// if it weren't there. The rows are what a <see cref="CardSection"/> takes, in the sheet's look. As macOS' <c>RunsCard</c>.
/// </summary>
/// <example>
/// <code>
/// var runs = new RunsCard { Title = L("怎么运行", "How it runs") };
/// runs.Add(KeyRow());
/// runs.Add(new LandingBlock(_model, _model.Title));
/// </code>
/// A search result lands on its rows as on any section's: they're in its <see cref="CardSection"/>.
/// </example>
internal sealed class RunsCard : UserControl
{
    private readonly RunsLines _lines = new();

    public RunsCard()
    {
        IsTabStop = false;
        Section = new CardSection();
        Section.Body.Add(_lines);
        Content = Section;
    }

    /// <summary>The section it's made of, for its title, its "?" and a landing on it.</summary>
    public CardSection Section { get; }

    public string Title { get => Section.Title; set => Section.Title = value; }

    public string? Help { get => Section.Help; set => Section.Help = value; }

    public void Add(FrameworkElement row) => _lines.Add(row);
}

/// <summary>The rows one under the other, each but the first one in sight with a hairline on its top edge.</summary>
internal sealed class RunsLines : StackPanel
{
    public void Add(FrameworkElement row)
    {
        CardRow.UseSheetLook(row);
        var line = new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Fill = Sheet.HairlineBrush };
        var holder = new Grid { Children = { row, line }, Visibility = row.Visibility };
        // A row that's hidden takes its place and its hairline with it.
        row.RegisterPropertyChangedCallback(VisibilityProperty, (sender, _) =>
        {
            holder.Visibility = ((UIElement)sender).Visibility;
            ShowLines();
        });
        Children.Add(holder);
        ShowLines();
    }

    /// <summary>None over the first row: the panel's edge is above it.</summary>
    private void ShowLines()
    {
        var isFirst = true;
        foreach (var holder in Children.OfType<Grid>().Where(holder => holder.Visibility == Visibility.Visible))
        {
            holder.Children[1].Opacity = isFirst ? 0 : 1;
            isFirst = false;
        }
    }
}

/// <summary>
/// A row of "How it runs" whose setting is chosen somewhere else, or from a list of its own: its title, its value at the end in
/// the secondary colour, and a chevron, to the right for another page, down for a list. The whole row is the button, as in
/// Windows' own Settings, so the values of the card end on one line. Where the two don't fit beside each other the value stands
/// under the title. As macOS' <c>RunsValueRow</c>.
/// </summary>
internal sealed class RunsValueRow : UserControl
{
    private readonly TextBlock _value = Ui.Text("", TextRole.RowTitle, Sheet.SecondaryBrush);
    private readonly Button _button;

    public string Title { get; }

    /// <param name="title">What the row sets; a landing finds it by this.</param>
    /// <param name="open">What a press does; null where the row has a <see cref="Flyout"/>.</param>
    public RunsValueRow(string title, Action? open = null)
    {
        Title = title;
        IsTabStop = false;
        _value.MaxLines = 1;
        _value.TextTrimming = TextTrimming.CharacterEllipsis;
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Sheet.SecondaryBrush);
        if (open is null)
        {
            chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            chevron.RenderTransform = new RotateTransform { Angle = 90 };
        }
        _button = new Button
        {
            Content = new ValueLine(Ui.Text(title, TextRole.RowTitle, Sheet.PrimaryBrush), _value, chevron),
            MinHeight = Sheet.RowMinHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            // Its fill under the pointer reaches past the row's ends, as a landing's does.
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
            Padding = new Thickness(Space.S),
        };
        AutomationProperties.SetName(_button, title);
        if (open is not null) _button.Click += (_, _) => open();
        Content = _button;
    }

    /// <summary>The list the row opens.</summary>
    public Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase? Flyout { get => _button.Flyout; set => _button.Flyout = value; }

    /// <summary>
    /// Shows <paramref name="value"/>, with <paramref name="tip"/> as the row's tooltip. A value that <paramref name="isName"/>
    /// (a model's, the speaker's own) may be cut at its end: the tooltip has it whole.
    /// </summary>
    public void Show(string value, string? tip = null, bool isName = false)
    {
        _value.Text = value;
        if (isName) TrimAudit.Expected(_value);
        var whole = isName ? tip is null ? value : value + "\n" + tip : tip;
        ToolTipService.SetToolTip(_button, string.IsNullOrEmpty(whole) ? null : whole);
        AutomationProperties.SetHelpText(_button, value);
        AutomationProperties.SetFullDescription(_button, tip ?? "");
    }

    /// <summary>The title, the value and the chevron on one line, or the value under the title.</summary>
    private sealed class ValueLine : Panel
    {
        private readonly TextBlock _title;
        private readonly TextBlock _value;
        private readonly FontIcon _chevron;
        private bool _under;

        public ValueLine(TextBlock title, TextBlock value, FontIcon chevron)
        {
            (_title, _value, _chevron) = (title, value, chevron);
            Children.Add(title);
            Children.Add(value);
            Children.Add(chevron);
        }

        protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
        {
            var all = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (var child in Children) child.Measure(all);
            var end = _chevron.DesiredSize.Width + Space.S;
            var wanted = _title.DesiredSize.Width + _value.DesiredSize.Width + end + (_value.Text.Length > 0 ? Space.L : 0);
            var width = double.IsFinite(availableSize.Width) ? availableSize.Width : wanted;
            _under = _value.Text.Length > 0 && wanted > width;
            if (!_under) return new Windows.Foundation.Size(width, Math.Max(_title.DesiredSize.Height, _value.DesiredSize.Height));
            _value.Measure(new Windows.Foundation.Size(Math.Max(0, width - end), double.PositiveInfinity));
            return new Windows.Foundation.Size(width, _title.DesiredSize.Height + _value.DesiredSize.Height);
        }

        protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
        {
            void Put(FrameworkElement element, double x, double y) =>
                element.Arrange(new Windows.Foundation.Rect(Math.Max(0, x), y, element.DesiredSize.Width, element.DesiredSize.Height));
            double Middle(FrameworkElement element) => Math.Round((finalSize.Height - element.DesiredSize.Height) / 2);
            var end = finalSize.Width - _chevron.DesiredSize.Width;
            Put(_chevron, end, Middle(_chevron));
            Put(_title, 0, _under ? 0 : Middle(_title));
            if (_under) Put(_value, 0, _title.DesiredSize.Height);
            else Put(_value, end - Space.S - _value.DesiredSize.Width, Middle(_value));
            return finalSize;
        }
    }
}
