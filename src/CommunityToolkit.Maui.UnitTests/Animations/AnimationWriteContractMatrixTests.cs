using System.Collections.Concurrent;
using System.Globalization;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// Checks every scenario against the animation write contract (AnimationWriteContract.md): P0 in every row, P1 or P2 through shadow views, the limits only in their documented form
public class AnimationWriteContractMatrixTests : BaseAnimationTest
{
	// .NET MAUI's FadeToAsync ends at 0.15000000000000002 where the shadow replays its target, 0.15
	const double shadowValueTolerance = 1e-9;

	static readonly ConcurrentDictionary<string, MatrixOutcome> outcomes = new(StringComparer.Ordinal);

	static readonly ConcurrentDictionary<string, int> judgedRowCountsByGroup = new(StringComparer.Ordinal);

	public static IEnumerable<TheoryDataRow<string>> Scenarios { get; } = [.. MatrixScenarios.All.Select(scenario => new TheoryDataRow<string>(scenario.Key) { TestDisplayName = $"Matrix {scenario.Family}: {scenario.Name}" })];

	[Theory]
	[MemberData(nameof(Scenarios))]
	public void Animate_KeepsTheAnimationWriteContract(string scenarioKey)
	{
		var scenario = MatrixScenarios.ByKey[scenarioKey];

		try
		{
			var outcome = GetOutcome(scenario);
			var failures = JudgeP0(outcome).Concat(JudgeP1AndP2(outcome)).Concat(JudgeTheSameRule(outcome)).Concat(JudgeTheTranslationFrames(outcome)).ToList();

			if (failures.Count > 0)
			{
				Assert.Fail(string.Join(Environment.NewLine, failures) + Environment.NewLine + "Trace: " + outcome.Trace);
			}
		}
		finally
		{
			ReleaseTheGroupsOutcomesOnceEveryRowIsJudged(scenario);
		}
	}

	[Fact]
	public void Scenarios_HaveUniqueNames()
	{
		Assert.Equal(MatrixScenarios.All.Count, MatrixScenarios.DistinctNameCount);
	}

	// The rows of a group run together so P2-same-rule can compare them, and each row then reads its own outcome
	static MatrixOutcome GetOutcome(MatrixScenario scenario)
	{
		if (!outcomes.ContainsKey(scenario.Key))
		{
			foreach (var member in MatrixScenarios.ByGroup[scenario.GroupName])
			{
				outcomes.TryAdd(member.Key, MatrixScenarioRunner.Run(member));
			}
		}

		return outcomes[scenario.Key];
	}

	// Kept to the end of a full run, the outcomes of every row made each later full garbage collection slow enough to time out PopupServiceTests
	static void ReleaseTheGroupsOutcomesOnceEveryRowIsJudged(MatrixScenario scenario)
	{
		var groupName = scenario.GroupName;
		var group = MatrixScenarios.ByGroup[groupName];

		var judgedRowCount = judgedRowCountsByGroup.AddOrUpdate(groupName, 1, (_, previousJudgedRowCount) => previousJudgedRowCount + 1);

		if (judgedRowCount < group.Count)
		{
			return;
		}

		judgedRowCountsByGroup.TryRemove(groupName, out _);

		foreach (var member in group)
		{
			outcomes.TryRemove(member.Key, out _);
		}
	}

	static IEnumerable<string> JudgeP0(MatrixOutcome outcome)
	{
		foreach (var problem in outcome.ScenarioProblems)
		{
			yield return problem.StartsWith("P0", StringComparison.Ordinal) ? problem : "MATRIX: " + problem;
		}

		var isAmbiguousEqualWriteChain = outcome.Chains.LastOrDefault() is ChainFacts lastChain && lastChain.WereAllExternalWritesEqualToTheValueTheyReplaced;
		var endSnapshot = outcome.Snapshots.FirstOrDefault();
		var primaryPropertyName = MatrixAnimations.GetPrimaryProperty(outcome.Scenario.Animation).PropertyName;
		var shadowMomentsOfTheActualOutcome = GetShadowMomentsOfMauisOwnDesyncs(outcome);

		ViewSnapshot? previousSnapshot = null;

		foreach (var snapshot in outcome.Snapshots)
		{
			var isTheLimitL2ShapeOfThePrimaryProperty = false;

			foreach (var propertySnapshot in snapshot.Properties)
			{
				var isInSync = propertySnapshot.ViewValue == propertySnapshot.PlatformValue && propertySnapshot.ViewValue == propertySnapshot.LastNotifiedValue;

				if (isInSync)
				{
					continue;
				}

				// L1 excuses only the writes that never land: the platform update MAUI skipped after the throw is still possible through IElementHandler.UpdateValue
				if (propertySnapshot.PropertyName == outcome.StuckPropertyName)
				{
					yield return Invariant($"P0-a {snapshot.Moment}: {propertySnapshot.PropertyName}, whose handler threw, view {propertySnapshot.ViewValue}, platform view {propertySnapshot.PlatformValue}, last PropertyChanged {propertySnapshot.LastNotifiedValue} (throwing write {outcome.ValueOfTheThrowingWrite}, platform view before it {outcome.PlatformValueBeforeTheThrowingWrite})");
					continue;
				}

				// Without any run, .NET MAUI shows the same value without a PropertyChanged here (a local value under an active VisualState over a TwoWay binding)
				if (propertySnapshot.PropertyName == primaryPropertyName && shadowMomentsOfTheActualOutcome.Exists(shadowMoment => shadowMoment.Moment == snapshot.Moment
					&& shadowMoment.ViewValue != shadowMoment.LastNotifiedValue && shadowMoment.ViewValue == propertySnapshot.ViewValue && shadowMoment.LastNotifiedValue == propertySnapshot.LastNotifiedValue))
				{
					continue;
				}

				// L12: a handler's local nested write goes under the active VisualState without a PropertyChanged, so only the platform view can follow the state's value
				if (outcome.Scenario.Start is StartingValueSource.VisualStateSetterOverALocalValue && outcome.Scenario.Moment is WriteMoment.OnEveryFrame && propertySnapshot.PropertyName == primaryPropertyName
					&& propertySnapshot.ViewValue == propertySnapshot.PlatformValue && propertySnapshot.LastNotifiedValue == outcome.ValueOfTheLastPropertyChangedInWhichAHandlerWrote)
				{
					continue;
				}

				// L2: an equal-value write that counted as the animation's own surfaces only at a later lower-ranked write, which leaves the platform view where it was
				if (isAmbiguousEqualWriteChain && previousSnapshot is not null
					&& propertySnapshot.ViewValue == outcome.ValueTheAmbiguousWriteWrote
					&& propertySnapshot.PlatformValue == previousSnapshot.Properties.First(previousProperty => previousProperty.PropertyName == propertySnapshot.PropertyName).PlatformValue)
				{
					isTheLimitL2ShapeOfThePrimaryProperty |= propertySnapshot.PropertyName == primaryPropertyName;
					continue;
				}

				yield return Invariant($"P0-a {snapshot.Moment}: {propertySnapshot.PropertyName} view {propertySnapshot.ViewValue}, platform view {propertySnapshot.PlatformValue}, last PropertyChanged {propertySnapshot.LastNotifiedValue}");
			}

			// L1: a later source change of the property whose handler threw never reaches the view, but the throwing write reached the source unless the source was already out of sync at the throw
			var isPrimaryStuckAfterTheEnd = primaryPropertyName == outcome.StuckPropertyName && (!ReferenceEquals(snapshot, endSnapshot) || outcome.WasTheTwoWaySourceOutOfSyncAtTheThrow);

			// ClearValue never writes a TwoWay binding's source, and a lower write that BindableObject stores silently never reaches it, so without any run the source can already differ from the view
			var primaryViewValue = snapshot.Properties.First(propertySnapshot => propertySnapshot.PropertyName == primaryPropertyName).ViewValue;
			var isMauisOwnSourceDesync = shadowMomentsOfTheActualOutcome.Exists(shadowMoment => shadowMoment.Moment == snapshot.Moment && shadowMoment.TwoWaySourceValue is double shadowSourceValue
				&& shadowSourceValue != shadowMoment.ViewValue && shadowSourceValue == snapshot.TwoWaySourceValue && shadowMoment.ViewValue == primaryViewValue);

			// The lower write that shows the equal write's value under limit L2 stores it silently, so a TwoWay source keeps what the platform view shows
			var isTheSourceLeftWhereTheLimitL2ShapeLeftIt = isTheLimitL2ShapeOfThePrimaryProperty && snapshot.TwoWaySourceValue == previousSnapshot?.TwoWaySourceValue;

			if (snapshot.TwoWaySourceValue is double sourceValue && snapshot.ExpectedTwoWaySourceValue is double expectedSourceValue && sourceValue != expectedSourceValue && !isPrimaryStuckAfterTheEnd && !isMauisOwnSourceDesync
				&& !isTheSourceLeftWhereTheLimitL2ShapeLeftIt)
			{
				yield return Invariant($"P0-b {snapshot.Moment}: the TwoWay source holds {sourceValue}, the view {expectedSourceValue}");
			}

			previousSnapshot = snapshot;
		}

		foreach (var run in outcome.Runs)
		{
			// L1: the property whose handler threw stays being set with its writes queued for good
			var queuedProperties = run.PropertiesBeingSetWithQueuedWritesWhenItEnded.Where(queued => !queued.StartsWith(outcome.StuckPropertyName + " ", StringComparison.Ordinal)).ToList();

			if (queuedProperties.Count > 0)
			{
				yield return $"P0-c: the {run.Label}'s Task ended while {string.Join(", ", queuedProperties)} still had writes queued";
			}

			if (run.WasTheLastToEnd && !run.DidAnythingActAfterItEnded && endSnapshot is not null)
			{
				foreach (var propertySnapshot in endSnapshot.Properties.Where(endProperty => endProperty.PropertyName != outcome.StuckPropertyName))
				{
					if (run.ValuesWhenItEnded.TryGetValue(propertySnapshot.PropertyName, out var valueWhenItEnded) && valueWhenItEnded != propertySnapshot.ViewValue)
					{
						yield return Invariant($"P0-c: the {run.Label}'s Task ended before its end value was visible: {propertySnapshot.PropertyName} was {valueWhenItEnded} then, {propertySnapshot.ViewValue} at the end");
					}
				}
			}

			var (expectedStatus, expectedException) = run.ThrownInsideItsWriteBeforeItEnded is Exception thrown
				? (TaskStatus.Faulted, thrown)
				: run.WasCancelledBeforeItEnded ? (TaskStatus.Canceled, null) : (TaskStatus.RanToCompletion, (Exception?)null);

			if (run.Status != expectedStatus || (expectedException is not null && !ReferenceEquals(run.Exception, expectedException)))
			{
				yield return $"P0-d: the {run.Label}'s Task is {run.Status}{(run.Exception is null ? string.Empty : $" ({run.Exception.GetType().Name})")}, expected {expectedStatus}";
			}
		}

		var wasThrownAfterItsRunEnded = outcome.ThrownException is not null && outcome.Runs.TrueForAll(run => !ReferenceEquals(run.ThrownInsideItsWriteBeforeItEnded, outcome.ThrownException));

		foreach (var escaped in outcome.EscapedExceptions)
		{
			// L5: a handler that throws after its run's Task ended has no Task left to fault, so its exception goes on to .NET MAUI's frame
			if (wasThrownAfterItsRunEnded && outcome.EscapedHandlerExceptions.Count is 1 && escaped.StartsWith(nameof(MatrixHandlerException), StringComparison.Ordinal))
			{
				continue;
			}

			yield return $"P0-d: an exception escaped a frame or a continuation: {escaped}";
		}

		foreach (var change in outcome.ChangesAfterTheLastRunEnded)
		{
			yield return $"P0-d: {change}";
		}

		foreach (var write in outcome.WritesAfterARunsEndWrite)
		{
			yield return $"P0-d: {write}";
		}

		// Not a limit: MAUI's AbortAnimation loop ends a run started under its handle only while a restore runs inside that abort
		if (outcome.WasTheRunStartedInTheRestoreAbortedAtOnce)
		{
			yield return "P0-d: the run started inside the restore's PropertyChanged ended at once without being cancelled, replaced or completed";
		}

		if (outcome.WasTheAppsOwnAnimationAborted)
		{
			yield return "P0-d: the app's own .NET MAUI animation that stopped the run was aborted";
		}
	}

	// Only a shadow with every other write and no write of the runs shows what .NET MAUI does without them: R as a handler value is the runs' own write, which over a lower value
	// makes the very desync P2-restore-handler must not make (M3), and limit L2's replay leaves out external writes that did happen.
	// P1 and P2 do not judge a P0-only row's end, so its shadows excuse a desync whatever the row ended at; limit L10's shadow writes R after a frame, as the run does
	static List<ShadowMoment> GetShadowMomentsOfMauisOwnDesyncs(MatrixOutcome outcome) => outcome.Scenario.IsP0Only
		? [.. GetAllowedOutcomes(outcome)
			.Where(expected => !expected.DoTheEqualWritesInsideAWriteCountAsTheAnimationsOwn && !expected.DoesTheShadowKeepTheFrameUnderABinding
				&& (expected.DoesTheShadowWriteTheOriginalValueAfterAFrame || !expected.ChainOutcomes.Contains(ChainOutcome.OriginalValueAsAHandlerValue)))
			.SelectMany(expected => expected.Moments)]
		: [.. GetMatchingOutcomes(outcome)
			.Where(expected => !expected.ChainOutcomes.Contains(ChainOutcome.OriginalValueAsAHandlerValue) && !expected.DoTheEqualWritesInsideAWriteCountAsTheAnimationsOwn && !expected.DoesTheShadowKeepTheFrameUnderABinding
				&& !expected.DoesTheShadowWriteTheOriginalValueAfterAFrame)
			.SelectMany(expected => expected.Moments),

		// Limit L8's shadow excuses only a desync that shows the frame a binding kept under it, whatever the run ended with above that frame
		.. GetMatchingOutcomes(outcome)
			.Where(expected => expected.DoesTheShadowKeepTheFrameUnderABinding)
			.SelectMany(expected => expected.Moments.Where(moment => moment.ViewValue == outcome.ValueOfTheFrameKeptUnderABinding))];

	static IEnumerable<string> JudgeP1AndP2(MatrixOutcome outcome)
	{
		if (outcome.Scenario.IsP0Only || outcome.ScenarioProblems.Count > 0 || outcome.Chains.Count is 0)
		{
			yield break;
		}

		var primaryProperty = MatrixAnimations.GetPrimaryProperty(outcome.Scenario.Animation);

		if (outcome.StuckPropertyName != primaryProperty.PropertyName)
		{
			var matchingOutcomes = GetMatchingOutcomes(outcome);

			if (matchingOutcomes.Count is 0)
			{
				var lastChain = outcome.Chains[^1];
				var rule = !lastChain.DidAnExternalWriteLand ? "P1" : lastChain.WereAllExternalWritesEqualToTheValueTheyReplaced ? "P1 or P2 (limit L2)" : "P2-defined";
				var allowed = GetAllowedOutcomes(outcome).Select(expected => Invariant($"{expected.Name} = ({expected.EndValue}, {expected.ValueAfterTheLaterChange})"));

				var laterStep = outcome.Scenario.LaterStep is LaterStep.None ? string.Empty : Invariant($", then {outcome.ActualValueAfterTheLaterStep} after the later step");
				var allowedWithTheLaterStep = outcome.Scenario.LaterStep is LaterStep.None
					? allowed
					: GetAllowedOutcomes(outcome).Select(expected => Invariant($"{expected.Name} = ({expected.EndValue}, {expected.ValueAfterTheLaterChange}, {expected.ValueAfterTheLaterStep})"));

				yield return Invariant($"{rule}: {primaryProperty.PropertyName} ends at {outcome.ActualEndValue} and shows {outcome.ActualValueAfterTheLaterChange} after a later change of its starting value source{laterStep}; allowed (end, after the change{(outcome.Scenario.LaterStep is LaterStep.None ? string.Empty : ", after the later step")}): {string.Join("; ", allowedWithTheLaterStep)}");
			}
		}

		var endSnapshot = outcome.Snapshots.FirstOrDefault();

		foreach (var secondary in endSnapshot?.Properties.Where(endProperty => endProperty.PropertyName != primaryProperty.PropertyName && endProperty.PropertyName != outcome.StuckPropertyName) ?? [])
		{
			var localStartValue = MatrixValues.GetLocalStartValue(MatrixValues.AnimatableProperties.First(animatable => animatable.PropertyName == secondary.PropertyName));

			if (secondary.PropertyName == outcome.OtherAnimatedPropertyWrittenByTheApp)
			{
				// P2 on a local start: the original as a local value or the app's value; a handler value over the app's value fails P0-a at the binding written after the end
				if (secondary.ViewValue != localStartValue && secondary.ViewValue != outcome.ValueTheAppWroteToTheOtherAnimatedProperty)
				{
					yield return Invariant($"P2-defined: {secondary.PropertyName}, which the app wrote, ends at {secondary.ViewValue} instead of its local value {localStartValue} or the app's value {outcome.ValueTheAppWroteToTheOtherAnimatedProperty}");
				}
			}
			else if (secondary.ViewValue != localStartValue)
			{
				yield return Invariant($"P1: {secondary.PropertyName}, which nothing else wrote, ends at {secondary.ViewValue} instead of its local value {localStartValue}");
			}
		}
	}

	static IEnumerable<string> JudgeTheSameRule(MatrixOutcome outcome)
	{
		if (!IsJudgedAsP2(outcome))
		{
			yield break;
		}

		var ownOutcomes = GetLastChainOutcomesThatMatch(outcome);

		if (ownOutcomes.Count is 0)
		{
			yield break;
		}

		var others = MatrixScenarios.ByGroup[outcome.Scenario.GroupName]
			.Where(member => member != outcome.Scenario)
			.Select(member => outcomes.TryGetValue(member.Key, out var memberOutcome) ? memberOutcome : null)
			.OfType<MatrixOutcome>()
			.Where(IsJudgedAsP2)
			.Select(memberOutcome => (memberOutcome.Scenario, Outcomes: GetLastChainOutcomesThatMatch(memberOutcome)))
			.Where(member => member.Outcomes.Count > 0)
			.ToList();

		var shared = new HashSet<ChainOutcome>(ownOutcomes);

		foreach (var other in others)
		{
			shared.IntersectWith(other.Outcomes);
		}

		if (shared.Count is 0)
		{
			var othersDescription = others.Select(other => $"{other.Scenario.Animation}{(other.Scenario.SecondAnimation == other.Scenario.Animation ? string.Empty : $" by {other.Scenario.SecondAnimation}")}: {string.Join("/", other.Outcomes)}");
			yield return $"P2-same-rule: this row ends {string.Join("/", ownOutcomes)}, the other animations of its kind class end {string.Join("; ", othersDescription)}";
		}
	}

	// Adding the offsets to a nested write of its own frame would add the run's offset again in every frame (AnimationWriteContract.md, Translation frames)
	static IEnumerable<string> JudgeTheTranslationFrames(MatrixOutcome outcome)
	{
		if (!outcome.Scenario.IsJudgedByTheTranslationFrameRule || outcome.ScenarioProblems.Count > 0)
		{
			yield break;
		}

		var step = GetTheStepOfTheNestedWrites(outcome.Scenario);
		var (lowestOffset, highestOffset) = outcome.KeyframeOffsets;
		var lowestAllowed = outcome.OriginalValue + lowestOffset - step - shadowValueTolerance;
		var highestAllowed = outcome.OriginalValue + highestOffset + step + shadowValueTolerance;

		var indexOutOfRange = outcome.FramesOfTheFirstRun.FindIndex(frame => frame < lowestAllowed || frame > highestAllowed);

		if (indexOutOfRange >= 0)
		{
			yield return Invariant($"Translation frames: the first run wrote {outcome.FramesOfTheFirstRun[indexOutOfRange]}, outside its keyframe offsets [{lowestOffset}, {highestOffset}] around the original value {outcome.OriginalValue}, widened by {step}");
		}
	}

	// The matrix cannot tell the rounding binding's write-back from the run's own frame, and a rounding or farther nested write lands up to a grid step away
	static double GetTheStepOfTheNestedWrites(MatrixScenario scenario) => scenario.IsP0Only ? 0.5
		: scenario.Write is OtherWrite.HandlerRoundsFramesToAGrid or OtherWrite.HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged or OtherWrite.HandlerSetsAFrameFartherThenTheNextWithinRoundOff
			? MatrixValues.GetGridStep(MatrixAnimations.GetPrimaryProperty(scenario.Animation))
		: 0;

	static bool IsJudgedAsP2(MatrixOutcome outcome) =>
		!outcome.Scenario.IsP0Only && outcome.ScenarioProblems.Count is 0 && outcome.Chains.Count > 0
		&& outcome.Chains[^1].DidAnExternalWriteLand && !outcome.Chains[^1].WereAllExternalWritesEqualToTheValueTheyReplaced
		&& outcome.StuckPropertyName != MatrixAnimations.GetPrimaryProperty(outcome.Scenario.Animation).PropertyName;

	static HashSet<ChainOutcome> GetLastChainOutcomesThatMatch(MatrixOutcome outcome) => [.. GetMatchingOutcomes(outcome).Select(expected => expected.ChainOutcomes[^1])];

	static List<ExpectedOutcome> GetMatchingOutcomes(MatrixOutcome outcome) =>
		[.. GetAllowedOutcomes(outcome).Where(expected => IsTheShadowsValue(outcome.ActualEndValue, expected.EndValue) && IsTheShadowsValue(outcome.ActualValueAfterTheLaterChange, expected.ValueAfterTheLaterChange)
			&& (outcome.Scenario.LaterStep is LaterStep.None || IsTheShadowsValue(outcome.ActualValueAfterTheLaterStep, expected.ValueAfterTheLaterStep)))];

	static bool IsTheShadowsValue(double viewValue, double shadowValue) => Math.Abs(viewValue - shadowValue) < shadowValueTolerance;

	static IEnumerable<ExpectedOutcome> GetAllowedOutcomes(MatrixOutcome outcome) =>
		outcome.ExpectedOutcomes.Where(expected => expected.ChainOutcomes.Select((chainOutcome, index) => IsAllowed(outcome.Chains[index], chainOutcome)).All(isAllowed => isAllowed) && IsTheDocumentedOutcomeOfAnEqualWrite(outcome, expected));

	// AnimationWriteContract.md L2, in a chain that one run plays alone: only the end is documented, since the handler's write is a real local value whatever the Toolkit
	// counts it as, so the value after the later change follows .NET MAUI
	static bool IsTheDocumentedOutcomeOfAnEqualWrite(MatrixOutcome outcome, ExpectedOutcome expected)
	{
		var scenario = outcome.Scenario;
		var doesASecondRunAnimateTheProperty = MatrixScenarios.DoesEndingStartASecondRun(scenario.Ending) && MatrixAnimations.GetAnimatedProperties(scenario.SecondAnimation).Contains(MatrixAnimations.GetPrimaryProperty(scenario.Animation));

		if (outcome.Chains.Count is not 1 || !outcome.Chains[0].WereAllExternalWritesEqualToTheValueTheyReplaced || !outcome.AreTheEqualWritesInsideAWriteHandlerWrites || doesASecondRunAnimateTheProperty)
		{
			return true;
		}

		var isTheEqualWriteTheAnimationsOwn = MatrixAnimations.GetKind(scenario.Animation) is AnimatedPropertyKind.Translation
			|| MatrixScenarios.DoesABindingWriteEveryValueBack(scenario) || outcome.WereTheEqualWritesInsideTheChainsFirstChange;
		var documentedEndValue = isTheEqualWriteTheAnimationsOwn
			? outcome.OriginalValue
			: outcome.ExpectedOutcomes.First(other => !other.DoTheEqualWritesInsideAWriteCountAsTheAnimationsOwn && other.ChainOutcomes[0] is ChainOutcome.UnderlyingValue).EndValue;

		return IsTheShadowsValue(expected.EndValue, documentedEndValue);
	}

	static bool IsAllowed(ChainFacts chain, ChainOutcome chainOutcome)
	{
		// L2 chains may count the equal write as the animation's own (P1) or as an external write (P2)
		if (!chain.DidAnExternalWriteLand)
		{
			return chainOutcome is ChainOutcome.UnderlyingValue or ChainOutcome.OriginalValueAsAHandlerValue;
		}

		return true;
	}

	static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}