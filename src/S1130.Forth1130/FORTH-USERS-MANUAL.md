# IBM 1130 Forth â€” User's Manual

This manual describes Charles H. Moore's Forth for the IBM 1130 (about 1968), as
restored in this project from the original listings. It covers the restored system:
the original program plus one added word, `SHOW` (see
[Restored/CHANGES.md](Restored/CHANGES.md)).

This early Forth predates the Forth of the 1970s. It has a stack, a dictionary and
words, but many familiar words are missing (there is no `.`, `:` works differently,
there is no `IF` at the keyboard level, and so on). Read sections 2 and 3 before typing.

Notes on accuracy:

- âœ“ marks behaviour checked on the emulator for this manual.
- Everything else is read from the source ([Original/FO.FO.txt](Original/FO.FO.txt)
  and the assembler listing [Original/forth-listing.txt](Original/forth-listing.txt)).
  Where the meaning of a word is uncertain, the entry says so.
- Stack effects are written `( before -- after )`, with the top of the stack on the
  right. All numbers in this manual are hexadecimal, as Forth reads them.

---

## 1. Starting Forth

Forth runs under DMS V2 on the emulator's web site:

1. On the **Disks** tab, mount `forth-cart3333-show.dsk` on drive 1. This is cartridge
   3333, which holds the Forth source file. Use `forth-cart3333.dsk` for the original
   without `SHOW`.
2. Load the job deck `forth-job.txt` (Load file, then Load into hopper if needed).
   The deck assembles Forth's machine code (`// ASM`), stores it as `FORTX`
   (`// DUP *STORECI`) and runs it (`// XEQ FORTX`).
3. Press **Boot DMS**. After about ten seconds the console typewriter prints:

   ```
   HI THERE
   ```

   Forth has now read and compiled its source from the disk and is waiting for the
   keyboard.

On the IBM 1130, Forth is a stand-alone program. Once it is running, DMS is no longer
in control.

---

## 2. Talking to Forth

### 2.1 Typing words

Type words separated by spaces. **Each word is carried out as soon as you type the space
after it.** There is no line buffer and no need to press Enter. âœ“

```
4 2 + SHOW
0006
$
OK
```

Output appears on a new line in black; what you type is red. The words `$` (types
`OK`) and `SHOW` (types the top of the stack) are the easiest way to see that Forth is
listening.

### 2.2 Keys that do nothing

There is no way to correct a typing mistake.

- **Enter** (EOF) and **Backspace** echo `?` and are otherwise ignored. âœ“ Forth's keyboard
  table (`CSKB`) has no entry for them.
- Erase Field likewise echoes `?`.
- If you mistype a word, type the correct word next. The wrong word has already run, or
  has been taken as a number and pushed (see 2.4). Use `DROP` to remove it.

### 2.3 How words are split

Forth reads a word as follows:

- Letters and digits run together into one word.
- A punctuation character ends the word before it and starts a new one, so `IN=` is the
  two words `IN` and `=`, and `1+` is `1` and `+`. The source uses this heavily:
  `WTC+`, `5+=`, `10/`, `14*`.
- `.` `:` `'` `"` and `@` are always words by themselves: `.SQ` is `.` then `SQ`.

> **At the keyboard, always put a space before punctuation.** Forth looks one character
> ahead to find the end of a word. Reading the disk it can back up; reading the keyboard
> it cannot, so the punctuation key is lost. `CNT=` typed at the keyboard becomes `CNT`
> and the `=` disappears; `.SQ DUP *,` never ends its definition. âœ“ Type `CNT =` and
> `.SQ DUP * ,` instead.

### 2.4 Numbers

A word that is not in the dictionary is taken as a **hexadecimal** number and pushed.
âœ“ There is no other number base and no error message for unknown words.

- `0A 6 + SHOW` types `0010`. âœ“
- A number that is also a word **is** the word. `A`, `B`, `D`, `E`, `I`, `L` and `T`
  are words, so write `0A`, `0B`, `0D`, `0E`. âœ“ (`A` pushes the address of the keyboard
  vector; `T` types a line of a file.)
- Negative numbers: `5 MINUS` is `FFFB`. A leading `-` is not understood.
- Numbers are 16 bits. Only the last four digits of a longer number count.
- A misspelled word is quietly turned into a number. If nothing seems to happen, look
  at your spelling.

### 2.5 Names: only four characters count

The dictionary keeps the **first four characters** of a name. `INTEGER` and `INTERPRET`
are the same name, `INTE`. A later definition hides an earlier one with the same first
four letters, everywhere you type it.

This has consequences at the keyboard, where the newest definition always wins:

| You type | You get | Because |
|----------|---------|---------|
| `INTEGER` | `INTERPRET` | crashes Forth âœ“ â€” use `VECTOR` (section 4.3) |
| `CONSTANT` | `CONSOLE` | use `VECTOR`, or a `.` definition holding a number |
| `POSITIVE` | `POSITION` | reads the disk and crashes âœ“ â€” write the condition as `8` |
| `CHARACTER`, `FILL`, `DEPOSIT` | the newest of several definitions | â€” |

Inside the source file this did not matter, because a word defined with `.` looks up
its words only among the words older than itself (section 3.2).

Choose names for your own words whose first four letters are new. Defining `STARS`
hides `START` (`STAR`) and breaks every later loop. âœ“ Check the list in section 6.

### 2.6 Stack depth

The data stack holds about 15 numbers. Pushing more overwrites the interpreter's
return-stack pointer. Popping an empty stack returns junk (often `4040`, two blanks).
âœ“ Keep the stack shallow and clean.

---

## 3. Defining words

There are three kinds of definition.

### 3.1 Text definitions: `.NAME text ,`

```
.SQ DUP * ,
5 SQ SHOW
0019
```

âœ“ `.` starts a definition, the next word is the name, and the definition ends at `,`.
`: NAME text ;` does the same thing (`:` and `.` are the same word, and so are `;` and
`,`). âœ“

```
: CUBE DUP SQ * ;
3 CUBE SHOW
001B
```

The text of a definition is kept in memory and **read again every time the word is
used**, as if you had typed it. This has some unusual effects:

- A definition can do anything you could type, including defining other words and
  reading the words that follow it in the input.
- A word used inside a definition is looked up when the definition runs, not when it is
  defined. A definition can use a word that is defined later in the file only if that
  word is older than the definition itself; see 3.2.
- Redefining a word with the same name makes the new one current. Older definitions
  that used the old word still use it. âœ“

### 3.2 Scope inside definitions

While a text definition runs, Forth searches the dictionary **starting at the entry just
below that definition**. A definition therefore:

- sees only words that existed when it was defined (it cannot call itself, and does not
  see later redefinitions);
- is not affected by later words with the same first four letters.

The source relies on this. After line 157 redefines `ST` to mean "indexed by the stack
register", older words such as `BASA`, `START` and `TR` still assemble the original `STO`.
At the keyboard, though, you get the newest `ST` (see section 5.1).

The word `TOP` makes the whole dictionary visible again (used by `INTERPRET`).

### 3.3 Self-converting definitions: variables and arrays

A text definition may change its own dictionary entry the first time it runs. The source
uses this for data. The pattern is to define the word and use it once straight away:

```
.CNT 1 VECTOR , CNT
```

Here `CNT` runs once and turns itself into a constant holding the address of a 1-word
area. From then on `CNT` pushes that address. âœ“

```
7 CNT = CNT VALUE SHOW
0007
CNT INC SHOW
0008
```

- `n VECTOR` reserves n words. âœ“ They are **not cleared**; store a value before using one.
- `.TB 3 VECTOR , TB` defines a 3-word array. `TB 2 + VALUE` fetches the third word. âœ“
- In the source, `.NAME INTEGER,` (for example `.LINE INTEGER,`) defines a variable the
  same way. **Do not type `INTEGER` at the keyboard** (section 2.5).
- `.NAME n DATA FILL v1 v2 â€¦ , NAME` builds a table of n hex values (`CSKB`, `CSCP`).

### 3.4 Machine-code definitions: `OPERATION NAME â€¦ RETURN`

`OPERATION NAME` creates a word whose action is 1130 machine code, assembled by the
words that follow, up to and including `RETURN`. This is how all the fast primitives
(`DUP`, `+`, `SWAP` â€¦) are written. The assembler words are described in section 5.

```
OPERATION DOUBLE 0 M ST 0 ADD ST 0 TS RETURN
21 DOUBLE SHOW
0042
```

âœ“ `Â¢` is a synonym for `OPERATION`.

### 3.5 Forgetting: `REMEMBER NAME`

`REMEMBER EMPTY` creates the word `EMPTY`. Using `EMPTY` later removes every word
defined after it and frees their memory. âœ“

```
REMEMBER EMPTY
.ONE 1 SHOW , ONE
0001
EMPTY ONE
                    (ONE is no longer defined: it is now a number)
```

### 3.6 Immediate code: `TRANSIENT â€¦ EXECUTE`

`TRANSIENT` starts assembling code in free memory. `EXECUTE` ends it with a return, runs
it once, and then frees the memory. This lets you use the loop and test words (which
only exist as machine code) without defining a word. âœ“ `MOVE` in the source is written
this way.

```
TRANSIENT LD CSCP 2E + VALUE ACC LOC TYP CALL EXECUTE
*
```

### 3.7 Comments and strings

- `( text )` is a comment: the text is read into the `ALPHA` buffer and ignored. âœ“
- `'text'` puts the text into `ALPHA`, at most 40 characters. `'HELLO WORLD' REPLY`
  types `HELLO WORLD`. âœ“

---

## 4. Words for everyday use

### 4.1 Stack and arithmetic

| Word | Stack | Description |
|------|-------|-------------|
| `DUP` | `( a -- a a )` | Copy the top. âœ“ |
| `DROP` | `( a -- )` | Discard the top. âœ“ |
| `SWAP` | `( a b -- b a )` | âœ“ |
| `RAISE` | `( -- a )` | Un-drop: push back the value that was last dropped. |
| `+` | `( a b -- a+b )` | âœ“ |
| `-` | `( a b -- a-b )` | âœ“ |
| `*` | `( a b -- a*b )` | Low 16 bits of the product. âœ“ |
| `/` | `( a b -- quot rem )` | Signed divide. **Leaves both results**, the remainder on top: `11 4 /` gives `4 1`. âœ“ |
| `MINUS` | `( a -- -a )` | âœ“ |
| `AND` | `( a b -- a&b )` | âœ“ |
| `OR` | `( a b -- a|b )` | âœ“ |
| `SHOW` | `( a -- )` | Type `a` as four hex digits on a new line. **Added in the restoration.** âœ“ |

### 4.2 Memory

| Word | Stack | Description |
|------|-------|-------------|
| `VALUE` | `( addr -- x )` | Fetch the word at `addr`. âœ“ |
| `=` | `( x addr -- )` | Store `x` at `addr`. âœ“ |
| `INC` | `( addr -- x+1 )` | Add 1 to the word at `addr` and push the new value. âœ“ |
| `EXCHANGE` | `( addr -- )` | Swap the words at `addr` and `addr+1`. |
| `MOVE` | `( to from n -- )` | Copy words `from+1 â€¦ from+n` to `to+1 â€¦ to+n`. |
| `PUSH` | `( x addr -- )` | Push `x` on the software stack whose pointer is at `addr`. |
| `PULL` | `( addr -- x )` | Pop from such a stack. |
| `IC` | `( -- addr )` | Address of the code pointer (the last word assembled). |
| `E`, `E1` | `( -- addr )` | Addresses of the dictionary search start and the dictionary top. |

### 4.3 Defining

| Word | Use | Description |
|------|-----|-------------|
| `.` or `:` | `.NAME text ,` | Text definition (3.1). âœ“ |
| `,` or `;` | | Ends a text definition. |
| `OPERATION` or `Â¢` | `OPERATION NAME â€¦ RETURN` | Machine-code definition (3.4). âœ“ |
| `VECTOR` | `.NAME n VECTOR , NAME` | n-word array; NAME pushes its address. âœ“ |
| `INTEGER` | `.NAME INTEGER, NAME` | Variable; source file only (2.5). |
| `CONSTANT` | `( x -- x )` | Make the newest word a constant `x`; source file only. |
| `DATA` | `.NAME n DATA FILL vâ€¦ , NAME` | Table of n values. |
| `ENTRY` | `ENTRY NAME` | Make a bare dictionary entry. |
| `REMEMBER` | `REMEMBER NAME` | NAME forgets everything after it (3.5). âœ“ |
| `FORGET` | | The action of a REMEMBER word. |
| `LOC` | `LOC NAME` `( -- addr )` | Address of NAME's code. |

### 4.4 Conditionals at the keyboard

There is no `IF â€¦ THEN` outside machine code. Instead, a test can skip the next word:

| Word | Stack | Description |
|------|-------|-------------|
| `NONZERO` | `( x -- )` | Run the next word only if `x` is not 0; otherwise skip it. âœ“ |
| `FALSE` | `( x -- )` | Run the next word only if `x` is 0. âœ“ |
| `EVEN` | `( x -- )` | Run the next word only if `x` is even. âœ“ |

```
0 NONZERO $        (nothing)
1 NONZERO $
OK
```

The next word may be a text definition, so one test can control any amount of work.
For real `IF â€¦ ELSE â€¦ THEN` and loops, use `OPERATION` or `TRANSIENT â€¦ EXECUTE`
(section 5).

### 4.5 Console typewriter

| Word | Stack | Description |
|------|-------|-------------|
| `$` | | Type `OK`. âœ“ |
| `SHOW` | `( x -- )` | Type `x` as four hex digits. âœ“ |
| `'` | `'text'` | Put text in `ALPHA`. âœ“ |
| `(` | `( text )` | Comment (text into `ALPHA`). âœ“ |
| `REPLY` | | Type the text in `ALPHA` on a new line. âœ“ |
| `MESSAGE` | `( caddr n -- )` | Black ribbon, new line, type n characters from character address `caddr`, red ribbon, new line. |
| `TYPE` | `( caddr n -- )` | Type n characters (no ribbon or new line). |
| `RIBBON` | `( code -- )` | Shift the ribbon (`RED` or `BLACK`) and start a new line. |
| `RED`, `BLACK` | `( -- code )` | Ribbon shift codes `900` and `500`. |
| `TYP` | | Code-level: type the console printer code in the accumulator. âœ“ |
| `CSCP` | `( -- addr )` | Table: console printer code of each Forth character. âœ“ |
| `CSKB` | `( -- addr )` | Table: keyboard code of each Forth character. |
| `ALPHA` | `( -- addr )` | 20-word buffer: word 0 is the length, then the characters. |
| `WTC` | `( addr -- caddr )` | Word address to character address (`1+ 2*`). |
| `CONSOLE` | | Switch input to the keyboard (the last word of the source). |

**Character addresses.** Text is stored two characters to a word, and text words take a
*character address*. `WTC` converts a word address, so the characters of word `w+1` are
at `w WTC` and `w WTC 1+`.

**Forth character codes.** Characters are numbered in this order:

```
00-09  0123456789        0A-23  ABCDEFGHIJKLMNOPQRSTUVWXYZ
24     space             25-3E  Â¢ # < ( + | & ! $ * ) ; Â¬ - / , % _ > ? : . @ ' = "
```

So the code of `*` is `2E`, and `CSCP 2E + VALUE` is its console printer code (`D600`). âœ“

### 4.6 Disk files

Forth keeps a directory of named files on cartridge 3333 (drive 1, directory in sector
`2E0`). A file is a run of lines of 40 characters, 16 lines to a sector. Line numbers
are relative to the start of the file.

| Word | Stack | Description |
|------|-------|-------------|
| `CREATE` | `'NAME' CREATE` | Add a 16-line file NAME to the directory. âœ“ |
| `ACTIVATE` | `'NAME' ACTIVATE` | Make NAME the current file, or type `NO SUCH FILE`. âœ“ |
| `DELETE` | | Mark the directory entry found by the last search as deleted. |
| `T` | `( n -- )` | Type line n of the current file. âœ“ |
| `L` | `( -- n )` | The line last typed by `T`. |
| `EXAMINE` | `( off n -- )` | Type n characters of the sector buffer, from character `off`. âœ“ |
| `EMPLACE` | | Meant to replace a line with typed text. **Does not work as transcribed;** see below. |
| `RETRIEVE` | `'NAME' RETRIEVE` | Interpret file NAME as Forth input (load it). |
| `INTERPRET` | | Interpret the current file. |
| `SECTOR` | `( n -- )` | Read sector n into the buffer `IN`. |
| `WRITE` | | Write `IN` back to the sector last read. |
| `POSITION` | `( line -- addr )` | Read the sector holding an absolute line and return the line's word address. |
| `RELATIVE` | `( n -- line )` | Add the current file's first line. |
| `FILE` | `( -- addr )` | The current directory entry: words 1â€“4 the name, 5 the first line, 6 the current line, 7 the last line. |
| `IN` | `( -- addr )` | The sector buffer (word 0 = `141`, the transfer count). |
| `LINE` | `( -- addr )` | Variable: the line last typed. |
| `HOME` | | Seek drive 1 to cylinder 0. |

> **The file words are best treated as historical.**
> - `EMPLACE` should read a typed line into the sector buffer and write it back, but as
>   transcribed it takes its delimiter and address from the wrong stack positions, and
>   stores the text into low core instead. âœ“ The listing has a hand-drawn circle in the
>   margin beside this line; Moore may have marked it himself.
> - On the restored cartridge the directory starts empty, and the first `CREATE`
>   allocates lines 2â€“11, which is the cartridge's own sector 0. âœ“ Do not write to that
>   file; the cartridge label would be overwritten.
>
> To keep definitions permanently, add them to the source file instead (section 7).

---

## 5. Writing machine code

### 5.1 How the assembler works

Inside `OPERATION`, instruction words push 1130 operation codes, and *finishing* words
combine them with operands and **deposit** them at `IC + 1`. The source defines two
vocabularies:

- the early long names (lines 9â€“38), such as `LD`, `ST`, `LS`, `SS` and `MS`;
- short names (lines 155â€“157), used by the later source, such as `M`, `TS`, `TR`, `CS`
  and `ST`.

At the keyboard, **`ST` means "indexed by XR2"** (`FS`), not "store". âœ“ Use `TS` to store
on the stack and `TR` to store into the instruction stream.

Registers:

- XR2 is the data stack pointer: `0 M ST` loads the top of the stack, `FF M ST` the item
  below it.
- XR1 points to the keyboard vector `A`.
- XR3 is free for use as a loop index in your code. Do not rely on it across calls to
  other words.

### 5.2 Operation codes (push a code)

| Word | Code | 1130 instruction |
|------|------|------------------|
| `LD` (`M`) | C000 | Load ACC |
| `ST` | D000 | Store ACC (until line 157; at the keyboard `ST` = `FS`) |
| `ADD`, `SUB` | 8000, 9000 | Add, subtract |
| `MUL`, `DIV` | A000, A800 | Multiply, divide |
| `LX`, `SX`, `MX` | 6000, 6800, 7000 | Load / store / modify index |
| `B` | 7000 | Short branch (MDX with no tag) |
| `BL` | 4800 | Branch or skip on condition (BSC) |
| `BSI` | 4000 | Branch and store IAR (call) |
| `XIO` | 0800 | Execute I/O |
| `GOR`, `GAND` | E800, E000 | OR, AND |

### 5.3 Modifiers and finishing words

| Word | Effect |
|------|--------|
| `X1`, `X2`, `X3` | OR the tag for an index register into the code. |
| `FS` | Tag XR2 and deposit (the stack, short form). `ST` at the keyboard. |
| `INST` | OR the code and displacement, and deposit one short instruction: `5 B INST`. |
| `LONG` | Deposit a long instruction: `addr LD LONG`. |
| `I` | Deposit a long indirect instruction. |
| `REL` (`AT`) | Long, indexed by XR3: `CSCP M AT` loads `CSCP[XR3]`. |
| `RELS` | Short, indexed by XR3. |
| `ACC` | Literal operand: `LD 41 ACC` loads the constant 41 (assembles a skip, the constant and the instruction). |
| `LT` | Like `ACC` with the operands swapped: `41 M LT`. |
| `MT` | `LONG` (short name). |
| `RT` | `INST` (short name). |
| `LOAD`, `STORE` | `addr LOAD` loads ACC from `addr`; `addr STORE` stores it. |
| `TM` | `STORE`. |
| `CALL` | `addr CALL` calls a subroutine: `LOC TYP CALL`. |
| `MDM` | `addr n MDM` adds n to the word at `addr`. |
| `RETURN` | Return from the operation. **Every OPERATION ends with RETURN.** |

### 5.4 Stack shorthands

| Word | Assembles | Meaning |
|------|-----------|---------|
| `n LS`, `n M ST` | `LD 2 n` | Load stack item n (0 = top, FF = next, FE = third). |
| `n SS`, `n TS` | `STO 2 n` | Store into stack item n. |
| `n MS`, `n CS` | `MDX 2 n` | Move the stack pointer: `FF CS` pops, `1 CS` pushes. |
| `n LSI`, `n SSI` | `LD/STO I2 n` | Load or store through the address in stack item n. |
| `n TR` | `STO *+n` | Store ACC into the code n words ahead (self-modifying code). |

### 5.5 Shifts and register moves

| Word | Instruction |
|------|-------------|
| `ZERO` (`ZLT`) | `SRA 16`: clear ACC |
| `XCH` | `RTE 16`: swap ACC and EXT |
| `n TOD` | `SRT n` (shift ACC:EXT right) |
| `n TXD` | `SRT n` |
| `n TAD` | `SRA n` |
| `n TOM` | `SLA n` |
| `n TXM` | `SLT n` (shift ACC:EXT left) |
| `NOP` | `NOP` |
| `ALIGN` | NOP if needed, so the next word is at an even address (for an IOCC) |
| `addr func GXIO` | XIO with an inline IOCC |
| `BASA` | Load XR3 from ACC |
| `n BASE` | Load XR3 with n |

### 5.6 Tests: `IF ELSE THEN`

`condition IF â€¦ THEN` runs the code between them only if the condition holds for ACC;
`ELSE` adds an alternative. âœ“

| Condition | Value | True when ACC is |
|-----------|-------|------------------|
| `POSITIVE` | `8` | > 0 (type `8` at the keyboard, see 2.5) |
| `NEGATIVE` | `10` | < 0 |
| `EQUAL` | `20` | 0 |
| `NOT` | `18` | not 0 |
| | `4` | even |
| | `2`, `1` | carry, overflow off |

```
OPERATION ABS 0 M ST NEGATIVE IF ZLT 0 SUB ST 0 TS THEN RETURN
5 MINUS ABS SHOW
0005
OPERATION MAX 0 M ST FF CS 0 SUB ST 8 IF 1 M ST 0 TS THEN RETURN
3 9 MAX SHOW
0009
OPERATION ISNEG 0 M ST 10 IF LD 1 ACC ELSE ZLT THEN 0 TS RETURN
5 MINUS ISNEG SHOW
0001
```

All âœ“.

### 5.7 Loops

**Counted loop: `n START â€¦ STOP`.** This runs the body n times, with the count kept in
the code. For a count taken from the stack at run time, store it with `1 TR 0 START`.

```
OPERATION ASTER 0 M ST FF CS 1 TR 0 START
   LD CSCP 2E + VALUE ACC LOC TYP CALL STOP RETURN
5 ASTER
*****
```

âœ“ Note `CSCP 2E + VALUE`: ordinary Forth arithmetic runs while assembling, here to look
up the printer code of `*`.

**Indexed loop: `n MARK â€¦ LOOP`.** This runs the body with XR3 = n, nâˆ’1, â€¦ 1, so `AT`
and `TA` address `table+XR3`. Example: `MOVE`.

**Branches:** `BACK` branches to an address on the compile stack. `BZ` and `BNZ` are
conditional branches.

### 5.8 Useful code-level routines (`LOC name CALL`)

| Routine | Effect |
|---------|--------|
| `TYP` | Type the console printer code in ACC and wait. âœ“ |
| `FETCH` | ACC = character address; returns the character (also in `A`). |
| `DEPOSIT` (`DEP`) | Store the character in `A` at the character address in ACC. |
| `NEXT` | Read the next word of input into the word buffer. |
| `HEX` | Convert the word buffer to a number and push it. |
| `SECTOR`, `CYLINDER` | Disk positioning and reading (see 4.6). |

`DIGITS` is the code half of `SHOW`. It types the top of the stack as four hex digits
without a new line, and pops it.

---

## 6. Complete word list

The dictionary as it stands after `HI THERE`, oldest first. **Words marked *keyboard*
are the ones a user normally types.** The rest are internal or assembler words. Some
names occur more than once; the newest hides the others at the keyboard.

### Built into the assembler program (FORTX)

| Word | Description |
|------|-------------|
| `FORTH` | The interpreter's main loop (restart point). |
| `RECURSE` | Pushes the address of the return-stack pointer `R` (internal). |
| `FIND` | Look up the word buffer in the dictionary (internal). |
| `ADDRESS` | Run-time action of a variable: push the entry's data address. |
| `END` | End interpreting a definition (the action of `,` and `;`). |
| `HEX` | Convert the word buffer to a number (the action for unknown words). |
| `OR` | *keyboard* `( a b -- a|b )`. |
| `=` | *keyboard* `( x addr -- )` store. |
| `:` `.` | *keyboard* begin a text definition. |
| `;` `,` | *keyboard* end a text definition. |
| `IC` | Address of the code pointer. |
| `Â¢` `OPERATION` | *keyboard* begin a machine-code definition. |
| `ENTRY` | Create a dictionary entry from the next word. |
| `INTEGER` | Variable; hidden at the keyboard by `INTERPRET`. |
| `INC` | *keyboard* `( addr -- x+1 )`. |
| `SD` | Deposit the top of the stack at `IC+1`. |
| `CONVERT` `FETCH` `DEPOSIT` `PUT` `PRINT` `NEXT` | Assembler subroutines: keyboard code conversion, character fetch/store, 1132 printer line output, read a word. |
| `LOC` | *keyboard* `LOC NAME` pushes NAME's code address. |
| `E` `E1` `LIT` | Dictionary pointers; `LIT` is the literal routine. |

### Defined in the source file (FO.FO), by line

| Lines | Words |
|-------|-------|
| 9â€“38 | Assembler: `DEP DEPOSIT INST LD ST ADD SUB MUL DIV LX SX MX B BL BSI XIO X1 X2 X3 MDM ZERO XCH I L LONG STORE LOAD CALL ACC GDEP GOR GAND GWAIT REL RELS BASE BASA TOD TOM TXD TAD TXM ZF LF FS LS SS LSI SSI MS RETURN` |
| 42 | `CONSTANT` |
| 46â€“60 | `REVERT TOP DUP VALUE DROP RAISE SWAP MSI + AND DISP - MINUS / *` |
| 62â€“70 | `PUSH PULL STACK LITS VECTOR XS TRANSIENT EXECUTE` |
| 72â€“89 | Control: `BACK MARK LOOP START STOP CONDITION NONZERO FALSE EVEN IF THEN ELSE POSITIVE NEGATIVE EQUAL NOT` |
| 90â€“96 | Multitasking: `PROGRAM QUEUE ENQUEUE REACTIVATE BNZ` |
| 98â€“108 | `BUFFER EXCHANGE CLEAR NOP ALIGN GXIO WTC FILL DATA` |
| 112â€“133 | Keyboard: `CSKB CSCP A RESTORE CONTINUE READY CHA CHARACTER ACCEPT CONSOLE` |
| 135â€“145 | Typewriter: `TYP RED BLACK RIBBON TYPE MESSAGE ALPHA REPLY` |
| 147â€“170 | Disk: `D QUERY DONE HOME IN BZ M CS ZLT TS TM TR TA ST MT RT AT LT FIXUP CYLINDER SECTOR WRITE CHARACTER REP` |
| 173â€“182 | Text: `FILL BLANK LIZ ' (` |
| 183 | `$` |
| 184â€“214 | Files: `FILE LINE POSITION FILL L RELATIVE T EXAMINE EMPLACE S SV MOVE COMPARE SEARCH CREATE WARN ACTIVATE DELETE SEC STRAIGHT SET INTERPRET RETRIEVE` |
| 216â€“220 | `XT FORGET REMEMBER` |
| restored | `DIGITS SHOW` |

Words with uncertain purpose:

- `BUFFER` appears to set up a buffer header but is never used.
- `REVERT` resets the dictionary top to the search start.
- `CLEAR` assembles an interrupt-return sequence.
- `PROGRAM`, `QUEUE`, `ENQUEUE` and `REACTIVATE` implement waiting for I/O interrupts; the
  operation that started the I/O sleeps until its interrupt routine reactivates it.

---

## 7. Programming hints and tips

1. **Space everything at the keyboard.** Put a space before every `=`, `+`, `,` and other
   punctuation character (2.3).
2. **Write hex.** Prefix values that look like words with `0`: `0A`, `0B`, `0E` (2.4).
3. **Check your names.** Only four letters count. A new word can hide an old one and break
   older definitions that you type later (2.5). Avoid prefixes such as `STAR`, `INTE`,
   `CONS`, `POSI`, `CHAR`, `DEPO` and `FILL`.
4. **Use `SHOW` and `$` as probes.** `SHOW` reveals the stack; `$` shows that Forth is
   still listening. If `$` stops answering, the machine has crashed; reboot DMS.
5. **Initialise variables.** `VECTOR` does not clear memory.
6. **Keep the stack shallow** (about 15 items) and balanced. `/` leaves two results.
7. **`REMEMBER` before experimenting.** `REMEMBER CLEAN` lets you throw away a session's
   words with `CLEAN`.
8. **Text definitions are macros.** They are slower (re-read every time) but can do
   anything you can type. Put loops and tests in `OPERATION`s, and glue them together
   with text definitions, as `SHOW` (text) does with `DIGITS` (code).
9. **At the keyboard use the short assembler names** `M`, `TS`, `CS`, `TR`, `LT` and `AT`,
   as the later source does. Never use a bare `ST` to mean "store".
10. **Numbers inside an OPERATION are assembler operands.** A stray number upsets the
    assembler stack and the code. Every `IF` needs its `THEN`; every `START` its `STOP`.
11. **Permanent words go in the source.** Forth compiles `FO.FO` from cartridge 3333 every
    time it starts. To add words for good, insert them before the last line of
    [Restored/FO.FO.txt](Restored/FO.FO.txt) (the line that ends with `CONSOLE`), and
    rebuild the cartridge:

    ```
    dotnet run --project src/S1130.Forth1130 -- cart src/S1130.Forth1130 <file.dsk> Restored
    ```

    Source lines are at most 80 characters and may use only Forth's 63 characters
    (capital letters, digits and the punctuation in 4.5). In the source file, punctuation
    may be written directly after a word (`CNT=`); the keyboard restriction does not apply.
12. **Recovering from a crash.** Press Boot DMS again with the deck in the hopper. Words
    typed at the keyboard are lost; words in the source file are rebuilt.

---

## 8. Glossary of system internals

| Address | Name | Contents |
|---------|------|----------|
| /0900 | `CONVE` | Keyboard code to Forth character |
| /0922 | `NEXT` | Read a word into `WORD` |
| /0993 | `DO` | Look up `WORD` in the dictionary |
| /09AB | `HEX` | Convert `WORD` to a number |
| /09D2 | `ENTER` | `.` and `:` |
| /0A31 | `FORTH` | Main loop: `NEXT`, `DO`, call the word, repeat |
| /0AD7, /0AD8 | `E1`, `E` | Dictionary top; search start |
| /0ADF | `A` | Keyboard vector (XR1) |
| /0AE2 | `WORD` | Word buffer; first four characters are the name |
| /0AF6 | `STACK` | Data stack (XR2 grows upward) |
| /0B06 | `R` | Return stack pointer for text definitions |
| /0C0A | `BUF` | Disk buffer used while reading the source |
| /0D4C | | The dictionary: 4 words per entry: name (2 words), code address, parameter |
| /0D83 | `IC` | Code pointer; code and definitions are added from here |
