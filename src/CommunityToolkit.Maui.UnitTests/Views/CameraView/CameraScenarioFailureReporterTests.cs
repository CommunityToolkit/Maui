using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraScenarioFailureReporterTests
{
	[Fact]
	public void ReportsOnlyTheFirstFrameFailureOfASession()
	{
		var reports = new List<CameraScenarioException>();
		var reporter = CreateReporter(reports);

		reporter.ReportFrameFailure(new InvalidOperationException("one"));
		reporter.ReportFrameFailure(new InvalidOperationException("two"));
		reporter.ReportFrameFailure(new InvalidOperationException("three"));
		Assert.Single(reports);

		reporter.RecordFrameSuccess();
		reporter.ReportFrameFailure(new InvalidOperationException("four"));
		Assert.Single(reports);

		CreateReporter(reports).ReportFrameFailure(new InvalidOperationException("next session"));
		Assert.Equal(2, reports.Count);
	}

	[Fact]
	public void ReportsNoFrameFailureAfterItStopped()
	{
		var reports = new List<CameraScenarioException>();
		var reporter = CreateReporter(reports);

		reporter.StopReportingFrameFailures();
		reporter.ReportFrameFailure(new InvalidOperationException("late frame"));
		Assert.Empty(reports);

		reporter.ReportAttachFailure(new InvalidOperationException("attach"));
		reporter.ReportDetachFailure(new InvalidOperationException("detach"));
		Assert.Equal(2, reports.Count);
	}

	[Fact]
	public void ReportsEveryAttachFailureWithScenarioAndInnerException()
	{
		var scenario = new TestScenario();
		var reports = new List<CameraScenarioException>();
		var reporter = new CameraScenarioFailureReporter(scenario, reports.Add);
		var first = new InvalidOperationException("first");
		var second = new InvalidOperationException("second");

		reporter.ReportAttachFailure(first);
		reporter.ReportAttachFailure(second);

		Assert.Equal(2, reports.Count);
		Assert.All(reports, report => Assert.Same(scenario, report.Scenario));
		Assert.Same(first, reports[0].InnerException);
		Assert.Same(second, reports[1].InnerException);
	}

	static CameraScenarioFailureReporter CreateReporter(List<CameraScenarioException> reports) => new(new TestScenario(), reports.Add);

	sealed class TestScenario : PlatformCameraScenario;
}
