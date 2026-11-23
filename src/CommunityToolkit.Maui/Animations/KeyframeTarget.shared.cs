namespace CommunityToolkit.Maui.Animations;

sealed class KeyframeTarget
{
	readonly IReadOnlyDictionary<BindableProperty, double> originalValues;
	readonly Dictionary<BindableProperty, TranslationComposer> translationComposers = [];

	bool hasRunEnded;

	public KeyframeTarget(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties, IReadOnlyDictionary<BindableProperty, double> originalValues, Func<Exception, bool> tryAbortRunWithException)
	{
		View = view;
		this.originalValues = originalValues;

		foreach (var property in animatedProperties)
		{
			if (property == VisualElement.TranslationXProperty || property == VisualElement.TranslationYProperty)
			{
				translationComposers[property] = new TranslationComposer(view, AnimatedPropertyTracker.GetOrCreate(view, property).Writer, originalValues[property], tryAbortRunWithException);
			}
		}
	}

	public VisualElement View { get; }

	public double GetOriginalValue(BindableProperty property) => originalValues[property];

	// MAUI plays the rest of a frame's keyframes after a write aborts the run, and those must not move the view the run hands back
	public Action<double> GetKeyframeSetter(BindableProperty property)
	{
		if (translationComposers.TryGetValue(property, out var composer))
		{
			return composer.Write;
		}

		var writer = AnimatedPropertyTracker.GetOrCreate(View, property).Writer;

		return value =>
		{
			if (!hasRunEnded)
			{
				writer.WriteFrame(value);
			}
		};
	}

	public void StopWriting()
	{
		hasRunEnded = true;

		foreach (var composer in translationComposers.Values)
		{
			composer.Stop();
		}
	}

	// A .NET MAUI TranslateToAsync keeps running under an attention seeker and writes the translation as an absolute value too, so the keyframes
	// ride on top of the value the view would show without the runs: the keyframes' offset from the original value is added to it.
	sealed class TranslationComposer(VisualElement view, AnimatedValueWriter writer, double originalValue, Func<Exception, bool> tryAbortRunWithException)
	{
		double keyframeValue;
		double underlyingValueOfTheLastWrite;
		double composedValueOfTheLastWrite;

		bool isWriting;
		bool isListeningToBatches;
		bool hasStopped;

		public void Write(double keyframeValue)
		{
			if (hasStopped)
			{
				return;
			}

			if (!isListeningToBatches)
			{
				// A writer whose animation started after this run ticks after it in every frame, so its write would otherwise be the one the frame shows
				isListeningToBatches = true;
				view.BatchCommitted += HandleBatchCommitted;
			}

			this.keyframeValue = keyframeValue;
			WriteComposedValue();
		}

		public void Stop()
		{
			hasStopped = true;
			view.BatchCommitted -= HandleBatchCommitted;
		}

		void HandleBatchCommitted(object? sender, EventArgs e)
		{
			// A PropertyChanged handler that batches the view raises this inside this composer's own write, and MAUI raises it from
			// the invocation list it read before a handler earlier in that list ended the run
			if (hasStopped || isWriting)
			{
				return;
			}

			writer.RecordWriteWithoutPropertyChanged();

			// A TranslateToAsync that moves only the other axis replaces this frame's value with the same underlying value in every frame
			if (writer.UnderlyingValue == underlyingValueOfTheLastWrite && writer.ReadValue() == composedValueOfTheLastWrite)
			{
				return;
			}

			using var scope = AnimatedWriteScope.Enter();

			// BatchCommit raises this inside another animation's frame, such as the app's TranslateToAsync, outside the run's own catch
			try
			{
				WriteComposedValue();
			}
			catch (Exception exception)
			{
				if (!tryAbortRunWithException(exception))
				{
					throw;
				}
			}
		}

		void WriteComposedValue()
		{
			writer.RecordWriteWithoutPropertyChanged();
			underlyingValueOfTheLastWrite = writer.UnderlyingValue;

			// Adding 0 when nothing else writes the property keeps every frame exactly the keyframe's value
			composedValueOfTheLastWrite = keyframeValue + (underlyingValueOfTheLastWrite - originalValue);
			isWriting = true;

			try
			{
				writer.WriteFrame(composedValueOfTheLastWrite);
			}
			finally
			{
				isWriting = false;
			}
		}
	}
}
