using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class MediaManagerArtworkUpdateTests : BaseTest
{
	readonly Queue<Action> dispatchedActions = new();
	readonly RecordingLogger logger = new();

	[Theory]
	[InlineData("artwork, source", 0)]
	[InlineData("source, artwork", 1)]
	[InlineData("artwork, artwork, artwork", 1)]
	[InlineData("artwork, next turn, source", 1)]
	[InlineData("artwork, next turn, artwork", 2)]
	public async Task ArtworkChangesOfOneTurnUpdateTheLoadedMediaOnceUnlessANewSourceFollows(string steps, int expectedArtworkUpdates)
	{
		// Arrange
		var manager = CreateManager();
		List<Task> updateTasks = [];

		// Act
		foreach (var step in steps.Split(", "))
		{
			switch (step)
			{
				case "artwork":
					updateTasks.Add(manager.UpdateMetadataArtwork().AsTask());
					break;
				case "source":
					updateTasks.Add(manager.UpdateSource().AsTask());
					break;
				default:
					RunDispatchedActions();
					break;
			}
		}

		RunDispatchedActions();
		await Task.WhenAll(updateTasks);

		// Assert
		manager.ArtworkUpdateCount.Should().Be(expectedArtworkUpdates);
	}

	[Fact]
	public async Task ArtworkUpdateThatFailsIsLoggedAndDoesNotThrow()
	{
		// Arrange
		var failure = new InvalidOperationException("The platform player refused the artwork.");
		var manager = CreateManager();
		manager.ArtworkUpdateFailure = failure;

		// Act
		var updateTask = manager.UpdateMetadataArtwork().AsTask();
		RunDispatchedActions();
		await updateTask;

		// Assert
		logger.Warnings.Should().Equal(failure);
	}

	ArtworkUpdateRecordingMediaManager CreateManager() =>
		new(new LoggingMauiContext(logger), new MediaElement(), new MainThreadQueueingDispatcher(dispatchedActions));

	void RunDispatchedActions()
	{
		while (dispatchedActions.TryDequeue(out var runAction))
		{
			runAction();
		}
	}

	sealed class ArtworkUpdateRecordingMediaManager(IMauiContext context, MediaElement mediaElement, IDispatcher dispatcher)
		: MediaManager(context, mediaElement, dispatcher)
	{
		public int ArtworkUpdateCount { get; private set; }

		public Exception? ArtworkUpdateFailure { get; set; }

		protected override ValueTask PlatformUpdateSource() => ValueTask.CompletedTask;

		private protected override ValueTask PlatformUpdateMetadataArtwork()
		{
			ArtworkUpdateCount++;
			return ArtworkUpdateFailure is null ? ValueTask.CompletedTask : ValueTask.FromException(ArtworkUpdateFailure);
		}
	}

	sealed class LoggingMauiContext(ILogger logger) : IMauiContext, IServiceProvider, ILoggerFactory
	{
		public IServiceProvider Services => this;

		public IMauiHandlersFactory Handlers => throw new NotSupportedException();

		public object? GetService(Type serviceType) => serviceType == typeof(ILoggerFactory) ? this : null;

		public ILogger CreateLogger(string categoryName) => logger;

		public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

		public void Dispose()
		{
		}
	}

	sealed class RecordingLogger : ILogger
	{
		public List<Exception?> Warnings { get; } = [];

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel is LogLevel.Warning)
			{
				Warnings.Add(exception);
			}
		}
	}
}