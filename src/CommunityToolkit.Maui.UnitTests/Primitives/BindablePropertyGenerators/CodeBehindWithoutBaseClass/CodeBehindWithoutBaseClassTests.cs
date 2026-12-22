using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.CodeBehindWithoutBaseClass;

// The MAUI XAML source generator writes the base class of these controls, which the toolkit generator cannot see (https://github.com/CommunityToolkit/Maui/issues/3567).
public class CodeBehindWithoutBaseClassTests : BaseTest
{
	[Fact]
	public void PropertySetInCSharp_StoresTheValueAndRaisesPropertyChanged()
	{
		// Arrange
		var card = new CodeBehindWithoutBaseClassCard();
		var changedPropertyNames = new List<string?>();
		card.PropertyChanged += (_, args) => changedPropertyNames.Add(args.PropertyName);

		// Act
		card.Caption = "from C#";

		// Assert
		Assert.Equal("from C#", card.Caption);
		Assert.Equal("from C#", card.GetValue(CodeBehindWithoutBaseClassCard.CaptionProperty));
		Assert.Equal("from C#", card.CaptionLabel.Text);
		Assert.Contains(nameof(CodeBehindWithoutBaseClassCard.Caption), changedPropertyNames);
	}

	[Fact]
	public void PropertySetInXaml_StoresTheValue()
	{
		// Act
		var page = new CodeBehindWithoutBaseClassPage();

		// Assert
		Assert.Equal("literal", page.LiteralCard.Caption);
		Assert.Equal("literal", page.LiteralCard.CaptionLabel.Text);
	}

	[Fact]
	public void PropertyBoundInXaml_FollowsTheSource()
	{
		// Arrange
		var page = new CodeBehindWithoutBaseClassPage();
		var source = new Label { Text = "first" };

		// Act
		page.BindingCard.BindingContext = source;

		// Assert
		Assert.Equal("first", page.BindingCard.Caption);

		// Act
		source.Text = "second";

		// Assert
		Assert.Equal("second", page.BindingCard.Caption);
	}

	[Fact]
	public void PropertyThatIsNotSet_ReturnsItsInitializer()
	{
		// Act
		var card = new CodeBehindWithoutBaseClassCard();

		// Assert
		Assert.Equal("default", card.Caption);
		Assert.Equal("default", CodeBehindWithoutBaseClassCard.CaptionProperty.DefaultValue);
	}

	[Fact]
	public void InitializerThatCreatesAnObject_RunsOncePerInstance()
	{
		// Arrange
		var firstCard = new CodeBehindWithoutBaseClassCard();
		var secondCard = new CodeBehindWithoutBaseClassCard();

		// Act
		firstCard.Tags.Add("tag");

		// Assert
		Assert.Equal(["tag"], firstCard.Tags);
		Assert.Empty(secondCard.Tags);
	}

	[Fact]
	public void PropertyChangedCallback_SetsAReadOnlyPropertyThroughItsKey()
	{
		// Arrange
		var card = new CodeBehindWithoutBaseClassCard();

		// Act
		card.Caption = "first";
		card.Caption = "second";

		// Assert
		Assert.True(CodeBehindWithoutBaseClassCard.CaptionChangeCountProperty.IsReadOnly);
		Assert.Equal(2, card.CaptionChangeCount);
	}

	[Fact]
	public void PropertyOfADerivedClass_StoresTheValue()
	{
		// Act
		var page = new CodeBehindWithoutBaseClassPage();

		// Assert
		Assert.Equal(4, page.DerivedCard.Level);
		Assert.Equal("derived", page.DerivedCard.Caption);
		Assert.Equal(2, new CodeBehindWithoutBaseClassDerivedCard().Level);
	}
}
