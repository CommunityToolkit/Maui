using System.Diagnostics;
using System.Windows.Input;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A slider with two thumbs, with which the user selects a range of numbers, such as a lowest and a highest price.
/// </summary>
/// <remarks>
/// The control never changes a <see cref="LowerValue"/> or <see cref="UpperValue"/> that the app set. A thumb whose value can't be shown, because
/// it is outside <see cref="Minimum"/> to <see cref="Maximum"/> or past the other thumb, is drawn at the nearest possible place. Once a value
/// is set, the control changes it only when the user moves a thumb: then both properties get the values that the thumbs show. A value that nothing has set
/// follows its end of the range.
/// To show the high end on the left, set <see cref="VisualElement.FlowDirection"/> to <see cref="FlowDirection.RightToLeft"/>.
/// While it is disabled, the control has the platform's disabled look, so the colors that a Disabled visual state sets have no effect. Only iOS and
/// Mac Catalyst keep the track colors, at half strength.
/// </remarks>
public partial class RangeSlider : View, IRangeSlider
{
	// Long enough for a Maximum that arrives from a server after a Minimum from XAML
	internal static readonly TimeSpan ReversedRangeTraceDelay = TimeSpan.FromSeconds(5);

	bool isLowerValueSet;
	bool isUpperValueSet;
	bool isFollowingRange;
	bool isReversedRangeTraceStarted;

	/// <summary>
	/// Gets or sets the lowest value the user can select. The default is 0. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// While <see cref="Minimum"/> isn't below <see cref="Maximum"/>, as when a range hasn't loaded yet, the user can't move the thumbs.
	/// To show the highest value on the left, don't swap the two: set <see cref="VisualElement.FlowDirection"/> to <see cref="FlowDirection.RightToLeft"/>.
	/// Analyzer MCT006 warns about swapped numbers.
	/// </remarks>
	[BindableProperty(PropertyChangedMethodName = nameof(OnMinimumPropertyChanged))]
	public partial double Minimum { get; set; } = RangeSliderDefaults.Minimum;

	/// <summary>
	/// Gets or sets the highest value the user can select. The default is 1. This is a bindable property.
	/// </summary>
	/// <remarks>The user can always select <see cref="Maximum"/>, also when <see cref="StepSize"/> doesn't divide the range evenly.</remarks>
	[BindableProperty(PropertyChangedMethodName = nameof(OnMaximumPropertyChanged))]
	public partial double Maximum { get; set; } = RangeSliderDefaults.Maximum;

	/// <summary>
	/// Gets or sets the value of the lower thumb: the start of the selected range. It binds two-way by default. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// Until something sets it, it equals <see cref="Minimum"/> and follows it. After that, the control keeps the value that was set, even one
	/// outside the range, and changes it only when the user moves a thumb.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, CoerceValueMethodName = nameof(CoerceLowerValue), PropertyChangedMethodName = nameof(OnLowerValuePropertyChanged))]
	public partial double LowerValue { get; set; } = RangeSliderDefaults.Minimum;

	/// <summary>
	/// Gets or sets the value of the upper thumb: the end of the selected range. It binds two-way by default. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// Until something sets it, it equals <see cref="Maximum"/> and follows it. After that, the control keeps the value that was set, even one
	/// outside the range, and changes it only when the user moves a thumb.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, CoerceValueMethodName = nameof(CoerceUpperValue), PropertyChangedMethodName = nameof(OnUpperValuePropertyChanged))]
	public partial double UpperValue { get; set; } = RangeSliderDefaults.Maximum;

	/// <summary>
	/// Gets or sets the distance between two values that the user can select, counted from <see cref="Minimum"/>. The default,
	/// <see langword="null"/>, lets the user select any value. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// A value that isn't finite and greater than 0 is ignored, and .NET MAUI logs a warning. A value that the app sets isn't rounded to a step.
	/// </remarks>
	[BindableProperty(ValidateValueMethodName = nameof(IsNullOrPositive))]
	public partial double? StepSize { get; set; }

	/// <summary>
	/// Gets or sets the color of the track outside the two thumbs, or <see langword="null"/>, the default, for the platform's color. This is a bindable property.
	/// </summary>
	[BindableProperty]
	public partial Color? TrackColor { get; set; }

	/// <summary>
	/// Gets or sets the color of the track between the two thumbs, or <see langword="null"/>, the default, for the platform's color. This is a bindable property.
	/// </summary>
	[BindableProperty]
	public partial Color? SelectedRangeColor { get; set; }

	/// <summary>
	/// Gets or sets the color of the lower thumb, or <see langword="null"/>, the default, for the platform's color. This is a bindable property.
	/// </summary>
	[BindableProperty]
	public partial Color? LowerThumbColor { get; set; }

	/// <summary>
	/// Gets or sets the color of the upper thumb, or <see langword="null"/>, the default, for the platform's color. This is a bindable property.
	/// </summary>
	[BindableProperty]
	public partial Color? UpperThumbColor { get; set; }

	/// <summary>
	/// Gets or sets the thickness of the track, in device-independent units, or <see langword="null"/>, the default, for the platform's thickness.
	/// This is a bindable property.
	/// </summary>
	/// <remarks>
	/// The track between the two thumbs has the same thickness, unless <see cref="SelectedRangeThickness"/> is set. The thumbs keep their size, and the
	/// control grows when the track needs more height. A negative or non-finite value is ignored, and .NET MAUI logs a warning.
	/// </remarks>
	[BindableProperty(ValidateValueMethodName = nameof(IsNullOrNotNegative))]
	public partial double? TrackThickness { get; set; }

	/// <summary>
	/// Gets or sets the thickness of the track between the two thumbs, in device-independent units, or <see langword="null"/>, the default, for the
	/// same thickness as the rest of the track. This is a bindable property.
	/// </summary>
	/// <remarks>A negative or non-finite value is ignored, and .NET MAUI logs a warning.</remarks>
	[BindableProperty(ValidateValueMethodName = nameof(IsNullOrNotNegative))]
	public partial double? SelectedRangeThickness { get; set; }

	/// <summary>
	/// Gets or sets the radius of the corners at both ends of the track, in device-independent units, or <see langword="null"/>, the default, for the
	/// platform's fully round ends. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// 0 gives straight ends. More than half of the thickness counts as half, which is fully round. A negative or non-finite value is ignored, and
	/// .NET MAUI logs a warning.
	/// </remarks>
	[BindableProperty(ValidateValueMethodName = nameof(IsNullOrNotNegative))]
	public partial double? TrackCornerRadius { get; set; }

	/// <summary>
	/// Gets or sets the radius of the corners at both ends of the track between the two thumbs, in device-independent units, or
	/// <see langword="null"/>, the default, for the same radius as <see cref="TrackCornerRadius"/>, or the platform's shape when neither is set.
	/// This is a bindable property.
	/// </summary>
	/// <remarks>
	/// These ends are at the middle of the thumbs, so the thumbs usually hide them. They show when the track is thicker than the thumbs, on Android with
	/// Material 3, which leaves a gap beside each thumb, and through a pressed thumb on iOS 26 and later. More than half of the thickness counts as half.
	/// A negative or non-finite value is ignored, and .NET MAUI logs a warning.
	/// </remarks>
	[BindableProperty(ValidateValueMethodName = nameof(IsNullOrNotNegative))]
	public partial double? SelectedRangeCornerRadius { get; set; }

	/// <summary>
	/// Gets or sets what a screen reader calls the lower thumb, such as "Lowest price". This is a bindable property.
	/// </summary>
	/// <remarks>
	/// Screen readers say it after the control's <c>SemanticProperties.Description</c>. The default, <see langword="null"/>, says "Range start",
	/// which only Android translates: set it in an app with more languages.
	/// </remarks>
	[BindableProperty]
	public partial string? LowerThumbDescription { get; set; }

	/// <summary>
	/// Gets or sets what a screen reader calls the upper thumb, such as "Highest price". This is a bindable property.
	/// </summary>
	/// <remarks>
	/// Screen readers say it after the control's <c>SemanticProperties.Description</c>. The default, <see langword="null"/>, says "Range end",
	/// which only Android translates: set it in an app with more languages.
	/// </remarks>
	[BindableProperty]
	public partial string? UpperThumbDescription { get; set; }

	/// <summary>
	/// Gets or sets the command that runs, without a parameter, when the user starts to drag a thumb. This is a bindable property.
	/// </summary>
	/// <remarks>The command isn't executed when its <see cref="ICommand.CanExecute(object?)"/> returns <see langword="false"/>.</remarks>
	[BindableProperty]
	public partial ICommand? DragStartedCommand { get; set; }

	/// <summary>
	/// Gets or sets the command that runs, without a parameter, when the user releases a thumb. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// It also runs after a tap and when the system cancels the drag. Use it for slow work, such as a search. Keyboard and screen reader changes don't run it, so also handle <see cref="LowerValueChanged"/>
	/// and <see cref="UpperValueChanged"/> when those users need the same result.
	/// The command isn't executed when its <see cref="ICommand.CanExecute(object?)"/> returns <see langword="false"/>.
	/// </remarks>
	[BindableProperty]
	public partial ICommand? DragCompletedCommand { get; set; }

	/// <summary>
	/// Occurs after <see cref="LowerValue"/> changed: the user moved a thumb, the app set the property, or the property followed
	/// <see cref="Minimum"/> because nothing has set it yet.
	/// </summary>
	public event EventHandler<ValueChangedEventArgs>? LowerValueChanged;

	/// <summary>
	/// Occurs after <see cref="UpperValue"/> changed: the user moved a thumb, the app set the property, or the property followed
	/// <see cref="Maximum"/> because nothing has set it yet.
	/// </summary>
	public event EventHandler<ValueChangedEventArgs>? UpperValueChanged;

	/// <summary>
	/// Occurs once when the user starts to drag a thumb, before the values change. A tap on a thumb or on the track counts as a short drag.
	/// </summary>
	public event EventHandler? DragStarted;

	/// <summary>
	/// Occurs once when the user releases a thumb, after the last change of the values. It also occurs after a tap and when the system cancels the drag.
	/// </summary>
	/// <remarks>
	/// Keyboard and screen reader changes don't raise it, so also handle <see cref="LowerValueChanged"/> and <see cref="UpperValueChanged"/>
	/// when those users need the same result.
	/// </remarks>
	public event EventHandler? DragCompleted;

	bool IsRangeReversed => Minimum > Maximum;

	// SetValueFromRenderer instead of a local value, so that a OneWay binding or a Style keeps applying its later values
	double IRangeSlider.LowerValue
	{
		get => LowerValue;
		set => SetValueFromRenderer(LowerValueProperty, value);
	}

	double IRangeSlider.UpperValue
	{
		get => UpperValue;
		set => SetValueFromRenderer(UpperValueProperty, value);
	}

	void IRangeSlider.DragStarted()
	{
		DragStarted?.Invoke(this, EventArgs.Empty);
		ExecuteCommand(DragStartedCommand);
	}

	void IRangeSlider.DragCompleted()
	{
		DragCompleted?.Invoke(this, EventArgs.Empty);
		ExecuteCommand(DragCompletedCommand);
	}

	/// <inheritdoc/>
	protected override void OnHandlerChanged()
	{
		base.OnHandlerChanged();

		UpdateAppThemeSubscription();
		TraceRangeThatStaysReversed();
	}

	static void ExecuteCommand(ICommand? command)
	{
		if (command?.CanExecute(null) is true)
		{
			command.Execute(null);
		}
	}

	static bool IsNullOrPositive(BindableObject bindable, object value) => value is null || (value is double number && double.IsFinite(number) && number > 0);

	static bool IsNullOrNotNegative(BindableObject bindable, object value) => value is null || (value is double number && double.IsFinite(number) && number >= 0);

	// A coerce callback, because it also runs when the app sets the value the property already has. The value itself is never changed.
	static object CoerceLowerValue(BindableObject bindable, object value)
	{
		var rangeSlider = (RangeSlider)bindable;
		rangeSlider.isLowerValueSet |= !rangeSlider.isFollowingRange;

		// Reset here, not after SetValueFromRenderer: a handler of the change event may set the other value
		rangeSlider.isFollowingRange = false;
		return value;
	}

	static object CoerceUpperValue(BindableObject bindable, object value)
	{
		var rangeSlider = (RangeSlider)bindable;
		rangeSlider.isUpperValueSet |= !rangeSlider.isFollowingRange;
		rangeSlider.isFollowingRange = false;
		return value;
	}

	static void OnMinimumPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var rangeSlider = (RangeSlider)bindable;
		if (!rangeSlider.isLowerValueSet || !rangeSlider.IsSet(LowerValueProperty))
		{
			rangeSlider.FollowMinimum();
		}

		rangeSlider.TraceRangeThatStaysReversed();
	}

	static void OnMaximumPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var rangeSlider = (RangeSlider)bindable;
		if (!rangeSlider.isUpperValueSet || !rangeSlider.IsSet(UpperValueProperty))
		{
			rangeSlider.FollowMaximum();
		}

		rangeSlider.TraceRangeThatStaysReversed();
	}

	static void OnLowerValuePropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var rangeSlider = (RangeSlider)bindable;
		rangeSlider.LowerValueChanged?.Invoke(rangeSlider, new ValueChangedEventArgs((double)oldValue, (double)newValue));

		// What set the value is gone, for example a DataTrigger whose condition ended
		if (!rangeSlider.IsSet(LowerValueProperty))
		{
			rangeSlider.FollowMinimum();
		}
	}

	static void OnUpperValuePropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var rangeSlider = (RangeSlider)bindable;
		rangeSlider.UpperValueChanged?.Invoke(rangeSlider, new ValueChangedEventArgs((double)oldValue, (double)newValue));

		// What set the value is gone, for example a DataTrigger whose condition ended
		if (!rangeSlider.IsSet(UpperValueProperty))
		{
			rangeSlider.FollowMaximum();
		}
	}

	partial void UpdateAppThemeSubscription();

	void FollowMinimum()
	{
		isLowerValueSet = false;
		isFollowingRange = true;
		SetValueFromRenderer(LowerValueProperty, Minimum);
	}

	void FollowMaximum()
	{
		isUpperValueSet = false;
		isFollowingRange = true;
		SetValueFromRenderer(UpperValueProperty, Maximum);
	}

	void TraceRangeThatStaysReversed()
	{
		// Without a handler there may be no dispatcher, for example in an app's own unit tests
		if (isReversedRangeTraceStarted || Handler is null || !IsRangeReversed)
		{
			return;
		}

		isReversedRangeTraceStarted = true;
		Dispatcher.DispatchDelayed(ReversedRangeTraceDelay, TraceReversedRange);
	}

	void TraceReversedRange()
	{
		if (Handler is null || !IsRangeReversed)
		{
			isReversedRangeTraceStarted = false;
			return;
		}

		Trace.TraceWarning(FormattableString.Invariant($"{nameof(RangeSlider)}: {nameof(Minimum)} ({Minimum}) is greater than {nameof(Maximum)} ({Maximum}), so the user can't move the thumbs. Set {nameof(Minimum)} to the lower number. To show the highest value on the left, set {nameof(FlowDirection)} to {nameof(FlowDirection.RightToLeft)}."));
	}
}