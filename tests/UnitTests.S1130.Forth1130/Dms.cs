using S1130.Forth1130;
using S1130.Site.Machines;

namespace UnitTests.S1130.Forth1130;

/// <summary>Runs DMS jobs on a private site machine.</summary>
internal static class Dms
{
	public const string Disk1403 = "dms-r2v12-1403-1442-32k.dsk";
	public const string Disk1132 = "dms-r2v12-1132-1442-32k.dsk";

	public static string? FindDisk(string name)
	{
		for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
		{
			var candidate = Path.Combine(dir.FullName, "src", "S1130.Site", "Disks", name);
			if (File.Exists(candidate)) return candidate;
		}
		return null;
	}

	public static string NewScratchDirectory()
	{
		var path = Path.Combine(Path.GetTempPath(), $"s1130-forth-{Guid.NewGuid():N}");
		Directory.CreateDirectory(path);
		return path;
	}

	/// <summary>Boots DMS on <paramref name="host"/> with the cards in the reader and waits for <paramref name="expected"/> in the printout.</summary>
	public static string Run(MachineHost host, string disk, IEnumerable<string> cards, string expected, int seconds = 60)
	{
		var list = cards.ToList();
		host.LoadDeck(TextDeck.Parse(string.Join("\n", list) + "\n", list.Count + 1));
		host.Boot(disk);
		var deadline = DateTime.UtcNow.AddSeconds(seconds);
		var text = "";
		while (DateTime.UtcNow < deadline)
		{
			text = host.ReadPrintout(0).Text;
			if (text.Contains(expected)) break;
			Thread.Sleep(50);
		}
		return text;
	}

	public static IReadOnlyList<ListingLine> OriginalListing() => ListingTranscript.Load(ForthDecks.OriginalListingPath);
}
