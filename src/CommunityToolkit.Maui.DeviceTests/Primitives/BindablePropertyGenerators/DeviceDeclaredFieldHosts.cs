namespace CommunityToolkit.Maui.DeviceTests;

// XAML in the same project cannot see members that a source generator writes, so these hosts declare what the page uses.
[AttachedBindableProperty<int>("Level", DefaultValue = 3)]
public static partial class DeviceDeclaredStaticConstructorHost
{
	public static readonly BindableProperty LevelProperty;
	public static partial int GetLevel(BindableObject bindable);
	public static partial void SetLevel(BindableObject bindable, int value);
}

[AttachedBindableProperty<int>("Level", DefaultValue = 3)]
public partial class DeviceDeclaredFactoryHost : BindableObject
{
	public static readonly BindableProperty LevelProperty = CreateLevelProperty();

	// Declared to prove that the factory form does not clash with a static constructor of the user's own.
	static DeviceDeclaredFactoryHost()
	{
	}

	public static partial int GetLevel(BindableObject bindable);
}

[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
public static partial class DeviceDeclaredReadOnlyHost
{
	public static readonly BindableProperty StageProperty;
	public static partial int GetStage(BindableObject bindable);

	public static void Assign(BindableObject bindable, int value) => SetStage(bindable, value);
}

[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
public static partial class DeviceDeclaredReadOnlyFactoryHost
{
	public static readonly BindableProperty StageProperty = CreateStageProperty();
	public static partial int GetStage(BindableObject bindable);

	public static void Assign(BindableObject bindable, int value) => SetStage(bindable, value);
}

[AttachedBindableProperty<int>("Rating", DefaultValueCreatorMethodName = nameof(CreateRatingDefault))]
public partial class DeviceDeclaredMixedHost : ContentView
{
	public static readonly BindableProperty RatingProperty;
	public static partial int GetRating(BindableObject bindable);

	public static readonly BindableProperty CaptionProperty;

	[BindableProperty]
	public partial string Caption { get; set; }

	static object CreateRatingDefault(BindableObject bindable) => 8;
}

public partial class DeviceDeclaredBadge : ContentView
{
	public static readonly BindableProperty CaptionProperty;
	public static readonly BindableProperty LevelProperty;

	[BindableProperty]
	public partial string Caption { get; set; }

	[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateLevelDefault))]
	public partial int Level { get; set; }

	static object CreateLevelDefault(BindableObject bindable) => 2;
}