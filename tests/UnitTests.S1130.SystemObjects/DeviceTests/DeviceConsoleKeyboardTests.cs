using S1130.SystemObjects;
using S1130.SystemObjects.Devices;
using S1130.SystemObjects.Instructions;
using Xunit;

namespace UnitTests.S1130.SystemObjects.DeviceTests;

public class DeviceConsoleKeyboardTests : DeviceTestBase
{
    private DeviceConsoleKeyboard _console;

    protected override void BeforeEachTest()
    {
        base.BeforeEachTest();
        _console = new DeviceConsoleKeyboard(InsCpu);
        InsCpu.AddDevice(_console);
    }

    private void Issue(DevFunction function, int address = 0)
    {
        InsCpu.IoccDeviceCode = _console.DeviceCode;
        InsCpu.IoccFunction = function;
        InsCpu.IoccAddress = address;
        InsCpu.IoccModifiers = 0;
        _console.ExecuteIocc();
    }

    [Fact]
    public void ShouldHaveCorrectDeviceId()
    {
        BeforeEachTest();
        Assert.Equal(0x01, _console.DeviceCode);
    }

    [Fact]
    public void ShouldShowPrinterReadyWhenNothingHappening()
    {
        BeforeEachTest();
        SenseDevice(_console);
        Assert.Equal(DeviceConsoleKeyboard.PrinterReady, InsCpu.Acc);
    }

    [Fact]
    public void WritePrintsOneCharacter_BusyUntilRun_ThenPrinterResponseOnLevel4()
    {
        BeforeEachTest();
        InsCpu[0x300] = 0xC4FF;                                               // bits 0-7 = C4; low byte ignored
        Issue(DevFunction.Write, 0x300);
        Assert.True(_console.IsPrinterBusy);
        SenseDevice(_console);
        Assert.Equal(DeviceConsoleKeyboard.PrinterBusyStatus | DeviceConsoleKeyboard.PrinterNotReadyStatus, InsCpu.Acc);

        _console.Run();
        Assert.False(_console.IsPrinterBusy);
        Assert.True(_console.PrinterBuffer.TryDequeue(out var printed));
        Assert.Equal(0xC400, printed);
        Assert.Equal(DeviceConsoleKeyboard.InterruptLevel, _console.ActiveInterrupt.InterruptLevel);
        Assert.Equal(DeviceConsoleKeyboard.Ilsw, _console.ActiveInterrupt.Ilsw);
        SenseDevice(_console, 1);
        Assert.Equal(DeviceConsoleKeyboard.PrinterResponseStatus, InsCpu.Acc);
        Assert.Null(_console.ActiveInterrupt);
        SenseDevice(_console);
        Assert.Equal(0, InsCpu.Acc);
    }

    [Fact]
    public void WriteWhilePrinterBusyIsIgnored()
    {
        BeforeEachTest();
        InsCpu[0x300] = 0xC100;
        InsCpu[0x301] = 0xC200;
        Issue(DevFunction.Write, 0x300);
        Issue(DevFunction.Write, 0x301);                                      // dropped silently
        _console.Run();
        Assert.Single(_console.PrinterBuffer);
        Assert.True(_console.PrinterBuffer.TryDequeue(out var printed));
        Assert.Equal(0xC100, printed);
    }

    [Fact]
    public void KeyboardProtocol_SelectKeyReadDeselects()
    {
        BeforeEachTest();
        Assert.False(_console.PressKey(0x9000));                              // not selected: key ignored

        Issue(DevFunction.Control);                                           // select keyboard
        Assert.True(_console.KeyboardSelected);
        SenseDevice(_console);
        Assert.Equal(DeviceConsoleKeyboard.KeyboardBusyStatus, InsCpu.Acc);

        Assert.True(_console.PressKey(0x9000));                               // operator types 'A'
        Assert.Equal(4, _console.ActiveInterrupt.InterruptLevel);
        SenseDevice(_console, 1);
        Assert.Equal(DeviceConsoleKeyboard.KeyboardResponseStatus | DeviceConsoleKeyboard.KeyboardBusyStatus, InsCpu.Acc);

        Issue(DevFunction.Read, 0x400);
        Assert.Equal(0x9000, InsCpu[0x400]);
        Assert.False(_console.KeyboardSelected);                              // Read removes select status
    }

    [Fact]
    public void ReadWhenNotSelectedStoresNothing()
    {
        BeforeEachTest();
        InsCpu[0x400] = 0x1234;
        Issue(DevFunction.Read, 0x400);
        Assert.Equal(0x1234, InsCpu[0x400]);
    }

    [Fact]
    public void InterruptRequestKey_SetsDswBit2_AndReportsSwitchPosition()
    {
        BeforeEachTest();
        _console.ConsoleSwitchInConsolePosition = true;
        _console.PressInterruptRequest();
        Assert.Equal(4, _console.ActiveInterrupt.InterruptLevel);
        SenseDevice(_console);
        Assert.Equal(DeviceConsoleKeyboard.InterruptRequestStatus | DeviceConsoleKeyboard.ConsoleSwitchStatus, InsCpu.Acc);
    }

    [Fact]
    public void FunctionKeysDeliverSingleBitWords()
    {
        BeforeEachTest();
        Issue(DevFunction.Control);
        _console.PressKey(DeviceConsoleKeyboard.EofKey);
        Issue(DevFunction.Read, 0x400);
        Assert.Equal(0x0008, InsCpu[0x400]);                                  // bit 12
    }

    [Fact]
    public void Cpu_RegistersConsoleKeyboardAsDevice1()
    {
        var cpu = new Cpu();
        Assert.NotNull(cpu.ConsoleKeyboard);
        Assert.Same(cpu.ConsoleKeyboard, cpu.Devices[1]);
    }

    [Fact]
    public void Print_CompletesOnlyAfterPrintIntervalInstructions()
    {
        BeforeEachTest();
        InsCpu.IgnoreInstructionCount = false;
        _console.PrintInterval = 3;
        InsCpu[0x300] = 0x3C00;                                               // 'a'
        Issue(DevFunction.Write, 0x300);
        _console.Run();
        Assert.True(_console.IsPrinterBusy);                                  // no instructions ran yet
        for (var i = 0; i < 3; i++)
        {
            _console.Run();
            Assert.True(_console.IsPrinterBusy);                              // still printing after i instructions
            InstructionBuilder.BuildShortAtIar(OpCodes.Load, 0, 0, InsCpu);
            InsCpu.ExecuteInstruction();
        }
        _console.Run();
        Assert.False(_console.IsPrinterBusy);
        Assert.Equal("A", _console.PrintedText);
        Assert.NotNull(_console.ActiveInterrupt);
    }

    [Fact]
    public void Print_CompletesAtOnceWhileCpuWaits()
    {
        BeforeEachTest();
        InsCpu.IgnoreInstructionCount = false;
        _console.PrintInterval = 1000;
        InsCpu[0x300] = 0x3C00;
        Issue(DevFunction.Write, 0x300);
        _console.Run();
        Assert.True(_console.IsPrinterBusy);
        InsCpu.Wait = true;
        _console.Run();
        Assert.False(_console.IsPrinterBusy);
    }

    private void Print(params byte[] codes)
    {
        foreach (var code in codes)
        {
            InsCpu[0x300] = (ushort)(code << 8);
            Issue(DevFunction.Write, 0x300);
            _console.Run();
            SenseDevice(_console, 1);
        }
    }

    [Fact]
    public void RibbonShifts_TrackColourAndMarkTheOutput()
    {
        BeforeEachTest();
        Print(0x3C, 0x09, 0x18, 0x05, 0x1C, 0x81);                         // a RED b BLACK c NL
        Assert.Equal("ABC\n", _console.PrintedText);                          // plain text has no markers
        Assert.False(_console.RibbonIsRed);
        Assert.Equal("A\u000EB\u000FC\n", _console.TakeOutput());
        Assert.Equal("", _console.TakeOutput());                              // taken once
        Print(0x09);
        Assert.True(_console.RibbonIsRed);
    }

    [Fact]
    public void Control_ForgetsAnUnreadKey()
    {
        BeforeEachTest();
        Issue(DevFunction.Control);
        _console.PressKey(0x9000);
        Issue(DevFunction.Control);                                           // select again without reading
        Issue(DevFunction.Read, 0x400);
        Assert.Equal(0, InsCpu[0x400]);
    }

    [Fact]
    public void TypeAhead_PressesOneKeyEachTimeTheProgramSelectsTheKeyboard()
    {
        BeforeEachTest();
        _console.TypeAhead(0x9000, 0x8800);                                   // A B typed before the program asks
        _console.Run();
        Assert.Null(_console.ActiveInterrupt);                                // not selected: keys wait
        Assert.Equal(2, _console.TypeAheadCount);

        Issue(DevFunction.Control);
        _console.Run();
        Assert.NotNull(_console.ActiveInterrupt);                             // A pressed
        _console.Run();
        Assert.Equal(1, _console.TypeAheadCount);                             // B waits for the read
        SenseDevice(_console, 1);
        Issue(DevFunction.Read, 0x400);
        Assert.Equal(0x9000, InsCpu[0x400]);

        _console.Run();
        Assert.Equal(1, _console.TypeAheadCount);                             // deselected by the read
        Issue(DevFunction.Control);
        _console.Run();
        Issue(DevFunction.Read, 0x401);
        Assert.Equal(0x8800, InsCpu[0x401]);
        Assert.Equal(0, _console.TypeAheadCount);
    }

    [Fact]
    public void TypeAhead_WaitsForTheEchoAndForTheLastResponseToBeServiced()
    {
        BeforeEachTest();
        InsCpu.IgnoreInstructionCount = false;                                // the print takes PrintInterval instructions
        _console.PrintInterval = 2;
        _console.KeyInterval = 2;
        _console.TypeAhead(0x9000);
        Issue(DevFunction.Control);                                           // TYPE0 selects the keyboard...
        InsCpu[0x300] = 0x3C00;
        Issue(DevFunction.Write, 0x300);                                      // ...before echoing the last key

        _console.Run();
        Assert.Equal(1, _console.TypeAheadCount);                             // printer busy: the key waits

        for (var i = 0; i < 2; i++)
        {
            InstructionBuilder.BuildShortAtIar(OpCodes.Load, 0, 0, InsCpu);
            InsCpu.ExecuteInstruction();
        }
        _console.Run();
        Assert.Equal(1, _console.TypeAheadCount);                             // echo done, printer response not yet serviced

        SenseDevice(_console, 1);
        _console.Run();
        Assert.Equal(0, _console.TypeAheadCount);                             // now the key is pressed
    }

    [Fact]
    public void TypeAhead_WaitsKeyIntervalInstructionsAfterTheKeyboardIsSelected()
    {
        BeforeEachTest();
        InsCpu.IgnoreInstructionCount = false;
        _console.KeyInterval = 3;
        _console.TypeAhead(0x9000);
        Issue(DevFunction.Control);
        for (var i = 0; i < 3; i++)
        {
            _console.Run();
            Assert.Equal(1, _console.TypeAheadCount);                         // the operator has not reacted yet
            InstructionBuilder.BuildShortAtIar(OpCodes.Load, 0, 0, InsCpu);
            InsCpu.ExecuteInstruction();
        }
        _console.Run();
        Assert.Equal(0, _console.TypeAheadCount);
    }

    [Fact]
    public void TypeAhead_PressesAtOnceWhileCpuWaits()
    {
        BeforeEachTest();
        InsCpu.IgnoreInstructionCount = false;
        _console.KeyInterval = 1000;
        _console.TypeAhead(0x9000);
        Issue(DevFunction.Control);
        InsCpu.Wait = true;
        _console.Run();
        Assert.Equal(0, _console.TypeAheadCount);
    }

    [Fact]
    public void ClearTypeAhead_ForgetsQueuedKeys()
    {
        BeforeEachTest();
        _console.TypeAhead(0x9000, 0x8800);
        _console.ClearTypeAhead();
        Assert.Equal(0, _console.TypeAheadCount);
    }
}
