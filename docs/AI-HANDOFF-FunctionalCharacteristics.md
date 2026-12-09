# AI Handoff: Reading the IBM 1130 Functional Characteristics Manual

**Audience:** a future AI (or human) working on the S1130 emulator who needs the authoritative hardware behavior.
**Written:** 2026-10-10, after a full review of `ForReferenceOnly/functional/`. **Updated:** 2026-10-19 (section 5: running DMS on the emulator).
**Companion:** [IBM1130-Functional-Characteristics-Summary.md](./IBM1130-Functional-Characteristics-Summary.md) — the verified structured summary.

---

## 1. What the source is and where it lives

`ForReferenceOnly/functional/*.html` is the IBM manual **GA26-5881, "IBM 1130 Functional Characteristics"**, converted to HTML (the ibm1130.net edition). ~60 files, ~1.1 MB. It is **gitignored** (`ForReferenceOnly/` is in `.gitignore`), so:

- `glob`/`grep` tools that honor `.gitignore` **will not find it**. Use PowerShell `Get-ChildItem -Recurse` or pass the explicit path.
- It is not in the repo history. If it's missing on a fresh clone, the source is https://www.ibm1130.net/functional/.

Start at `TOC.html` or `MainIndex.html`. One HTML file per chapter; one file per instruction (`LDinstr.html`, `BSCBOSCinstr.html`, …).

### Reading the HTML
The pages are table-heavy with nested `<td>`s. A reliable way to get text in PowerShell:

```powershell
$h = Get-Content -Raw 'ForReferenceOnly\functional\CPU.html'
$h -replace '<script[\s\S]*?</script>','' -replace '<style[\s\S]*?</style>','' `
   -replace '<br\s*/?>',"`n" -replace '</(p|div|tr|h\d|li|td|th)>',"`n" `
   -replace '<[^>]+>',' ' -replace '&nbsp;',' ' -replace '&amp;','&' `
   -replace '[ \t]{2,}',' ' -replace '(\r?\n[ \t]*){2,}',"`n"
```

Tables come out one cell per line — readable but you must count columns yourself. **Many bit-layout figures (instruction formats, DSW bit maps, Figures 5/6/22/37/41/43) are images and are NOT in the text.** For those, the surrounding prose names the bits ("Bit 4 printer busy"); harvest from the prose.

---

## 2. Hard-won process lesson: do not trust summarizer agents on this material

I first fanned the manual out to five parallel "explore" subagents and asked each for a dense structured summary. **Every one of them fabricated tables** while sounding completely authoritative:

| Agent claimed | Source actually says |
|---|---|
| Reserved locations `/0000`, `/0004–7`, two-word vectors at `/0008–/000F`, `/0010–/001F` | Only `/0001–3` (XRs), `/0008–D` (one word per level), `/0020–27` (1132 scan field) |
| Short EA = IAR + Disp + XRn | EA = (IAR **or** XRn) + Disp — tag 00 means IAR, tag ≠ 0 means XRn *instead of* IAR |
| "Five models, Model 1–5" | Fourteen models 1A…5D with letter suffixes |
| LD opcode `00000` | `11000` |
| XIO functions "0 control, 1 read, 2 write, 3 sense device, 4 sense interrupt…" | `001` Write, `010` Read, `011` Sense Interrupt, `100` Control, `101` Init Write, `110` Init Read, `111` Sense Device |
| 1442 device code `00100` | `00010` (`00100` is the CPU single disk) |

The fabrications were *plausible* — they looked like 1130 facts and used the right vocabulary. Spot-checking a single table against the source was what exposed them. **Rule: for this manual, read the source yourself. If you must delegate, delegate extraction of verbatim text, not summarization, and verify every table you intend to rely on.** The unverified agent drafts were discarded.

---

## 3. What I verified and the mental model I ended up with

Everything below was read directly from the manual text. Details and tables are in the companion summary; this is the shape of the machine as I now hold it.

### The CPU is small and regular, with a few sharp edges
- 16-bit words, two's complement, ACC + EXT form a 32-bit pair. XR1–3 **are core locations `/0001–3`**, not hidden registers — storing to `/0001` changes XR1.
- Two instruction formats. Short: `op(5) F=0 T(2) disp(8)`. Long: `op(5) F=1 T(2) IA(1) bit9 mods(6) | addr(16)`.
- **Short-format EA = base + sign-extended disp**, where base is IAR (already advanced past the instruction) when T=00, else XRn. Short is *direct only*.
- **Long-format EA = addr (+ XRn if T≠00)**; IAR is never involved. IA=1 adds one indirection through that word.
- High address bits beyond the installed core are silently ignored (wraparound). An emulator with 32K should mask to 15 bits.
- Double-precision ops require an even address; with an odd address the hardware uses the odd word twice. That's documented behavior, not UB.
- Overflow is **sticky** for A/AD/S/SD: once set it stays set until tested by BSC/BSI or overwritten by LDS/STS. Carry is reset before every add/subtract.
- **All unassigned opcodes execute as WAIT.**
- Shifts are short-format only; bits 8–9 pick the variant; count is the low 6 bits of disp (T=00) or of XRn. SLCA/SLC with T≠00 write the *residual* count back into XRn — the manual's intended idiom for scanning a status word to index a jump table.
- M: ACC × mem → ACC:EXT. D: ACC:EXT ÷ mem → quotient ACC, remainder EXT (remainder takes the dividend's sign); overflow on ÷0 or quotient out of 16-bit range, ACC/EXT then undefined.
- BSC modifier bits 10–15 = Zero, Negative, Plus, Even, Carry-off, Overflow-off. **Short skips if ANY selected condition is true; long branches if NONE is.** Testing resets Overflow but not Carry. Bit 9 = BOSC, which resets the interrupt level **only if the branch/skip is actually taken**.
- MDX: short adds disp to IAR (T=00, pure branch) or XRn; long T=00 adds disp to the addressed word, long T≠00 adds the address field (or its contents if IA) to XRn. Skips one word if the modified location changes sign or becomes zero — never for IAR.

### I/O is a single instruction plus a two-word command block
- `XIO` EA must be even and points at an IOCC: word 1 = address, word 2 = `dev(5) func(3) mods(8)`. **XIO destroys ACC.**
- Two transfer styles, and the emulator already models both:
  - **Direct program control** (1442, console, paper tape, plotter): one Read/Write IOCC per word, program updates the address itself. Each word arrives via an interrupt. Timing-critical.
  - **Cycle steal** (single disk, 2310/2311, 1132, 2501, anything on the SAC): one Initiate Read/Write, hardware moves the block. Address word points at a **word-count word**; data follows it.
- Device codes and function codes are in the summary. The ones I'd keep in my head: console `00001`, 1442 `00010`, CPU disk `00100`, 1132 `00110`, CES/stop-key `00111`, 2501 `01001`, 2310 drives `10001–10100`.
- Sense Device modifier bit 15 resets the device's highest-level interrupt, bit 14 the next. A device that isn't installed returns an all-zero DSW — indistinguishable from "ready and idle".

### Interrupts are a forced BSI
- Six levels, vectors at `/0008–/000D`, one word each. Level 0 highest.
- On interrupt: finish current instruction → forced **BSI indirect via the vector** (IAR saved in the handler's first word, execution starts at word+1) → handler does Sense Interrupt (ILSW, levels 1–5) → Sense Device with reset → service → **BOSC indirect through its own first word** to return and release the level.
- Level 0 is 1442-only (no ILSW needed). Level 4 is the crowded one (console, 2501, 1442 op-complete, paper tape, 1403, …). Level 5 is the console program-stop key and INT RUN mode, and uses device code `00111` for its DSW.
- Equal-or-lower requests are held off while a level is active; higher ones preempt.

### Devices — the parts the emulator cares about
- **1442**: level 0 per-column Read Response (serve within 800/700 µs) and Punch Response (300 µs); level 4 Operation Complete. Control modifiers: bit 13 Start Read, 14 Feed, 15 Start Punch, 8 Stacker Select. Punching ends at the first word with **bit 12 = 1**. Card rows 12,11,0–9 → bits 0–11.
- **2501**: cycle steal; word count in **bits 9–15** of the first buffer word, max 80; single Operation Complete interrupt on level 4 (ILSW bit 3).
- **Disk** (single/2310): 8 sectors/cylinder, 200 cylinders (+3 spares), 321 words/sector physically, 320 usable (DMS puts the sector address in word 0). Init Read/Write: address = WCA, mods 13–15 = sector, bit 8 = read-check. Control: address = cylinder count, bit 13 = direction (0 = toward center). Seek time 7.5·N + 22.5 ms. Only one interrupt (Operation Complete, level 2). Word count 0 is a hardware hang.
- **Console**: printer takes one Write per character (bit 6 case, bit 7 control-vs-data), ignores writes while busy. Keyboard needs a Control to select before each key; the key then interrupts on level 4 and a Read collects it. INT REQ key → level 4 with DSW bit 2. Console entry switches read via Read with device `00111`.
- **1132**: program drives printing by filling the scan field at `/0020–/0027` once per emitter character cycle (48 cycles/line). Level 1.

---

## 4. Where this matters for the S1130 codebase

A full conformance audit was performed and remediated the same day — see [FunctionalCharacteristics-Audit.md](./FunctionalCharacteristics-Audit.md) for every finding, its severity, and its resolution. Headline fixes: short-format EA was off by one (emulator used the instruction's own address as the IAR base), MDX opcode was `0x0A` instead of `0x0E`, SRT was a logical shift, Sense Interrupt was unimplemented, and the 1442 control-modifier bits were reversed. If you touch these areas again, the audit lists the exact manual text each behavior is based on.

Spec points still worth keeping in mind when extending the code:

- Short-format EA base is `IAR + 1` (handled centrally in `InstructionBase`); long format never uses the IAR.
- The IOCC low byte is IBM bits 8–15, so bit *n* is `1 << (15 − n)`: bit 15 = `0x01`, bit 13 = `0x04`, bit 8 = `0x80`. Several past bugs came from reading "bit 13" as `0x20`.
- Sense Device returns the DSW *and then* applies the reset modifier; it never aborts an operation.
- Level 0 has no ILSW; levels 1–5 do. `Cpu.SenseInterruptLevelStatusWord()` ORs the pending devices on the level being serviced.
- Each `DeviceBase` tracks one `ActiveInterrupt`, except the 1442: it holds its level-0 response and level-4 completion as two separate requests (`HoldsInterrupt` checks both), because both can be outstanding at once.
- Interrupt timing matters to real software, not just to the manual's response windows. See section 5.

---

## 5. Running DMS: what bit us (2026-10-19)

The new web site (`src/S1130.Site`, see [WebSite-Plan.md](./WebSite-Plan.md)) runs real DMS jobs from the 1442 to the 1403. Getting there exposed two problems that the manual alone would not have revealed.

### Device events must not complete during the XIO that starts them
DMS's resident card routine (`pmondevs.lst`, around `CD110`) does:
```
CD110 XIO     CD220     START READER OR PUNCH
      MDX  L  $IOCT,1   INCREMENT IOCS CNTR
      STX  L0 $IBSY     SET I/O BUSY SW NON-ZERO
```
Our 1442 used to raise every column response and the op-complete *inside* the Start Read XIO. The level-4 handler then decremented `$IOCT` before the `MDX` incremented it. The increment went to zero, which makes `MDX` skip, and execution landed mid-instruction on a word that decodes as WAIT (`/0396`). DMS hung with the rest of the deck unread.

On real hardware the first column arrives milliseconds later. The rule now: **a device schedules its responses and completion and delivers them from `Run()` once N instructions have run (or at once if the CPU is in WAIT)**. `Device1403`, `Device1132` and `Device1442` use `EventInterval`, and `Device2310` uses the IBM disk times (`TransferDelay`, `SeekIncrementDelay`, `SeekSettleDelay` at 125 instructions per ms). Unit tests set `EventInterval = 0` (or `IgnoreInstructionCount`) to get synchronous behaviour.

### `Run()` must not block, and must not depend on OS sleeps
`DeviceRunner` calls `Run()` from a background thread with `Thread.Sleep(1)` between passes. On Windows that sleep is a ~15.6 ms timer tick, so each 1442 column cost a tick and a short assembly took 32 s (357M instructions, almost all of them DMS spinning in its wait loop). `MachineHost` now calls every device's `Run()` on its own CPU thread every 32 instructions, and right away on WAIT. That takes 0.2 s and 0.65M instructions. For that to work:
- `Device2310.Run()` no longer calls `LetInstuctionsExecute`, which spins until the CPU runs and would deadlock on the CPU thread.
- `DeviceBase.Run()` no longer calls `Thread.Sleep(0)`.

Keep any new device's `Run()` non-blocking and instruction-count timed.

### Debugging technique that worked
- Write a throwaway xunit test that boots `dms.dsk` with a real `Cpu`, steps it, and logs every XIO. Detect it with `(cpu[iar] >> 11) == 1` before the step, then read `IoccDeviceCode/Function/Modifiers/Address` after it.
- Dump core around the hang address.
- The DMS listings in `ForReferenceOnly\1130SW\dmsr2v12\*.lst` use relocatable addresses, so search them for **instruction word patterns** (e.g. `7401 0032` = `MDX L $IOCT,1`), not addresses.
- `ForReferenceOnly` is gitignored, so use PowerShell `Select-String`, not the grep tool.
- The C reference `ForReferenceOnly\ibm1130_cr.c` (`xio_1442_card`, `cr_svc`) is the best cross-check for 1442 semantics.

### Writing programs for DMS on the 1403
`LIBF PRNT3` with control `/2000` (print, then space) and `/0000` (busy test: returns to LIBF+2 while busy, LIBF+3 when done). The I/O area is a word count followed by 1403 printer codes, two per word, high byte first (`Device1403.Chain` has the table; blank is `/7F`). **There is no `!` on the chain.** Assembler cards: label in column 21, opcode in 27, format/tag in 32-33, operands from 35.

FORTRAN works too: `*IOCS(1403 PRINTER)`, then `WRITE(5,n)`. The first character of a FORMAT's output is carriage control (`1` = skip to a new page, blank = space, `0` = double space, `+` = overprint). The FORTRAN runtime turns it into the printer's space and skip commands; the printer itself only prints lines and moves paper. Count `nH` Hollerith fields exactly. One character short gives `C 27 ERROR` and `COMPILATION DISCONTINUED`.

### Printers write each line out as soon as it is printed (2026-10-20)
`Device1403` and `Device1132` are ports of `ibm1130_prt.c`, which kept the printed line in a buffer until the carriage moved, so overprints could be merged into it. A job whose last action was "skip, then print" (FORTRAN `1` carriage control on the last WRITE) therefore never showed its last line. Printers are unit-record equipment: once a line is printed, it is on the paper. So now:
- The 1403 writes the line out at Print Complete. The 1132 does it when the program stops the printer, and also on a print check or forms check.
- Space and skip just end the line. A second print without spacing is written after CR (the same `A\rB` text as before).
- The 1403 keeps a `_pageHasText` flag to decide whether a skip needs a form feed. Never decide that by looking at `_output`, because the host takes the text out of it as it goes.

### Disk library
The genned system disks are in `src/S1130.Site/Disks`, committed and copied to the build output. Names say how each disk was genned: `<system>-<release>-<printer>-<card device>-<core>[-<extra>].dsk`. The README there lists each disk and how it was built; never change a listed disk, make a new one instead. The site boots `Site:DiskLibrary` + `Site:MasterDisk` (default `dms-r2v12-1403-1442-32k.dsk`, the former `ForReferenceOnly/1130SW/dms.dsk`). Site tests find it through `TestFiles.FindMasterDisk()`. `tests/UnitTests.S1130.SystemObjects/disk/dms.dsk` is a different, older image. There is no DMS disk for the 1132 yet (the user is making one), so the 1132 changes are covered only by unit tests.

---

## 6. Still unread in detail

I only skimmed headings for: `SCA.html` (comms adapter), `DisplayUnit.html` (2250), `OMPR.html` (1231), `Plotter.html`, `PaperTape.html`, the 1403 half of `Printers.html`, `System7.html`, `AppendixA.html` (character code tables), `Glossary.html`. The summary marks these **[overview only]**. If you need them, read the HTML directly — don't trust a summarizer.
