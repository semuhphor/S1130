using System.Collections.Concurrent;
using System.Text;
using S1130.SystemObjects.Utility;

namespace S1130.SystemObjects.Devices;

/* ******************************************************************************************
 * Device: 1131 console printer and keyboard (device code 00001, interrupt level 4)
 *
 * Direct-program-control device (IBM 1130 Functional Characteristics, "Console").
 *
 *  Write   (001)  bits 0-7 of the addressed word go to the printer, one character per IOCC.
 *                 Bit 6 = case (0 lower, 1 upper), bit 7 = 0 data / 1 control character.
 *                 A write issued while the printer is busy is silently ignored.
 *                 When the character has been printed the printer requests a level-4 interrupt
 *                 (DSW bit 0, printer response).
 *  Control (100)  selects the keyboard (KB SELECT light); a key can then be entered.
 *                 Any previously latched key is forgotten.
 *  Read    (010)  stores the latched keyboard character at the addressed word and removes the
 *                 keyboard from select status. If the keyboard is not selected nothing is stored.
 *  Sense   (111)  DSW -> ACC; modifier bit 15 resets all keyboard/printer responses.
 *
 * Device status word:
 *   bit 0  1... .... .... ....  Printer response      (level 4)
 *   bit 1  .1.. .... .... ....  Keyboard response     (level 4)
 *   bit 2  ..1. .... .... ....  Interrupt request key (level 4)
 *   bit 3  ...1 .... .... ....  Console/keyboard switch in CONSOLE position
 *   bit 4  .... 1... .... ....  Printer busy
 *   bit 5  .... .1.. .... ....  Printer not ready
 *   bit 6  .... ..1. .... ....  Keyboard busy (selected)
 *
 * Keyboard characters arrive in IBM card code (same image as a 1442 column, e.g. 'A' = /9000).
 * The EOF, backspace and ERASE FIELD keys deliver words with only bit 12, 13 or 14 set.
 * The space bar delivers /0001 (as the C simulator does) so it differs from "no key".
 * See ConsoleKeyboardCodes for the ASCII mapping used by hosts.
 *
 * Timing: a printed character completes PrintInterval instructions after the Write (at once
 * while the CPU waits). The real 1053 prints up to 15.5 characters per second.
 * Ribbon shift controls (/05 black, /09 red) set RibbonIsRed and mark TakeOutput().
 * ******************************************************************************************/
public class DeviceConsoleKeyboard : DeviceBase
{
	public override byte DeviceCode { get; } = 0x01;

	public const int InterruptLevel = 4;
	public const ushort Ilsw = 0x4000;                       // level-4 ILSW bit 1 = console

	public const ushort PrinterResponseStatus = 0x8000;
	public const ushort KeyboardResponseStatus = 0x4000;
	public const ushort InterruptRequestStatus = 0x2000;
	public const ushort ConsoleSwitchStatus = 0x1000;
	public const ushort PrinterBusyStatus = 0x0800;
	public const ushort PrinterNotReadyStatus = 0x0400;
	public const ushort KeyboardBusyStatus = 0x0200;

	public const ushort PrinterReady = 0x0000;
	public const ushort PrinterBusy = PrinterBusyStatus;

	public const ushort EofKey = 0x0008;                     // bit 12
	public const ushort BackspaceKey = 0x0004;               // bit 13
	public const ushort EraseFieldKey = 0x0002;              // bit 14

	public const ushort UpperCaseBit = 0x0200;               // bit 6 of the print word
	public const ushort ControlCharacterBit = 0x0100;        // bit 7 of the print word

	/// <summary>Characters (bits 0-7 of each print word) that have been printed.</summary>
	public ConcurrentQueue<ushort> PrinterBuffer = new ConcurrentQueue<ushort>();

	private readonly StringBuilder _printedText = new StringBuilder();
	private readonly StringBuilder _output = new StringBuilder();
	private readonly ConcurrentQueue<ushort> _typeAhead = new ConcurrentQueue<ushort>();

	/// <summary>Everything printed so far, decoded from the printer's tilt/rotate codes.</summary>
	public string PrintedText
	{
		get { lock (_printedText) { return _printedText.ToString(); } }
	}

	public void ClearPrintedText()
	{
		lock (_printedText) { _printedText.Clear(); }
	}

	/// <summary>
	/// Returns what was printed since the last call and forgets it. Ribbon shifts appear as
	/// <see cref="ConsolePrinterCodes.RedRibbon"/> / <see cref="ConsolePrinterCodes.BlackRibbon"/> markers.
	/// </summary>
	public string TakeOutput()
	{
		lock (_printedText)
		{
			var text = _output.ToString();
			_output.Clear();
			return text;
		}
	}

	/// <summary>True while the ribbon is shifted to red.</summary>
	public bool RibbonIsRed { get; private set; }

	/// <summary>Instructions the CPU runs before a printed character completes (at once while the CPU waits).</summary>
	public int PrintInterval { get; set; } = 100;

	/// <summary>
	/// Instructions the CPU runs after selecting the keyboard before a typed-ahead key is pressed (at once while
	/// the CPU waits). Like an operator's reaction time, it keeps a key from arriving between the select and the
	/// echo of the previous key, which no typist could manage and which TYPE0 reports as printer not ready.
	/// </summary>
	public int KeyInterval { get; set; } = 100;

	/// <summary>Position of the two-position CONSOLE/KEYBOARD switch (true = CONSOLE).</summary>
	public bool ConsoleSwitchInConsolePosition { get; set; }

	/// <summary>False when the printer is out of forms.</summary>
	public bool PrinterHasForms { get; set; } = true;

	private volatile bool _printerBusy;
	private ushort _printing;
	private ulong _printStarted;
	private ulong _keyboardSelectedAt;
	private volatile bool _printerResponse;
	private volatile bool _keyboardSelected;
	private volatile bool _keyboardResponse;
	private volatile bool _interruptRequest;
	private ushort _keyboardCharacter;
	private readonly object _lock = new object();

	public DeviceConsoleKeyboard(ICpu cpu)
	{
		CpuInstance = cpu;
	}

	public bool KeyboardSelected => _keyboardSelected;
	public bool IsPrinterBusy => _printerBusy;

	/// <summary>Key codes typed ahead and not yet taken by the program.</summary>
	public int TypeAheadCount => _typeAhead.Count;

	public override void ExecuteIocc()
	{
		lock (_lock)
		{
			switch (CpuInstance.IoccFunction)
			{
				case DevFunction.SenseDevice:
					SenseDevice();
					break;
				case DevFunction.Read:
					ReadKeyboard();
					break;
				case DevFunction.Write:
					WritePrinter();
					break;
				case DevFunction.Control:
					_keyboardSelected = true;                 // KB SELECT light on
					_keyboardSelectedAt = CpuInstance.InstructionCount;
					_keyboardCharacter = 0;                   // no key character yet
					break;
			}
		}
	}

	private void SenseDevice()
	{
		ushort dsw = 0;
		if (_printerResponse) dsw |= PrinterResponseStatus;
		if (_keyboardResponse) dsw |= KeyboardResponseStatus;
		if (_interruptRequest) dsw |= InterruptRequestStatus;
		if (ConsoleSwitchInConsolePosition) dsw |= ConsoleSwitchStatus;
		if (_printerBusy) dsw |= PrinterBusyStatus;
		if (!PrinterHasForms || _printerBusy) dsw |= PrinterNotReadyStatus;
		if (_keyboardSelected) dsw |= KeyboardBusyStatus;
		CpuInstance.Acc = dsw;

		if ((CpuInstance.IoccModifiers & 1) != 0)
		{
			_printerResponse = _keyboardResponse = _interruptRequest = false;
			DeactivateInterrupt(CpuInstance);
		}
	}

	private void WritePrinter()
	{
		if (_printerBusy || !PrinterHasForms)
		{
			return;                                           // ignored, no indication to the program
		}
		_printing = (ushort)(CpuInstance[CpuInstance.IoccAddress] & 0xFF00);
		_printStarted = CpuInstance.InstructionCount;
		_printerBusy = true;
	}

	private void ReadKeyboard()
	{
		if (!_keyboardSelected)
		{
			return;                                           // "no bits are entered into core storage"
		}
		CpuInstance[CpuInstance.IoccAddress] = _keyboardCharacter;
		_keyboardCharacter = 0;
		_keyboardSelected = false;
	}

	/// <summary>
	/// Completes a character at the printer once it is due (raising the printer response), and
	/// presses the next typed-ahead key once the program has selected the keyboard.
	/// </summary>
	public override void Run()
	{
		lock (_lock)
		{
			if (_printerBusy && PrintIsDue())
			{
				PrinterBuffer.Enqueue(_printing);
				var shift = ConsolePrinterCodes.RibbonShift(_printing);
				if (shift.HasValue) RibbonIsRed = shift.Value;
				lock (_printedText)
				{
					_printedText.Append(ConsolePrinterCodes.Decode(_printing));
					_output.Append(ConsolePrinterCodes.DecodeWithRibbon(_printing));
				}
				_printerBusy = false;
				_printerResponse = true;
				ActivateInterrupt(CpuInstance, InterruptLevel, Ilsw);
			}
			if (_keyboardSelected && _keyboardCharacter == 0 && !_printerBusy && !_printerResponse && !_keyboardResponse
				&& IsDue(_keyboardSelectedAt, KeyInterval) && _typeAhead.TryDequeue(out var key))
			{
				PressKeyNow(key);                             // like an operator who waits for the echo of the last key
			}
		}
		base.Run();
	}

	private bool PrintIsDue() => IsDue(_printStarted, PrintInterval);

	private bool IsDue(ulong since, int interval) =>
		CpuInstance.IgnoreInstructionCount
		|| CpuInstance.Wait
		|| CpuInstance.InstructionCount - since >= (ulong)interval;

	/// <summary>
	/// Operator presses a character or function key. Only honoured while the keyboard is selected;
	/// the character is latched and a keyboard-response interrupt is requested.
	/// </summary>
	public bool PressKey(ushort cardCode)
	{
		lock (_lock)
		{
			if (!_keyboardSelected)
			{
				return false;
			}
			PressKeyNow(cardCode);
			return true;
		}
	}

	private void PressKeyNow(ushort cardCode)
	{
		_keyboardCharacter = cardCode;
		_keyboardResponse = true;
		ActivateInterrupt(CpuInstance, InterruptLevel, Ilsw);
	}

	/// <summary>
	/// Queues keys for the program. A key is pressed (see <see cref="PressKey"/>) each time the program
	/// selects the keyboard and has taken the previous key, so a web user can type ahead of the program.
	/// </summary>
	public void TypeAhead(params ushort[] keyCodes)
	{
		foreach (var code in keyCodes)
		{
			_typeAhead.Enqueue(code);
		}
	}

	/// <summary>Forgets any typed-ahead keys.</summary>
	public void ClearTypeAhead()
	{
		while (_typeAhead.TryDequeue(out _))
		{
		}
	}

	/// <summary>Operator presses INT REQ: restores the keyboard and requests a level-4 interrupt.</summary>
	public void PressInterruptRequest()
	{
		lock (_lock)
		{
			_keyboardSelected = false;
			_keyboardCharacter = 0;
			_interruptRequest = true;
			ActivateInterrupt(CpuInstance, InterruptLevel, Ilsw);
		}
	}
}
