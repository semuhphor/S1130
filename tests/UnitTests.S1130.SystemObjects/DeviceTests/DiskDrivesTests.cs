using System.Linq;
using S1130.SystemObjects;
using S1130.SystemObjects.Devices;
using S1130.SystemObjects.Devices.Disks;
using S1130.SystemObjects.Instructions;
using Xunit;

namespace UnitTests.S1130.SystemObjects.DeviceTests
{
	/// <summary>
	/// Tests the five disk drives the CPU provides: the 1131's built-in drive (0) and 2310 drives 1-4
	/// (two drives per 2310 cabinet, up to two cabinets).
	/// </summary>
	public class DiskDrivesTests : DeviceTestBase
	{
		public DiskDrivesTests()
		{
			BeforeEachTest();
		}

		[Fact]
		public void Cpu_RegistersFiveDrives_AtTheirDeviceCodes()
		{
			Assert.Equal(5, InsCpu.DiskDrives.Count);
			Assert.Same(InsCpu.BuiltInDisk, InsCpu.DiskDrives[0]);
			var codes = new byte[] { 0x04, 0x11, 0x12, 0x13, 0x14 };
			for (var drive = 0; drive < 5; drive++)
			{
				Assert.Equal(drive, InsCpu.DiskDrives[drive].DriveNumber);
				Assert.Equal(codes[drive], InsCpu.DiskDrives[drive].DeviceCode);
				Assert.Same(InsCpu.DiskDrives[drive], InsCpu.Devices[codes[drive]]);
			}
		}

		[Theory]
		[InlineData(0, 0x8000)]
		[InlineData(1, 0x4000)]
		[InlineData(2, 0x2000)]
		[InlineData(3, 0x1000)]
		[InlineData(4, 0x0800)]
		public void Seek_InterruptsOnLevel2_WithTheDrivesIlswBit(int driveNumber, int ilsw)
		{
			var drive = InsCpu.DiskDrives[driveNumber];
			drive.Mount(DiskImageCartridge.CreateBlank(true));
			IssueControl(drive, 2, Device2310.SeekForward);
			drive.Run();

			Assert.NotNull(drive.ActiveInterrupt);
			Assert.Equal(Device2310.InterruptLevel, drive.ActiveInterrupt.InterruptLevel);
			Assert.Equal(ilsw, drive.ActiveInterrupt.Ilsw);
			Assert.Equal(ilsw, drive.Ilsw);
		}

		[Fact]
		public void Drives_WithNoCartridge_ReadNotReady_AndIgnoreOperations()
		{
			foreach (var drive in InsCpu.DiskDrives)
			{
				Assert.False(drive.IsMounted);
				InitiateRead(drive, 0x1000, 321, false, 0);
				drive.Run();
				Assert.Null(drive.ActiveInterrupt);
				SenseDevice(drive);
				Assert.Equal(Device2310.NotReady, InsCpu.Acc & 0xfffc);
			}
		}

		[Fact]
		public void UnMount_WithNoCartridge_DoesNothing()
		{
			var drive = InsCpu.DiskDrives[3];
			drive.UnMount();
			Assert.False(drive.IsMounted);
			Assert.Null(drive.Cartridge);
		}

		[Fact]
		public void Mount_ShowsMountedCartridge_UntilUnMounted()
		{
			var drive = InsCpu.DiskDrives[1];
			var cartridge = DiskImageCartridge.CreateBlank(true);
			drive.Mount(cartridge);
			Assert.True(drive.IsMounted);
			Assert.Same(cartridge, drive.Cartridge);
			drive.UnMount();
			Assert.False(drive.IsMounted);
			Assert.Null(drive.Cartridge);
		}

		[Fact]
		public void Drives_HaveIndependentCartridgesAndHeads()
		{
			var cart0 = DiskImageCartridge.CreateBlank(true);
			var cart1 = DiskImageCartridge.CreateBlank(true);
			var drive0 = InsCpu.DiskDrives[0];
			var drive1 = InsCpu.DiskDrives[1];
			drive0.Mount(cart0);
			drive1.Mount(cart1);

			IssueControl(drive1, 5, Device2310.SeekForward);				// only drive 1 moves
			drive1.Run();
			SenseDevice(drive1, 1);
			InitiateDiskWrite(drive1, 0x2000, 321, 5 * 8 + 3);
			drive1.Run();
			SenseDevice(drive1, 1);

			SenseDevice(drive0);
			Assert.Equal(Device2310.AtCylZero, InsCpu.Acc & 0xfffc);		// drive 0 heads still home
			SenseDevice(drive1);
			Assert.Equal(0, InsCpu.Acc & Device2310.AtCylZero);				// drive 1 heads moved

			cart1.CurrentCylinder = 5;
			Assert.Equal(InsCpu[0x2002], cart1.Read(3)[1]);					// written on drive 1's cartridge
			cart0.CurrentCylinder = 5;
			Assert.Equal(0, cart0.Read(3)[1]);								// .. and not on drive 0's
		}

		[Fact]
		public void TwoDrivesCompleting_ShareLevel2_AndSenseInterruptShowsBoth()
		{
			var drive0 = InsCpu.DiskDrives[0];
			var drive2 = InsCpu.DiskDrives[2];
			drive0.Mount(DiskImageCartridge.CreateBlank(true));
			drive2.Mount(DiskImageCartridge.CreateBlank(true));
			InsCpu[Constants.InterruptVectors[2]] = 0x500;

			IssueControl(drive0, 1, Device2310.SeekForward);
			drive0.Run();
			IssueControl(drive2, 1, Device2310.SeekForward);
			drive2.Run();
			InsCpu.HandleInterrupt();										// enter the level-2 handler

			Assert.Equal(0x501, InsCpu.Iar);
			Assert.Equal(0x8000 | 0x2000, InsCpu.SenseInterruptLevelStatusWord());
			SenseDevice(drive0, 1);											// servicing drive 0 leaves drive 2's bit
			Assert.Equal(0x2000, InsCpu.SenseInterruptLevelStatusWord());
			SenseDevice(drive2, 1);
			Assert.Equal(0, InsCpu.SenseInterruptLevelStatusWord());
		}

		[Fact]
		public void Xio_ReachesTheAddressedDrive()
		{
			var drive3 = InsCpu.DiskDrives[3];
			drive3.Mount(DiskImageCartridge.CreateBlank(true));

			// XIO short at 0x100; EA = 0x101 + 0x0f = 0x110 (even). IOCC: device 10011, Sense Device with reset.
			InstructionBuilder.BuildShortAtIar(OpCodes.ExecuteInputOutput, 0, 0x0f, InsCpu);
			InsCpu[0x110] = 0;
			InsCpu[0x111] = (ushort)((0x13 << 11) | ((int)DevFunction.SenseDevice << 8) | 1);
			InsCpu.ExecuteInstruction();

			Assert.Equal(Device2310.AtCylZero, InsCpu.Acc & 0xfffc);		// drive 3 is ready (the others are not)
			Assert.Equal(0, InsCpu.Acc & Device2310.NotReady);
			Assert.True(InsCpu.DiskDrives.Where(d => d != drive3).All(d => !d.IsMounted));
		}
	}
}
