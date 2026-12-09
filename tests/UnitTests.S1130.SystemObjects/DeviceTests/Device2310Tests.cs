using System;
using Xunit;
using S1130.SystemObjects;
using S1130.SystemObjects.Devices;
using S1130.SystemObjects.Instructions;

namespace UnitTests.S1130.SystemObjects.DeviceTests
{
	public class Device2310Tests : DeviceTestBase
	{
		private Device2310 _2310;                                       // 2310 for testing
		private FakeCartridge _cartridge;                               // cartridge to test

		protected override void BeforeEachTest()                            // before each test ..
		{
			base.BeforeEachTest();                                          // .. run the base (creates new cpu)
			_2310 = new Device2310(InsCpu);                                 // creeate new 2310
			_cartridge = new FakeCartridge();                               // .. and new cartridge to use
		}

		[Fact]
		public void CreateDeviceTests_ShouldHaveCorrectDeviceId()       // test that device ids are correct
		{
			BeforeEachTest();
			Assert.Equal(0x04, new Device2310(InsCpu).DeviceCode);      // CPU single disk (00100)
			Assert.Equal(0x11, new Device2310(InsCpu, 1).DeviceCode);   // 2310 drive 1 (10001)
			Assert.Equal(0x12, new Device2310(InsCpu, 2).DeviceCode);   // 2310 drive 2 (10010)
			Assert.Equal(0x13, new Device2310(InsCpu, 3).DeviceCode);   // 2310 drive 3 (10011)
			Assert.Equal(0x14, new Device2310(InsCpu, 4).DeviceCode);   // 2310 drive 4 (10100)
		}

		[Fact]
		public void BadDeviceNumber_InvalidDriveNumberThrowsException() // test that it won't create bad devices
		{
			BeforeEachTest();
			TestBadDriveNumber(-1);                                         // test that device number below zero fails
			TestBadDriveNumber(5);                                          // .. and device number above four fails
		}

		[Fact]
		public void Sense_NextSectorCountAdvancesAndWrapsAtFour()       // spinning disk: bits 14-15 count 1,2,3,0,1...
		{
			BeforeEachTest();
			StartDriveAndTestReady();                                       // (this already sensed once: count is 1)
			var counts = new int[5];
			for (var i = 0; i < counts.Length; i++)
			{
				SenseDevice(_2310);                                         // sense (no reset)
				counts[i] = InsCpu.Acc & Device2310.NextSectorMask;         // keep only the sector count
			}
			Assert.Equal(new[] { 2, 3, 0, 1, 2 }, counts);
		}

		[Fact]
		public void Sense_BusyAlsoReadsNotReadyAndHidesCarriageHome()   // busy => not ready, no carriage home
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			IssueControl(_2310, 1, Device2310.SeekForward);                 // start a seek (stays busy until Run)
			Assert.Equal(Device2310.Busy | Device2310.NotReady, Sense(_2310));
		}

		[Fact]
		public void Seek_StepCountIsEightBits()                         // bit 8 of the address is not part of the count
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			IssueControl(_2310, 0x100, Device2310.SeekForward);             // 256 & 0xff == 0 steps
			Assert.Equal(Device2310.AtCylZero, Sense(_2310));               // no seek started: still ready, no busy
		}

		[Fact]
		public void Write_ToReadOnlyCartridge_IsHardErrorWithNoInterrupt()  // write protect => permanent data error
		{
			BeforeEachTest();
			((FakeCartridge)_cartridge).ReadOnly = true;
			StartDriveAndTestReady();
			InitiateDiskWrite(_2310, 0x1000, 321, 0);
			_2310.Run();
			Assert.False(((FakeCartridge)_cartridge).WriteCalled);          // nothing written
			Assert.Null(_2310.ActiveInterrupt);                             // no interrupt
			Assert.Equal(Device2310.DataError | Device2310.NotReady, Sense(_2310, 1)); // data error + not ready
			Assert.Equal(Device2310.DataError | Device2310.NotReady, Sense(_2310)); // survives the reset: it is hard
		}

		[Fact]
		public void HardError_ClearsWhenCartridgeRemounted()            // power cycle clears a hard error
		{
			BeforeEachTest();
			((FakeCartridge)_cartridge).ReadOnly = true;
			StartDriveAndTestReady();
			InitiateDiskWrite(_2310, 0x1000, 321, 0);
			_2310.UnMount();
			((FakeCartridge)_cartridge).ReadOnly = false;
			StartDriveAndTestReady();                                       // checks status is a clean "ready at cyl 0"
		}

		[Fact]
		public void Read_WordCountTooBig_TransfersSectorAndRaisesDataError()    // count > 321
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InitiateRead(_2310, 0x1000, 322, false, 0);
			_2310.Run();
			Assert.Equal(1, InsCpu[0x1001 + 1]);                            // data was transferred
			Assert.NotNull(_2310.ActiveInterrupt);                          // and the op completed
			Assert.Equal(Device2310.DataError | Device2310.OperationComplete | Device2310.AtCylZero, Sense(_2310, 1));
			Assert.Equal(Device2310.AtCylZero, Sense(_2310));               // reset cleared both bits
		}

		[Fact]
		public void Timing_DefaultsFollowTheIbmDiskTimes()             // 30 ms per sector, 15 ms per 2 cylinders, 22.5 ms settle
		{
			BeforeEachTest();
			Assert.Equal(30 * Device2310.InstructionsPerMillisecond, _2310.TransferDelay);
			Assert.Equal(15 * Device2310.InstructionsPerMillisecond, _2310.SeekIncrementDelay);
			Assert.Equal(45 * Device2310.InstructionsPerMillisecond / 2, _2310.SeekSettleDelay);
		}

		[Fact]
		public void Read_CompletesAfterTransferDelayInstructions()      // a read is not instant
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InsCpu.IgnoreInstructionCount = false;
			_2310.TransferDelay = 3;
			InitiateRead(_2310, 0x1000, 3, false, 0);
			InsCpu[0x1002] = 0xabcd;
			ExecuteInstructions(2);
			_2310.Run();
			Assert.Null(_2310.ActiveInterrupt);                             // still reading
			Assert.Equal(0xabcd, InsCpu[0x1002]);
			ExecuteInstructions(1);
			_2310.Run();
			Assert.NotNull(_2310.ActiveInterrupt);                          // done after TransferDelay instructions
			Assert.Equal(1, InsCpu[0x1002]);
		}

		[Fact]
		public void Seek_TakesOneIncrementPerTwoCylindersPlusSettle()   // 7.5N + 22.5 ms, N rounded up to even
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InsCpu.IgnoreInstructionCount = false;
			_2310.SeekIncrementDelay = 10;
			_2310.SeekSettleDelay = 5;
			IssueControl(_2310, 3, Device2310.SeekForward);                 // 3 cylinders = 2 increments: 25 instructions
			ExecuteInstructions(24);
			_2310.Run();
			Assert.Null(_2310.ActiveInterrupt);                             // arm still moving
			ExecuteInstructions(1);
			_2310.Run();
			Assert.NotNull(_2310.ActiveInterrupt);
			Assert.Equal(Device2310.OperationComplete, Sense(_2310, 1));    // at cylinder 3
		}

		[Fact]
		public void Read_CompletesAtOnceWhileTheCpuWaits()              // nothing can race the drive during a wait
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InsCpu.IgnoreInstructionCount = false;
			InsCpu.Wait = true;
			InitiateRead(_2310, 0x1000, 3, false, 0);
			_2310.Run();
			Assert.NotNull(_2310.ActiveInterrupt);
			Assert.Equal(1, InsCpu[0x1002]);
		}

		private void ExecuteInstructions(int count)
		{
			for (var i = 0; i < count; i++)
			{
				InstructionBuilder.BuildShortAtIar(OpCodes.Load, 0, 0, InsCpu);
				InsCpu.ExecuteInstruction();
			}
		}

		[Fact]
		public void Read_ShortWordCount_TransfersOnlyThatMany()         // count < 321 limits the transfer
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InitiateRead(_2310, 0x1000, 3, false, 0);
			InsCpu[0x1004] = 0xabcd;                                        // word just beyond the count
			_2310.Run();
			Assert.Equal(1, InsCpu[0x1002]);                                // (word 0 of the sector, its address, lands at wca+1)
			Assert.Equal(2, InsCpu[0x1003]);
			Assert.Equal(0xabcd, InsCpu[0x1004]);                           // untouched
		}

		[Fact]
		public void Read_ZeroWordCount_LocksUpController()              // zero count: busy forever, no interrupt
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InsCpu[0x1000] = 0;
			InsCpu.IoccDeviceCode = _2310.DeviceCode;
			InsCpu.IoccFunction = DevFunction.InitRead;
			InsCpu.IoccAddress = 0x1000;
			InsCpu.IoccModifiers = 0;
			_2310.ExecuteIocc();
			_2310.Run();
			Assert.Null(_2310.ActiveInterrupt);
			Assert.Equal(Device2310.Busy | Device2310.NotReady, Sense(_2310));
		}

		[Fact]
		public void Write_WrongSectorAddressWord_IsFlaggedButStillWritten() // the drive stores whatever it is given
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InitiateDiskWrite(_2310, 0x1000, 5, 0);
			InsCpu[0x1001] = 0x55;                                          // not 0 (cyl 0, sector 0)
			_2310.Run();
			Assert.True(_2310.SectorAddressMismatch);
			Assert.True(((FakeCartridge)_cartridge).WriteCalled);
		}

		[Fact]
		public void Write_CorrectSectorAddressWord_IsNotFlagged()       // normal write
		{
			BeforeEachTest();
			StartDriveAndTestReady();
			InitiateDiskWrite(_2310, 0x1000, 5, 0);
			_2310.Run();
			Assert.False(_2310.SectorAddressMismatch);
		}

		[Fact]
		public void Sense_NoCartridgeIsNotReady()                       // empty drive is not ready
		{
			BeforeEachTest();
			Assert.Equal(Device2310.NotReady, Sense(_2310));
		}

		[Fact]
		public void Seek_TestNewCylIlswAndIntLevel()                    // test that seek move head and interrupts
		{
			BeforeEachTest();
			StartDriveAndTestReady();                                       // prepare drive to accept command
			var acc = Sense(_2310);                                         // check the status
			Assert.Equal(Device2310.AtCylZero, acc);                        // ensure at cyl 0
			IssueControl(_2310, 1, Device2310.SeekForward);                 // move in one cylinder
			acc = Sense(_2310);                                             // check the status
			Assert.Equal(Device2310.Busy | Device2310.NotReady, acc);       // .. busy reads as not ready, and carriage home is not reported
			_2310.Run();                                                    // .. now run the seek
			Assert.Equal(1, _cartridge.CurrentCylinder);                    // assert the move occurred
			var activeInterrupt = _2310.ActiveInterrupt;                    // get the active interrupt
			Assert.NotNull(activeInterrupt);                                // .. assert an interrupt requested
			Assert.Equal(2, activeInterrupt.InterruptLevel);                // .. assert level 2
			Assert.Equal(0x8000, activeInterrupt.Ilsw);                     // .. and is for drive 0
			acc = Sense(_2310);                                             // check the status
			Assert.Equal(Device2310.OperationComplete, InsCpu.Acc);         // operation is complete
		}

		[Fact]
		public void Seek_TestZeroCylinderSeek()                         // test that zero cylinder seek does nothing
		{
			BeforeEachTest();
			StartDriveAndTestReady();                                       // prepare drive to accept command
			var acc = Sense(_2310);                                         // check the status
			Assert.Equal(Device2310.AtCylZero, acc);                        // ensure at cyl 0
			IssueControl(_2310, 0, Device2310.SeekForward);                 // move zero cylinders
			_2310.Run();                                                    // .. and run the seek
			Assert.Equal(0, _cartridge.CurrentCylinder);                    // assert no move occurred
			var activeInterrupt = _2310.ActiveInterrupt;                    // get the active interrupt
			Assert.Null(activeInterrupt);                                   // .. assert no interrupt requested
			acc = Sense(_2310);                                             // check the status
			Assert.Equal(Device2310.AtCylZero, acc);                        // ensure at cyl 0
		}

		[Fact]
		public void WithoutDisk_DriveNotReady()                         // test that drive not ready before mount
		{
			BeforeEachTest();
			var acc = Sense(_2310);                                         // sense the drive
			Assert.Equal(Device2310.NotReady, acc);                     // .. check that it's not ready
		}

		[Fact]
		public void WithDisk_DriveReady_MarksDriveMounted()             // test that mounting makes drive ready
		{
			BeforeEachTest();
			Assert.False(_cartridge.Mounted);                               // check that it's not mounted yet
			_2310.Mount(_cartridge);                                        // .. mount it.
			var acc = Sense(_2310);                                         // get DSW from drive
			Assert.Equal(Device2310.AtCylZero, acc);                        // .. it is at cyl 0
			Assert.True(_cartridge.MountCalled);                            // .. mount was called on cart
			Assert.True(_cartridge.Mounted);                                // .. cart thinks it is mounted
		}

		[Fact]
		public void UnMount_DriveNotReadey_Flushes()                    // test that unmounting flushes and makes not ready
		{
			BeforeEachTest();
			_2310.Mount(_cartridge);                                        // mount one up
			Assert.True(_cartridge.Mounted);                                // .. check it's mounted
			_2310.UnMount();                                                // now unmount it
			var acc = Sense(_2310);                                         // get DSW
			Assert.Equal(Device2310.NotReady, acc);                     // .. check not ready
			Assert.True(_cartridge.FlushCalled);                            // .. check that device told cart to flush
			Assert.False(_cartridge.Mounted);                               // .. check it not mounted any more
		}

		[Fact]
		public void MulipleSeeks()                                      // test that we can seek around easily
		{
			BeforeEachTest();
			_2310.Mount(_cartridge);                                        // mount up cartridge
			SeekToCylinder(100, _cartridge);                                // go to cylinder 100
			Assert.Equal(100, _cartridge.CurrentCylinder);                  // .. assure we are there
			SeekToCylinder(95, _cartridge);                                 // go to cylinder 95
			Assert.Equal(95, _cartridge.CurrentCylinder);                   // .. assure we are there
			SeekToCylinder(0, _cartridge);                                  // go to cylinder 95
			Assert.Equal(0, _cartridge.CurrentCylinder);                    // .. assure we are there
		}

		[Fact]
		public void Read_ReadSector_Zero()                              // test read for sector zero
		{
			BeforeEachTest();
			ReadSectorAndCheck(0, 0x1000);                                  // read sector zero
		}

		[Fact]
		public void Read_ReadSector_44()                                // test read for sector zero
		{
			BeforeEachTest();
			ReadSectorAndCheck(44, 0x1000);                                 // read sector zero
		}

		[Fact]
		public void Write_WriteSector_Zero()                            // Write the first sector on the disk
		{
			BeforeEachTest();
			WriteSectorAndCheck(0, 0x1000);                                 // write a sector and check the output
		}

		[Fact]
		public void Write_WriteSector_1205()                            // Write sector 1205
		{
			BeforeEachTest();
			WriteSectorAndCheck(1205, 0x1000);                                  // write a sector and check the output
		}

		[Fact]
		public void Write_WriteSector_47()                              // Write sector 1200
		{
			BeforeEachTest();
			WriteSectorAndCheck(47, 0x1000);                                    // write a sector and check the output
		}

		[Fact]
		public void Read_ReadSector_Last()                              // test read for sector zero
		{
			BeforeEachTest();
			int sector = (202 << 3) + 7;                                    // get last sector	
			ReadSectorAndCheck(sector, 0x1000);                             // read sector zero
		}

		#region Helpers

		private void ReadSectorAndCheck(int sector, int wca)            // mount a fake cartride, read it and check results
		{
			var cart = new FakeCartridge();                                 // make a fake
			_2310.Mount(cart);                                              // mount it
			SeekToCylinder(sector >> 3, cart);                              // .. get to the correct cylinder
			ReadSector(sector, (ushort)wca, cart);                          // .. attempt read of sector zero
			CheckSectordReadProperly(wca + 1, InsCpu[wca], cart, sector);   // .. check that the sector read ok.
			Assert.True(cart.ReadCalled);                                   // ensure it was read
			Assert.Equal(sector & 0x7, cart.SectorNumber);                  // ensure correct sector
			_2310.UnMount();                                                // remove the fake
		}

		private void WriteSectorAndCheck(int sector, int wca)           // mount a fake cartride, write to it and check results
		{
			var cart = new FakeCartridge();                                 // make a fake
			_2310.Mount(cart);                                              // mount it
			SeekToCylinder(sector >> 3, cart);                              // .. get to the correct cylinder
			WriteSector(sector, (ushort)wca, cart);                     // .. attempt write of sector zero
			Assert.True(cart.WriteCalled);                                  // ensure it was written
			CheckSectorWroteProperly(wca + 1, InsCpu[wca], cart, sector);   // .. check that the sector wrote ok.
			Assert.Equal(sector & 0x7, cart.SectorNumber);                  // ensure correct sector
			_2310.UnMount();                                                // remove the fake
		}

		private void SeekToCylinder(int cylNumber, ICartridge cart)     // seek to specific cylinder
		{
			var offset = cylNumber - cart.CurrentCylinder;                  // distance and direction to move
			if (offset == 0)                                                // q. any movement?
				return;                                                     // a. no .. don't move
			byte dir = (byte)(offset < 0 ? Device2310.SeekBackward : 0);    // set direction
			offset = Math.Abs(offset);                                      // ensure offset positive
			IssueControl(_2310, offset, dir);                               // seek to new cylinder
			Assert.Equal(Device2310.Busy | Device2310.NotReady, Sense(_2310)); // .. ensure it is busy (and so not ready)
			_2310.Run();                                                    // .. do the seek
			var status = GetCurrentStatus(cart) | Device2310.OperationComplete; // op complete ... maybe home
			Assert.Equal(status, Sense(_2310, 1));                          // Reset the interrupt and ensure complete
		}

		private void ReadSector(int sectorNumber, ushort wca, ICartridge cart)  // read a sector into memory
		{                                                                       // note sector number is (cyl * 8) + sector {0-7}
			SeekToCylinder(sectorNumber >> 3, cart);                            // go to that cylinder
			InitiateRead(_2310, wca, 32, false, (byte)sectorNumber & 0x07); // get the requested sector
			_2310.Run();                                                        // DO IT!
		}

		private void WriteSector(int sectorNumber, ushort wca, ICartridge cart) // write sector from memory
		{                                                                       // note sector number is (cyl * 8) + sector {0-7}
			SeekToCylinder(sectorNumber >> 3, cart);                            // go to that cylinder
			InitiateDiskWrite(_2310, wca, 321, sectorNumber);                   // .. write the requested sector
			_2310.Run();                                                        // DO IT!
		}

		private static ushort GetCurrentStatus(ICartridge cart)         // Get the current cartridge status
			=> (ushort)(cart.CurrentCylinder == 0 ? Device2310.AtCylZero : 0); // return indicator for cylinder zero

		private void StartDriveAndTestReady()                           // mount a cart and check it's ready
		{
			_2310.Mount(_cartridge);                                            // mount the cart
			var acc = Sense(_2310);                                             // ... get the sense valueg
			Assert.Equal(Device2310.AtCylZero, acc);                            // ... should be ready at cylinder 0
		}

		private ushort Sense(IDevice device, ushort resetBit = 0)       // sense without returning sector counts
		{
			SenseDevice(device, resetBit);                                      // sense the device
			return (ushort)(InsCpu.Acc & 0xfffc);                               // .. return acc without sector count bits
		}

		private void TestBadDriveNumber(int driveNumber)                // check bad drive numbers
		{
			try                                                                 // catch any error
			{                                                                   // .. for bad device
				_2310 = new Device2310(InsCpu, driveNumber);                    // try to create bad device
			}
			catch (ArgumentException ex)                                        // catch an argument exception..
			{                                                                   // .. assure it has the right message
				Assert.Equal("2310 drive number must be between 0 and 4", ex.Message);
				return;                                                         // .. and return after exception
			}
			Assert.Fail("Bad Device number should have thrown exception."); // uh oh.. wrong or no exception.
		}

		protected void CheckSectordReadProperly(int address, int wc, ICartridge cart, int sectorNumber)
		{
			var cyl = sectorNumber >> 3;
			var sector = sectorNumber & 7;
			cart.CurrentCylinder = cyl;
			var testSector = cart.Read(sector);
			for (var i = 0; i < wc; i++)
			{
				if (InsCpu[address + i] != testSector[i])
				{
					Assert.Fail(string.Format("Sector mismatch at offset {0}: memory: {1:x}, sectorWord: {2:x}", i, InsCpu[address + i], testSector[i]));
				}
			}
		}

		protected void CheckSectorWroteProperly(int address, int wc, ICartridge cart, int sectorNumber)
		{
			var cyl = sectorNumber >> 3;
			var sector = sectorNumber & 7;
			cart.CurrentCylinder = cyl;
			ushort[] sectorWritten = ((FakeCartridge)cart).Sector;
			for (var i = 0; i < wc; i++)
			{
				if (InsCpu[address + i] != sectorWritten[i])
				{
					Assert.Fail(string.Format("Sector mismatch at offset {0}: memory: {1:x}, sectorWord: {2:x}, address: {3:x}, wc: {4}", i, InsCpu[address + i], sectorWritten[i], address, InsCpu[address - 1]));
				}
			}
		}

		#endregion

		#region Fake Cartridge

		/******************************
		 * Fake cartridge for testing 
		 ******************************/

		public class FakeCartridge : ICartridge                             // make believe cartridge
		{
			public int CurrentCylinder { get; set; }                        // current cylinder (set after seek)
			public bool MountCalled { get; set; }                           // indicates mount called
			public bool ReadCalled { get; set; }                            // indicates read called
			public bool WriteCalled { get; set; }                           // indicates write called
			public int SectorNumber { get; set; }                           // sector read
			public bool FlushCalled { get; set; }                           // indicates flush called
			public bool Mounted { get; private set; }                       // indicates if mounted
			public bool ReadOnly { get; set; }                              // write protect (set by tests)
			public readonly ushort[] Sector = new ushort[321];              // place for a sector

			public ushort[] Read(int sectorNumber)                              // read a sector
			{
				Assert.False(sectorNumber < 0 || sectorNumber > 7, "Bad sector number!");   // q. sector ok?
																							// a. no .. fail. With Meaning.
				ReadCalled = true;                                              // show that a read was called
				SectorNumber = sectorNumber;                                    // sector number requested
				for (int i = 1; i <= 32; i++)                                   // load the first 32 words
				{
					Sector[i] = (ushort)(i & 0xffff);                           // .. with their offset
				}
				Sector[0] = (ushort)(sectorNumber | CurrentCylinder << 3);      // set the sector number
				return Sector;                                                  // .. and return the sector
			}

			public void Write(int sectorNumber, ArraySegment<ushort> sector, int wc)
			{
				Assert.False(sectorNumber < 0 || sectorNumber > 7, "Bad sector number!");   // q. sector ok?
																							// a. no .. fail. With Meaning.
				InitSector();                                                   // ensure all zeros ..
				WriteCalled = true;                                             // show that a read was called
				SectorNumber = sectorNumber;                                    // sector number requested
				Array.Copy(sector.Array, sector.Offset, Sector, 0, sector.Count);   // copy the requested words
				Sector[0] = (ushort)(sectorNumber | CurrentCylinder << 3);      // set the sector number
			}

			public void Mount()                                             // mount	
			{
				MountCalled = true;                                             // show mount called
				Mounted = true;                                                 // .. and show mounted
			}

			public void Flush()                                             // flush
			{
				FlushCalled = true;                                             // show flush called
			}

			public void UnMount()                                           // Remove cart from drive
			{
				Mounted = false;                                                // unmounted!
			}

			private void InitSector()                                       // reset sector to all zeros
			{
				for (int i = 0; i < Sector.Length; i++)
				{
					Sector[i] = 0;
				}
			}
		}

		#endregion
	}
}