using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.DeclaredFields;

// XAML in the same project cannot see members that a source generator writes, so these hosts declare what the pages use.
[AttachedBindableProperty<int>("Level", DefaultValue = 3)]
public static partial class DeclaredFieldAttachedHost
{
	public static readonly BindableProperty LevelProperty;
	public static partial int GetLevel(BindableObject bindable);
}

[AttachedBindableProperty<int>("Level", DefaultValue = 3)]
public partial class DeclaredFieldAttachedFactoryHost : BindableObject
{
	public static readonly BindableProperty LevelProperty = CreateLevelProperty();
	public static partial int GetLevel(BindableObject bindable);
}

[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
public static partial class DeclaredFieldReadOnlyAttachedHost
{
	public static readonly BindableProperty StageProperty;
	public static partial int GetStage(BindableObject bindable);

	public static void Assign(BindableObject bindable, int value) => SetStage(bindable, value);
}

public partial class DeclaredFieldBadge : ContentView
{
	public static readonly BindableProperty CaptionProperty;
	public static readonly BindableProperty LevelProperty;

	[BindableProperty]
	public partial string Caption { get; set; }

	[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateLevelDefault))]
	public partial int Level { get; set; }

	static object CreateLevelDefault(BindableObject bindable) => 2;
}

public partial class DeclaredFieldFactoryBadge : ContentView
{
	public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();
	public static readonly BindableProperty LevelProperty = CreateLevelProperty();

	// Declared to prove that the factory form does not clash with a static constructor of the user's own.
	static DeclaredFieldFactoryBadge()
	{
	}

	[BindableProperty]
	public partial string Caption { get; set; }

	[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateLevelDefault))]
	public partial int Level { get; set; }

	static object CreateLevelDefault(BindableObject bindable) => 2;
}

public partial class DeclaredFieldScore : ContentView
{
	public static readonly BindableProperty ScoreProperty;

	[BindableProperty]
	public partial int Score { get; private set; }

	public void Assign(int value) => Score = value;
}

public partial class DeclaredFieldFactoryScore : ContentView
{
	public static readonly BindableProperty ScoreProperty = CreateScoreProperty();

	[BindableProperty]
	public partial int Score { get; private set; }

	public void Assign(int value) => Score = value;
}

public partial class DeclaredFieldStars : ContentView
{
	public static readonly BindableProperty StarsProperty;

	[BindableProperty]
	public partial int Stars { get; }
}

[AttachedBindableProperty<int>("Rating")]
[AttachedBindableProperty<int>("Rank", SetterAccessibility = AccessModifier.Private)]
public partial class DeclaredFieldMixedHost : ContentView
{
	public static readonly BindableProperty RatingProperty;
	public static partial int GetRating(BindableObject bindable);

	public static readonly BindableProperty RankProperty;
	public static partial int GetRank(BindableObject bindable);

	public static void AssignRank(BindableObject bindable, int value) => SetRank(bindable, value);

	public static readonly BindableProperty CaptionProperty;

	[BindableProperty]
	public partial string Caption { get; set; }
}

public partial class DeclaredFieldOuter
{
	public partial class DeclaredFieldGenericInner<T> : ContentView
	{
		public static readonly BindableProperty ItemProperty;

		[BindableProperty]
		public partial T? Item { get; set; }
	}
}

public class DeclaredFieldProbe : ContentView
{
	public BindableProperty? Target { get; set; }
}

public sealed class DeclaredFieldViewModel : INotifyPropertyChanged
{
	int number = 6;
	int score;
	bool flag;

	public event PropertyChangedEventHandler? PropertyChanged;

	public int Number
	{
		get => number;
		set => Set(ref number, value);
	}

	public int Score
	{
		get => score;
		set => Set(ref score, value);
	}

	public bool Flag
	{
		get => flag;
		set => Set(ref flag, value);
	}

	void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
	{
		field = value;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}
}
