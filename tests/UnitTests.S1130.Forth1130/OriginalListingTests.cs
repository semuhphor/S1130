using System.Text.RegularExpressions;
using S1130.Forth1130;
using S1130.Site.Machines;

namespace UnitTests.S1130.Forth1130;

public class OriginalListingTests : IDisposable
{
	private readonly string _folder = Dms.NewScratchDirectory();

	public void Dispose()
	{
		try { Directory.Delete(_folder, true); } catch (IOException) { }
	}

	[Fact]
	public void Transcript_ParsesEveryStatement()
	{
		var listing = Dms.OriginalListing();

		Assert.Equal(37, listing[0].Card.IndexOf("FORTH"));
		Assert.Contains(listing, l => l.Card == "                    CV1   LD   L3");
		Assert.Equal("                          END     START-1", listing[^1].Card);
	}

	[Fact]
	public void Card_PutsEachFieldInItsColumn()
	{
		var card = ListingTranscript.Card("NE1", "BSI", "I1", "-2", 39, "ACCEPT");

		Assert.Equal("                    NE1   BSI  I1 -2  ACCEPT", card);
	}

	[Fact]
	public void Card_RejectsACommentThatRunsIntoTheOperand()
	{
		Assert.Throws<FormatException>(() => ListingTranscript.Card("", "LD", "", "TEMP", 38, "X"));
	}

	[Fact]
	public void DmsAssembler_ProducesTheObjectCodeOfTheOriginalListing()
	{
		var disk = Dms.FindDisk(Dms.Disk1403);
		if (disk == null) return;
		var listing = Dms.OriginalListing();
		using var host = new MachineHost(_folder);

		var printout = Dms.Run(host, disk, ForthDecks.AssembleJob(listing), "ASSEMBLY");

		var assembled = ObjectCode(printout);
		var differences = listing
			.Where(l => l.Address != null && l.ObjectCode.Length > 0)
			.Select(l => (Address: l.Address!.Value, Expected: l.ObjectCode, Actual: assembled.GetValueOrDefault(l.Address!.Value, "missing")))
			.Where(d => d.Expected != d.Actual)
			.Select(d => $"{d.Address:X4}: listing {d.Expected}, DMS {d.Actual}")
			.ToList();
		Assert.True(differences.Count == 0, string.Join("\n", differences) + "\n\n" + Tail(printout));
		Assert.Contains("NO ERROR(S)", printout);
		Assert.Contains("099 SYMBOLS DEFINED", printout);
	}

	/// <summary>Address to object code from a DMS assembler listing ("0904 00 C7000000   CV1 ...").</summary>
	internal static Dictionary<int, string> ObjectCode(string printout)
	{
		var result = new Dictionary<int, string>();
		foreach (Match m in Regex.Matches(printout, @"^\s*([0-9A-F]{4}) +(?:[0-9]{1,2} +)?([0-9A-F]{4}(?:[0-9A-F]{4})?)\b", RegexOptions.Multiline))
			result[Convert.ToInt32(m.Groups[1].Value, 16)] = m.Groups[2].Value;
		return result;
	}

	private static string Tail(string text) => text.Length > 6000 ? text[^6000..] : text;
}
