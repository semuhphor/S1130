namespace S1130.Site.Machines;

/// <summary>What the console lights and device indicators show at one moment.</summary>
public sealed record MachineSnapshot(
	bool PoweredOn,
	bool Running,
	bool Wait,
	ushort Iar,
	ushort Acc,
	ushort Ext,
	ushort Xr1,
	ushort Xr2,
	ushort Xr3,
	bool Carry,
	bool Overflow,
	int[] ActiveLevels,
	ulong InstructionCount,
	int HopperCount,
	bool DiskMounted,
	string? Error)
{
	/// <summary>The 16 console entry switches.</summary>
	public ushort ConsoleSwitches { get; init; }

	/// <summary>True if the CONSOLE/KEYBOARD switch is at CONSOLE (the program reads the entry switches).</summary>
	public bool ConsolePosition { get; init; }

	/// <summary>The KB SELECT light: the program is waiting for a key.</summary>
	public bool KeyboardSelected { get; init; }

	/// <summary>Keys typed but not yet taken by the program.</summary>
	public int TypeAhead { get; init; }

	/// <summary>Cartridge mounted on each 2310 drive, 0 (built-in) to 4.</summary>
	public bool[] DrivesMounted { get; init; } = [];

	public static readonly MachineSnapshot Off =
		new(false, false, false, 0, 0, 0, 0, 0, 0, false, false, [], 0, 0, false, null);
}

/// <summary>Printer or typewriter output from character <see cref="Start"/>; ask again from <see cref="Next"/> for more.</summary>
public sealed record PrintoutChunk(long Start, string Text, long Next);
