using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// The MaskedBehavior is a behavior that allows the user to define an input mask for data entry. Adding this behavior to an <see cref="InputView"/> (i.e. <see cref="Entry"/>) control will force the user to only input values matching a given mask. Examples of its usage include input of a credit card number or a phone number.
/// </summary>
/// <remarks>
/// Format characters after the last <see cref="UnmaskedCharacter"/> in <see cref="Mask"/>, such as a closing quote or a unit, are added as soon as the text reaches them.
/// On iOS and Mac Catalyst the mask is applied while the change of <see cref="InputView.Text"/> is handled, so the text is already masked when the change returns.
/// On the other platforms the mask is applied right after the change, from the dispatcher of the view.
/// </remarks>
public partial class MaskedBehavior : BaseBehavior<InputView>, IDisposable
{
	readonly SemaphoreSlim applyMaskSemaphoreSlim = new(1, 1);

	bool isDisposed;

	IReadOnlyDictionary<int, char>? maskPositions;

	string? lastWrittenText;

	/// <summary>
	/// Finalizer
	/// </summary>
	~MaskedBehavior() => Dispose(false);

	/// <summary>
	/// The mask that the input value needs to match. This is a bindable property.
	/// </summary>
	[BindableProperty(PropertyChangedMethodName = nameof(OnMaskPropertyChanged))]
	public partial string? Mask { get; set; }

	/// <summary>
	/// Gets or sets which character in the <see cref="Mask"/> property that will be visible and entered by a user. Defaults to 'X'. This is a bindable property.
	/// <br/>
	/// By default, the 'X' character will be unmasked therefore a <see cref="Mask"/> of "XX XX XX" would display "12 34 56".
	/// If you wish to include 'X' in your <see cref="Mask"/> then you could set this <see cref="UnmaskedCharacter"/> to something else
	/// e.g. '0' and then use a <see cref="Mask"/> of "00X00X00" which would then display "12X34X56".
	/// </summary>
	[BindableProperty(DefaultValueCreatorMethodName = nameof(UnmaskedCharacterValueCreator), PropertyChangedMethodName = nameof(OnUnmaskedCharacterPropertyChanged))]
	public partial char UnmaskedCharacter { get; set; }

	/// <inheritdoc/>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc/>
	protected virtual void Dispose(bool disposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (disposing)
		{
			applyMaskSemaphoreSlim.Dispose();
		}

		isDisposed = true;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> is <see langword="null"/>.</exception>
	protected override void OnAttachedTo(InputView bindable)
	{
		ArgumentNullException.ThrowIfNull(bindable);

		base.OnAttachedTo(bindable);

		ForgetLastWrittenText();

		// Otherwise the first backspace in text that is already masked, such as a page adding the behavior back, adds the deleted format character back
		if (IsMasked(bindable.Text))
		{
			lastWrittenText = bindable.Text;
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="e"/> is <see langword="null"/>.</exception>
	protected override void OnViewPropertyChanged(InputView sender, PropertyChangedEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		base.OnViewPropertyChanged(sender, e);

		if (e.PropertyName == InputView.TextProperty.PropertyName)
		{
			HandleTextPropertyChanged();
		}
	}

	static object UnmaskedCharacterValueCreator(BindableObject bindable) => 'X';

	static void OnMaskPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var mask = (string?)newValue;
		var maskedBehavior = (MaskedBehavior)bindable;

		maskedBehavior.ForgetLastWrittenText();
		maskedBehavior.SetMaskPositions(mask);
	}

	static async void OnUnmaskedCharacterPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var maskedBehavior = (MaskedBehavior)bindable;
		await maskedBehavior.OnMaskChanged(maskedBehavior.Mask, CancellationToken.None).ConfigureAwait(false);
	}

	static int CountTrailingFormatCharactersAtTheEndOf(string text, string trailingFormatCharacters)
	{
		for (var count = trailingFormatCharacters.Length; count > 0; count--)
		{
			if (text.EndsWith(trailingFormatCharacters[..count], StringComparison.Ordinal))
			{
				return count;
			}
		}

		return 0;
	}

	// An async void method reports a null argument through the synchronization context instead of to its caller, so the overrides validate their arguments before they call it
	async void HandleTextPropertyChanged() => await OnTextPropertyChanged(CancellationToken.None);

	Task OnTextPropertyChanged(CancellationToken token)
	{
#if IOS || MACCATALYST
		// UIKit delivers the keystrokes that are still pending inside the setter of UITextField.Text and then stores the value it was given,
		// so a mask written later, from the dispatcher, dropped the characters typed in between: the mask must reach the UITextField before
		// UIKit handles the next keystroke. The masked text that ApplyMask writes raises this handler again only after the current change
		// completes (.NET MAUI defers setting a property while that property is being set), when ApplyMask has already released its semaphore.
		return ApplyMask(View?.Text, token);
#else
		// Android does not play well when we update the Text inside the TextChanged event. 
		// Therefore, if we dispatch the mechanism of updating the Text property it solves the issue of the caret position being updated incorrectly.
		// https://github.com/CommunityToolkit/Maui/issues/460
		return View?.Dispatcher.DispatchAsync(() => ApplyMask(View?.Text, token)) ?? Task.CompletedTask;
#endif
	}

	// New input must not be compared with text written for another mask or another view, or fresh input is mistaken for a backspace
	void ForgetLastWrittenText() => lastWrittenText = null;

	bool IsMasked([NotNullWhen(true)] string? text) => !string.IsNullOrWhiteSpace(text) && maskPositions is not null && string.Equals(MaskText(text, maskPositions), text, StringComparison.Ordinal);

	void SetMaskPositions(in string? mask)
	{
		if (string.IsNullOrEmpty(mask))
		{
			maskPositions = null;
			return;
		}

		var list = new Dictionary<int, char>();

		for (var i = 0; i < mask.Length; i++)
		{
			if (mask[i] != UnmaskedCharacter)
			{
				list.Add(i, mask[i]);
			}
		}

		maskPositions = list;
	}

	async ValueTask OnMaskChanged(string? mask, CancellationToken token)
	{
		ForgetLastWrittenText();

		if (string.IsNullOrEmpty(mask))
		{
			maskPositions = null;
			return;
		}

		var originalText = RemoveMask(View?.Text);

		SetMaskPositions(mask);

		await ApplyMask(originalText, token);
	}

	[return: NotNullIfNotNull(nameof(text))]
	string? RemoveMask(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return text;
		}

		var maskChars = maskPositions?
			.Select(c => c.Value)
			.Distinct()
			.ToArray();

		return string.Join(string.Empty, text.Split(maskChars));
	}

	async Task ApplyMask(string? text, CancellationToken token)
	{
		await applyMaskSemaphoreSlim.WaitAsync(token);

		try
		{
			// Android and Windows queue one pass per change and every pass reads the latest text, so a pass over the text this behavior wrote must not re-add what the user deleted
			if (string.Equals(text, lastWrittenText, StringComparison.Ordinal))
			{
				return;
			}

			if (!string.IsNullOrWhiteSpace(text) && maskPositions is not null)
			{
				text = MaskText(text, maskPositions);
			}

			lastWrittenText = text;

			if (View is not null)
			{
				View.Text = text;
			}
		}
		finally
		{
			applyMaskSemaphoreSlim.Release();
		}
	}

	[MemberNotNullWhen(true, nameof(lastWrittenText))]
	bool IsEndOfLastWrittenTextDeleted(string text) => lastWrittenText is not null && lastWrittenText.Length > text.Length && lastWrittenText.StartsWith(text, StringComparison.Ordinal);

	string GetTrailingFormatCharacters(int lastUnmaskedPosition) => Mask is null || lastUnmaskedPosition < 0 ? string.Empty : Mask[(lastUnmaskedPosition + 1)..];

	bool IsDeletionInsideTheTrailingFormatCharacters(string text, string trailingFormatCharacters) => IsEndOfLastWrittenTextDeleted(text) && lastWrittenText.Length - text.Length < CountTrailingFormatCharactersAtTheEndOf(lastWrittenText, trailingFormatCharacters);

	string MaskText(string text, IReadOnlyDictionary<int, char> formatCharacters)
	{
		var incomingText = text;
		var lastUnmaskedPosition = Mask?.LastIndexOf(UnmaskedCharacter, StringComparison.Ordinal) ?? -1;
		var trailingFormatCharacters = GetTrailingFormatCharacters(lastUnmaskedPosition);
		// Otherwise backspace could not delete the format characters at the end of the mask: they would be added back right away
		var isEndOfLastWrittenTextDeleted = IsEndOfLastWrittenTextDeleted(text);

		// RemoveMask would strip the format characters that are still there, so one backspace would delete all of them
		if (IsDeletionInsideTheTrailingFormatCharacters(text, trailingFormatCharacters))
		{
			return text;
		}

		// .NET MAUI moves the caret by the whole change in length, so trailing format characters removed at the end by an edit in the middle put the next character in the wrong place
		var areTrailingFormatCharactersKept = !isEndOfLastWrittenTextDeleted
			&& trailingFormatCharacters.Length > 0
			&& lastWrittenText?.EndsWith(trailingFormatCharacters, StringComparison.Ordinal) is true
			&& text.EndsWith(trailingFormatCharacters, StringComparison.Ordinal);

		text = RemoveMask(text);
		foreach (var position in formatCharacters)
		{
			// A format character is added once the text goes past it, but no typed character comes after the ones at the end of the mask, so they are added when the text reaches them
			var isAddedWhenReached = position.Key > lastUnmaskedPosition && !isEndOfLastWrittenTextDeleted;
			if (text.Length < (isAddedWhenReached ? position.Key : position.Key + 1))
			{
				continue;
			}

			var value = position.Value.ToString();

			// !important - If user types in masked value, don't add masked value
			if (text.Length == position.Key || text.Substring(position.Key, 1) != value)
			{
				text = text.Insert(position.Key, value);
			}
		}

		// The pass raised by writing this text returns early, so the text must already fit the mask
		var maskedText = Mask is not null && text.Length > Mask.Length ? text.Remove(Mask.Length) : text;

		var isKeptTextMissingTrailingFormatCharacters = areTrailingFormatCharactersKept && maskedText.Length > 0 && !maskedText.EndsWith(trailingFormatCharacters, StringComparison.Ordinal);
		var textWithTrailingFormatCharacters = maskedText + trailingFormatCharacters;

#if ANDROID
		// Android puts the caret at the end on every write, so the next backspace would delete the trailing format characters instead of a digit
		isKeptTextMissingTrailingFormatCharacters &= string.Equals(textWithTrailingFormatCharacters, incomingText, StringComparison.Ordinal);
#endif

		return isKeptTextMissingTrailingFormatCharacters ? textWithTrailingFormatCharacters : maskedText;
	}
}