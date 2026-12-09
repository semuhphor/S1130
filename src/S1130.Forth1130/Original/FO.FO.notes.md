# FO.FO transcription notes

`FO.FO.txt` is a line-for-line transcription of the Forth source file listed on
scans `ForReferenceOnly/FORTH/1130_0002.jpg` through `1130_0005.jpg` (source lines
1–222). Line *n* of the text file is source line *n* of the listing; the listing's
line numbers themselves are not part of the source.

## Conventions

- Forth tokenizes on blanks, so the number of blanks between words does not
  change meaning. Spacing was copied from the scans as closely as possible but is
  approximate (the listing was printed in a proportional-looking font).
- The printer distinguishes `.` (a raised dot) from `,` (a dot with a tail). Each
  case was checked on zoomed crops of the scans.
- Lines 1–8 are blank on the listing.

## Uncertain or reconstructed readings

| Line | Reading | Reason |
|------|---------|--------|
| 38   | `... .SSI  ST X2 I,` | Right edge of the scan is cut off; `I,` inferred from the `.LSI  LD X2 I,` pattern. |
| 53   | `... FF  SS  RETURN` | Right edge cut off; `RETURN` inferred (every `OPERATION` ends with `RETURN`). |
| 116  | `4000 3000 ...` | First digit of `3000` is blotted. `3000` is the Hollerith 0-1 punch for `/`, which is the next entry in the CSKB keyboard table. |

## Handwritten corrections on the listing

| Line | Printed | Handwritten | Transcribed as |
|------|---------|-------------|----------------|
| 152  | `IN 140 IN=` | `140` struck out, `141` written with a check mark | `141`. A 2310 transfer is the sector-address word plus 320 data words = /141 words. |
| 199–200 | `2E0 SECTOR` … `SV 6+=  RAISE` | A pen stroke underlines `2E0 SECTOR` and trails across `SV 6+= RAI` | Unchanged. The stroke is read as an underline, not a deletion. |
