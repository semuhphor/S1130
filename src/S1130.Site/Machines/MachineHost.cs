using S1130.SystemObjects;
using S1130.SystemObjects.Devices;
using S1130.SystemObjects.Devices.Disks;
using S1130.SystemObjects.Utility;

namespace S1130.Site.Machines;

/// <summary>Where a cartridge mounted on a 2310 drive comes from.</summary>
public enum DriveSource
{
	/// <summary>A new, formatted, empty cartridge (replaces the drive's saved cartridge).</summary>
	Blank,
	/// <summary>A copy of a disk from the site's library (replaces the drive's saved cartridge).</summary>
	Library,
	/// <summary>The cartridge this session last used on the drive.</summary>
	Saved
}

/// <summary>A 2310 drive as the console shows it.</summary>
public sealed record DriveStatus(int Drive, bool Mounted, bool Saved);

/// <summary>
/// One visitor's private IBM 1130: the CPU, the thread that runs it, the working disk on the built-in
/// 2310, cartridges on 2310 drives 1-4, the console typewriter and keyboard, and the printout
/// collected from the printers.
///
/// The run thread also services the devices (calls their <c>Run</c>) every few instructions, so
/// device timing follows the instruction count and no device waits for an OS timer tick. Every CPU
/// access from outside goes through <see cref="_lock"/>. The run thread holds the lock for a batch
/// of instructions at a time, so callers wait at most one batch.
/// </summary>
public sealed class MachineHost : IDisposable
{
	public const string WorkDiskName = "work.dsk";
	public const int FirstExtraDrive = 1;
	public const int LastExtraDrive = Device2310.DriveCount - 1;
	private const int StepsPerBatch = 20_000;
	private const int StepsPerDeviceService = 32;							// well under the 1442/1403/console event intervals (100)

	private readonly Lock _lock = new();
	private readonly AutoResetEvent _wake = new(false);
	private readonly OutputLog _printout = new();
	private readonly OutputLog _typewriter = new();
	private readonly string _diskFolder;
	private readonly string _diskPath;
	private readonly DiskImageCartridge?[] _drives = new DiskImageCartridge?[Device2310.DriveCount];	// [0] unused: the work disk is _disk
	private readonly Thread _thread;
	private Cpu _cpu;
	private DiskImageCartridge? _disk;
	private volatile bool _running;
	private volatile bool _disposed;
	private string? _error;
	private string? _deviceError;
	private long _lastUsedTicks = DateTime.UtcNow.Ticks;

	/// <param name="sessionDirectory">Folder for this session's files; disks live in its <c>disks</c> folder.</param>
	public MachineHost(string sessionDirectory)
	{
		_diskFolder = Path.Combine(sessionDirectory, "disks");
		_diskPath = Path.Combine(_diskFolder, WorkDiskName);
		_cpu = new Cpu();
		_thread = new Thread(RunLoop) { IsBackground = true, Name = "S1130 machine" };
		_thread.Start();
	}

	public DateTime LastUsedUtc => new(Interlocked.Read(ref _lastUsedTicks), DateTimeKind.Utc);

	public void Touch() => Interlocked.Exchange(ref _lastUsedTicks, DateTime.UtcNow.Ticks);

	/// <summary>
	/// Cold-starts DMS from the working disk, making the disk from <paramref name="masterDiskPath"/> first if
	/// this session has none yet. The machine is reset first; cards already in the hopper and cartridges on
	/// drives 1-4 stay where they are.
	/// </summary>
	public void Boot(string masterDiskPath)
	{
		lock (_lock)
		{
			ResetLocked();
			if (_disk == null)
			{
				if (!File.Exists(_diskPath))
				{
					Directory.CreateDirectory(_diskFolder);
					File.Copy(masterDiskPath, _diskPath);
				}
				_disk = DiskImageCartridge.Load(_diskPath);
				_cpu.BuiltInDisk.Mount(_disk);
			}
			ProgramLoad.ColdStart(_cpu, ColdStartKind.Dms, 0);
			_running = true;
		}
		_wake.Set();
	}

	/// <summary>Places cards at the back of the 1442 hopper and readies the reader. Returns the hopper count.</summary>
	public int LoadDeck(IEnumerable<ICard> cards)
	{
		lock (_lock)
		{
			var reader = Reader;
			foreach (var card in cards) reader.Hopper.Enqueue(card);
			reader.Start();
			return UnreadCards;
		}
	}

	/// <summary>Console PROGRAM START: run from the current IAR, leaving any wait state.</summary>
	public void Start()
	{
		lock (_lock)
		{
			_error = null;
			_cpu.Wait = false;
			_running = true;
		}
		_wake.Set();
	}

	/// <summary>Console PROGRAM STOP.</summary>
	public void Stop()
	{
		lock (_lock) { _running = false; }
	}

	/// <summary>Console RESET: clears the processor and devices, keeping the disks, the hopper and the switches.</summary>
	public void Reset()
	{
		lock (_lock) { ResetLocked(); }
	}

	/// <summary>Sets the 16 console entry switches and, if given, the CONSOLE/KEYBOARD switch (true = CONSOLE).</summary>
	public void SetSwitches(ushort entrySwitches, bool? consolePosition = null)
	{
		lock (_lock)
		{
			_cpu.ConsoleSwitches = entrySwitches;
			if (consolePosition.HasValue) _cpu.ConsoleKeyboard.ConsoleSwitchInConsolePosition = consolePosition.Value;
		}
	}

	/// <summary>
	/// Types text at the console keyboard. Keys wait (type-ahead) until the program selects the keyboard.
	/// A new line is the EOF key and a backspace character the backspace key; characters the 1130 keyboard
	/// does not have are skipped. Returns the number of keys accepted.
	/// </summary>
	public int Type(string text)
	{
		var keys = new List<ushort>();
		foreach (var c in text.Replace("\r\n", "\n"))
		{
			if (c is '\n' or '\r') keys.Add(DeviceConsoleKeyboard.EofKey);
			else if (c == '\b') keys.Add(DeviceConsoleKeyboard.BackspaceKey);
			else if (ConsoleKeyboardCodes.TryGetKey(c, out var code)) keys.Add(code);
		}
		lock (_lock) { _cpu.ConsoleKeyboard.TypeAhead(keys.ToArray()); }
		_wake.Set();
		return keys.Count;
	}

	/// <summary>Presses a console function key: <c>eof</c>, <c>backspace</c>, <c>erase</c> or <c>intreq</c>.</summary>
	/// <returns>False if there is no such key.</returns>
	public bool PressConsoleKey(string name)
	{
		lock (_lock)
		{
			var keyboard = _cpu.ConsoleKeyboard;
			switch (name.ToLowerInvariant())
			{
				case "eof": keyboard.TypeAhead(DeviceConsoleKeyboard.EofKey); break;
				case "backspace": keyboard.TypeAhead(DeviceConsoleKeyboard.BackspaceKey); break;
				case "erase": keyboard.TypeAhead(DeviceConsoleKeyboard.EraseFieldKey); break;
				case "intreq":
					keyboard.ClearTypeAhead();									// INT REQ restores the keyboard
					keyboard.PressInterruptRequest();
					break;
				default: return false;
			}
		}
		_wake.Set();
		return true;
	}

	/// <summary>The four 2310 drives (1-4) and whether each has a cartridge mounted or saved.</summary>
	public DriveStatus[] Drives()
	{
		lock (_lock)
		{
			return Enumerable.Range(FirstExtraDrive, LastExtraDrive)
				.Select(d => new DriveStatus(d, _drives[d] != null, File.Exists(DrivePath(d))))
				.ToArray();
		}
	}

	/// <summary>Mounts a cartridge on 2310 drive 1-4, first unmounting (and saving) any cartridge there.</summary>
	/// <param name="libraryDiskPath">The library disk to copy, for <see cref="DriveSource.Library"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">The drive is not 1-4.</exception>
	/// <exception cref="FileNotFoundException">No saved or library cartridge to mount.</exception>
	public void MountDrive(int drive, DriveSource source, string? libraryDiskPath = null)
	{
		CheckExtraDrive(drive);
		lock (_lock)
		{
			UnmountDriveLocked(drive);
			var path = DrivePath(drive);
			Directory.CreateDirectory(_diskFolder);
			DiskImageCartridge cartridge;
			switch (source)
			{
				case DriveSource.Blank:
					cartridge = DiskImageCartridge.CreateBlank(true, path);
					break;
				case DriveSource.Library:
					if (libraryDiskPath == null || !File.Exists(libraryDiskPath))
						throw new FileNotFoundException("That disk is not in the library.");
					File.Copy(libraryDiskPath, path, overwrite: true);
					cartridge = DiskImageCartridge.Load(path);
					break;
				default:
					if (!File.Exists(path))
						throw new FileNotFoundException($"Drive {drive} has no saved cartridge.");
					cartridge = DiskImageCartridge.Load(path);
					break;
			}
			_cpu.DiskDrives[drive].Mount(cartridge);
			_drives[drive] = cartridge;
		}
	}

	/// <summary>Unmounts the cartridge on 2310 drive 1-4, saving it for <see cref="DriveSource.Saved"/>.</summary>
	public void UnmountDrive(int drive)
	{
		CheckExtraDrive(drive);
		lock (_lock) { UnmountDriveLocked(drive); }
	}

	/// <summary>The session's file for the cartridge on 2310 drive 1-4.</summary>
	public string DrivePath(int drive) => Path.Combine(_diskFolder, $"drive{drive}.dsk");

	public MachineSnapshot Snapshot()
	{
		lock (_lock)
		{
			var keyboard = _cpu.ConsoleKeyboard;
			return new MachineSnapshot(
				PoweredOn: true,
				Running: _running,
				Wait: _cpu.Wait,
				Iar: _cpu.Iar,
				Acc: _cpu.Acc,
				Ext: _cpu.Ext,
				Xr1: _cpu.Xr[1],
				Xr2: _cpu.Xr[2],
				Xr3: _cpu.Xr[3],
				Carry: _cpu.Carry,
				Overflow: _cpu.Overflow,
				ActiveLevels: _cpu.CurrentInterrupt.Select(i => i.InterruptLevel).Distinct().Order().ToArray(),
				InstructionCount: _cpu.InstructionCount,
				HopperCount: UnreadCards,
				DiskMounted: _disk != null,
				Error: _error ?? _deviceError)
			{
				ConsoleSwitches = _cpu.ConsoleSwitches,
				ConsolePosition = keyboard.ConsoleSwitchInConsolePosition,
				KeyboardSelected = keyboard.KeyboardSelected,
				TypeAhead = keyboard.TypeAheadCount,
				DrivesMounted = _cpu.DiskDrives.Select(d => d.IsMounted).ToArray()
			};
		}
	}

	/// <summary>Printer output from character position <paramref name="since"/> on (0 = from the start).</summary>
	public PrintoutChunk ReadPrintout(long since)
	{
		lock (_lock)
		{
			CollectOutput();
			return _printout.Read(since);
		}
	}

	/// <summary>Tears off the printout: later reads start after everything printed so far.</summary>
	public void ClearPrintout()
	{
		lock (_lock)
		{
			CollectOutput();
			_printout.Clear();
		}
	}

	/// <summary>
	/// Console typewriter output from character position <paramref name="since"/> on. Ribbon shifts appear as
	/// <see cref="ConsolePrinterCodes.RedRibbon"/> and <see cref="ConsolePrinterCodes.BlackRibbon"/>.
	/// </summary>
	public PrintoutChunk ReadTypewriter(long since)
	{
		lock (_lock)
		{
			CollectOutput();
			return _typewriter.Read(since);
		}
	}

	/// <summary>Tears off the typewriter paper.</summary>
	public void ClearTypewriter()
	{
		lock (_lock)
		{
			CollectOutput();
			_typewriter.Clear();
		}
	}

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		_running = false;
		_wake.Set();
		_thread.Join(TimeSpan.FromSeconds(2));
		lock (_lock)
		{
			UnmountDisk();
			for (var drive = FirstExtraDrive; drive <= LastExtraDrive; drive++) UnmountDriveLocked(drive);
		}
		_wake.Dispose();
	}

	private Device1442 Reader => (Device1442)_cpu.Devices[0x02];

	private int UnreadCards => Reader.Hopper.Count + (Reader.CardAtReadStation != null ? 1 : 0);	// a read card moves on to the punch station

	private static void CheckExtraDrive(int drive)
	{
		if (drive < FirstExtraDrive || drive > LastExtraDrive)
			throw new ArgumentOutOfRangeException(nameof(drive), "2310 drives are numbered 1-4.");
	}

	private void UnmountDriveLocked(int drive)
	{
		if (_drives[drive] == null) return;
		_cpu.DiskDrives[drive].UnMount();									// saves anything written
		_drives[drive] = null;
	}

	private void ResetLocked()
	{
		_running = false;
		_error = null;
		_deviceError = null;
		CollectOutput();
		var hopper = (Reader.CardAtReadStation is { } atStation ? new[] { atStation } : [])
			.Concat(Reader.Hopper).ToArray();									// unread cards go back to the new reader's hopper
		var switches = _cpu.ConsoleSwitches;								// switches are physical: RESET leaves them
		var consolePosition = _cpu.ConsoleKeyboard.ConsoleSwitchInConsolePosition;
		if (_disk != null) _cpu.BuiltInDisk.UnMount();						// saves anything written
		for (var drive = FirstExtraDrive; drive <= LastExtraDrive; drive++)
		{
			if (_drives[drive] != null) _cpu.DiskDrives[drive].UnMount();
		}

		_cpu = new Cpu { ConsoleSwitches = switches };
		_cpu.ConsoleKeyboard.ConsoleSwitchInConsolePosition = consolePosition;
		foreach (var card in hopper) Reader.Hopper.Enqueue(card);
		if (hopper.Length > 0) Reader.Start();
		if (_disk != null) _cpu.BuiltInDisk.Mount(_disk);
		for (var drive = FirstExtraDrive; drive <= LastExtraDrive; drive++)
		{
			if (_drives[drive] is { } cartridge) _cpu.DiskDrives[drive].Mount(cartridge);
		}
	}

	private void UnmountDisk()
	{
		if (_disk == null) return;
		_cpu.BuiltInDisk.UnMount();
		_disk = null;
	}

	private void RunLoop()
	{
		while (!_disposed)
		{
			if (!_running)
			{
				_wake.WaitOne(100);
				continue;
			}
			bool waiting;
			lock (_lock)
			{
				waiting = RunBatch();
			}
			if (waiting) _wake.WaitOne(1);									// wait state: let devices (or a key) raise interrupts without burning a core
		}
	}

	private bool RunBatch()													// true if the CPU is in a wait state
	{
		try
		{
			for (var i = 0; i < StepsPerBatch && _running; i++)
			{
				if (i % StepsPerDeviceService == 0) RunDevices();
				if (!_cpu.Step())
				{
					RunDevices();												// in a wait every device event is due now
					_cpu.Step();												// take an interrupt a device just raised
					if (_cpu.Wait) return true;
				}
			}
			return false;
		}
		catch (Exception ex)
		{
			_error = $"Processor stopped: {ex.Message}";
			_running = false;
			return true;
		}
		finally
		{
			CollectOutput();
		}
	}

	private void RunDevices()
	{
		foreach (var device in _cpu.Devices)
		{
			if (device == null) continue;
			try
			{
				device.Run();
			}
			catch (Exception ex)												// a faulty device must not stop the others
			{
				_deviceError = $"Device {device.DeviceCode:X2}: {ex.Message}";
			}
		}
	}

	private void CollectOutput()
	{
		if (_cpu.Devices[0x15] is Device1403 p1403) _printout.Append(p1403.TakePrintedText());
		if (_cpu.Devices[0x06] is Device1132 p1132) _printout.Append(p1132.TakePrintedText());
		_typewriter.Append(_cpu.ConsoleKeyboard.TakeOutput());
	}
}
