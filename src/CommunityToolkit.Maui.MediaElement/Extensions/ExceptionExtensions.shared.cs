using System.Reflection;

namespace CommunityToolkit.Maui.Core.Extensions;

static class ExceptionExtensions
{
	// MAUI's WeakEventManager invokes the handlers of an event through reflection, which wraps the exception a handler throws
	internal static Exception UnwrapHandlerException(this Exception exception) =>
		exception is TargetInvocationException { InnerException: Exception innerException } ? innerException : exception;
}