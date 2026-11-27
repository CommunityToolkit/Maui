using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

// The '@' only tells the C# compiler that a keyword is used as an identifier; it is not part of the name (nameof(@event) is "event"),
// and MAUI raises PropertyChanged and PropertyChanging with BindableProperty.PropertyName, which bindings compare against the CLR name.
public class KeywordNamedPropertyNameTests : BaseTest
{
	[Fact]
	public void KeywordNamedBindableProperty_PropertyNameMatchesClrPropertyName()
	{
		Assert.Equal(nameof(KeywordNamedPropertiesView.@event), KeywordNamedPropertiesView.eventProperty.PropertyName);
		Assert.Equal("event", KeywordNamedPropertiesView.eventProperty.PropertyName);
	}

	[Fact]
	public void KeywordNamedReadOnlyBindableProperty_PropertyNameMatchesClrPropertyName()
	{
		Assert.Equal(nameof(KeywordNamedPropertiesView.@class), KeywordNamedPropertiesView.classProperty.PropertyName);
		Assert.Equal("class", KeywordNamedPropertiesView.classProperty.PropertyName);
	}

	[Fact]
	public void SettingKeywordNamedProperty_RaisesPropertyChangingAndPropertyChangedWithClrPropertyName()
	{
		var view = new KeywordNamedPropertiesView();
		var changingPropertyNames = new List<string?>();
		var changedPropertyNames = new List<string?>();
		view.PropertyChanging += (_, args) => changingPropertyNames.Add(args.PropertyName);
		view.PropertyChanged += (_, args) => changedPropertyNames.Add(args.PropertyName);

		view.@event = "b";

		Assert.Equal("b", view.@event);
		Assert.Contains("event", changingPropertyNames);
		Assert.Contains("event", changedPropertyNames);
		Assert.DoesNotContain("@event", changedPropertyNames);
	}

	[Fact]
	public void SettingKeywordNamedReadOnlyProperty_RaisesPropertyChangedWithClrPropertyName()
	{
		var view = new KeywordNamedPropertiesView();
		var changedPropertyNames = new List<string?>();
		view.PropertyChanged += (_, args) => changedPropertyNames.Add(args.PropertyName);

		view.UpdateClass("updated");

		Assert.Equal("updated", view.@class);
		Assert.Contains("class", changedPropertyNames);
		Assert.DoesNotContain("@class", changedPropertyNames);
	}
}

public partial class KeywordNamedPropertiesView : View
{
	[BindableProperty]
	public partial string @event { get; set; } = "a";

	[BindableProperty]
	public partial string? @class { get; private set; }

	public void UpdateClass(string value) => @class = value;
}
