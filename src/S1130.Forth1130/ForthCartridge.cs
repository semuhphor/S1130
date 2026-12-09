namespace S1130.Forth1130;

/// <summary>
/// Builds cartridge 3333, the disk FORTH reads its source from (logical drive 1 under the original // JOB).
///
/// It is a DMS non-system cartridge laid out as the DCIP utility initializes one: every sector address
/// written, sector 0 with the cartridge ID and an empty defective cylinder table, a DCOM in sector 1 and
/// an empty LET in sector 2. Then:
/// <list type="bullet">
/// <item>the source file (FO.FO) starting at sector /0EE, read by FORTH's BLOCK/RECOR/FIXUP routines.
///   Each sector holds 8 records of 80 EBCDIC characters, two to a word. FORTH reads the records of a
///   sector from last to first and reverses the 40 words of each record before reading it (FIXUP), so
///   source line 1 is the last record of the first sector, stored with its words in reverse order.</item>
/// <item>an empty FORTH file directory at sector /2E0: the directory's file count is kept in the sector
///   address word (FO.FO's CREATE uses "IN 1+"), so that word is 0.</item>
/// </list>
/// </summary>
public static class ForthCartridge
{
	public const ushort CartridgeId = 0x3333;
	public const int SourceSector = 0x0EE;
	public const int DirectorySector = 0x2E0;
	public const int RecordsPerSector = 8;
	public const int RecordWords = 40;									// 80 characters

	private const int Sectors = 1624;									// 203 cylinders x 8
	private const int WordsPerSector = 321;								// sector address + 320 data words
	private const ushort NoDefectiveCylinder = 0x0658;					// DCIP @MSCT: 1 + highest sector address
	private const ushort NonSystemCartridge = 0xFFFE;					// DCIP @DM2I
	private const ushort FirstUserSector = 0x0018;						// DCIP @FPAD

	/// <summary>FORTH's character set in the order of its BCD table (Forth codes /00-/3E).</summary>
	public const string ForthCharacters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ ¢#<(+|&!$*);¬-/,%_>?:.@'=\"";

	public static string OriginalSourcePath => Path.Combine(AppContext.BaseDirectory, "Original", "FO.FO.txt");

	/// <summary>FO.FO with the restoration's additions (the SHOW word); see Restored/CHANGES.md.</summary>
	public static string RestoredSourcePath => Path.Combine(AppContext.BaseDirectory, "Restored", "FO.FO.txt");

	/// <summary>
	/// The EBCDIC code of each character FORTH knows, read from the BCD table (BCD through BCD+62) of
	/// the assembled listing.
	/// </summary>
	public static IReadOnlyDictionary<char, byte> EbcdicTable(IReadOnlyList<ListingLine> listing)
	{
		var bcd = listing.First(l => l.Card.Length > 25 && l.Card.Substring(20, 5).TrimEnd() == "BCD").Address!.Value;
		var table = new Dictionary<char, byte>();
		for (var code = 0; code < ForthCharacters.Length; code++)
		{
			var line = listing.First(l => l.Address == bcd + code);
			table[ForthCharacters[code]] = (byte)Convert.ToUInt16(line.ObjectCode, 16);
		}
		return table;
	}

	/// <summary>Builds the cartridge image (the emulator's .dsk format: 321 little-endian words per sector).</summary>
	/// <param name="source">The FORTH source lines (at most 80 characters each).</param>
	/// <param name="ebcdic">The character to EBCDIC table (see <see cref="EbcdicTable"/>).</param>
	public static byte[] Build(IReadOnlyList<string> source, IReadOnlyDictionary<char, byte> ebcdic)
	{
		var words = new ushort[Sectors * WordsPerSector];
		for (var sector = 0; sector < Sectors; sector++) words[sector * WordsPerSector] = (ushort)sector;

		WriteIdSector(words);
		WriteDcom(words);
		WriteLet(words);
		WriteSource(words, source, ebcdic);
		words[DirectorySector * WordsPerSector] = 0;

		var image = new byte[words.Length * 2];
		for (var i = 0; i < words.Length; i++)
		{
			image[i * 2] = (byte)words[i];
			image[i * 2 + 1] = (byte)(words[i] >> 8);
		}
		return image;
	}

	/// <summary>Index in the image of data word <paramref name="word"/> (0-319) of <paramref name="sector"/>.</summary>
	public static int DataWord(int sector, int word) => sector * WordsPerSector + 1 + word;

	private static void WriteIdSector(ushort[] words)
	{
		for (var i = 0; i < 3; i++) words[DataWord(0, i)] = NoDefectiveCylinder;
		words[DataWord(0, 3)] = CartridgeId;
		words[DataWord(0, 7)] = NonSystemCartridge;
	}

	private static void WriteDcom(ushort[] words)
	{
		words[DataWord(1, 35)] = FirstUserSector * 16;					// #ANDU, in disk blocks
		words[DataWord(1, 40)] = FirstUserSector * 16;					// #BNDU
		words[DataWord(1, 45)] = FirstUserSector;						// #FPAD
		words[DataWord(1, 55)] = CartridgeId;							// #CIDN
		words[DataWord(1, 60)] = 8;										// #CIBA
		words[DataWord(1, 80)] = 2;										// #ULET
	}

	private static void WriteLet(ushort[] words)
	{
		ushort[] let =
		[
			0,															// LET sector number
			FirstUserSector,											// user area sector address
			0,
			320 - 5 - 3,												// words available
			0,															// chain address
			0x7112, 0x4528,												// 1DUMY: the rest of the cartridge
			(Sectors - 24 - FirstUserSector) * 16
		];
		for (var i = 0; i < let.Length; i++) words[DataWord(2, i)] = let[i];
	}

	private static void WriteSource(ushort[] words, IReadOnlyList<string> source, IReadOnlyDictionary<char, byte> ebcdic)
	{
		var records = (source.Count + RecordsPerSector - 1) / RecordsPerSector * RecordsPerSector;
		for (var line = 0; line < records; line++)
		{
			var text = (line < source.Count ? source[line] : "").PadRight(80);
			if (text.Length > 80) throw new FormatException($"Source line {line + 1} is longer than 80 characters.");
			var sector = SourceSector + line / RecordsPerSector;
			var record = RecordsPerSector - 1 - line % RecordsPerSector;
			for (var j = 0; j < RecordWords; j++)
			{
				var at = 2 * (RecordWords - 1 - j);
				words[DataWord(sector, record * RecordWords + j)] = (ushort)(Code(text[at], line, ebcdic) << 8 | Code(text[at + 1], line, ebcdic));
			}
		}
	}

	private static byte Code(char c, int line, IReadOnlyDictionary<char, byte> ebcdic) =>
		ebcdic.TryGetValue(c, out var code) ? code : throw new FormatException($"Source line {line + 1}: FORTH has no character '{c}'.");
}
