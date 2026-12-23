namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The sources of the scenarios that CommunityToolkit/Maui#3096 tested for its default value creator analyzer, without the hand-written generated half of each: the real generators write it here.
/// A flagged source marks the expected span with « and », and the returned expression with ‹ and ›.
/// </summary>
static class SharedStaticDefaultValuePortedScenarios
{
	public static readonly (string Name, string MarkedSource)[] Flagged =
	[
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyField", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultStateViews›;
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyProperty", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static IList<View> DefaultStateViews { get; } = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultStateViews›;
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyPropertyFromDifferentClass", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultValues.StateViews›;
	}

	public static class DefaultValues
	{
		public static IList<View> StateViews { get; } = new List<View>();
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodHasBlockBodyReturningStaticReadonlyField", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			return ‹DefaultStateViews›;
		}
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodHasMultipleReturnStatementsWithOneReturningStaticReadonly", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			if (bindable is null)
			{
				return ‹DefaultStateViews›;
			}
			return new List<View>();
		}
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticNonReadonlyProperty", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static IList<View> DefaultStateViews { get; set; } = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultStateViews›;
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyFieldWithConditionalExpression", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
		public partial IList<View> StateViews { get; set; }

		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => bindable is not null ? ‹DefaultStateViews› : [];
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsCreateDefaultValueDelegateThatReturnsAStaticMember", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateStateViewsDelegate)»)]
		public partial IList<View>? StateViews { get; set; }

		static readonly BindableProperty.CreateDefaultValueDelegate CreateStateViewsDelegate = _ => ‹StateViewsList›;

		static List<View> StateViewsList { get; } = [];
	}

}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyField", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultStateViews›;
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyProperty", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static IList<View> DefaultStateViews { get; } = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultStateViews›;
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsCreateDefaultValueDelegateThatReturnsAStaticInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateStateViewsDelegate)»)]
	public static partial class TestContainer
	{
		static readonly BindableProperty.CreateDefaultValueDelegate CreateStateViewsDelegate = _ => ‹StateViewList›;

		static List<View> StateViewList { get; } = [];
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyPropertyFromDifferentClass", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultValues.StateViews›;
	}

	public static class DefaultValues
	{
		public static IList<View> StateViews { get; } = new List<View>();
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodHasBlockBodyReturningStaticReadonlyField", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			return ‹DefaultStateViews›;
		}
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodHasMultipleReturnStatementsWithOneReturningStaticReadonly", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			if (bindable is null)
			{
				return ‹DefaultStateViews›;
			}
			return new List<View>();
		}
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticNonReadonlyProperty", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static IList<View> DefaultStateViews { get; set; } = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => ‹DefaultStateViews›;
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyFieldWithConditionalExpression", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", «DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews)»)]
	public static partial class TestContainer
	{
		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => bindable is not null ? ‹DefaultStateViews› : [];
	}
}
""")
	];

	public static readonly (string Name, string MarkedSource)[] NotFlagged =
	[
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNewInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View> StateViews { get; set; }

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => [];
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNewList", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View> StateViews { get; set; }

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => new List<View>();
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsMethodCall", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View> StateViews { get; set; }

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => CreateNewList();

		static IList<View> CreateNewList() => new List<View>();
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNonStaticProperty", """
#nullable enable
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultText))]
		public partial string Text { get; set; }

		static string CreateDefaultText(BindableObject bindable) => ((TestControl)bindable).DefaultText;

		public string DefaultText { get; } = "Default";
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodHasBlockBodyReturningNewInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View> StateViews { get; set; }

		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			return [];
		}
	}

}
"""),
		("BP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyFieldForStringType", """
#nullable enable
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultText))]
		public partial string Text { get; set; }

		static readonly string DefaultText = "Default";

		static string CreateDefaultText(BindableObject bindable) => DefaultText;
	}

}
"""),
		("BP-VerifyNoErrorWhenAttributeIsNotBindableProperty", """
#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[Obsolete("Test")]
	public partial class TestControl : View
	{
		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => DefaultStateViews;
	}
}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNonStaticReadonlyField", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View> StateViews { get; set; }

		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			var instance = new InstanceClass();
			return instance.DefaultStateViews;
		}
	}

	public class InstanceClass
	{
		public readonly IList<View> DefaultStateViews = new List<View>();
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsLiteral", """
#nullable enable
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultText))]
		public partial string Text { get; set; }

		static string CreateDefaultText(BindableObject bindable) => "Default";
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsDefault", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View>? StateViews { get; set; }

		static IList<View>? CreateDefaultStateViews(BindableObject bindable) => default;
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNull", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
		public partial IList<View>? StateViews { get; set; }

		static IList<View>? CreateDefaultStateViews(BindableObject bindable) => null;
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsCreateDefaultValueDelegateThatReturnsANewInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateStateViewsDelegate))]
		public partial IList<View>? StateViews { get; set; }

		static readonly BindableProperty.CreateDefaultValueDelegate CreateStateViewsDelegate = (x) => new List<View>();
	}

}
"""),
		("BP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsAConst", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	public partial class TestControl : View
	{
		[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateStateViewsDelegate))]
		public partial bool StateViews { get; set; }

		const bool trueConstant = true;
		static object CreateStateViewsDelegate(BindableObject bindable) => trueConstant;
	}

}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNewInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
	public static partial class TestContainer
	{
		static IList<View> CreateDefaultStateViews(BindableObject bindable) => [];
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNewList", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
	public static partial class TestContainer
	{
		static IList<View> CreateDefaultStateViews(BindableObject bindable) => new List<View>();
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsMethodCall", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
	public static partial class TestContainer
	{
		static IList<View> CreateDefaultStateViews(BindableObject bindable) => CreateNewList();

		static IList<View> CreateNewList() => new List<View>();
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNonStaticProperty", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<string>("Text", DefaultValueCreatorMethodName = nameof(CreateDefaultText))]
	public static partial class TestContainer
	{
		static string CreateDefaultText(BindableObject bindable) => ((TestClass)bindable).DefaultText;
	}

	public class TestClass : BindableObject
	{
		public string DefaultText { get; } = "Default";
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodHasBlockBodyReturningNewInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
	public static partial class TestContainer
	{
		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			return [];
		}
	}
}
"""),
		("ABP-VerifyNoErrorWhenNoDefaultValueCreatorMethodName", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<string>("Text")]
	public static partial class TestContainer
	{
		static readonly string DefaultText = "Default";
	}
}
"""),
		("ABP-VerifyErrorWhenDefaultValueCreatorMethodReturnsStaticReadonlyFieldForStringType", """
#nullable enable
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<string>("Text", DefaultValueCreatorMethodName = nameof(CreateDefaultText))]
	public static partial class TestContainer
	{
		static readonly string DefaultText = "Default";

		static string CreateDefaultText(BindableObject bindable) => DefaultText;
	}
}
"""),
		("ABP-VerifyNoErrorWhenAttributeIsNotAttachedBindableProperty", """
#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[Obsolete("Test")]
	public static partial class TestContainer
	{
		static readonly IList<View> DefaultStateViews = new List<View>();

		static IList<View> CreateDefaultStateViews(BindableObject bindable) => DefaultStateViews;
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNonStaticReadonlyField", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews))]
	public static partial class TestContainer
	{
		static IList<View> CreateDefaultStateViews(BindableObject bindable)
		{
			var instance = new InstanceClass();
			return instance.DefaultStateViews;
		}
	}

	public class InstanceClass
	{
		public readonly IList<View> DefaultStateViews = new List<View>();
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsLiteral", """
#nullable enable
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<string>("Text", DefaultValueCreatorMethodName = nameof(CreateDefaultText))]
	public static partial class TestContainer
	{
		static string CreateDefaultText(BindableObject bindable) => "Default";
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsDefault", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews), IsNullable = true)]
	public static partial class TestContainer
	{
		static IList<View>? CreateDefaultStateViews(BindableObject bindable) => default;
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsNull", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateDefaultStateViews), IsNullable = true)]
	public static partial class TestContainer
	{
		static IList<View>? CreateDefaultStateViews(BindableObject bindable) => null;
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsCreateDefaultValueDelegateThatReturnsANewInstance", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<IList<View>>("StateViews", DefaultValueCreatorMethodName = nameof(CreateStateViewsDelegate))]
	public static partial class TestContainer
	{
		static readonly BindableProperty.CreateDefaultValueDelegate CreateStateViewsDelegate = (x) => new List<View>();
	}
}
"""),
		("ABP-VerifyNoErrorWhenDefaultValueCreatorMethodReturnsCreateMethodReturningConst", """
#nullable enable
using System.Collections.Generic;
using CommunityToolkit.Maui;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.UnitTests
{
	[AttachedBindableProperty<bool>("StateViews", DefaultValueCreatorMethodName = nameof(CreateStateViewsDelegate))]
	public static partial class TestContainer
	{
		const bool trueConstant = true;
		static object CreateStateViewsDelegate(BindableObject bindable) => trueConstant;
	}
}
""")
	];
}