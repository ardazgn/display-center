using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DisplayCenter.App.Controls;

/// <summary>
/// A slider that reports only what the user did. <see cref="Model"/> flows in; <see cref="UserChanged"/> flows
/// out for dragging, clicking, keys, the wheel and UI Automation, never for coercion or binding updates. So
/// showing a value can never turn into a write to the monitor.
/// </summary>
public class UserSlider : Slider
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(double), typeof(UserSlider),
        new PropertyMetadata(0.0, (d, _) => ((UserSlider)d).ApplyModel()));

    private static long _lastScroll;
    private int _userDepth;
    private bool _dragging;

    static UserSlider()
    {
        // A wheel notch that scrolls a page must not catch the slider that slides under the pointer next.
        EventManager.RegisterClassHandler(
            typeof(ScrollViewer),
            ScrollViewer.ScrollChangedEvent,
            new ScrollChangedEventHandler((_, e) =>
            {
                if (e.VerticalChange != 0)
                {
                    _lastScroll = Environment.TickCount64;
                }
            }));
    }

    public UserSlider()
    {
        IsMoveToPointEnabled = true;
        IsSnapToTickEnabled = true;
        TickFrequency = 1;
        SmallChange = 1;
    }

    public event EventHandler<double>? UserChanged;

    public double Model
    {
        get => (double)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>Sets the value as the user would, for UI Automation.</summary>
    internal void SetByUser(double value)
    {
        if (IsEnabled)
        {
            double wanted = Math.Clamp(Math.Round(value), Minimum, Maximum);
            if (Ticks is { Count: > 0 } ticks)
            {
                wanted = ticks.MinBy(t => Math.Abs(t - wanted));
            }

            AsUser(() => SetCurrentValue(ValueProperty, wanted));
        }
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        if (_userDepth > 0)
        {
            UserChanged?.Invoke(this, newValue);
        }
    }

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        ApplyModel();
    }

    protected override void OnThumbDragStarted(DragStartedEventArgs e)
    {
        _dragging = true;
        _userDepth++;
        base.OnThumbDragStarted(e);
    }

    protected override void OnThumbDragCompleted(DragCompletedEventArgs e)
    {
        base.OnThumbDragCompleted(e);
        if (_dragging)
        {
            _dragging = false;
            _userDepth--;
            ApplyModel();
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) =>
        AsUser(() => base.OnPreviewMouseLeftButtonDown(e));

    protected override void OnIncreaseSmall() => AsUser(() => base.OnIncreaseSmall());

    protected override void OnDecreaseSmall() => AsUser(() => base.OnDecreaseSmall());

    protected override void OnIncreaseLarge() => AsUser(() => base.OnIncreaseLarge());

    protected override void OnDecreaseLarge() => AsUser(() => base.OnDecreaseLarge());

    protected override void OnMaximizeValue() => AsUser(() => base.OnMaximizeValue());

    protected override void OnMinimizeValue() => AsUser(() => base.OnMinimizeValue());

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!IsEnabled || e.Delta == 0 || Environment.TickCount64 - _lastScroll < 400)
        {
            return;
        }

        SetByUser(Notch(Math.Sign(e.Delta)));
        e.Handled = true;
    }

    /// <summary>One wheel notch from here: the large change, or the next listed value.</summary>
    private double Notch(int direction)
    {
        if (Ticks is not { Count: > 0 } ticks)
        {
            return Value + (direction * LargeChange);
        }

        var beyond = ticks.Where(t => direction > 0 ? t > Value : t < Value);
        return beyond.Any() ? direction > 0 ? beyond.Min() : beyond.Max() : Value;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new UserSliderPeer(this);

    private void ApplyModel()
    {
        if (_dragging)
        {
            return;
        }

        int depth = _userDepth;
        _userDepth = 0;
        SetCurrentValue(ValueProperty, Model);
        _userDepth = depth;
    }

    private void AsUser(Action action)
    {
        _userDepth++;
        try
        {
            action();
        }
        finally
        {
            _userDepth--;
        }
    }

    private sealed class UserSliderPeer(UserSlider owner) : SliderAutomationPeer(owner), IRangeValueProvider
    {
        bool IRangeValueProvider.IsReadOnly => !owner.IsEnabled;

        double IRangeValueProvider.LargeChange => owner.LargeChange;

        double IRangeValueProvider.Maximum => owner.Maximum;

        double IRangeValueProvider.Minimum => owner.Minimum;

        double IRangeValueProvider.SmallChange => owner.SmallChange;

        double IRangeValueProvider.Value => owner.Value;

        void IRangeValueProvider.SetValue(double value) => owner.SetByUser(value);
    }
}
