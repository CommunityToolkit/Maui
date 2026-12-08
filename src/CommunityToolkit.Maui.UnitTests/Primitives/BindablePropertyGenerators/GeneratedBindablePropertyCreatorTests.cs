using System.Diagnostics;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedBindablePropertyCreatorTests : BaseTest
{
	const int defaultCreatorThreadCount = 3;
	static readonly TimeSpan readDuration = TimeSpan.FromSeconds(2);

	[Fact]
	public async Task ReadingASetValue_IsNotAffectedByDefaultValueCreationOnOtherThreads()
	{
		var host = new ConcurrentCreatorHost();
		var valueSetOnHost = new List<int> { 1 };
		host.Items = valueSetOnHost;

		using var stopCreatingDefaults = new CancellationTokenSource();
		var defaultCreators = Enumerable.Range(0, defaultCreatorThreadCount)
			.Select(creatorIndex => Task.Run(() =>
			{
				while (!stopCreatingDefaults.IsCancellationRequested)
				{
					_ = new ConcurrentCreatorHost().Items;
				}
			}, TestContext.Current.CancellationToken))
			.ToArray();

		long readsThatDidNotReturnTheSetValue = 0;
		var readStopwatch = Stopwatch.StartNew();
		while (readStopwatch.Elapsed < readDuration)
		{
			if (!ReferenceEquals(valueSetOnHost, host.Items))
			{
				readsThatDidNotReturnTheSetValue++;
			}
		}

		await stopCreatingDefaults.CancelAsync();
		await Task.WhenAll(defaultCreators);

		Assert.Equal(0L, readsThatDidNotReturnTheSetValue);
	}

	[Fact]
	public void ReadingASetValue_IsNotAffectedByADefaultValueCreatorThatThrewForAnotherObject()
	{
		var host = new ThrowingCreatorHost();
		var valueSetOnHost = new List<int> { 1 };
		host.Items = valueSetOnHost;
		var secondHost = new ThrowingCreatorHost();
		var valueSetOnSecondHost = new List<int> { 2 };
		secondHost.Items = valueSetOnSecondHost;

		// MAUI's GetValue accepts any BindableProperty on any BindableObject, so the generated creator's cast to the declaring type throws here.
		var exception = Record.Exception(() => new UnrelatedCreatorBindableObject().GetValue(ThrowingCreatorHost.ItemsProperty));

		Assert.IsType<InvalidCastException>(exception);
		Assert.Same(valueSetOnHost, host.Items);
		Assert.Same(valueSetOnSecondHost, secondHost.Items);
		Assert.Same(valueSetOnHost, host.GetValue(ThrowingCreatorHost.ItemsProperty));
	}

	[Fact]
	public void ReadingASetValue_IsNotAffectedByLaterDefaultCreationOnAnotherInstance()
	{
		var host = new ThrowingCreatorHost();
		var valueSetOnHost = new List<int> { 1 };
		host.Items = valueSetOnHost;

		Assert.Empty(new ThrowingCreatorHost().Items);
		new ThrowingCreatorHost().Items = [];

		Assert.Same(valueSetOnHost, host.Items);
	}

	[Fact]
	public void EachInstance_GetsItsOwnDefault()
	{
		var first = new ThrowingCreatorHost();
		var second = new ThrowingCreatorHost();

		Assert.NotSame(first.Items, second.Items);
	}

	[Fact]
	public void GenericHost_GetsItsOwnDefaultAndKeepsSetValues()
	{
		var host = new GenericCreatorHost<string>();
		var other = new GenericCreatorHost<string>();
		var valueSetOnHost = new List<string> { "a" };
		host.Items = valueSetOnHost;

		Assert.Same(valueSetOnHost, host.Items);
		Assert.Empty(other.Items);
		Assert.NotSame(other.Items, new GenericCreatorHost<string>().Items);
	}

	[Fact]
	public void ReadOnlyHost_GetsItsOwnDefault()
	{
		var first = new ReadOnlyCreatorHost();
		var second = new ReadOnlyCreatorHost();

		Assert.NotNull(first.Items);
		Assert.NotSame(first.Items, second.Items);
	}

	[Fact]
	public void CreatorPath_DefaultValueOfBindablePropertyIsDefaultOfTypeWhileInstancesReadTheInitializerValue()
	{
		// Pins today's behavior (S14a): MAUI asks the creator per instance, so the property-level DefaultValue stays default(T).
		var host = new ThrowingCreatorHost();
		var durationHost = new DurationCreatorHost();

		Assert.Null(ThrowingCreatorHost.ItemsProperty.DefaultValue);
		Assert.NotNull(host.Items);
		Assert.Equal(default, (TimeSpan)DurationCreatorHost.DurationProperty.DefaultValue);
		Assert.Equal(TimeSpan.FromDays(1), durationHost.Duration);
	}

	[Fact]
	public void PrivateAndProtectedNestedHosts_GetTheirOwnDefaultAndKeepSetValues()
	{
		var privateFirst = NestedHostContainer.CreatePrivateHost();
		var privateSecond = NestedHostContainer.CreatePrivateHost();
		var protectedFirst = NestedHostContainer.CreateProtectedHost();
		var protectedSecond = NestedHostContainer.CreateProtectedHost();

		NestedHostContainer.AssertOwnDefaultAndSetValueRoundTrip(privateFirst, privateSecond);
		NestedHostContainer.AssertOwnDefaultAndSetValueRoundTrip(protectedFirst, protectedSecond);
	}

	[Fact]
	public void StaticReadonlyFieldDeclaredInAnotherPartialFile_IsAssignedBeforeTheGeneratedPropertyReadsIt()
	{
		// Generated trees come after the user's trees, so a static readonly initializer in a user file runs first; this relies on Roslyn's tree order, which the language leaves undefined.
		var host = new PartialFilesCreatorHost();

		Assert.Equal(PartialFilesCreatorHost.SeedValue, host.Count);
		Assert.Equal([PartialFilesCreatorHost.SeedValue], host.Seeded);
	}

	[Fact]
	public void GetterInsideCreator_ReturnsInitializerValueOnlyForTheInstanceBeingCreated()
	{
		var first = new ThrowingCreatorHost();
		var assigned = new List<int> { 5 };
		first.Items = assigned;
		var second = new ThrowingCreatorHost();

		Assert.Empty(second.Items);
		Assert.Same(assigned, first.Items);
	}
}

public partial class ConcurrentCreatorHost : BindableObject
{
	[BindableProperty]
	public partial List<int> Items { get; set; } = new();
}

public partial class ThrowingCreatorHost : BindableObject
{
	[BindableProperty]
	public partial List<int> Items { get; set; } = new();
}

public partial class GenericCreatorHost<T> : BindableObject
{
	[BindableProperty]
	public partial List<T> Items { get; set; } = new();
}

public partial class ReadOnlyCreatorHost : BindableObject
{
	[BindableProperty]
	public partial List<int> Items { get; private set; } = new();
}

public class UnrelatedCreatorBindableObject : BindableObject
{
}
public partial class DurationCreatorHost : BindableObject
{
	[BindableProperty]
	public partial TimeSpan Duration { get; set; } = TimeSpan.FromDays(1);
}

public partial class NestedHostContainer
{
	public static BindableObject CreatePrivateHost() => new PrivateNestedHost();

	public static BindableObject CreateProtectedHost() => new ProtectedNestedHost();

	public static void AssertOwnDefaultAndSetValueRoundTrip(BindableObject first, BindableObject second)
	{
		var itemsProperty = first is PrivateNestedHost ? PrivateNestedHost.ItemsProperty : ProtectedNestedHost.ItemsProperty;
		var firstDefault = (List<int>)first.GetValue(itemsProperty);
		var secondDefault = (List<int>)second.GetValue(itemsProperty);

		Assert.NotNull(firstDefault);
		Assert.NotNull(secondDefault);
		Assert.NotSame(firstDefault, secondDefault);

		var valueSetOnFirst = new List<int> { 1 };
		first.SetValue(itemsProperty, valueSetOnFirst);

		Assert.Same(valueSetOnFirst, first.GetValue(itemsProperty));
		Assert.Same(secondDefault, second.GetValue(itemsProperty));
	}

	partial class PrivateNestedHost : BindableObject
	{
		[BindableProperty]
		public partial List<int> Items { get; set; } = new();
	}

	protected partial class ProtectedNestedHost : BindableObject
	{
		[BindableProperty]
		public partial List<int> Items { get; set; } = new();
	}
}