namespace CommunityToolkit.Maui.Core;

static class VideoRangeLuma
{
	const int videoRangeBlack = 16;
	const int videoRangeWhite = 235;

	static readonly byte[] fullRangeByVideoRange = CreateLookupTable();

	public static byte ToFullRange(byte videoRangeLuma) => fullRangeByVideoRange[videoRangeLuma];

	public static void ExpandToFullRange(Span<byte> luma)
	{
		var table = fullRangeByVideoRange;
		for (var index = 0; index < luma.Length; index++)
		{
			luma[index] = table[luma[index]];
		}
	}

	static byte[] CreateLookupTable()
	{
		var table = new byte[256];
		for (var luma = 0; luma < table.Length; luma++)
		{
			var expanded = (int)Math.Round((luma - videoRangeBlack) * 255d / (videoRangeWhite - videoRangeBlack), MidpointRounding.AwayFromZero);
			table[luma] = (byte)Math.Clamp(expanded, 0, 255);
		}

		return table;
	}
}
