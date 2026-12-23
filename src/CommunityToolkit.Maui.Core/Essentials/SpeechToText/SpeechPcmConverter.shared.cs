using System.Buffers.Binary;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Converts decoded PCM to the 16 kHz mono 16-bit little-endian PCM that the speech recognizers are fed.
/// Android's speech service aborts without reporting an error for some other sample rates (observed: 44.1 kHz and 22.05 kHz).
/// </summary>
sealed class SpeechPcmConverter
{
	public const int TargetSampleRate = 16000;

	const int sincHalfWidth = 16;

	readonly int inputSampleRate;
	readonly int inputChannelCount;
	readonly bool isFloatInput;
	readonly double cutoff;

	readonly int phaseStep;
	readonly double[]?[] weightsByPhase;

	double[] pendingSamples = new double[4096];
	byte[] outputScratch = new byte[8192];
	int pendingCount;
	long pendingFirstIndex;
	long nextOutputIndex;

	public SpeechPcmConverter(int inputSampleRate, int inputChannelCount, bool isFloatInput)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(inputSampleRate, 0);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(inputChannelCount, 0);

		this.inputSampleRate = inputSampleRate;
		this.inputChannelCount = inputChannelCount;
		this.isFloatInput = isFloatInput;
		cutoff = Math.Min(1.0, (double)TargetSampleRate / inputSampleRate);
		phaseStep = GreatestCommonDivisor(inputSampleRate, TargetSampleRate);
		weightsByPhase = new double[]?[TargetSampleRate / phaseStep];
	}

	public byte[] Convert(ReadOnlySpan<byte> decodedPcm)
	{
		AppendMonoSamples(decodedPcm);
		return ProduceOutput(isEndOfInput: false);
	}

	// The last samples need the window beyond the end of the input, which does not exist
	public byte[] Finish() => ProduceOutput(isEndOfInput: true);

	static int GreatestCommonDivisor(int first, int second) => second == 0 ? first : GreatestCommonDivisor(second, first % second);

	static double Sinc(double value) => value == 0 ? 1.0 : Math.Sin(Math.PI * value) / (Math.PI * value);

	static double HannWindow(double distance) =>
		Math.Abs(distance) <= sincHalfWidth ? 0.5 * (1 + Math.Cos(Math.PI * distance / sincHalfWidth)) : 0;

	void AppendMonoSamples(ReadOnlySpan<byte> decodedPcm)
	{
		var bytesPerSample = isFloatInput ? sizeof(float) : sizeof(short);
		var frameCount = decodedPcm.Length / (bytesPerSample * inputChannelCount);
		EnsurePendingCapacity(pendingCount + frameCount);

		for (var frame = 0; frame < frameCount; frame++)
		{
			double sum = 0;
			for (var channel = 0; channel < inputChannelCount; channel++)
			{
				var sampleStart = ((frame * inputChannelCount) + channel) * bytesPerSample;
				var sample = decodedPcm[sampleStart..];
				sum += isFloatInput
					? Math.Clamp(BinaryPrimitives.ReadSingleLittleEndian(sample), -1f, 1f) * short.MaxValue
					: BinaryPrimitives.ReadInt16LittleEndian(sample);
			}

			pendingSamples[pendingCount++] = sum / inputChannelCount;
		}
	}

	byte[] ProduceOutput(bool isEndOfInput)
	{
		var lastInputIndex = pendingFirstIndex + pendingCount - 1;
		var outputLength = 0;

		while (true)
		{
			var scaledPosition = nextOutputIndex * inputSampleRate;
			var centerIndex = scaledPosition / TargetSampleRate;
			var hasWholeWindow = centerIndex + sincHalfWidth <= lastInputIndex;
			var isInsideInput = centerIndex <= lastInputIndex;

			if (!(hasWholeWindow || (isEndOfInput && isInsideInput)))
			{
				break;
			}

			var value = (short)Math.Clamp(Math.Round(InterpolateAt(scaledPosition, centerIndex)), short.MinValue, short.MaxValue);
			EnsureOutputCapacity(outputLength + sizeof(short));
			BinaryPrimitives.WriteInt16LittleEndian(outputScratch.AsSpan(outputLength), value);
			outputLength += sizeof(short);
			nextOutputIndex++;
		}

		DiscardConsumedSamples(nextOutputIndex * inputSampleRate / TargetSampleRate);
		return outputScratch.AsSpan(0, outputLength).ToArray();
	}

	double InterpolateAt(long scaledPosition, long centerIndex)
	{
		if (inputSampleRate == TargetSampleRate)
		{
			return pendingSamples[centerIndex - pendingFirstIndex];
		}

		var weights = GetWeightsForPhase((int)(scaledPosition % TargetSampleRate / phaseStep));
		var windowStartIndex = centerIndex - (sincHalfWidth - 1);
		var firstIndex = Math.Max(windowStartIndex, pendingFirstIndex);
		var lastIndex = Math.Min(centerIndex + sincHalfWidth, pendingFirstIndex + pendingCount - 1);

		double weightedSum = 0;
		double weightTotal = 0;
		for (var index = firstIndex; index <= lastIndex; index++)
		{
			var weight = weights[index - windowStartIndex];
			weightedSum += weight * pendingSamples[index - pendingFirstIndex];
			weightTotal += weight;
		}

		return weightTotal == 0 ? 0 : weightedSum / weightTotal;
	}

	// The fractional position of an output sample repeats every TargetSampleRate / phaseStep output samples, so its filter taps are computed once per phase
	double[] GetWeightsForPhase(int phase)
	{
		if (weightsByPhase[phase] is double[] cachedWeights)
		{
			return cachedWeights;
		}

		var fraction = (double)phase * phaseStep / TargetSampleRate;
		var weights = new double[2 * sincHalfWidth];
		for (var tap = 0; tap < weights.Length; tap++)
		{
			var distance = fraction + (sincHalfWidth - 1) - tap;
			weights[tap] = cutoff * Sinc(cutoff * distance) * HannWindow(distance);
		}

		weightsByPhase[phase] = weights;
		return weights;
	}

	void EnsureOutputCapacity(int requiredLength)
	{
		if (requiredLength > outputScratch.Length)
		{
			Array.Resize(ref outputScratch, Math.Max(requiredLength, outputScratch.Length * 2));
		}
	}

	void DiscardConsumedSamples(long nextCenterIndex)
	{
		var firstNeededIndex = nextCenterIndex - (sincHalfWidth - 1);
		var discardCount = (int)Math.Clamp(firstNeededIndex - pendingFirstIndex, 0, pendingCount);
		if (discardCount == 0)
		{
			return;
		}

		Array.Copy(pendingSamples, discardCount, pendingSamples, 0, pendingCount - discardCount);
		pendingCount -= discardCount;
		pendingFirstIndex += discardCount;
	}

	void EnsurePendingCapacity(int requiredCount)
	{
		if (requiredCount > pendingSamples.Length)
		{
			Array.Resize(ref pendingSamples, Math.Max(requiredCount, pendingSamples.Length * 2));
		}
	}
}