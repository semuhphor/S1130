using System.Collections.Generic;

namespace S1130.SystemObjects.Utility
{
	/// <summary>
	/// Console printer (1053) tilt/rotate codes from Functional Characteristics Appendix A.
	/// The high byte of a print word holds the code: bit 6 selects upper case, bit 7 marks a control function.
	/// A control code (bit 7 = 1) may combine one ribbon shift (bit 5 black, bit 4 red) with one
	/// carrier action (bit 6 line feed, bit 3 backspace, bit 2 space, bit 1 tab, bit 0 carrier return),
	/// as the C simulator's COUT_CTRL_* bits define.
	/// </summary>
	public static class ConsolePrinterCodes
	{
		/// <summary>Marker placed in console output where the ribbon shifts to red.</summary>
		public const char RedRibbon = '\u000E';

		/// <summary>Marker placed in console output where the ribbon shifts to black.</summary>
		public const char BlackRibbon = '\u000F';

		private const byte ControlBit = 0x01;
		private const byte ShiftToBlack = 0x04;
		private const byte ShiftToRed = 0x08;
		private const byte LineFeed = 0x02;
		private const byte Backspace = 0x10;
		private const byte Space = 0x20;
		private const byte Tab = 0x40;
		private const byte CarrierReturn = 0x80;

		private static readonly Dictionary<byte, char> Graphics = BuildGraphics();

		/// <summary>Returns the text produced by a print word, or an empty string for codes that print nothing (ribbon shifts included).</summary>
		public static string Decode(ushort printWord)
		{
			var code = (byte)(printWord >> 8);
			if ((code & ControlBit) == 0)
			{
				return Graphics.TryGetValue(code, out var c) ? c.ToString() : string.Empty;
			}
			if ((code & CarrierReturn) != 0) return "\n";				// carrier return also feeds a line
			if ((code & LineFeed) != 0) return "\n";
			if ((code & Tab) != 0) return "\t";
			if ((code & Space) != 0) return " ";
			if ((code & Backspace) != 0) return "\b";
			return string.Empty;
		}

		/// <summary>The ribbon a print word shifts to: true = red, false = black, null = no shift.</summary>
		public static bool? RibbonShift(ushort printWord)
		{
			var code = (byte)(printWord >> 8);
			if ((code & ControlBit) == 0) return null;
			if ((code & ShiftToBlack) != 0) return false;
			if ((code & ShiftToRed) != 0) return true;
			return null;
		}

		/// <summary>As <see cref="Decode"/>, but a ribbon shift is preceded by <see cref="RedRibbon"/> or <see cref="BlackRibbon"/>.</summary>
		public static string DecodeWithRibbon(ushort printWord)
		{
			var text = Decode(printWord);
			switch (RibbonShift(printWord))
			{
				case true: return RedRibbon + text;
				case false: return BlackRibbon + text;
				default: return text;
			}
		}

		private static Dictionary<byte, char> BuildGraphics()
		{
			var map = new Dictionary<byte, char>();
			// Letters: two codes each (the two case hemispheres of the type element). Appendix A gives the same
			// graphic for both, as the 1130 character set has only capital letters.
			const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
			byte[] lower =
			{
				0x3C, 0x18, 0x1C, 0x30, 0x34, 0x10, 0x14, 0x24, 0x20,		// A-I
				0x7C, 0x58, 0x5C, 0x70, 0x74, 0x50, 0x54, 0x64, 0x60,		// J-R
				0x98, 0x9C, 0xB0, 0xB4, 0x90, 0x94, 0xA4, 0xA0				// S-Z
			};
			for (var i = 0; i < letters.Length; i++)
			{
				map[lower[i]] = letters[i];
				map[(byte)(lower[i] + 2)] = letters[i];
			}
			map.Remove(0x7E);											// j + 2 is not a code: J's upper case is 0xCE
			map[0xCE] = 'J';
			// Digits 0-9.
			byte[] digits = { 0xC4, 0xFC, 0xD8, 0xDC, 0xF0, 0xF4, 0xD0, 0xD4, 0xE4, 0xE0 };
			for (var i = 0; i < digits.Length; i++)
			{
				map[digits[i]] = (char)('0' + i);
			}
			// Special characters.
			map[0x00] = '.';
			map[0x80] = ',';
			map[0x84] = '-';
			map[0xBC] = '/';
			map[0x44] = '&';
			map[0x40] = '$';
			map[0xC0] = '#';
			map[0x04] = '@';
			map[0x02] = '\u00A2';
			map[0xDE] = '<';
			map[0xFE] = '(';
			map[0xDA] = '+';
			map[0xC6] = '|';
			map[0x42] = '!';
			map[0xD6] = '*';
			map[0xF6] = ')';
			map[0xD2] = ';';
			map[0xF2] = '\u00AC';
			map[0x06] = '%';
			map[0xBE] = '_';
			map[0x46] = '>';
			map[0x86] = '?';
			map[0x82] = ':';
			map[0xE6] = '\'';
			map[0xC2] = '=';
			map[0xE2] = '"';
			return map;
		}
	}
}
