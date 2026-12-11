using CommunityToolkit.Maui.Behaviors;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SelectAllTextBehaviorTests
{
	// Not verified on a device: the WinUI element is only reachable through COM wrappers, so the toolkit-owned managed objects are what the leak tests require.
	static bool CanAssertPlatformViewIsCollected => false;

	public static TheoryData<InputKind> InputKinds => [InputKind.Entry, InputKind.Editor, InputKind.SearchBar];

	// WinUI's AutoSuggestBox starts a 150 ms timer when its Text is set and crashes the app (0xC0000005 in AutoSuggestBox::OnTextChangedEventTimerTick)
	// if it is destroyed before the timer fires, so the leak tests must let TextChanged arrive before they release a SearchBar.
	private static partial Func<Task> ObservePlatformTextChanged(InputView input)
	{
		if (input is not SearchBar searchBar)
		{
			return static () => Task.CompletedTask;
		}

		var textChangedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		searchBar.HandlerChanged += OnHandlerChanged;

		return async () =>
		{
			try
			{
				await textChangedSource.Task.WaitAsync(TimeSpan.FromSeconds(3));
			}
			catch (TimeoutException ex)
			{
				throw new Xunit.Sdk.XunitException("The SearchBar's AutoSuggestBox never raised TextChanged within 3 seconds of loading, so releasing it could crash the app: " + ex.Message);
			}
		};

		void OnHandlerChanged(object? sender, EventArgs e)
		{
			searchBar.HandlerChanged -= OnHandlerChanged;

			if (searchBar.Handler?.PlatformView is AutoSuggestBox autoSuggestBox)
			{
				autoSuggestBox.TextChanged += OnTextChanged;
			}
		}

		void OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
		{
			sender.TextChanged -= OnTextChanged;
			textChangedSource.TrySetResult();
		}
	}

	static (int Start, int Length) GetNativeSelection(PlatformView platformView)
	{
		var textBox = GetTextBox(platformView);

		return (textBox.SelectionStart, textBox.SelectionLength);
	}

	static void CollapseNativeSelection(PlatformView platformView) => GetTextBox(platformView).Select(0, 0);

	// MAUI's own lookup of the AutoSuggestBox's TextBox (GetFirstDescendant) is internal.
	static TextBox GetTextBox(PlatformView platformView) => platformView switch
	{
		TextBox textBox => textBox,
		AutoSuggestBox autoSuggestBox => FindTextBoxIn(autoSuggestBox) ?? throw new InvalidOperationException("The AutoSuggestBox has no TextBox in its template."),
		_ => throw new InvalidOperationException($"Unexpected platform view {platformView.GetType()}")
	};

	static TextBox? FindTextBoxIn(DependencyObject parent)
	{
		for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
		{
			var child = VisualTreeHelper.GetChild(parent, i);

			if ((child as TextBox ?? FindTextBoxIn(child)) is TextBox textBox)
			{
				return textBox;
			}
		}

		return null;
	}

	[Fact]
	public async Task AttachingAndDetachingDoNothingForAPlatformViewWithoutATextBox()
	{
		SetupBuilder();

		var probe = new SelectAllTextBehaviorProbe();
		var entry = new Entry { Text = text };

		await InvokeOnMainThreadAsync(() =>
		{
			var border = new Microsoft.UI.Xaml.Controls.Border();

			Assert.Null(Record.Exception(() => probe.AttachTo(entry, border)));
			Assert.Null(Record.Exception(() => probe.DetachFrom(entry, border)));
		});
	}

	[Fact]
	public async Task MissingPlatformViewThrowsArgumentNullExceptionWhenTheBehaviorAttachesOrDetaches()
	{
		SetupBuilder();

		var probe = new SelectAllTextBehaviorProbe();
		var entry = new Entry { Text = text };

		await InvokeOnMainThreadAsync(() =>
		{
#pragma warning disable CS8625 // The test passes null to a parameter that is not nullable on purpose
			var attachException = Assert.Throws<ArgumentNullException>(() => probe.AttachTo(entry, null));
			var detachException = Assert.Throws<ArgumentNullException>(() => probe.DetachFrom(entry, null));
#pragma warning restore CS8625

			Assert.Equal("platformView", attachException.ParamName);
			Assert.Equal("platformView", detachException.ParamName);
		});
	}
}