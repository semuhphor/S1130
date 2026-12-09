# Current Status

Keep this file up to date with every change. Last updated: 2026-10-22 (realistic 2310 timing: DUP STORECI on the 1132 system; original 1130 Forth runs).

See [ComputerRoom-Plan.md](./ComputerRoom-Plan.md) for the target design and milestones.
A separate, simpler web site (boot DMS, submit a deck, get a printout, live lights, cabinet) is planned in [WebSite-Plan.md](./WebSite-Plan.md). How to start it: [WEB-FRONTEND-HOWTO.md](../WEB-FRONTEND-HOWTO.md).

**Web site (`src/S1130.Site`), W1 done (commit `6ffc1ed`):**
- One private machine per browser (HttpOnly session cookie `s1130_session`).
- `MachineHost`: CPU run thread that also services the devices, working disk copied from the master DMS image, 1403/1132 printout buffer.
- `MachineManager`: machine limit (`Site:MaxMachines`, 8) and idle stop (`Site:IdleMinutes`, 30).
- `/api/machine` endpoints: boot, deck, start/stop/reset, printout, tear off.
- A plain HTML page: register/level/status lamps (polled every 200 ms), a deck box and a greenbar 1403 pane.
- Real jobs run:
  - `// DUP` `*DUMPLET` prints the LET.
  - A `// FOR` compile prints its listing and `END OF COMPILATION`.
  - A `// ASM` + `// XEQ` program that calls `PRNT3` prints `HELLORLD.` on the 1403. The job takes 0.2 s from boot. The 1403 chain has no `!` character.
  - A `// FOR` + `// XEQ` program with `*IOCS(1403 PRINTER)` prints its `WRITE` output, including page skips (`1` carriage control).
- 15 tests in `tests/UnitTests.S1130.Site`.
- **Disk library:** `src/S1130.Site/Disks` holds the genned system disks, committed with the site and copied to its output. Names say how each disk was genned (`<system>-<release>-<printer>-<card device>-<core>.dsk`), and its [README](../src/S1130.Site/Disks/README.md) lists them. The master disk is `Site:DiskLibrary` + `Site:MasterDisk`, by default `dms-r2v12-1403-1442-32k.dsk` (the former `ForReferenceOnly/1130SW/dms.dsk`). `dms-r2v12-1132-1442-32k.dsk` is the DMS disk for the 1132.
- **Fixed (last printed line missing):** both printers held a printed line until the carriage next moved, so a final line printed after a page skip never showed up. The 1403 now writes a line out as soon as Print Complete happens. The 1132 does it when the program stops the printer, or when the print is cancelled by a print check or forms check. Space and skip just end the line, and overprints follow the line after CR. The 1403 now tracks whether the current page already has text, instead of looking at the end of its output (which the host may have taken), so page breaks are never lost.
- **Fixed (1442 timing):** DMS used to stop after the first card. Its card routine issues Start Read and only then increments `$IOCT`. Our 1442 gave every column and the op-complete at once, so the completion decremented `$IOCT` before the increment. The `MDX` then hit zero and skipped into the middle of the next instruction (a WAIT at `/0396`). `Device1442` now delivers responses and operation complete from `Run()` after `EventInterval` instructions (default 100; at once while the CPU waits), like the printers. `EventInterval = 0` keeps the old during-the-XIO behaviour for unit tests.
- **Fixed (speed):** jobs ran about 100x too slow. `DeviceRunner` sleeps between passes, and on Windows `Thread.Sleep(1)` lasts a ~15.6 ms timer tick. That cost each 1442 column (and each disk/printer step) one tick while DMS spun in its wait loop. `MachineHost` no longer uses a `DeviceRunner`: its run thread calls every device's `Run()` every 32 instructions, and at once when the CPU enters a wait. `Device2310.Run()` no longer blocks (it completes once its delay in instructions has run, or while the CPU waits; see the 2310 timing fix below), and `DeviceBase.Run()` no longer yields. A HELLORLD assemble-and-run job went from 32 s to 0.2 s. The emulator now runs faster than a real 1130; there is no real-speed throttle.
- **Console, extra drives and device tabs:**
  - Drives 1-4 (devices 0x11-0x14, ILSW 0x4000/0x2000/0x1000/0x0800) can each hold a blank cartridge, a copy of a library disk, or the session's saved cartridge (`{session}/disks/drive{n}.dsk`). They survive Reset.
  - Endpoints: `GET/POST/DELETE /api/machine/drives[/{n}]`, `POST /switches`, `POST /keyboard` (text) and `/keyboard/{eof|backspace|erase|intreq}`, `GET/DELETE /typewriter`.
  - The page has 16 entry switches with a CONSOLE/KEYBOARD toggle. Devices are on tabs: Console typewriter (type into the paper; Enter = EOF, Ctrl+U = Erase Field, Ctrl+Q = INT REQ), Printer (1132/1403) and Disks.
  - `DeviceConsoleKeyboard` has type-ahead. A typed key is pressed only when the keyboard is selected, the printer is idle, no response is pending, and `KeyInterval` instructions (default 100, an operator's reaction time) have passed since the select. Without that delay, DMS's TYPE0 (which selects the keyboard before echoing) saw the printer busy and stopped at its `$PST4` not-ready trap.
  - The console printer prints capitals for both codes of each letter, as in Appendix A (the C simulator prints lower case).
  - Checked with DMS jobs: a FORTRAN `READ(6)`/`WRITE(1)` program, and assembler `LIBF TYPE0` with backspace (prints the slash). In FORTRAN (TYPEZ) backspace restarts the field, as on DMS.
- **Fixed (DUP STORECI hung on the 1132 system):** DUP EXIT copies its Core Load Builder loader into core /20-/27, which is the 1132 print buffer, without waiting for the `*STORECI` line to finish printing (`jidexit.asm`). On a real 1130 the ~50 disk operations before that (seeks of up to 64 cylinders) take over a second, longer than a 1132 line. The 2310 finished each one in 10 instructions, so the printer fired hammers from code, got a print check, and DMS waited on `$PBSY` forever. The C simulator (disk wait 50) has the same problem; its documentation says "DUP STORECI crashes DMS". `Device2310` now takes the IBM times: a read or write takes `TransferDelay` (30 ms, 20 ms rotational delay plus the transfer). A seek takes `SeekIncrementDelay` per two cylinders (15 ms) plus `SeekSettleDelay` (22.5 ms). Time is counted at `InstructionsPerMillisecond` = 125, the printers' scale. Operations still complete at once while the CPU waits.
- **Fixed (space bar):** the keyboard sent /0001 for space (copied from the C simulator). The 1130 keyboard sends /0000 for space: see the HOLL table in `u4holl.asm` and TYPE0's `SLA 13` test in `u2type0.asm`, where /0001 would be read as Erase Field. Original Forth's `CSKB` table also has space as /0000, so with /0001 every space echoed as `?`. In Forth, each word runs when its trailing space is typed; Enter (EOF) is not in `CSKB`, so it echoes `?`. The original does the same.
- Note: a DMS boot prints two job pages. The first (`// JOB    000B`) is DMS's own cold-start job, which reads no card. The second is the deck's real `// JOB` card.
- The old `S1130.WebApi` still uses `DeviceRunner`, so its device timing still waits for the timer tick.

## Done

**CPU and instruction set**
- Full IBM 1130 instruction set, plus the assembler.
- Interrupt-level status words (ILSW) are faithful to the hardware:
  - Sense Device reset removes the device's request from the CPU immediately (through `DeviceBase.DeactivateInterrupt`).
  - BOSC resets only the level (`IDevice.HoldsInterrupt` keeps a still-held request queued).
  - `ICpu.RemoveInterrupt` and `Interrupt.Pending` support this.

**Devices**
- 2501 card reader (block mode).
- 1442 card read/punch (character mode). Level 0 (response) and level 4 (operation complete) interrupts are held separately, which fixed a single-slot bug. Column responses and operation complete are timed by instruction count (`EventInterval`, delivered from `Run()`).
- 2310 disk drive (`Device2310`): drive 0 is the built-in drive (device 4, ILSW `0x8000`); drives 1-4 use devices 0x11-0x14. Audited against `ibm1130_disk.c` (see "To do" for the gaps).
- `DiskImageCartridge`: in-memory 2315 cartridge whose image file is byte-compatible with the C simulator (203 cyl x 8 sectors x 321 little-endian words = 1,042,608 bytes, no header). Loads/saves files (atomic save, only when changed), creates blank packs (formatted or not), supports read-only. Verified against the real `dms.dsk`.
- `DeviceRunner`: background thread that calls `Run()` on every device so started operations complete while programs run; a failing device is recorded in `LastError` and does not stop the others. `EmulatorService` starts one per CPU (and replaces it on Reset). Device state flags touched by both threads are `volatile`.
- The `Cpu` registers the built-in 2310 as device 4 (`Cpu.BuiltInDisk`). Tested with a real `DiskImageCartridge`: seek, read, write, and save on unmount (`BuiltInDiskTests`).
- 2310 now follows the reference for status and errors: next-sector count, busy/empty/hard-error read as not ready, carriage home hidden when busy, data-error bit (bad word count > 321, cleared by sense reset), write to a read-only cartridge is a permanent hard error (no interrupt, cleared by remount), zero word count locks the controller, short counts transfer only that many words, 8-bit seek step, and a `SectorAddressMismatch` flag. `ICartridge` gained `ReadOnly`.
- Console keyboard and printer (`DeviceConsoleKeyboard`, device 1): registered in `BuildDefaultDevices`; printed characters decode to text (`ConsolePrinterCodes`, `PrintedText`). Each printed character takes `PrintInterval` instructions (not the real 15.5 chars/s); type-ahead keys wait `KeyInterval` instructions after the keyboard is selected.
- `ProgramLoad` (IPL): expands a card's 80 columns into core words 0-79 (same conversion as the C simulator) and starts at 0 (`FromCard`, `FromReader` for the 1442 then 2501 hopper); `ColdStart` loads the built-in DMS/APL cold-start card and sets the console entry switches to the boot drive. `Cpu.Step()` runs one instruction, or in a wait state only checks for an interrupt; taking an interrupt now ends the wait. A test boots the real `dms.dsk` cold start through the resident monitor load.
- DMS disk findings (`ForReferenceOnly\1130SW\dms.dsk`): built with 1442 reader + 1132 printer (1134 requested), core size 16K baked into the resident monitor (`$CORE` at core word /0E); it must be rebuilt (`loaddms` run on a 32K machine) for DMS to use 32K. The disk boots fine on our 32K CPU.

**Tests and docs**
- `Device1132` printer (device 6, level 1): port of the C `ibm1130_prt.c`. Core-word print buffer (words 32-39), 48-char drum read, emitter/hammer scan with print check, 66-line carriage tape with skip/space, text output via `PrintedText`/`TakePrintedText()`, offline/forms check, timed by instruction count. Registered by default, as is the 1442.
- `Device1403` printer (device 0x15, level 4): port of the C 1403 code. Block device: InitWrite prints 60 words (120 columns), Control spaces, Write skips to a carriage-tape channel; transfer/print/carriage-complete interrupts; same text output and timing model as the 1132. Registered by default. Skip-to-channel writes a form feed (new page). 12 tests.
- New `ForReferenceOnly\1130SW\dms.dsk` is built for 1403 + 1442 + 32K (core word /0E = /8000); the boot test now expects that. **DMS now boots, reads a `// JOB` card from the 1442 and prints the job header, cartridge table and `V2 M12 ACTUAL 32K CONFIG 32K` on the 1403** (test `Dms_With1403_...`).
- CPU bugs found by tracing DMS against the reference: shift with an index register (count = XR & 0x3F, type from the displacement; SLCA/SLC keep the XR high byte), and STX with no tag stores the address of the next instruction.
- Stand-alone A-Z 1132 program (`docs\TestAsm\alphabet1132.s1130`) is work in progress: on the reference SIMH it prints only some letters, on ours nothing; its test is skipped.
- Assembler limitations found: negative LDX immediates, no indirect LDX, BOSC never sets the reset bit.
- 590 SystemObjects (1 skipped) + 23 WebApi + 14 Site tests pass with `dotnet test .\S1130.sln --nologo -v q`.
- Functional-characteristics audit in `docs\FunctionalCharacteristics-Audit.md` (items 3.1/3.2 detail is stale).
- Computer-room plan written and committed.

**Reference review**
- Read the C reference simulator in `ForReferenceOnly` (ILSW model, XIO, console, 1442, disk). Findings are in the session handoff notes; no code was changed.

## To do

Milestones from the plan:
- **M1 Emulator foundations:**
  - ~~Device scheduling~~ done: `DeviceRunner` (see above) calls `Run()` on a background thread.
  - 2310 remaining: timing uses average figures (30 ms per sector, 7.5N + 22.5 ms seeks); it does not model the rotational position, so consecutive-sector reads are not faster than random ones.
  - ~~Console switches (device 7) and IPL~~ done. Still to do: level 5 / program stop and device 7 sense; register the 1442 in `BuildDefaultDevices` (done); 1132 printer (done); 1442 column timing (done, `EventInterval`); 1442 punch output queue; observable CPU state for the UI (done for the site: `MachineSnapshot`).
- **M2 DMS bring-up:** trace against the reference simulator; confirm the DMS image's device configuration (`ForReferenceOnly\dmsr2v12`).
- **M3 Web back end:** per-user machine host, SignalR, library API, quota, deck format detection, PDF generation, Identity (TOTP, passkeys), admin invites.
- **M4 Computer-room UI:** clickable SVG room and zoom views. A first room illustration is in `docs/ui/computer-room.svg` (the original sketch is `docs/ui/room-mockup.png`): 1442 on the left, 1131 console with lamp panel and 2310 drive in the centre, 1403 on the right. Add `class="loaded"` to `#disk-drive` to show a cartridge. Lamps are still static and need binding to CPU state.
- **M5 Packaging:** Dockerfile, volume layout. The master DMS disk now ships in `src/S1130.Site/Disks`.

Other open items:
- Update the stale 3.1/3.2 detail in `FunctionalCharacteristics-Audit.md`.
- Decide the concurrency limit for active machines.
- Decide whether the console panel shows register lamps or status lamps only at first.
- Check licensing and rights for the DMS image and any fonts.

## Next steps

1. Restore Chuck Moore's 1130 Forth (from the scanned listings) in its own project, add the word `SHOW`, and document the changes. It reads its source from drive 1 and uses the console keyboard and typewriter. Progress (`src/S1130.Forth1130`): the assembler listing and the FO.FO source screens are transcribed. DMS reproduces the listing's object code. `ForthCartridge` builds the source cartridge 3333 for drive 1. The original job (`// ASM`, `*STORECI`, `// XEQ FORTX`) runs on the 1132 system, and Forth types `HI THERE` on the console. Keyboard input works. `SHOW` (pop and type 4 hex digits) is added in `Restored/FO.FO.txt`, and `Restored/CHANGES.md` documents it; `cart <folder> <file.dsk> Restored` builds the cartridge with it. `FORTH-USERS-MANUAL.md` is the user's manual (every word, defining words, keyboard pitfalls), checked against the running system.
2. Web site W2: SignalR live lights and printout streaming (see [WebSite-Plan.md](./WebSite-Plan.md)).
3. Try more real jobs on the site: larger FORTRAN and assembler programs, `// DUP` store/delete. (FORTRAN compile-and-run with 1403 output works.)
4. Optional: a "real speed" throttle so the site can run at roughly the original instruction rate.
5. Optional: move `S1130.WebApi` to the same in-thread device servicing as `MachineHost`.
