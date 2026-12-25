namespace CommunityToolkit.Maui.DeviceTests;

/// <summary>
/// The destinations that an app can show by setting a CurrentItem of its Shell, for which .NET MAUI doesn't always raise NavigatedFrom.
/// </summary>
public enum ShellDestination
{
	FlyoutItem,

	// Shell creates the page while it switches, so it raises Navigated in the middle of the platform's own switch
	FlyoutItemNotVisitedYet,

	Tab
}

static class MediaElementShellScenarios
{
	public static Shell CreateShell(out ContentPage firstPage)
	{
		firstPage = new ContentPage { Title = "First" };

		return new Shell
		{
			Items =
			{
				new TabBar
				{
					Items =
					{
						new Tab { Title = "First", Items = { new ShellContent { Route = "first", Content = firstPage } } },
						new Tab { Title = "Other", Items = { new ShellContent { Route = "other", Content = new ContentPage { Title = "Other" } } } }
					}
				},
				new ShellContent { Route = "second", Content = new ContentPage { Title = "Second" } },
				new ShellContent { Route = "notVisitedYet", ContentTemplate = new DataTemplate(static () => new ContentPage { Title = "Not visited yet" }) }
			}
		};
	}

	public static void SetCurrentItem(Shell shell, ShellDestination destination)
	{
		if (destination is ShellDestination.Tab)
		{
			shell.Items[0].CurrentItem = shell.Items[0].Items[1];
			return;
		}

		shell.CurrentItem = shell.Items[destination is ShellDestination.FlyoutItem ? 1 : 2];
	}

	public static void SetCurrentItemBack(Shell shell, ShellDestination destination)
	{
		if (destination is ShellDestination.Tab)
		{
			shell.Items[0].CurrentItem = shell.Items[0].Items[0];
			return;
		}

		shell.CurrentItem = shell.Items[0];
	}
}