# Changes to the original 1130 Forth

This folder holds the restored Forth source. `FO.FO.txt` here is the transcription in
[`../Original/FO.FO.txt`](../Original/FO.FO.txt) with one addition, the word `SHOW`.
Nothing in the original was changed or removed. The assembler program
([`../Original/FORTH.asm`](../Original/FORTH.asm), from the listing) is unchanged.

## The addition

Four lines are inserted between original lines 221 and 222. Line 222,
`LOC DONE 0A=  HOME  'HI THERE' REPLY  CONSOLE`, turns the interpreter over to the
keyboard, so a word must be defined before it to exist when the operator types.

```
OPERATION DIGITS  4 START  0 M ST  XCH  ZLT  4 TXM  XCH  0 TS  XCH
   BASA  CSCP M AT  LOC TYP CALL  STOP  FF CS  RETURN
.SHOW  BLACK RIBBON  DIGITS  RED RIBBON,

```

`SHOW` removes the top of the stack and types it on the console printer as four
hexadecimal digits, on its own line in black, as `REPLY` types a message. For example:

```
4 2 + SHOW
0006
0A 6 + SHOW
0010
1 MINUS SHOW
FFFF
```

## Why `SHOW` and not `.`

In this Forth `.` is the defining word: `.NAME text,` enters NAME, whose text is
interpreted when NAME is used (the symbol table entry for `.` at /0D74 calls `ENTER`).
A word cannot be named `.`. Names are compared on their first four characters, and no
original name begins with `SHOW` or `DIGI`.

## Why hexadecimal

The only number reader is the `HEX` routine of the assembler program (/09AB). Every
number in the source and at the keyboard is hexadecimal, so `SHOW` prints in the same
base. Note that a number that is also a name is the name: `A`, `B`, `D`, `E`, `I` and
`L` are words, so type `0A`, `0B` and so on.

## How it is written

Only words of the original are used, in the way the original uses them:

| Words | Assembles | As in the original |
|-------|-----------|--------------------|
| `4 START` â€¦ `STOP` | a loop run four times | `OPERATION FILL  28 START  â€¦  STOP` (line 173) |
| `0 M ST` | `LD 2 0`: the top of the stack | `0 M ST` in `SECTOR`, `BLANK`, `LIZ` |
| `XCH` `ZLT` `4 TXM` | `RTE 16`, `SRA 16`, `SLT 4`: the top four bits into the accumulator | `.ZLT  ZERO,` (line 155), `3 TXM` in `FIXUP` |
| `0 TS` | `STO 2 0`: keep the rest for the next digit | `0 TS` in `POSITION`, `SEARCH` |
| `BASA  CSCP M AT  LOC TYP CALL` | the digit's console printer code from `CSCP`, then type it | `OPERATION TYPE` (lines 140â€“142) |
| `FF CS` | `MDX 2 -1`: drop the value | `FF CS` in `SECTOR`, `BLANK` |
| `BLACK RIBBON` â€¦ `RED RIBBON` | black ribbon and new line before, red and new line after | `.MESSAGE  BLACK RIBBON  TYPE  RED RIBBON,` (line 143) |

The source uses the short names defined on lines 157â€“159 (`M`, `TS`, `CS`, `ZLT`, `AT`),
as the code after them does. A definition's text is interpreted with only the words
older than itself visible, so `BASA`, `START` and `STOP`, written with the earlier `ST`,
still assemble `STO` after line 157 makes `ST` mean "indexed by XR2". The value is kept
on the stack between digits, because `TYP` waits for the printer (`ENQUEUE`) and other
tasks may use the accumulator and extension meanwhile.

Hexadecimal digits are Forth character codes /00â€“/0F, so a digit is its own index
into `CSCP`.

## Verification

- `tests/UnitTests.S1130.Forth1130/RestoredForthTests.cs` checks that the restored file
  is the original plus the inserted lines.
- The same test runs the original job (`// ASM` of the listing, `// DUP *STORECI` as
  `FORTX`, `// XEQ FORTX`) under DMS V2M12 on the S1130 emulator, with cartridge 3333
  built from this file. It types `4 2 + SHOW 0A 6 + SHOW 1 MINUS SHOW 7 SHOW` and checks
  for `0006`, `0010`, `FFFF` and `0007`. The last value also shows that `SHOW` drops what
  it prints.

## Emulator corrections found while running Forth

These are changes to the emulator, not to Forth. They are listed here because the
original needs them to run.

- **2310 disk timing.** DUP's `*STORECI` copies a loader into core /20â€“/27, the 1132
  print buffer, without waiting for the line being printed. On a real 1130 the disk work
  before that takes over a second. The emulated disk was instant, so the printer printed
  from the loader. Disk operations now take the IBM seek and rotation times.
- **Space bar.** The console keyboard sends /0000 for space, as in DMS's Hollerith table
  and Forth's own `CSKB` table. The emulator sent /0001, so every space echoed as `?` and
  ended no word.

The EOF (Enter) key is not in `CSKB` and echoes `?`. That is original behaviour. A word
is interpreted when the space after it is typed.
