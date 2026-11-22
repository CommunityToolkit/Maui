namespace CommunityToolkit.Maui.Animations;

sealed class KeyframeTarget
{
	readonly IReadOnlyDictionary<BindableProperty, double> originalValues;
	readonly Dictionary<BindableProperty, TranslationComposer> translationComposers = [];
	readonly Dictionary<BindableProperty, AnimatedValueWriter> writers = [];

	bool hasRunEnded;

	public KeyframeTarget(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties, IReadOnlyDictionary<BindableProperty, double> originalValues, Func<Exception, bool> tryAbortRunWithException)
	{
		View = view;
		this.originalValues = originalValues;

		foreach (var property in animatedProperties)
		{
			if (property == VisualElement.TranslationXProperty || property == VisualElement.TranslationYProperty)
			{
				translationComposers[property] = new TranslationComposer(view, property, originalValues[property], tryAbortRunWithException);
			}
			else
			{
				writers[property] = new AnimatedValueWriter(view, property);
			}
		}
	}

	public VisualElement View { get; }

	public double GetOriginalValue(BindableProperty property) => originalValues[property];

	// MAUI plays the rest of a frame's keyframes after a write aborts the run, and those must not move the view the run has already restored
	public Action<double> GetKeyframeSetter(BindableProperty property)
	{
		if (translationComposers.TryGetValue(property, out var composer))
		{
			return composer.Write;
		}

		var writer = writers[property];

		return value =>
		{
			if (!hasRunEnded)
			{
				writer.WriteFrame(value);
			}
		};
	}

	public void RestoreValue(BindableProperty property, double value)
	{
		if (writers.TryGetValue(property, out var writer))
		{
			writer.RestoreValue(value);
		}
		else
		{
			translationComposers[property].RestoreValue(value);
		}
	}

	public double GetValueToRestore(BindableProperty property) =>
		translationComposers.TryGetValue(property, out var composer) ? composer.GetValueToRestore() : originalValues[property];

	public void StopWriting()
	{
		hasRunEnded = true;

		foreach (var composer in translationComposers.Values)
		{
			composer.Stop();
		}
	}

	// A .NET MAUI TranslateToAsync keeps running under an attention seeker and writes the translation as an absolute value too, so the keyframes
	// ride on top of the value the other writer left: the keyframes' offset from the original value is added to it.
	sealed class TranslationComposer
	{
		readonly VisualElement view;
		readonly BindableProperty property;
		readonly double originalValue;
		readonly Func<Exception, bool> tryAbortRunWithException;
		readonly AnimatedWriteState writeState;

		// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
		// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
		readonly bool canSeeAnEqualWrite;

		double baseValue;
		double keyframeValue;
		object? lastWrittenValue;

		double? deferredComposedValue;

		bool isWriting;
		bool hasStopped;

		public TranslationComposer(VisualElement view, BindableProperty property, double originalValue, Func<Exception, bool> tryAbortRunWithException)
		{
			this.view = view;
			this.property = property;
			this.originalValue = originalValue;
			this.tryAbortRunWithException = tryAbortRunWithException;
			canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));
			writeState = AnimatedPropertyTracker.GetOrCreate(view, property).WriteState;
		}

		public void Write(double keyframeValue)
		{
			if (hasStopped)
			{
				return;
			}

			if (lastWrittenValue is null)
			{
				// A writer whose animation started after this run ticks after it in every frame, so its write would otherwise be the one the frame shows
				view.BatchCommitted += HandleBatchCommitted;
			}

			if (WasWrittenByAnotherWriter())
			{
				baseValue = writeState.ReadValue();
			}
			// A restore queued behind another writer's write lands over it, so the view no longer shows the value the run must ride on
			else if (writeState.TryTakeValueLandedByAnotherWriter(out var valueLandedByAnotherWriter))
			{
				baseValue = valueLandedByAnotherWriter;
			}

			this.keyframeValue = keyframeValue;
			WriteComposedValue();
		}

		public void Stop()
		{
			hasStopped = true;
			view.BatchCommitted -= HandleBatchCommitted;
		}

		// The next run's tracker reads a restore that BindableObject deferred, such as one made inside this composer's own write, from the write state
		public void RestoreValue(double value)
		{
			var valueBeforeWrite = view.GetValue(property);
			var isNestedInAnotherWriteOfTheProperty = writeState.IsWriting;

			try
			{
				view.SetValueFromRenderer(property, value);
			}
			finally
			{
				writeState.RecordHandlerWrite(valueBeforeWrite, value);

				if (isNestedInAnotherWriteOfTheProperty)
				{
					writeState.TrackQueuedNestedWrite(value);
				}
			}
		}

		// A PropertyChanged handler can end the run inside this composer's write, before lastWrittenValue holds that write
		public double GetValueToRestore() => !isWriting && WasWrittenByAnotherWriter() ? writeState.ReadValue() : baseValue;

		void HandleBatchCommitted(object? sender, EventArgs e)
		{
			// A PropertyChanged handler that batches the view raises this inside this composer's own write, and MAUI raises it from
			// the invocation list it read before a handler earlier in that list ended the run
			if (!hasStopped && !isWriting && WasWrittenByAnotherWriter())
			{
				baseValue = writeState.ReadValue();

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
		}

		bool WasWrittenByAnotherWriter()
		{
			var currentValue = view.GetValue(property);
			var isLastWrittenValue = canSeeAnEqualWrite ? ReferenceEquals(currentValue, lastWrittenValue) : Equals(currentValue, lastWrittenValue);

			return !isLastWrittenValue && !(deferredComposedValue is double composedValue && Equals(currentValue, composedValue));
		}

		void WriteComposedValue()
		{
			var composedValue = keyframeValue + (baseValue - originalValue);
			var valueBeforeWrite = view.GetValue(property);
			var isNestedInAnotherWriteOfTheProperty = writeState.IsWriting;
			var hasHandlerThrown = false;
			isWriting = true;
			writeState.IsWriting = true;
			try
			{
				// Adding 0 when nothing else writes the property keeps every frame exactly the keyframe's value
				view.SetValueFromRenderer(property, composedValue);
			}
			catch
			{
				hasHandlerThrown = true;
				throw;
			}
			finally
			{
				isWriting = false;
				writeState.IsWriting = isNestedInAnotherWriteOfTheProperty;

				if (isNestedInAnotherWriteOfTheProperty)
				{
					writeState.TrackQueuedNestedWrite(composedValue);
				}
				else
				{
					writeState.StopTrackingQueuedNestedWrites();

					// The restore landed over the other writer's local value, and translations end at the other writer's value.
					// Not after a throw: MAUI leaves that property unable to change
					if (writeState.TryTakeWriteByAnotherWriterHiddenByARestore(out var valueWrittenByAnotherWriter) && !hasHandlerThrown)
					{
						view.SetValue(property, valueWrittenByAnotherWriter);
					}
				}

				// Read back even when a handler throws, and a handler's own write inside this one is not this composer's.
				// An unreplaced box means BindableObject deferred the write, see AnimatedWriteState.RecordHandlerWrite
				var storedValue = view.GetValue(property);
				var wasDeferred = canSeeAnEqualWrite && ReferenceEquals(storedValue, valueBeforeWrite);

				deferredComposedValue = wasDeferred ? composedValue : null;
				lastWrittenValue = wasDeferred || Equals(storedValue, composedValue) ? storedValue : new object();
			}
		}
	}
}
