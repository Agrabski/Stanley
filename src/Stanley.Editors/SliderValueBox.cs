using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>
/// The value beside a slider, which can be typed over (#129): it reads as plain text until
/// it's pointed at, a click selects the number, and Enter (or clicking away) sets it - Esc
/// puts it back. What's typed goes to the slider <see cref="For"/>, kept to its range, so it
/// takes the same path as a drag and is one undo step. <see cref="Display"/> is what it shows
/// ("7.5 heads", "120%"); a unit typed along with the number is ignored, and something that
/// isn't a number changes nothing.
/// </summary>
public sealed partial class SliderValueBox : TextBox
{
    public static readonly StyledProperty<Slider?> ForProperty = AvaloniaProperty.Register<SliderValueBox, Slider?>(nameof(For));
    public static readonly StyledProperty<string?> DisplayProperty = AvaloniaProperty.Register<SliderValueBox, string?>(nameof(Display));

    // What had the keyboard before a click here took it (the page, usually): it gets it back.
    private IInputElement? _before;

    public SliderValueBox()
    {
        Classes.Add("valueBox"); // styles match it as a TextBox (StyleKeyOverride), so its look hangs off a class
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (!IsFocused)
                _before = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        GotFocus += (_, _) => Dispatcher.UIThread.Post(SelectAll);
        LostFocus += (_, _) => Commit();
        // Another character or element: what was being typed was meant for the last one.
        DataContextChanged += (_, _) => ShowValue();
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <summary>The slider this is the value of.</summary>
    public Slider? For
    {
        get => GetValue(ForProperty);
        set => SetValue(ForProperty, value);
    }

    /// <summary>The value in effect, as it's shown.</summary>
    public string? Display
    {
        get => GetValue(DisplayProperty);
        set => SetValue(DisplayProperty, value);
    }

    /// <summary>The number at the start of <paramref name="entry"/> ("62", "7,5 heads", "-30°"), or null when there isn't one.</summary>
    public static double? Parse(string? entry) =>
        Number().Match(entry ?? "") is { Success: true } match
        && double.TryParse(match.Groups[1].Value.Replace(',', '.').Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    [GeneratedRegex(@"^\s*([-−+]?(?:\d+(?:[.,]\d*)?|[.,]\d+))")]
    private static partial Regex Number();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DisplayProperty)
            ShowValue();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;
        if (e.Key == Key.Enter)
            Commit();
        else
            ShowValue();
        e.Handled = true;
        if (_before is { } before && before.Focus())
            _before = null;
        else
            SelectAll();
    }

    private void Commit()
    {
        // Untouched text is never put back in: what's shown is rounded, the value may not be.
        if (Text != Display && For is { } slider && Parse(Text) is { } value)
            slider.SetCurrentValue(Slider.ValueProperty, Math.Clamp(value, slider.Minimum, slider.Maximum));
        ShowValue(); // what's really in effect, whether the entry was taken or not
    }

    private void ShowValue() => SetCurrentValue(TextProperty, Display);
}
