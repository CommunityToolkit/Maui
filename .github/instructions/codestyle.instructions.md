---
description: 'C# coding style guide covering naming conventions, code structure, element positioning (StyleCop SA1201, SA1202, SA1204, SA1214, SA1215), control flow, nullability, and asynchronous programming'
applyTo: '**/*.cs'
---

# Coding Style Guide
This guide provides a set of best practices and coding standards for writing C# code with GitHub Copilot. It covers various aspects of C# programming, including naming conventions, code structure, control flow, nullability, safe operations, asynchronous programming, and symbol references.

## C# File Naming

- Platform-suffix naming is required for files in projects that produce NuGet packages.
- Determine package-producing projects by checking for NuGet metadata in the `.csproj` (for example `PackageId`) and by following the pack targets in `.github/workflows/dotnet-build.yml`.
- For package-producing projects, C# files must use one of these patterns: `*.shared.cs`, `*.net.cs`, `*.ios.cs`, `*.macos.cs`, `*.macios.cs`, `*.android.cs`, `*.windows.cs`.
- Projects that do not produce NuGet packages (for example samples, tests, analyzers, and benchmarks) should keep standard `*.cs` naming, ignoring generated patterns like `*.xaml.cs` and `*.Designer.cs`.

## Comments:
- Never explain what the code does: descriptive names of types, members and variables carry that. If code seems to need a "what" comment, rename it or extract a well-named method.
- Comment only to explain why: a non-intuitive decision, a platform quirk or workaround (link the issue), an ordering or timing constraint, or code that looks unexpected or out of scope but is needed.
- Keep XML documentation comments on public APIs: they document the contract for callers.
	```csharp
	// Good: the name says what the code does
	var canRetry = attempts < maximumAttempts && !isCancelled;

	// Good: the comment explains why
	// AVPlayerItem reports an indefinite duration until its asset has loaded, so wait for ReadyToPlay before reading it
	await readyToPlaySource.Task.WaitAsync(token);

	// Avoid: the comment repeats the code
	// Check whether the user can retry
	if (attempts < 3 && !isCancelled)
	```

## Naming Conventions:

Names tell the story of the code, so it needs no comment that says *what* it does. Apply these rules to code you add or change. Don't rename code you aren't otherwise changing.

- **A name explains itself.** A developer understands what it is or does from the name alone, without reading its code or XML docs. Reviewers flag a name that needs its code or docs to be understood.
- **Methods, `Action`s and `Func`s are verbs** that describe both the action they do and the result they return.
  - `GetOrCreate(view, property)`, not `For(view, property)`
  - `StartAnimationAndGetOriginalValue(currentValue)`, not `Start(currentValue)`
  - A method that handles an event keeps the .NET `On<EventName>` form, such as `OnRegexPropertyChanged`. A callback passed as a parameter is still a verb: `handleFrame`, not `onFrame`.
  - Name every delegate for what calling it does, wherever it is stored (parameter, field, property or local): `runTest`, `getExpectedHeight`, `cancelTheLatestTransition`, not `test`, `height`, `cancellation`. A delegate is a verb even where other fields, properties and locals are nouns.
  - A delegate that returns a `bool` asks a question, like the method `IsLatest(animationId)`: `isRowExpanded(index)`, not `rowsAreOpen`.
- **Past tense is only for events.** A method that records that something happened still starts with a verb.
  - `RecordHandOverToApp(animationId)`, not `HandedOverToApp(animationId)`
- **A method that returns a `bool` to say whether it succeeded follows the [Try-Parse pattern](https://learn.microsoft.com/dotnet/standard/design-guidelines/exceptions-and-performance#try-parse-pattern).**
  - Start its name with `Try` and return `true` on success.
  - Return any other result through an `out` parameter. The parameter is `null` when the method returns `false`, and `[NotNullWhen(true)]` tells the compiler it isn't `null` when the method returns `true`.
  - A method that only answers a question, such as `IsLatest(animationId)`, is not a `Try` method.
  - Exception: an async `Try<Verb>Async` method can't have an `out` parameter. It returns `Task<<Success>Or<Failure>>`, a union such as `PopupResultOrException`, instead of `bool` + `out`. It never throws for the operation's own failures, and it still throws `ArgumentNullException` (at the call) for invalid arguments.

  ```csharp
  public bool TryGetTracker(VisualElement view, [NotNullWhen(true)] out AnimatedPropertyTracker? tracker)
  ```

- **Properties, fields and local variables are nouns.** A `bool` is a question.
  - `public bool DidAnimationComplete { get; private set; }`
  - `var wasTranslationInterrupted = ...`, not `var translationWasInterrupted = ...`
  - A `Task` or `TaskCompletionSource` ends with what it is: `peakReachedTask` and `animationEndedSource`, not `peakReached` and `animationEnded`.
- **Events say when they are raised:** past tense after a change (`MediaFailed`, `ExpandedChanged`), the -ing form just before one, paired with its past-tense event (`ExpandedChanging`). Never use a `Before` or `After` prefix.
  - `ExpandedChanging`, then `ExpandedChanged`
- **Union types (C# 15) are named like any other type.**
  - Use a noun for what the cases have in common, such as `Pet`. Never add a `Union` suffix.
  - When the cases are a result and its failure, and the success case already has the concept's name, use `<Success>Or<Failure>`, such as `PopupResultOrException`.
  - Never start a type name with `Try`. `Try` is reserved for methods: Try-Parse methods, and async Try methods that return a result-or-failure union.
- **In public API, read each new name the way an app developer sees it in IntelliSense.**
  - Expose one fact, not two members whose values always go together or follow from each other: `ExpandedChangingEventArgs.State`, not `OldIsExpanded` and `NewIsExpanded`, which always hold opposite values.
  - When a `bool` reads well for only one of its values, use an `enum` that names each case: `ExpanderState.Collapsing`, not `IsExpanding == false`.
  - Members that belong together read the same way: `ExpandingLength` and `CollapsingLength`, not `ExpandingLength` and `CollapseLength`.
- **A test method's name states the behavior it checks and the result it expects.**
  - `ControllerThatThrows_EndsInTheNewStateAndReportsTheFault`, not `ControllerExceptionTest`
- **Every test method is split into three parts marked with the comments `// Arrange`, `// Act` and `// Assert`, in that order.** A test with nothing to arrange still marks `// Act` and `// Assert`. When acting and asserting interleave, such as a sequence of taps that are each checked, use the labels per step: `// Act`, `// Assert`, `// Act`, `// Assert`. A step that needs its own setup starts with `// Arrange`. When the act runs inside the assertion, such as `Assert.Throws`, mark it `// Act & Assert`.

## Type Definitions:
- Prefer records for data types:
	```csharp
	// Good: Immutable data type with value semantics
	public sealed record CustomerDto(string Name, Email Email);
	
	// Avoid: Class with mutable properties
	public class Customer
	{
		public string Name { get; set; }
		public string Email { get; set; }
	}
	```

## Control Flow

- Prefer range indexers over LINQ:
	```csharp
	// Good: Using range indexers
	var lastItem = items[^1];
	var firstThree = items[..3];
	var slice = items[2..5];
	
	// Avoid: Using LINQ when range indexers are clearer
	var lastItem = items.LastOrDefault();
	var firstThree = items.Take(3).ToList();
	var slice = items.Skip(2).Take(3).ToList();
	```
- Prefer collection initializers:
	```csharp
	// Good: Using collection initializers
	string[] fruits = ["Maui", "Community", "Toolkit"];
	
	// Avoid: Using explicit initialization when type is clear
	var fruits = new List<int>() {
		"Maui",
		"Community",
		"Toolkit"
	};
	```
- Use pattern matching effectively:
	```csharp
	// Good: Clear pattern matching
	static bool TryGetModalPageButton(Microsoft.Maui.ILayout layout, [NotNullWhen(true)] out Button? button)
	{
		button = null;

		foreach (var view in layout)
		{
			switch (view)
			{
				case Button { Text: tryStatusBarOnModalPageButtonText } modalPageButton:
					button = modalPageButton;
					return true;

				case Microsoft.Maui.ILayout nestedLayout:
					if (TryGetModalPageButton(nestedLayout, out var modalPageButtonInLayout))
					{
						button = modalPageButtonInLayout;
						return true;
					}
					break;
			}
		}

		return false;
	}
	
	// Avoid: Nested if statements
	static bool TryGetModalPageButton(Microsoft.Maui.ILayout layout, [NotNullWhen(true)] out Button? button)
	{
		button = null;

		foreach (var view in layout)
		{
			if (view is Button { Text: tryStatusBarOnModalPageButtonText } modalPageButton)
			{
				button = modalPageButton;
				return true;
			}
			else if (view is Microsoft.Maui.ILayout nestedLayout)
			{
				if (TryGetModalPageButton(nestedLayout, out var modalPageButtonInLayout))
				{
					button = modalPageButtonInLayout;
					return true;
				}
			}
		}

		return false;
	}
	```

## Nullability:

- Mark nullable fields explicitly:
	```csharp
	// Good: Explicit nullability
	public partial class MaskedBehavior : BaseBehavior<InputView>, IDisposable
	{
		IReadOnlyDictionary<int, char>? maskPositions;
 
		void SetMaskPositions(in string? mask)
		{
			if (string.IsNullOrEmpty(mask))
			{
				maskPositions = null;
				return;
			}

			var list = new Dictionary<int, char>();

			for (var i = 0; i < mask.Length; i++)
			{
				if (mask[i] != UnmaskedCharacter)
				{
					list.Add(i, mask[i]);
				}
			}

			maskPositions = list;
		}
	}

	// Avoid: Implicit nullability
	public partial class MaskedBehavior : BaseBehavior<InputView>, IDisposable
	{
		IReadOnlyDictionary<int, char> maskPositions; // Warning: Could be null
		private string lastPosition; // Warning: Could be null
	}
	```
- Use null checks only when necessary for reference types and public methods:
	```csharp
	// Good: Proper null checking
	void HandleButtonClicked(object? sender, EventArgs e)
	{
		ArgumentNullException.ThrowIfNull(sender);
		var button = (Button)sender;
		button.Behaviors.Add(new IconTintColorBehavior
		{
			TintColor = Colors.Green
		});
	}
	
	// Good: Using pattern matching for null checks
	void OnRegexPropertyChanged(string? regexPattern, RegexOptions regexOptions) => regex = regexPattern switch
	{
		null => null,
		_ => new Regex(regexPattern, regexOptions)
	};

	// Avoid: null checks for value types
	public void ProcessOrder(int orderId)
	{
		ArgumentNullException.ThrowIfNull(orderId);
	}

	// Avoid: null checks for non-public methods
	private void ProcessOrder(Order order)
	{
		ArgumentNullException.ThrowIfNull(order);
	}
	```
- Never use null-forgiving operator, also not in documentation (docs pages, XML docs, the wiki, READMEs, release notes and their code samples):
	```csharp
	public class OrderValidator
	{
		private readonly IValidator<Order>? _validator;
		
		public ValidationResult Validate(Order order)
		{
			// Do not use the Null Forgiving Operator
			return _validator!.Validate(order);
		}
	}
	```
- Use nullability attributes when it aids the compiler and improves code clarity:
	```csharp
	[AcceptEmptyServiceProvider]
	public partial class ImageResourceConverter : BaseConverterOneWay<string?, ImageSource?>
	{
		[return: NotNullIfNotNull(nameof(value))]
		public override ImageSource? ConvertFrom(string? value, CultureInfo? culture = null) => value switch
		{
			null => null,
			_ => ImageSource.FromResource(value, Application.Current?.GetType().Assembly)
		};
		
		[return: NotNull]
		public static string EnsureNotNull(string? input) =>
			input ?? string.Empty;
		
		public static bool TryParse(string? input, [NotNullWhen(true)] out string? result)
		{
			result = null;
			if (string.IsNullOrEmpty(input))
				return false;
				
			result = input;
			return true;
		}
	}
	```
- Use the `required` keyword for properties with non-null validation that do not have a constructor where the properties can be set:
	```csharp
	// Good: Non-null validation in constructor
	public class AvatarModel
	{
		public required Color BackgroundColor { get; init; } = Colors.Black;
		public requiredColor BorderColor { get; init; } = Colors.White;
		
		public static AvatarModel Create(Color backgroundColor, Color borderColor) =>
			new(backgroundColor, borderColor);
	}
	```
- Document nullability in interfaces:
	```csharp
	public interface IOrderRepository
	{
		Task<Order?> FindByIdAsync(OrderId id, CancellationToken ct = default);
		
		[return: NotNull]
		Task<IReadOnlyList<Order>> GetAllAsync(CancellationToken ct = default);
		
		Task SaveAsync([NotNull] Order order, CancellationToken ct = default);
	}
	```

- Never use the empty property pattern `is { }` to check for null, also not nested (`{ Parent: { } parent }`); use a type pattern with the exact type (`{ Parent: SyntaxNode parent }`), or `is not null` when nothing is bound:
	```csharp
	// Good: a type pattern confirms the type and binds the value
	if (someColor is Color color && color != Colors.Transparent)
	{
	}

	// Avoid: the empty property pattern is hard to read
	if (someColor is { } color && color != Colors.Transparent)
	{
	}
	```

## Argument Validation:

- Prefer `ArgumentNullException.ThrowIfNull` over manual null checks:
	```csharp
	// Good: Concise null validation
	public void Write(byte[] buffer)
	{
		ArgumentNullException.ThrowIfNull(buffer);
		// Use buffer safely here
	}

	// Avoid: Verbose manual null check
	public void Write(byte[] buffer)
	{
		if (buffer is null)
		{
			throw new ArgumentNullException(nameof(buffer));
		}
		// Use buffer safely here
	}
	```

## Safe Operations:

- Use Try methods for safer operations:
	```csharp
	// Good: Using TryGetValue for dictionary access
	if (dictionary.TryGetValue(key, out var value))
	{
		// Use value safely here
	}
	else
	{
		// Handle missing key case
	}
	```
	```csharp
	// Avoid: Direct indexing which can throw
	var value = dictionary[key];  // Throws if key doesn't exist

	// Good: Using Uri.TryCreate for URL parsing
	if (Uri.TryCreate(urlString, UriKind.Absolute, out var uri))
	{
		// Use uri safely here
	}
	else
	{
		// Handle invalid URL case
	}
	```
	```csharp
	// Avoid: Direct Uri creation which can throw
	var uri = new Uri(urlString);  // Throws on invalid URL

	// Good: Using int.TryParse for number parsing
	if (int.TryParse(input, out var number))
	{
		// Use number safely here
	}
	else
	{
		// Handle invalid number case
	}
	```
	```csharp
	// Good: Combining Try methods with null coalescing
	var value = dictionary.TryGetValue(key, out var result)
		? result
		: defaultValue;

	// Good: Using Try methods in LINQ with pattern matching
	var validNumbers = strings
		.Select(s => (WasParsed: int.TryParse(s, out var num), Value: num))
		.Where(x => x.WasParsed)
		.Select(x => x.Value);
	```

- Prefer Try methods over exception handling:
	```csharp
	// Good: Using Try method
	if (decimal.TryParse(priceString, out var price))
	{
		// Process price
	}

	// Avoid: Exception handling for expected cases
	try
	{
		var price = decimal.Parse(priceString);
		// Process price
	}
	catch (FormatException)
	{
		// Handle invalid format
	}
	```

## Asynchronous Programming:

- Use Task.FromResult for pre-computed values:
	```csharp
	// Good: Return pre-computed value
	public Task<int> GetDefaultQuantityAsync() =>
		Task.FromResult(1);
	
	// Better: Use ValueTask for zero allocations
	public ValueTask<int> GetDefaultQuantityAsync() =>
		new ValueTask<int>(1);
	
	// Avoid: Unnecessary thread pool usage
	public Task<int> GetDefaultQuantityAsync() =>
		Task.Run(() => 1);
	```
- Always flow CancellationToken:
	```csharp
	// Good: Propagate cancellation
	public async Task<Order> ProcessOrderAsync(
		OrderRequest request,
		CancellationToken cancellationToken)
	{
		var order = await _repository.GetAsync(
			request.OrderId, 
			cancellationToken);
			
		await _processor.ProcessAsync(
			order, 
			cancellationToken);
			
		return order;
	}
	```
- Await every Task and ValueTask; never discard one (full rule: [CONTRIBUTING.md](../../CONTRIBUTING.md#await-every-task-and-valuetask)):
	```csharp
	// Good: Using await
	public async Task<Order> ProcessOrderAsync(OrderId id)
	{
		var order = await _repository.GetAsync(id);
		await _validator.ValidateAsync(order);
		return order;
	}
	
	// Good: Start it now, await it later
	var disposeTask = Task.Run(async () => await speech.DisposeAsync());
	// ...
	await disposeTask;
	
	// Good: From a synchronous callback that can't await
	LoadImageAsync(source).SafeFireAndForget(static ex => Trace.WriteLine(ex));
	
	// Avoid: If DisposeAsync faults, nobody knows
	_ = Task.Run(() => speech.DisposeAsync());
	
	// Avoid: Awaits the Task<ValueTask>, not the ValueTask, so its fault is lost
	await Task.Run(() => speech.DisposeAsync());
	```
- Never use Task.Result or Task.Wait:
	```csharp
	// Good: Async all the way
	public async Task<Order> GetOrderAsync(OrderId id)
	{
		return await _repository.GetAsync(id);
	}
	
	// Avoid: Blocking on async code
	public Order GetOrder(OrderId id)
	{
		return _repository.GetAsync(id).Result; // Can deadlock
	}
	```
- Use TaskCompletionSource correctly:
	```csharp
	// Good: Using RunContinuationsAsynchronously
	private readonly TaskCompletionSource<Order> orderSource = 
		new(TaskCreationOptions.RunContinuationsAsynchronously);
	
	// Avoid: Default TaskCompletionSource can cause deadlocks
	private readonly TaskCompletionSource<Order> orderSource = new();
	```
- Always dispose CancellationTokenSources:
	```csharp
	// Good: Proper disposal of CancellationTokenSource
	public async Task<Order> GetOrderWithTimeout(OrderId id)
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
		return await _repository.GetAsync(id, cts.Token).ConfigureAwait(false);
	}
	```

## Symbol References:

- Always use nameof operator:
	```csharp
	// Good: Using nameof in attributes
	public class OrderProcessor
	{
		[Required(ErrorMessage = "The {0} field is required")]
		[Display(Name = nameof(OrderId))]
		public string OrderId { get; init; }
		
		[MemberNotNull(nameof(_repository))]
		private void InitializeRepository()
		{
			_repository = new OrderRepository();
		}
		
		[NotifyPropertyChangedFor(nameof(FullName))]
		public string FirstName
		{
			get => _firstName;
			set => SetProperty(ref _firstName, value);
		}
	}
	```
- Use nameof with exceptions:
	```csharp
	public class OrderService
	{
		public async Task<Order> GetOrderAsync(OrderId id, CancellationToken ct)
		{
			var order = await _repository.FindAsync(id, ct);
			
			if (order is null)
				throw new OrderNotFoundException(
					$"Order with {nameof(id)} '{id}' not found");
					
			if (!order.Lines.Any())
				throw new InvalidOperationException(
					$"{nameof(order.Lines)} cannot be empty");
					
			return order;
		}
		
		public void ValidateOrder(Order order)
		{
			if (order.Lines.Count == 0)
				throw new ArgumentException(
					"Order must have at least one line",
					nameof(order));
		}
	}
	```
- Use nameof in logging:
	```csharp
	public class OrderProcessor
	{
		private readonly ILogger<OrderProcessor> _logger;
		
		public async Task ProcessAsync(Order order)
		{
			_logger.LogInformation(
				"Starting {Method} for order {OrderId}",
				nameof(ProcessAsync),
				order.Id);
				
			try
			{
				await ProcessInternalAsync(order);
			}
			catch (Exception ex)
			{
				_logger.LogError(
					ex,
					"Error in {Method} for {Property} {Value}",
					nameof(ProcessAsync),
					nameof(order.Id),
					order.Id);
				throw;
			}
		}
	}
	```

### Usings and Namespaces:

- Use implicit usings:
	```csharp
	// Good: Implicit
	namespace MyNamespace
	{
		public class MyClass
		{
			// Implementation
		}
	}
	// Avoid:
	using System; // DON'T USE
	using System.Collections.Generic; // DON'T USE
	using System.IO; // DON'T USE
	using System.Linq; // DON'T USE
	using System.Net.Http; // DON'T USE
	using System.Threading; // DON'T USE
	using System.Threading.Tasks;// DON'T USE
	using System.Net.Http.Json; // DON'T USE
	using Microsoft.AspNetCore.Builder; // DON'T USE
	using Microsoft.AspNetCore.Hosting; // DON'T USE
	using Microsoft.AspNetCore.Http; // DON'T USE
	using Microsoft.AspNetCore.Routing; // DON'T USE
	using Microsoft.Extensions.Configuration; // DON'T USE
	using Microsoft.Extensions.DependencyInjection; // DON'T USE
	using Microsoft.Extensions.Hosting; // DON'T USE
	using Microsoft.Extensions.Logging; // DON'T USE
	using Good: Explicit usings; // DON'T USE
	
	namespace MyNamespace
	{
		public class MyClass
		{
			// Implementation
		}
	}
	```
- Use file-scoped namespaces:
	```csharp
	// Good: File-scoped namespace
	namespace MyNamespace;
	
	public class MyClass
	{
		// Implementation
	}
	
	// Avoid: Block-scoped namespace
	namespace MyNamespace
	{
		public class MyClass
		{
			// Implementation
		}
	}
	```

### Element Positioning

Write new and modified code in this order from the start. It is the order of StyleCop's [SA1201](https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1201.md), [SA1202](https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1202.md), [SA1204](https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1204.md), [SA1214](https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1214.md) and [SA1215](https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1215.md) (version 1.3.180, which reports SA1215 as SA1214).

In a file or namespace, after the extern aliases, `using` directives and namespace:

1. Delegates
2. Enums
3. Interfaces
4. Structs, record structs and unions
5. Classes and records

Within a class, record, struct or interface:

1. Fields
2. Constructors
3. Finalizers
4. Delegates
5. Events
6. Enums
7. Interfaces
8. Extension blocks
9. Properties
10. Indexers
11. Conversion operators
12. Operators
13. Methods
14. Structs, record structs and unions
15. Classes and records

Then, within the same kind:

1. By access level: public, internal, protected internal, protected, private protected, private
2. Static before instance
3. Readonly fields before other fields, both static and instance (SA1214 and SA1215)

Initialization order wins over these rules for a static field that depends on another one, and declaration order wins for the fields of a struct whose memory layout matters. Keep such members between `#pragma warning disable SA1201, SA1202, SA1204, SA1214, SA1215` and `#pragma warning restore`, with a comment that says why. The bot puts a whole file back, with a warning, when a move would change the field order of a struct or could move a static field across one that its initializer reads, also through a method, property, constructor or generated method ([`eng/check-reordered-members.cs`](../../eng/check-reordered-members.cs)). That check matches names in one file, so keep the `#pragma` for an order that matters. The bot also can't move a member past a `#if` or `#pragma` line, so put those in order by hand.

StyleCop isn't referenced by any project, so builds, IDEs and pull request CI don't check this order. [`eng/format.ps1`](../../eng/format.ps1) references it for its own run only and moves members into order. A nightly bot runs the script and opens a pull request with the result. You can run it yourself, but you don't have to.

**Reviewers, Copilot included: don't comment on member order or formatting.** The nightly bot fixes them, so they never block a pull request or cost another review round.
