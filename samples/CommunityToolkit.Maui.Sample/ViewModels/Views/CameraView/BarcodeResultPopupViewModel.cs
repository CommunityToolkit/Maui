using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Shows a scanned barcode and what the user can do with it.</summary>
public sealed partial class BarcodeResultPopupViewModel : BaseViewModel, IQueryAttributable
{
	/// <summary>Gets the scanned text.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanOpenLink))]
	public partial string Code { get; private set; } = string.Empty;

	/// <summary>Gets the text of the copy button, which confirms the copy.</summary>
	[ObservableProperty]
	public partial string CopyButtonText { get; private set; } = "Copy";

	/// <summary>Gets whether the scanned text is a web address the browser can open.</summary>
	public bool CanOpenLink => Uri.TryCreate(Code, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

	void IQueryAttributable.ApplyQueryAttributes(IDictionary<string, object> query) => Code = (string)query[nameof(Code)];

	[RelayCommand(CanExecute = nameof(CanOpenLink))]
	async Task OpenLinkAsync()
	{
		if (Uri.TryCreate(Code, UriKind.Absolute, out var uri))
		{
			await Launcher.Default.OpenAsync(uri);
		}
	}

	[RelayCommand]
	async Task CopyAsync()
	{
		await Clipboard.Default.SetTextAsync(Code);
		CopyButtonText = "Copied!";
	}
}