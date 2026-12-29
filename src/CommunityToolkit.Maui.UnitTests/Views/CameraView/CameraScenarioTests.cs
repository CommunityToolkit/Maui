using System.Reflection;
using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraScenarioTests
{
	[Fact]
	public void OnDetachedRunsOnceForEachSessionThatBegan()
	{
		var scenario = new RecordingScenario();

		scenario.DetachFromSession();
		Assert.Equal((0, 0), (scenario.AttachCount, scenario.DetachCount));

		scenario.BeginSession();
		scenario.DetachFromSession();
		Assert.Equal((0, 1), (scenario.AttachCount, scenario.DetachCount));

		scenario.AttachToSession();
		scenario.DetachFromSession();
		Assert.Equal((1, 2), (scenario.AttachCount, scenario.DetachCount));

		scenario.DetachFromSession();
		Assert.Equal((1, 2), (scenario.AttachCount, scenario.DetachCount));

		scenario.BeginSession();
		scenario.AttachToSession();
		scenario.DetachFromSession();
		Assert.Equal((2, 3), (scenario.AttachCount, scenario.DetachCount));
	}

	[Fact]
	public void OnDetachedRunsWhenOnAttachedThrows()
	{
		var scenario = new RecordingScenario { ThrowOnAttached = true };

		Assert.Throws<InvalidOperationException>(scenario.AttachToSession);
		scenario.DetachFromSession();
		scenario.DetachFromSession();

		Assert.Equal(1, scenario.AttachCount);
		Assert.Equal(1, scenario.DetachCount);
	}

	[Fact]
	public void ClaimForLetsTheSameOwnerClaimAgain()
	{
		var scenario = new RecordingScenario();
		var owner = new object();

		scenario.ClaimFor(owner);
		scenario.ClaimFor(owner);
	}

	[Fact]
	public void ClaimForRejectsASecondOwnerWithoutRunningAnyHook()
	{
		var scenario = new RecordingScenario();
		scenario.ClaimFor(new object());

		var exception = Assert.Throws<CameraException>(() => scenario.ClaimFor(new object()));

		Assert.Contains("one instance per CameraView", exception.Message, StringComparison.OrdinalIgnoreCase);
		scenario.DetachFromSession();
		Assert.Equal((0, 0), (scenario.AttachCount, scenario.DetachCount));
	}

	[Fact]
	public void ReleaseClaimLetsTheOtherOwnerClaimAndIgnoresANonOwner()
	{
		var scenario = new RecordingScenario();
		var firstOwner = new object();
		var secondOwner = new object();
		scenario.ClaimFor(firstOwner);

		scenario.ReleaseClaim(secondOwner);
		Assert.Throws<CameraException>(() => scenario.ClaimFor(secondOwner));

		scenario.ReleaseClaim(firstOwner);
		scenario.ClaimFor(secondOwner);
	}

	[Fact]
	public void LifecycleHooksAreProtectedAndDataHooksArePublic()
	{
		const BindingFlags instanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		Assert.True(typeof(CameraScenario).GetMethod("OnAttached", instanceMembers)?.IsFamily);
		Assert.True(typeof(CameraScenario).GetMethod("OnDetached", instanceMembers)?.IsFamily);
		Assert.True(typeof(FrameAnalysisCameraScenario).GetMethod("AnalyzeFrame", instanceMembers)?.IsPublic);
		Assert.True(typeof(CameraPhotoEffect).GetMethod("ApplyPhotoEffect", instanceMembers)?.IsPublic);
		Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(CameraScenario)));
		Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(CameraPhotoEffect)));
	}

	sealed class RecordingScenario : PlatformCameraScenario
	{
		public int AttachCount { get; private set; }

		public int DetachCount { get; private set; }

		public bool ThrowOnAttached { get; init; }

		protected override void OnAttached()
		{
			AttachCount++;
			if (ThrowOnAttached)
			{
				throw new InvalidOperationException("Test OnAttached failure.");
			}
		}

		protected override void OnDetached() => DetachCount++;
	}
}