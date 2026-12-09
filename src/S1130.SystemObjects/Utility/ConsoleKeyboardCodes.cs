using System.Collections.Generic;

namespace S1130.SystemObjects.Utility
{
	/// <summary>
	/// Maps host (ASCII) characters to the words the 1130 console keyboard delivers: IBM card code
	/// (Functional Characteristics Appendix A; e.g. 'A' = /9000) or a function-key bit.
	/// The keyboard has no lower case, so letters are folded to upper case. Follows the C simulator's
	/// ascii_to_conin table, except for the space bar (see <see cref="Space"/>).
	/// </summary>
	public static class ConsoleKeyboardCodes
	{
		/// <summary>
		/// Space bar: no punches, /0000. The C simulator uses /0001, but DMS's TYPE0 takes bit 15 for its
		/// erase-field test (it shifts the word left 13), and the HOLL table and 1130 Forth's keyboard table list blank as /0000.
		/// </summary>
		public const ushort Space = 0x0000;

		private static readonly Dictionary<char, ushort> Keys = new Dictionary<char, ushort>
		{
			[' '] = Space,
			['&'] = 0x8000, ['-'] = 0x4000, ['/'] = 0x3000,
			['0'] = 0x2000, ['1'] = 0x1000, ['2'] = 0x0800, ['3'] = 0x0400, ['4'] = 0x0200,
			['5'] = 0x0100, ['6'] = 0x0080, ['7'] = 0x0040, ['8'] = 0x0020, ['9'] = 0x0010,
			['A'] = 0x9000, ['B'] = 0x8800, ['C'] = 0x8400, ['D'] = 0x8200, ['E'] = 0x8100,
			['F'] = 0x8080, ['G'] = 0x8040, ['H'] = 0x8020, ['I'] = 0x8010,
			['J'] = 0x5000, ['K'] = 0x4800, ['L'] = 0x4400, ['M'] = 0x4200, ['N'] = 0x4100,
			['O'] = 0x4080, ['P'] = 0x4040, ['Q'] = 0x4020, ['R'] = 0x4010,
			['S'] = 0x2800, ['T'] = 0x2400, ['U'] = 0x2200, ['V'] = 0x2100,
			['W'] = 0x2080, ['X'] = 0x2040, ['Y'] = 0x2020, ['Z'] = 0x2010,
			[':'] = 0x0820, ['#'] = 0x0420, ['@'] = 0x0220, ['\''] = 0x0120, ['='] = 0x00A0, ['"'] = 0x0060,
			['\u00A2'] = 0x8820, ['.'] = 0x8420, ['<'] = 0x8220, ['('] = 0x8120, ['+'] = 0x80A0, ['|'] = 0x8060,
			['!'] = 0x4820, ['$'] = 0x4420, ['*'] = 0x4220, [')'] = 0x4120, [';'] = 0x40A0, ['\u00AC'] = 0x4060,
			['~'] = 0x4060,
			[','] = 0x2420, ['%'] = 0x2220, ['_'] = 0x2120, ['>'] = 0x20A0, ['?'] = 0x2060,
		};

		/// <summary>Gets the keyboard word for a character; false if the 1130 keyboard has no such key.</summary>
		public static bool TryGetKey(char c, out ushort code)
		{
			return Keys.TryGetValue(char.ToUpperInvariant(c), out code);
		}
	}
}
