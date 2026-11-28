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
			if (hasRunEnded)
			{
				return;
			}

			foreach (var composer in translationComposers.Values)
			{
				composer.RecordTheWritesBeforeAnotherWriteOfTheRun();
			}

			writer.WriteFrame(value);

			foreach (var composer in translationComposers.Values)
			{
				composer.RecordTheWritesInsideThatWriteAsNestedWrites();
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

	// A .NET MAUI TranslateToAsync keeps running under a keyframe animation and writes the translation as an absolute value too, so the keyframes'
	// offset from the original value is added to the value the view would show without the runs.
	sealed class TranslationComposer(VisualElement view, AnimatedValueWriter writer, double originalValue, Func<Exception, bool> tryAbortRunWithException)
	{
		// A source that stores whole device-independent units or finer (an int or float view model, a converter that rounds or casts to an int, a setter that floors or ceils)
		// gives a frame back less than a whole unit off
		const double wholeUnit = 1;

		double keyframeValue;
		double valueUnderTheOffsets;
		double valueShownAfterTheLastWrite;
		int? externalWriteCountAfterTheLastWrite;
		int externalWriteCountBeforeAnotherWriteOfTheRun;
		int writesBelowTheHandlersSpecificityCountAfterTheLastWrite;
		bool didTheLastWriteGetANestedWriteAtTheHandlersSpecificity;

		bool isWriting;
		bool isListeningToBatches;
		bool hasStopped;

		// A batch committed by an external write composes the last frame again, which must be a frame the run could write
		public void Write(double keyframeValue)
		{
			if (hasStopped || !double.IsFinite(keyframeValue))
			{
				return;
			}

			if (!isListeningToBatches)
			{
				// The app's own animation that started after this run ticks after it in every frame, so its write would otherwise be the one the frame shows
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

		public void RecordTheWritesBeforeAnotherWriteOfTheRun()
		{
			writer.RecordWriteWithoutPropertyChanged();
			externalWriteCountBeforeAnotherWriteOfTheRun = writer.ExternalWriteCount;
		}

		// A handler of another animated property can write the translation inside the run's write of that property, as one that rounds the view to whole pixels
		// whenever the rotation changes does: that write is a nested write of the frame, like one inside this composer's own write. A write before it still moves the value under the offsets
		public void RecordTheWritesInsideThatWriteAsNestedWrites()
		{
			if (hasStopped || externalWriteCountAfterTheLastWrite != externalWriteCountBeforeAnotherWriteOfTheRun)
			{
				return;
			}

			writer.RecordWriteWithoutPropertyChanged();
			externalWriteCountAfterTheLastWrite = writer.ExternalWriteCount;
			writesBelowTheHandlersSpecificityCountAfterTheLastWrite = writer.WritesOutsideTheRunsWritesBelowTheHandlersSpecificityCount;
			valueShownAfterTheLastWrite = writer.ReadValue();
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

			// A nested write of this composer's own frame, such as a rounded value, already holds the run's offset, so only a later external write needs the frame again.
			// A TranslateToAsync that moves only the other axis writes this axis's unchanged value in every frame, which is such a write
			if (writer.ExternalWriteCount == externalWriteCountAfterTheLastWrite && writer.ReadValue() == valueShownAfterTheLastWrite)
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

		// Adding the offsets to a write made inside one of the run's writes, a nested write of its frame, would add the run's offset again in every frame, and so would adding them
		// to an equal write of the value the view showed after it, such as a TwoWay source that raises PropertyChanged again makes between frames (AnimationWriteContract.md L9)
		bool HasAnExternalWriteMovedTheValueSinceTheLastWrite() =>
			writer.ExternalWriteCount != externalWriteCountAfterTheLastWrite && !AnimatedValueWriter.AreEqualUpToRoundOff(writer.UnderlyingValue, valueShownAfterTheLastWrite)
			&& !HasATwoWayBindingOnlyWrittenTheLastFrameBack();

		// A TwoWay source that converts each value and posts its PropertyChanged writes the run's frame back rounded, between frames and at the handler's specificity,
		// so that write already holds the run's offset, as the frame written again does (AnimationWriteContract.md, Translation frames)
		bool HasATwoWayBindingOnlyWrittenTheLastFrameBack() =>
			!didTheLastWriteGetANestedWriteAtTheHandlersSpecificity
			&& writer.WritesOutsideTheRunsWritesBelowTheHandlersSpecificityCount == writesBelowTheHandlersSpecificityCountAfterTheLastWrite
			&& Math.Abs(writer.UnderlyingValue - valueShownAfterTheLastWrite) < wholeUnit;

		void WriteComposedValue()
		{
			writer.RecordWriteWithoutPropertyChanged();

			if (externalWriteCountAfterTheLastWrite is null || HasAnExternalWriteMovedTheValueSinceTheLastWrite())
			{
				valueUnderTheOffsets = writer.UnderlyingValue;
			}

			isWriting = true;

			try
			{
				// Adding 0 when nothing else writes the property keeps every frame exactly the keyframe's value
				writer.WriteFrame(keyframeValue + (valueUnderTheOffsets - originalValue));
			}
			finally
			{
				isWriting = false;
				externalWriteCountAfterTheLastWrite = writer.ExternalWriteCount;
				writesBelowTheHandlersSpecificityCountAfterTheLastWrite = writer.WritesOutsideTheRunsWritesBelowTheHandlersSpecificityCount;
				didTheLastWriteGetANestedWriteAtTheHandlersSpecificity = writer.DidTheRunsLastWriteGetANestedWriteAtTheHandlersSpecificity;
				valueShownAfterTheLastWrite = writer.ReadValue();
			}
		}
	}
}