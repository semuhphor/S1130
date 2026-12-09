using S1130.Forth1130;
using S1130.Site.Machines;

namespace UnitTests.S1130.Forth1130;

public class RestoredForthTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
	private readonly string _folder = Dms.NewScratchDirectory();

	public void Dispose()
	{
		try { Directory.Delete(_folder, true); } catch (IOException) { }
	}

	[Fact]
	public void RestoredSource_IsTheOriginalWithOnlyTheShowLinesInsertedBeforeTheLastLine()
	{
		var original = File.ReadAllLines(ForthCartridge.OriginalSourcePath);
		var restored = File.ReadAllLines(ForthCartridge.RestoredSourcePath);

		Assert.Equal(original[..^1], restored[..(original.Length - 1)]);
		Assert.Equal(original[^1], restored[^1]);
		Assert.Contains(restored, l => l.StartsWith(".SHOW "));
	}

	[Fact]
	public void Show_TypesTheTopOfTheStackAsFourHexDigitsAndPopsIt()
	{
		var disk = Dms.FindDisk(Dms.Disk1132);
		if (disk == null) return;
		var listing = Dms.OriginalListing();
		var cart = Path.Combine(_folder, "cart3333.dsk");
		File.WriteAllBytes(cart, ForthCartridge.Build(File.ReadAllLines(ForthCartridge.RestoredSourcePath), ForthCartridge.EbcdicTable(listing)));
		using var host = new MachineHost(_folder);
		host.MountDrive(1, DriveSource.Library, cart);
		Dms.Run(host, disk, ForthDecks.StoreAndRunJob(listing), "// XEQ FORTX", 60);
		Assert.Contains("HI THERE", OriginalForthTests.WaitForTypewriter(host, "HI THERE", 30));

		host.Type("4 2 + SHOW 0A 6 + SHOW 1 MINUS SHOW 7 SHOW ");
		var typewriter = Visible(OriginalForthTests.WaitForTypewriter(host, "0007", 20));

		output.WriteLine(typewriter);
		Assert.Contains("4 2 + SHOW \n0006\n0A 6 + SHOW \n0010\n1 MINUS SHOW \nFFFF\n7 SHOW \n0007\n", typewriter);
	}

	private static string Visible(string text) => new(text.Where(c => c == '\n' || !char.IsControl(c)).ToArray());
}
