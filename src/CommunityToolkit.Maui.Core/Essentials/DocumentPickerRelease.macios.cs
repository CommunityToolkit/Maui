using CoreFoundation;

namespace CommunityToolkit.Maui.Storage;

// iOS 18 and earlier throw NSInternalInconsistencyException ("deallocated host proxy") when the picker's view service, which runs in its
// own process, messages a picker that is already deallocated; iOS 26 only logs it. Apple knows it as FB16455002.
static class DocumentPickerRelease
{
	static readonly TimeSpan checkInterval = TimeSpan.FromMilliseconds(500);
	// The view service of an overloaded device falls seconds behind: it can even connect to the picker only after the picker left the
	// screen. Messages more than 3 s late crashed the app in CI, so this leaves a wide margin.
	static readonly TimeSpan viewServiceSettleTime = TimeSpan.FromSeconds(30);

	public static void DisposeOnceTheViewServiceIsDone(UIDocumentPickerViewController picker) => CheckLater(picker, TimeSpan.Zero);

	static void CheckLater(UIDocumentPickerViewController picker, TimeSpan offScreenFor) =>
		DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, checkInterval), () =>
		{
			var stillOffScreenFor = picker.PresentingViewController is null ? offScreenFor + checkInterval : TimeSpan.Zero;
			if (stillOffScreenFor >= viewServiceSettleTime)
			{
				picker.Dispose();
			}
			else
			{
				CheckLater(picker, stillOffScreenFor);
			}
		});
}