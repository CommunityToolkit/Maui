using System.Collections.Concurrent;
using System.Globalization;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// Checks every scenario against the animation write contract (impl4/CONTRACT.md): P0 in every row, P1 or P2 through shadow views, the limits only in their documented form
public class AnimationWriteContractMatrixTests : BaseAnimationTest
{
	static readonly ConcurrentDictionary<string, MatrixOutcome> outcomes = new(StringComparer.Ordinal);

	public static IEnumerable<TheoryDataRow<string>> Scenarios { get; } = [.. MatrixScenarios.All.Select(scenario => new TheoryDataRow<string>(scenario.Key) { TestDisplayName = $"Matrix {scenario.Family}: {scenario.Name}" })];

	[Theory]
	[MemberData(nameof(Scenarios))]
	public void Animate_KeepsTheAnimationWriteContract(string scenarioKey)
	{
		var outcome = GetOutcome(MatrixScenarios.ByKey[scenarioKey]);
		var failures = JudgeP0(outcome).Concat(JudgeP1AndP2(outcome)).Concat(JudgeTheSameRule(outcome)).ToList();

		if (failures.Count > 0)
		{
			Assert.Fail(string.Join(Environment.NewLine, failures) + Environment.NewLine + "Trace: " + outcome.Trace);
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

	static IEnumerable<string> JudgeP0(MatrixOutcome outcome)
	{
		foreach (var problem in outcome.ScenarioProblems)
		{
			yield return problem.StartsWith("P0", StringComparison.Ordinal) ? problem : "MATRIX: " + problem;
		}

		var isAmbiguousEqualWriteChain = outcome.Chains.LastOrDefault() is ChainFacts lastChain && lastChain.WereAllOtherWritesEqualToTheValueTheyReplaced;
		var endSnapshot = outcome.Snapshots.FirstOrDefault();

		foreach (var snapshot in outcome.Snapshots)
		{
			foreach (var propertySnapshot in snapshot.Properties)
			{
				var isInSync = propertySnapshot.ViewValue == propertySnapshot.PlatformValue && propertySnapshot.ViewValue == propertySnapshot.LastNotifiedValue;

				if (isInSync)
				{
					continue;
				}

				if (propertySnapshot.PropertyName == outcome.StuckPropertyName)
				{
					// L1: .NET MAUI leaves IsBeingSet set on the property whose handler threw and skips the platform update of that write
					var isAsDocumented = propertySnapshot.ViewValue == outcome.ValueOfTheThrowingWrite
						&& (propertySnapshot.PlatformValue == outcome.PlatformValueBeforeTheThrowingWrite || propertySnapshot.PlatformValue == propertySnapshot.ViewValue);

					if (!isAsDocumented)
					{
						yield return Invariant($"P0-a (limit L1 not as documented) {snapshot.Moment}: {propertySnapshot.PropertyName} view {propertySnapshot.ViewValue}, platform {propertySnapshot.PlatformValue}, throwing write {outcome.ValueOfTheThrowingWrite}, platform before it {outcome.PlatformValueBeforeTheThrowingWrite}");
					}

					continue;
				}

				// L2: an equal-value write that counted as the animation's own surfaces only at a later lower-ranked write
				if (isAmbiguousEqualWriteChain && endSnapshot is not null && !ReferenceEquals(snapshot, endSnapshot)
					&& propertySnapshot.ViewValue == outcome.ValueTheAmbiguousWriteWrote
					&& propertySnapshot.PlatformValue == endSnapshot.Properties.First(endProperty => endProperty.PropertyName == propertySnapshot.PropertyName).ViewValue)
				{
					continue;
				}

				yield return Invariant($"P0-a {snapshot.Moment}: {propertySnapshot.PropertyName} view {propertySnapshot.ViewValue}, platform view {propertySnapshot.PlatformValue}, last PropertyChanged {propertySnapshot.LastNotifiedValue}");
			}

			if (snapshot.TwoWaySourceValue is double sourceValue && snapshot.ExpectedTwoWaySourceValue is double expectedSourceValue && sourceValue != expectedSourceValue
				&& MatrixAnimations.GetPrimaryProperty(outcome.Scenario.Animation).PropertyName != outcome.StuckPropertyName)
			{
				yield return Invariant($"P0-b {snapshot.Moment}: the TwoWay source holds {sourceValue}, the view {expectedSourceValue}");
			}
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
	}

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
				var rule = !lastChain.DidAnotherWriterWrite ? "P1" : lastChain.WereAllOtherWritesEqualToTheValueTheyReplaced ? "P1 or P2 (limit L2)" : "P2-defined";
				var allowed = GetAllowedOutcomes(outcome).Select(expected => Invariant($"{expected.Name} = ({expected.EndValue}, {expected.ValueAfterTheLaterChange})"));

				yield return Invariant($"{rule}: {primaryProperty.PropertyName} ends at {outcome.ActualEndValue} and shows {outcome.ActualValueAfterTheLaterChange} after a later change of its starting value source; allowed (end, after the change): {string.Join("; ", allowed)}");
			}
		}

		var endSnapshot = outcome.Snapshots.FirstOrDefault();

		foreach (var secondary in endSnapshot?.Properties.Where(endProperty => endProperty.PropertyName != primaryProperty.PropertyName && endProperty.PropertyName != outcome.StuckPropertyName) ?? [])
		{
			var localStartValue = MatrixValues.GetLocalStartValue(MatrixValues.AnimatableProperties.First(animatable => animatable.PropertyName == secondary.PropertyName));

			if (secondary.ViewValue != localStartValue)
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

	static bool IsJudgedAsP2(MatrixOutcome outcome) =>
		!outcome.Scenario.IsP0Only && outcome.ScenarioProblems.Count is 0 && outcome.Chains.Count > 0
		&& outcome.Chains[^1].DidAnotherWriterWrite && !outcome.Chains[^1].WereAllOtherWritesEqualToTheValueTheyReplaced
		&& outcome.StuckPropertyName != MatrixAnimations.GetPrimaryProperty(outcome.Scenario.Animation).PropertyName;

	static HashSet<ChainOutcome> GetLastChainOutcomesThatMatch(MatrixOutcome outcome) => [.. GetMatchingOutcomes(outcome).Select(expected => expected.ChainOutcomes[^1])];

	static List<ExpectedOutcome> GetMatchingOutcomes(MatrixOutcome outcome) =>
		[.. GetAllowedOutcomes(outcome).Where(expected => expected.EndValue == outcome.ActualEndValue && expected.ValueAfterTheLaterChange == outcome.ActualValueAfterTheLaterChange)];

	static IEnumerable<ExpectedOutcome> GetAllowedOutcomes(MatrixOutcome outcome) =>
		outcome.ExpectedOutcomes.Where(expected => expected.ChainOutcomes.Select((chainOutcome, index) => IsAllowed(outcome.Chains[index], chainOutcome)).All(isAllowed => isAllowed));

	static bool IsAllowed(ChainFacts chain, ChainOutcome chainOutcome)
	{
		// L2 chains may count the equal write as the animation's own (P1) or as another writer's (P2)
		if (!chain.DidAnotherWriterWrite)
		{
			return chainOutcome is ChainOutcome.UnderlyingValue or ChainOutcome.OriginalValueAsAHandlerValue;
		}

		return true;
	}

	static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
