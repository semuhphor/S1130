using S1130.Forth1130;
using S1130.Site.Machines;

namespace UnitTests.S1130.Forth1130;

public class OriginalForthTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
	private readonly string _folder = Dms.NewScratchDirectory();

	public void Dispose()
	{
		try { Directory.Delete(_folder, true); } catch (IOException) { }
	}

	[Fact]
	public void EbcdicTable_ComesFromTheBcdTableOfTheListing()
	{
		var table = ForthCartridge.EbcdicTable(Dms.OriginalListing());

		Assert.Equal(63, table.Count);
		Assert.Equal(0xF0, table['0']);
		Assert.Equal(0xC1, table['A']);
		Assert.Equal(0x40, table[' ']);
		Assert.Equal(0x4B, table['.']);
		Assert.Equal(0x7F, table['"']);
	}

	[Fact]
	public void Cartridge_HoldsLineOneReversedInTheLastRecordOfTheFirstSourceSector()
	{
		var table = ForthCartridge.EbcdicTable(Dms.OriginalListing());

		var image = ForthCartridge.Build(["AB", "", "", "", "", "", "", "", "CD"], table);

		ushort Word(int sector, int word) { var i = ForthCartridge.DataWord(sector, word) * 2; return (ushort)(image[i] | image[i + 1] << 8); }
		Assert.Equal(0xC1C2, Word(ForthCartridge.SourceSector, 7 * 40 + 39));		// "AB" = columns 1-2 of record 7
		Assert.Equal(0x4040, Word(ForthCartridge.SourceSector, 7 * 40));
		Assert.Equal(0xC3C4, Word(ForthCartridge.SourceSector + 1, 7 * 40 + 39));
		Assert.Equal(0x3333, Word(0, 3));
		Assert.Equal(0, image[ForthCartridge.DirectorySector * 321 * 2]);
	}

	[Fact]
	public void OriginalJob_AssemblesStoresAndRunsForth_WhichGreetsOnTheConsole()
	{
		var disk = Dms.FindDisk(Dms.Disk1132);
		if (disk == null) return;
		var listing = Dms.OriginalListing();
		var cart = Path.Combine(_folder, "cart3333.dsk");
		File.WriteAllBytes(cart, ForthCartridge.Build(File.ReadAllLines(ForthCartridge.OriginalSourcePath), ForthCartridge.EbcdicTable(listing)));
		using var host = new MachineHost(_folder);
		host.MountDrive(1, DriveSource.Library, cart);

		var printout = Dms.Run(host, disk, ForthDecks.StoreAndRunJob(listing), "// XEQ FORTX", 60);
		var typewriter = WaitForTypewriter(host, "HI THERE", 30);

		output.WriteLine($"Typewriter:\n{host.ReadTypewriter(0).Text}\nState: {host.Snapshot()}");
		Assert.True(typewriter.Contains("HI THERE"), $"Typewriter:\n{typewriter}\n\nPrintout:\n{Tail(printout)}\n\nState: {host.Snapshot()}");

		host.Type("$ ");
		typewriter = WaitForTypewriter(host, "OK", 10);
		var visible = new string(typewriter.Where(c => c == '\n' || !char.IsControl(c)).ToArray());
		Assert.True(visible.Contains("$ \nOK"), $"Typewriter:\n{typewriter}\n\nState: {host.Snapshot()}");
	}

	internal static string WaitForTypewriter(MachineHost host, string expected, int seconds)
	{
		var deadline = DateTime.UtcNow.AddSeconds(seconds);
		var text = "";
		while (DateTime.UtcNow < deadline)
		{
			text = host.ReadTypewriter(0).Text;
			if (text.Contains(expected)) break;
			Thread.Sleep(50);
		}
		return text;
	}

	private static string Tail(string text) => text.Length > 4000 ? text[^4000..] : text;
}
