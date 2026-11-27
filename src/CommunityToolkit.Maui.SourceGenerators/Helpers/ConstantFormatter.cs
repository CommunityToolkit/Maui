using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class ConstantFormatter
{
	// The shortest of 15, 16 or 17 digits that parses back to the same bits. The default ToString does not round-trip on .NET Framework, which hosts the compiler in Visual Studio, so the result must not depend on the host.
	const int shortestDoubleDigits = 15;
	const int longestDoubleDigits = 17;
	const int shortestFloatDigits = 7;
	const int longestFloatDigits = 9;

	public static string Format(object value) => value switch
	{
		bool boolean => boolean ? "true" : "false",
		char character => SymbolDisplay.FormatLiteral(character, quote: true),
		string text => SymbolDisplay.FormatLiteral(text, quote: true),
		double number => FormatDouble(number),
		float number => FormatFloat(number),
		decimal number => number.ToString(CultureInfo.InvariantCulture) + "m",
		byte number => number.ToString(CultureInfo.InvariantCulture),
		sbyte number => number.ToString(CultureInfo.InvariantCulture),
		short number => number.ToString(CultureInfo.InvariantCulture),
		ushort number => number.ToString(CultureInfo.InvariantCulture),
		int number => number.ToString(CultureInfo.InvariantCulture),
		uint number => number.ToString(CultureInfo.InvariantCulture) + "U",
		long number => number.ToString(CultureInfo.InvariantCulture) + "L",
		ulong number => number.ToString(CultureInfo.InvariantCulture) + "UL",
		_ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null"
	};

	static string FormatDouble(double number)
	{
		if (double.IsNaN(number))
		{
			return "double.NaN";
		}

		if (double.IsPositiveInfinity(number))
		{
			return "double.PositiveInfinity";
		}

		if (double.IsNegativeInfinity(number))
		{
			return "double.NegativeInfinity";
		}

		if (number == double.Epsilon)
		{
			return "double.Epsilon";
		}

		if (number == double.MaxValue)
		{
			return "double.MaxValue";
		}

		if (number == double.MinValue)
		{
			return "double.MinValue";
		}

		// -0.0 equals 0.0, so only the sign bit tells them apart, and "0" would lose it.
		if (number == 0d && BitConverter.DoubleToInt64Bits(number) < 0)
		{
			return "-0.0d";
		}

		for (var digits = shortestDoubleDigits; digits < longestDoubleDigits; digits++)
		{
			var text = number.ToString("G" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
			if (double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) == number)
			{
				return text + "d";
			}
		}

		return number.ToString("G17", CultureInfo.InvariantCulture) + "d";
	}

	static string FormatFloat(float number)
	{
		if (float.IsNaN(number))
		{
			return "float.NaN";
		}

		if (float.IsPositiveInfinity(number))
		{
			return "float.PositiveInfinity";
		}

		if (float.IsNegativeInfinity(number))
		{
			return "float.NegativeInfinity";
		}

		if (number == float.Epsilon)
		{
			return "float.Epsilon";
		}

		if (number == float.MaxValue)
		{
			return "float.MaxValue";
		}

		if (number == float.MinValue)
		{
			return "float.MinValue";
		}

		// A float widens to a double with the same sign bit, and netstandard2.0 has no SingleToInt32Bits.
		if (number == 0f && BitConverter.DoubleToInt64Bits(number) < 0)
		{
			return "-0f";
		}

		for (var digits = shortestFloatDigits; digits < longestFloatDigits; digits++)
		{
			var text = number.ToString("G" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
			if (float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) == number)
			{
				return text + "f";
			}
		}

		return number.ToString("G9", CultureInfo.InvariantCulture) + "f";
	}
}