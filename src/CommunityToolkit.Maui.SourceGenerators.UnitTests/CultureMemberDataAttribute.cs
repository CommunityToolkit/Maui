using System.Reflection;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// Repeats every row of a member for "", "tr-TR" and "az-Latn-AZ" and passes the culture name as the first argument,
/// so each culture is reported as its own test.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
sealed class CultureMemberDataAttribute(string memberName) : MemberDataAttributeBase(memberName, [])
{
	public override async ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
	{
		var memberRows = await base.GetData(testMethod, disposalTracker);

		var rows = new List<ITheoryDataRow>(memberRows.Count * GeneratedCodeCompilation.CultureNames.Length);
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var memberRow in memberRows)
			{
				rows.Add(new TheoryDataRow([cultureName, .. memberRow.GetData()]));
			}
		}

		return rows;
	}
}