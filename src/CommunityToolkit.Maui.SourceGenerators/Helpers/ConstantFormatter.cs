using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class ConstantFormatter
{
	// The shortest candidate that the compiler's own lexer reads back as the same value. The host's double.Parse is not used: on .NET Framework (Visual Studio hosts the compiler there) it rounds wrongly and throws OverflowException near MaxValue.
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

		var sign = number < 0 ? "-" : string.Empty;
		var magnitude = Math.Abs(number);
		for (var digits = shortestDoubleDigits; digits < longestDoubleDigits; digits++)
		{
			var text = magnitude.ToString("G" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
			if (SyntaxFactory.ParseToken(text + "d").Value is double parsed && parsed == magnitude)
			{
				return sign + text + "d";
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

		var sign = number < 0 ? "-" : string.Empty;
		var magnitude = Math.Abs(number);
		for (var digits = shortestFloatDigits; digits < longestFloatDigits; digits++)
		{
			var text = magnitude.ToString("G" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
			if (SyntaxFactory.ParseToken(text + "f").Value is float parsed && parsed == magnitude)
			{
				return sign + text + "f";
			}
		}

		return number.ToString("G9", CultureInfo.InvariantCulture) + "f";
	}
}