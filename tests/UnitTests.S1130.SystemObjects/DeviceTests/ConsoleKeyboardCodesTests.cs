using S1130.SystemObjects.Utility;
using Xunit;

namespace UnitTests.S1130.SystemObjects.DeviceTests
{
	public class ConsoleKeyboardCodesTests
	{
		[Theory]
		[InlineData('A', 0x9000)]
		[InlineData('a', 0x9000)]
		[InlineData('Z', 0x2010)]
		[InlineData('0', 0x2000)]
		[InlineData('9', 0x0010)]
		[InlineData(' ', 0x0000)]                                    // blank column, as in the HOLL table (not the C simulator's /0001)
		[InlineData('.', 0x8420)]
		[InlineData(':', 0x0820)]
		[InlineData('\'', 0x0120)]
		[InlineData('"', 0x0060)]
		[InlineData('@', 0x0220)]
		[InlineData('+', 0x80A0)]
		[InlineData('-', 0x4000)]
		[InlineData('=', 0x00A0)]
		[InlineData(',', 0x2420)]
		public void TryGetKey_MapsToCardCode(char c, int expected)
		{
			Assert.True(ConsoleKeyboardCodes.TryGetKey(c, out var code));
			Assert.Equal(expected, code);
		}

		[Theory]
		[InlineData('[')]
		[InlineData('\n')]
		[InlineData('\u00E9')]
		public void TryGetKey_NoSuchKey(char c)
		{
			Assert.False(ConsoleKeyboardCodes.TryGetKey(c, out _));
		}

		[Fact]
		public void EveryKeyHasADistinctCode_ExceptNotSign()
		{
			var seen = new System.Collections.Generic.Dictionary<ushort, char>();
			for (var c = (char)0x20; c < 0x7F; c++)
			{
				if (c >= 'a' && c <= 'z') continue;
				if (c == '~') continue;											// a second key for the not sign
				if (!ConsoleKeyboardCodes.TryGetKey(c, out var code)) continue;
				Assert.False(seen.ContainsKey(code), $"'{c}' and '{(seen.ContainsKey(code) ? seen[code] : ' ')}' share {code:X4}");
				seen[code] = c;
			}
		}
	}
}
