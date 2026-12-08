using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraPreviewEffectFailureReporterTests
{
	[Fact]
	public void AttachFailuresAreReportedEveryTimeWithTheEffectAndTheCause()
	{
		var previewEffect = new TestPreviewEffect();
		var reports = new List<CameraPreviewEffectException>();
		var reporter = new CameraPreviewEffectFailureReporter(previewEffect, reports.Add);
		var cause = new InvalidOperationException("attach");

		reporter.ReportAttachFailure(cause);
		reporter.ReportAttachFailure(cause);

		Assert.Equal(2, reports.Count);
		Assert.All(reports, report =>
		{
			Assert.Same(previewEffect, report.PreviewEffect);
			Assert.Same(cause, report.InnerException);
		});
	}

	[Fact]
	public void EffectFailuresAreReportedOncePerAttachment()
	{
		var reports = new List<CameraPreviewEffectException>();
		var reporter = new CameraPreviewEffectFailureReporter(new TestPreviewEffect(), reports.Add);
		var firstFailure = new InvalidOperationException("first");

		reporter.ReportEffectFailure(firstFailure);
		reporter.ReportEffectFailure(new InvalidOperationException("second"));

		Assert.Same(firstFailure, Assert.Single(reports).InnerException);
	}

	[Fact]
	public void NothingIsReportedAfterStopReporting()
	{
		var reports = new List<CameraPreviewEffectException>();
		var reporter = new CameraPreviewEffectFailureReporter(new TestPreviewEffect(), reports.Add);

		reporter.StopReporting();
		reporter.ReportEffectFailure(new InvalidOperationException("late"));

		Assert.Empty(reports);
	}

	[Fact]
	public void AFailedAttachIsStillReportedAfterTheDetachStoppedTheReporter()
	{
		var reports = new List<CameraPreviewEffectException>();
		var reporter = new CameraPreviewEffectFailureReporter(new TestPreviewEffect(), reports.Add);

		reporter.StopReporting();
		reporter.ReportAttachFailure(new PlatformNotSupportedException("unsupported"));

		Assert.IsType<PlatformNotSupportedException>(Assert.Single(reports).InnerException);
	}

	[Fact]
	public void MessagesAreInvariantEnglishThatNameTheEffect()
	{
		var reports = new List<CameraPreviewEffectException>();
		var reporter = new CameraPreviewEffectFailureReporter(new TestPreviewEffect(), reports.Add);

		reporter.ReportAttachFailure(new InvalidOperationException());
		reporter.ReportEffectFailure(new InvalidOperationException());

		Assert.Equal("The camera preview effect TestPreviewEffect could not be shown in the viewfinder.", reports[0].Message);
		Assert.Equal("The camera preview effect TestPreviewEffect failed while the viewfinder showed it.", reports[1].Message);
	}

	sealed class TestPreviewEffect : CameraPreviewEffect;
}
