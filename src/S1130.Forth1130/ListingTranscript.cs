namespace S1130.Forth1130;

/// <summary>One statement of the transcribed listing: where it assembled, the object code printed for it, and its card.</summary>
public sealed record ListingLine(int? Address, string ObjectCode, string Card);

/// <summary>
/// Reads the field-by-field transcription of the original FORTH listing and lays each statement out
/// on an 80-column card exactly as the IBM 1130 DMS assembler wants it: label in column 21,
/// operation in 27, format in 32, tag in 33, operand from 35, comments where the listing shows them.
/// </summary>
public static class ListingTranscript
{
	public const int LabelColumn = 21;
	public const int OperationColumn = 27;
	public const int FormatColumn = 32;
	public const int TagColumn = 33;
	public const int OperandColumn = 35;

	/// <summary>Parses the transcription. Lines starting with '#' are notes.</summary>
	public static IReadOnlyList<ListingLine> Parse(IEnumerable<string> lines)
	{
		var result = new List<ListingLine>();
		var number = 0;
		foreach (var line in lines)
		{
			number++;
			if (line.Length == 0 || line[0] == '#') continue;
			var f = line.Split('|');
			if (f.Length != 8) throw new FormatException($"Line {number}: expected 8 fields, found {f.Length}.");
			int? address = f[0].Length == 0 ? null : Convert.ToInt32(f[0], 16);
			var commentColumn = f[6].Length == 0 ? 0 : int.Parse(f[6]);
			result.Add(new ListingLine(address, f[1], Card(f[2], f[3], f[4], f[5], commentColumn, f[7], number)));
		}
		return result;
	}

	public static IReadOnlyList<ListingLine> Load(string path) => Parse(File.ReadAllLines(path));

	/// <summary>Builds one assembler card (80 columns, trailing blanks kept off).</summary>
	public static string Card(string label, string operation, string formatTag, string operand, int commentColumn, string comment, int lineNumber = 0)
	{
		var card = new char[80];
		Array.Fill(card, ' ');
		Put(card, LabelColumn, label, 5, lineNumber);
		Put(card, OperationColumn, operation, 4, lineNumber);
		foreach (var c in formatTag)
		{
			if (char.IsDigit(c)) card[TagColumn - 1] = c;
			else card[FormatColumn - 1] = c;
		}
		Put(card, OperandColumn, operand, 80 - OperandColumn + 1, lineNumber);
		if (comment.Length > 0)
		{
			var end = OperandColumn + operand.Length;
			if (commentColumn <= end)
				throw new FormatException($"Line {lineNumber}: comment in column {commentColumn} would run into the operand field.");
			Put(card, commentColumn, comment, 80 - commentColumn + 1, lineNumber);
		}
		return new string(card).TrimEnd();
	}

	private static void Put(char[] card, int column, string text, int width, int lineNumber)
	{
		if (text.Length > width) throw new FormatException($"Line {lineNumber}: '{text}' is wider than {width} columns.");
		text.CopyTo(0, card, column - 1, text.Length);
	}
}
