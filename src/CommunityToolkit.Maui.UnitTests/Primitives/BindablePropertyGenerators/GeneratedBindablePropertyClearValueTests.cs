using System.Collections.Generic;
using Microsoft.Maui.Controls;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedBindablePropertyClearValueTests : BaseTest
{
	[Fact]
	public void ListInitializer_GivesEachInstanceItsOwnDefaultList()
	{
		var first = new ClearValueListHost();
		var second = new ClearValueListHost();

		Assert.NotSame(first.Items, second.Items);
	}

	[Fact]
	public void ListInitializer_ClearValueReturnsTheOriginalDefaultListWithItsChanges()
	{
		var host = new ClearValueListHost();
		var originalList = host.Items;
		originalList.Add("kept");

		host.Items = ["replacement"];
		host.ClearValue(ClearValueListHost.ItemsProperty);

		Assert.Same(originalList, host.Items);
		Assert.Equal(["kept"], host.Items);
	}

	[Fact]
	public void HandWrittenDefaultValueCreator_ClearValueReturnsTheOriginalDefaultListWithItsChanges()
	{
		var host = new HandWrittenClearValueListHost();
		var originalList = host.Items;
		originalList.Add("kept");

		host.Items = ["replacement"];
		host.ClearValue(HandWrittenClearValueListHost.ItemsProperty);

		Assert.Same(originalList, host.Items);
		Assert.Equal(["kept"], host.Items);
	}
}

public partial class ClearValueListHost : View
{
	[BindableProperty]
	public partial List<string> Items { get; set; } = new List<string>();
}

public class HandWrittenClearValueListHost : View
{
	public static readonly BindableProperty ItemsProperty = BindableProperty.Create(
		nameof(Items),
		typeof(List<string>),
		typeof(HandWrittenClearValueListHost),
		defaultValueCreator: static _ => new List<string>());

	public List<string> Items
	{
		get => (List<string>)GetValue(ItemsProperty);
		set => SetValue(ItemsProperty, value);
	}
}