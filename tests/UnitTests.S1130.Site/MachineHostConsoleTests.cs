using S1130.Site.Machines;
using S1130.SystemObjects.Devices.Disks;
using S1130.SystemObjects.Utility;

namespace UnitTests.S1130.Site;

public class MachineHostConsoleTests : IDisposable
{
	private readonly string _folder = TestFiles.NewScratchDirectory();

	public void Dispose()
	{
		try { Directory.Delete(_folder, true); } catch (IOException) { }
	}

	[Fact]
	public void Snapshot_NewMachine_HasNoExtraDrivesAndKeyboardIdle()
	{
		using var host = new MachineHost(_folder);
		var snapshot = host.Snapshot();

		Assert.Equal(new bool[5], snapshot.DrivesMounted);
		Assert.False(snapshot.KeyboardSelected);
		Assert.Equal(0, snapshot.TypeAhead);
	}

	[Fact]
	public void MountDrive_Blank_CreatesAFormattedCartridgeFile()
	{
		using (var host = new MachineHost(_folder))
		{
			host.MountDrive(2, DriveSource.Blank);

			Assert.True(host.Snapshot().DrivesMounted[2]);
			Assert.Equal(new DriveStatus(2, true, false), host.Drives()[1]);
		}																			// disposing saves the new cartridge

		var saved = DiskImageCartridge.Load(Path.Combine(_folder, "disks", "drive2.dsk"));
		Assert.Equal(5, saved.Read(5)[0]);											// sector address word of a formatted disk
	}

	[Fact]
	public void MountDrive_Library_CopiesTheDisk()
	{
		var library = Path.Combine(_folder, "library.dsk");
		var image = DiskImageCartridge.CreateBlank(true);
		image.Write(3, new ushort[] { 3, 0x1234 }, 2);								// cylinder 0, sector 3
		File.WriteAllBytes(library, image.ToImageBytes());
		using var host = new MachineHost(_folder);

		host.MountDrive(1, DriveSource.Library, library);
		host.UnmountDrive(1);

		Assert.Equal(new DriveStatus(1, false, true), host.Drives()[0]);
		Assert.Equal(0x1234, DiskImageCartridge.Load(host.DrivePath(1)).Read(3)[1]);
		Assert.Equal(0x1234, DiskImageCartridge.Load(library).Read(3)[1]);		// the library disk itself is untouched
	}

	[Fact]
	public void MountDrive_Saved_RemountsTheSessionsCartridge()
	{
		using var host = new MachineHost(_folder);
		host.MountDrive(4, DriveSource.Blank);
		host.UnmountDrive(4);

		host.MountDrive(4, DriveSource.Saved);

		Assert.True(host.Snapshot().DrivesMounted[4]);
	}

	[Fact]
	public void MountDrive_SavedWhenNoneSaved_Throws()
	{
		using var host = new MachineHost(_folder);
		Assert.Throws<FileNotFoundException>(() => host.MountDrive(3, DriveSource.Saved));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(5)]
	public void MountDrive_NotAnExtraDrive_Throws(int drive)
	{
		using var host = new MachineHost(_folder);
		Assert.Throws<ArgumentOutOfRangeException>(() => host.MountDrive(drive, DriveSource.Blank));
	}

	[Fact]
	public void Reset_KeepsDrivesAndSwitches()
	{
		using var host = new MachineHost(_folder);
		host.MountDrive(1, DriveSource.Blank);
		host.SetSwitches(0xA5C3, consolePosition: true);

		host.Reset();

		var snapshot = host.Snapshot();
		Assert.True(snapshot.DrivesMounted[1]);
		Assert.Equal(0xA5C3, snapshot.ConsoleSwitches);
		Assert.True(snapshot.ConsolePosition);
	}

	[Fact]
	public void SetSwitches_WithoutPosition_LeavesTheConsoleKeyboardSwitch()
	{
		using var host = new MachineHost(_folder);
		host.SetSwitches(1, consolePosition: true);

		host.SetSwitches(2);

		Assert.True(host.Snapshot().ConsolePosition);
		Assert.Equal(2, host.Snapshot().ConsoleSwitches);
	}

	[Fact]
	public void Type_QueuesKeys_NewLineIsEofAndUnknownCharactersAreSkipped()
	{
		using var host = new MachineHost(_folder);

		var accepted = host.Type("AB{\r\n");

		Assert.Equal(3, accepted);													// A, B, EOF
		Assert.Equal(3, host.Snapshot().TypeAhead);
	}

	[Theory]
	[InlineData("eof")]
	[InlineData("BACKSPACE")]
	[InlineData("erase")]
	public void PressConsoleKey_FunctionKey_IsQueued(string key)
	{
		using var host = new MachineHost(_folder);
		Assert.True(host.PressConsoleKey(key));
		Assert.Equal(1, host.Snapshot().TypeAhead);
	}

	[Fact]
	public void PressConsoleKey_IntReq_DropsTypeAhead()
	{
		using var host = new MachineHost(_folder);
		host.Type("ABC");

		Assert.True(host.PressConsoleKey("intreq"));

		Assert.Equal(0, host.Snapshot().TypeAhead);
	}

	[Fact]
	public void PressConsoleKey_Unknown_ReturnsFalse()
	{
		using var host = new MachineHost(_folder);
		Assert.False(host.PressConsoleKey("power"));
	}

	[Fact]
	public void Fortran_ReadsTheKeyboard_AndWritesTheTypewriter()
	{
		var master = TestFiles.FindMasterDisk();
		if (master == null) return;
		using var host = new MachineHost(_folder);
		host.LoadDeck(TextDeck.Parse(string.Join("\n",
			"// JOB",
			"// FOR",
			"*IOCS(1403 PRINTER,TYPEWRITER,KEYBOARD)",
			"      READ(6,10) I",
			"      J = I + 1",
			"      WRITE(1,11) J",
			"   10 FORMAT(I4)",
			"   11 FORMAT(5H GOT ,I5)",
			"      STOP",
			"      END",
			"// XEQ") + "\n", 20));
		host.Boot(master);
		host.Type("1234\n");														// waits until the program selects the keyboard

		var deadline = DateTime.UtcNow.AddSeconds(30);
		var text = "";
		while (DateTime.UtcNow < deadline && !text.Contains("GOT"))
		{
			text = host.ReadTypewriter(0).Text;
			Thread.Sleep(20);
		}
		text = WaitForMore(host, text, "1235");

		Assert.Contains("1234", text);												// the keyboard echoes on the typewriter
		Assert.Contains("GOT  1235", text);
	}

	[Fact]
	public void Fortran_KeyboardBackspace_RestartsTheField()
	{
		var master = TestFiles.FindMasterDisk();
		if (master == null) return;
		using var host = new MachineHost(_folder);
		host.LoadDeck(TextDeck.Parse(string.Join("\n",
			"// JOB",
			"// FOR",
			"*IOCS(1403 PRINTER,TYPEWRITER,KEYBOARD)",
			"      READ(6,10) I",
			"      WRITE(1,11) I",
			"   10 FORMAT(I2)",
			"   11 FORMAT(5H GOT ,I5)",
			"      STOP",
			"      END",
			"// XEQ") + "\n", 20));
		host.Boot(master);
		host.Type("41\b42\n");														// TYPEZ treats backspace as a restart, as erase field

		var text = WaitForMore(host, "", "   42");

		Assert.Contains("41\n42", text);											// carrier return, then the field again
		Assert.Contains("GOT    42", text);
	}

	[Fact]
	public void Assembler_Type0Backspace_PrintsASlashAndReplacesTheCharacter()
	{
		var master = TestFiles.FindMasterDisk();
		if (master == null) return;
		using var host = new MachineHost(_folder);
		host.LoadDeck(TextDeck.Parse(string.Join("\n",
			"// JOB",
			"// ASM",
			"                    START LIBF    TYPE0        READ AND PRINT 3 CHARACTERS",
			"                          DC      /1000",
			"                          DC      BUF",
			"                    WAIT  LIBF    TYPE0        WAIT UNTIL DONE",
			"                          DC      /0000",
			"                          MDX     WAIT",
			"                          EXIT",
			"                    BUF   DC      3",
			"                          BSS     3",
			"                          END     START",
			"// XEQ") + "\n", 20));
		host.Boot(master);
		host.Type("41\b23");

		var text = WaitForMore(host, "", "41\b/23");

		Assert.Contains("41\b/23", text);											// TYPE0: backspace, slash through the 1, then 2 and 3
	}

	[Fact]
	public void ClearTypewriter_LaterReadsStartAfterTheTornOffText()
	{
		using var host = new MachineHost(_folder);
		var before = host.ReadTypewriter(0);

		host.ClearTypewriter();

		Assert.Equal(before.Next, host.ReadTypewriter(0).Start);
	}

	private static string WaitForMore(MachineHost host, string text, string expected)
	{
		var deadline = DateTime.UtcNow.AddSeconds(30);
		while (DateTime.UtcNow < deadline && !text.Contains(expected))
		{
			Thread.Sleep(20);
			text = host.ReadTypewriter(0).Text;
		}
		return text.Replace(ConsolePrinterCodes.RedRibbon.ToString(), "").Replace(ConsolePrinterCodes.BlackRibbon.ToString(), "");
	}
}
