namespace CommunityToolkit.Maui;

/// <summary>
/// The access modifier of a member that a CommunityToolkit.Maui source generator creates.
/// </summary>
public enum AccessModifier
{
	/// <summary>Generates the <see langword="public"/> access modifier.</summary>
	Public = 0,

	/// <summary>Generates the <see langword="internal"/> access modifier.</summary>
	Internal = 1,

	/// <summary>Generates the <see langword="protected"/> <see langword="internal"/> access modifier. A <see langword="static"/> class cannot use it.</summary>
	ProtectedInternal = 2,

	/// <summary>Generates the <see langword="protected"/> access modifier. A <see langword="static"/> class cannot use it.</summary>
	Protected = 3,

	/// <summary>Generates the <see langword="private"/> <see langword="protected"/> access modifier. A <see langword="static"/> class cannot use it.</summary>
	PrivateProtected = 4,

	/// <summary>Generates the <see langword="private"/> access modifier.</summary>
	Private = 5,

	/// <summary>
	/// Generates no member. For the setter of an attached property, this also makes the property read-only. It is not valid for the <see cref="Microsoft.Maui.Controls.BindableProperty"/> field itself.
	/// </summary>
	None = 6
}