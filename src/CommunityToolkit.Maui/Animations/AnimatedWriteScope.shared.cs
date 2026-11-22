namespace CommunityToolkit.Maui.Animations;

// BindableObject queues a write made while the property is being set and applies it only after that set returns, and .NET MAUI's AbortAnimation keeps
// aborting whatever starts under its handle until it returns. A run that ends inside either decides and writes its end only once the outermost of them returned.
static class AnimatedWriteScope
{
	// Animations run on the view's dispatcher, and each thread drains its own settlements
	[ThreadStatic]
	static int depth;

	[ThreadStatic]
	static bool isSettling;

	[ThreadStatic]
	static Queue<Action>? settlementsWaitingForTheOutermostScope;

	public static Scope Enter()
	{
		depth++;
		return new Scope();
	}

	public static void Run(Action action)
	{
		using var scope = Enter();
		action();
	}

	public static void AbortAnimation(IAnimatable view, string animationHandle)
	{
		using var scope = Enter();
		view.AbortAnimation(animationHandle);
	}

	// A settlement must not throw: it runs inside whichever write or abort happened to be the outermost one
	public static void SettleAfterTheOutermostScope(Action settle)
	{
		if (depth is 0)
		{
			settle();
			return;
		}

		(settlementsWaitingForTheOutermostScope ??= new()).Enqueue(settle);
	}

	public static Task WhenTheOutermostScopeEndsAsync()
	{
		if (depth is 0)
		{
			return Task.CompletedTask;
		}

		var outermostScopeEndedSource = new TaskCompletionSource();
		SettleAfterTheOutermostScope(() => outermostScopeEndedSource.TrySetResult());

		return outermostScopeEndedSource.Task;
	}

	static void Exit()
	{
		// A settlement's own writes enter and exit scopes too; the loop below picks up what they add
		if (--depth > 0 || isSettling || settlementsWaitingForTheOutermostScope is null)
		{
			return;
		}

		isSettling = true;

		try
		{
			while (settlementsWaitingForTheOutermostScope.TryDequeue(out var settle))
			{
				settle();
			}
		}
		finally
		{
			isSettling = false;
		}
	}

	public readonly ref struct Scope
	{
		public void Dispose() => Exit();
	}
}
