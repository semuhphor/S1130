using S1130.Site.Machines;

namespace UnitTests.S1130.Forth1130;

/// <summary>
/// DUP EXIT moves its Core Load Builder loader over the 1132 print buffer (/20-/27) without waiting for the
/// *STORECI line to finish printing. That works on real hardware only because the disk work in between takes
/// longer than the line; with instant disk operations the printer hammered code and DMS hung on $PBSY.
/// </summary>
public class DmsStoreciTests : IDisposable
{
	private readonly string _folder = Dms.NewScratchDirectory();

	public void Dispose()
	{
		try { Directory.Delete(_folder, true); } catch (IOException) { }
	}

	[Theory]
	[InlineData(Dms.Disk1132)]
	[InlineData(Dms.Disk1403)]
	public void Storeci_StoresACoreImageThatXeqRuns(string diskName)
	{
		var disk = Dms.FindDisk(diskName);
		if (disk == null) return;
		using var host = new MachineHost(_folder);
		string[] cards =
		[
			"// JOB",
			"// ASM",
			"                          ABS",
			"                          ORG     /900",
			"                    GO    WAIT",
			"                          END     GO",
			"// DUP",
			"*STORECI    WS  UA  TINYX",
			"// XEQ TINYX",
		];

		var printout = Dms.Run(host, disk, cards, "// XEQ TINYX", 30);
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (DateTime.UtcNow < deadline && !(host.Snapshot().Wait && host.Snapshot().Iar == 0x901)) Thread.Sleep(20);

		var state = host.Snapshot();
		Assert.True(state.Wait && state.Iar == 0x901, $"State: {state}\n\nPrintout:\n{printout}");
		Assert.Contains("*STORECI    WS  UA  TINYX\n", printout);       // the control card printed cleanly
	}
}
