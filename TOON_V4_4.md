# Toon V4.4 Assessment

## Summary
Spec v4.4 (published 2026-10-08) is the end of a short run of decoder-tightening releases — 4.1.2, 4.1.3, 4.2, 4.3, 4.4 landed within a week of each other — on top of the 4.1.1 baseline this library currently claims. The headline change is that **non-strict mode shrinks to exactly five named recoveries (§14.4); everything else now errors in both modes.** Encoders change less: narrower quoting (§7.2), shortest round-trip numbers (§2), no blank lines (§12), and a quoted root string that starts with U+FEFF.

The more important finding is not in the 4.1.2 → 4.4 delta. **Running the spec's own conformance fixtures against this library shows 127 of 564 failing, and 67 of those are baseline (≤ 4.0) cases** — behavior the earlier plans ([TOON_V3.md](TOON_V3.md), [TOON_V4.md](TOON_V4.md)) recorded as done. Those plans audited against prose gap lists drawn from release notes; the fixtures are the first check against the spec's actual examples. So this is a re-baselining exercise as much as a 4.4 upgrade, and the version bump should wait until the baseline is honest.

Everything in this document was established by running code, not by reading it: a throwaway runner executed every `tests/fixtures/**/*.json` case from [toon-format/spec@v4.4.0](https://github.com/toon-format/spec/tree/v4.4.0/tests) through `Toon.Encode`/`Toon.Decode`, and a second probe exercised the things fixtures cannot express (raw bytes, non-JSON inputs, number edge cases). The existing suite was green at the time of the audit: **809/809** on net10.0 (1571 tests on 2026-12-16). **All planned breaking changes are collected in [Breaking changes](#breaking-changes-planned-for-440);** questions still open are under [Open issues](#open-issues-needing-an-owner-decision).

## Scope
Same surface as [TOON_V4.md](TOON_V4.md#scope), with the weight shifted:
- Decoder: [ToonScanner.cs](src/Toon.DotNet/Decode/ToonScanner.cs), [ToonParser.cs](src/Toon.DotNet/Decode/ToonParser.cs), [ToonDecoder.cs](src/Toon.DotNet/Decode/ToonDecoder.cs) — most of the work.
- Encoder: [ToonEncoder.cs](src/Toon.DotNet/Encode/ToonEncoder.cs), [Primitives.cs](src/Toon.DotNet/Encode/Primitives.cs), [StringUtils.cs](src/Toon.DotNet/Shared/StringUtils.cs), [LiteralUtils.cs](src/Toon.DotNet/Shared/LiteralUtils.cs).
- I/O and API: [ToonStream.cs](src/Toon.DotNet/ToonStream.cs), [Types.cs](src/Toon.DotNet/Types.cs), [Constants.cs](src/Toon.DotNet/Constants.cs).
- CSV/Excel packages: verify only (phase 7); no changes expected.
- Not applicable from the TS v4.4.0 release notes: the CLI items (`--no-strict` duplicate keys, usage on stdout) and "normalize sparse array holes to null" (a JavaScript-only concern). The root-string U+FEFF fix and the spec-4.2/4.4 decoder fixes do apply — see gaps F2 and the B/C groups.

## Spec baseline
`Constants.SpecVersion` is `"4.1.1"` ([Constants.cs](src/Toon.DotNet/Constants.cs)). It should not move to `"4.4"` until the acceptance criteria below are met; claiming 4.4 while 127 fixtures fail would repeat the overstatement this document corrects. See [Prior-claim reconciliation](#prior-claim-reconciliation) for which earlier "done" rows the fixtures contradict.

## v4.1.1 → v4.4 delta (from the spec changelog)

| Release | Encoders | Decoders |
|---|---|---|
| 4.1.2 | Root string starting with U+FEFF is quoted (§7.2) | — |
| 4.1.3 | — | A stray scalar line errors in non-strict mode even after a complete root form (§5, §8) |
| 4.2 | Shortest round-trip numbers (§2); literal output where no escape is needed, `\uXXXX` lowercase (§7.1); quote only where required, list items against the document delimiter (§7.2, §7.3) | `"` opens a quoted span at any position; hyphen marks a list item only at item depth (§5.2); a line with no unquoted colon is never a header (§6); strict rejects an indented first line, a tabs-only line, an empty field entry, a nameless or space-preceded nested group; raw controls inside quotes decode as themselves; an empty key token is the empty key |
| 4.3 | — | A line whose first unquoted `[` precedes its first unquoted `:` must be a valid header; strict errors on `a[2:]{x}` (§5.2, §14.2) |
| 4.4 | Blank lines never emitted (§12) | Non-strict keeps only the five §14.4 recoveries, each a MUST; only SP/HTAB are whitespace and characters are scalar values (§1.2); blank lines outside header spans and a trailing newline ignored in both modes (§12); extra spaces after a list-item hyphen (§5.2) |

The compatibility notes in the spec are worth restating because they set the risk: a document a conforming 4.x encoder emits still decodes as before. The tightenings only change results on input no conforming encoder produces — but that is exactly the input a non-strict caller was relying on this library to tolerate.

## Evidence: fixture results

| `minSpecVersion` | Pass | Fail |
|---|---|---|
| ≤ 4.0 (baseline) | 394 | 67 |
| 4.1 | 20 | 14 |
| 4.2 | 14 | 14 |
| 4.3 | 0 | 2 |
| 4.4 | 9 | 30 |
| **Total** | **437** | **127** (107 decode, 20 encode) |

The table and the "127 of 564" figures are the audit baseline of 2026-12-15. The 4.1.1.2 patch has since fixed four baseline (≤ 4.0) cases, `decode/objects#10`–`#13`, so the current figure is **441 pass, 123 fail** (103 decode, 20 encode; baseline 398 pass, 63 fail). The 4.1.1.3 patch then fixed `decode/arrays-nested#1`, `#2`, `#21` and `decode/arrays-tabular#23`: **445 pass, 119 fail** (99 decode, 20 encode). Phase 1 (2026-12-17, not yet released) brings it to **462 pass, 102 fail** (83 decode, 19 encode).

Fixture IDs below use `decode/<file>#<index>` and `encode/<file>#<index>` (index is the position in the file's `tests` array, per the fixture README's "key your runner on path and index, never name"). `d/` and `e/` abbreviate the two directories; files are abbreviated `an` arrays-nested, `ap` arrays-primitive, `at` arrays-tabular, `bl` blank-lines, `cm` comments, `dl` delimiters, `ie` indentation-errors, `nu` numbers, `ok` objects-keyed, `ob` objects, `pr` primitives, `rf` root-form, `ve` validation-errors, `ws` whitespace, `ao` arrays-objects.

## Highest-impact findings
Ordered by consequence, not by group:

1. **Silent data corruption: an empty-string key is dropped on encode.** `{"": [1,2,3]}` encodes to `[3]: 1,2,3`, which decodes as a root array. `FormatHeader` tests `!string.IsNullOrEmpty(key)`, conflating "no key" with the empty key (gap F4).
2. **Tab/pipe tabular output is not interoperable.** The encoder always writes comma-separated field lists (`items[2|]{sku,qty,price}:`); the spec splits the field list on the active delimiter. The decoder has the mirror bug, so it cannot read spec-conformant tab/pipe tabular headers at all (`Expected 1 tabular row cells, but found 3`). Round-trips within this library; fails against every other implementation (gap B6).
3. **Wrong depth for arrays/objects as the first field of a list-item object**, in both directions (gap D2), plus a keyed-tabular header on the hyphen line that neither side supports (D3), and an encoder that emits a keyless tabular header inside a list item, which a 4.4 decoder must reject (D4).
4. **The wrong exception escapes the decoder.** `a: 1e999`, `a: -1e999`, and `a: Infinity` throw `JsonReaderException`, not the library's `InvalidOperationException` — the number path parses with `double.TryParse` (which accepts `Infinity`, `1.`, `.5`, `+5`, and leading tabs) and then re-feeds the result to `JsonDocument.Parse` (gap E2).
5. **Non-strict mode is far more lenient than the spec allows.** The decoder is count-driven (`for i < header.Length`), so a declared count truncates a scope, over-indented and trailing lines are silently dropped, malformed headers fall through to key-value (gap groups B/C). This is also the area where fixing it is a behavior change for existing callers.
6. **Encoders emit a BOM and accept lone surrogates.** `Toon.Encode(obj, Stream)` writes `EF BB BF` (§12 forbids it; `Save()` does not). `"x\uD800y"` encodes without error (§3 requires one). (H2, F3)
7. **Empty arrays use a form the spec has said MUST NOT be emitted since v4.1.0**: `items[0]:` instead of `items: []` (gap G1). In spec 3.1 through 4.0 `key: []` was only a SHOULD and `key[0]:` an allowed MAY, so this is a violation for the default `V4` output, not for `V3`.

## Gap list
Status (2026-12-16): the A–H rows are open except where a row says otherwise. Fixed so far: part of B1 (4.1.1.2), J1 and J2 (4.1.1.1), and in 4.1.1.3 (published 2026-12-16) the parts of B3, D1 and D2 marked in their rows. Phase 1 (2026-12-17) closed all of group A, F2, and the rest of D1; the "Current state" column of those rows records the state before it.

### A. Line preparation, whitespace, indentation — [ToonScanner.cs](src/Toon.DotNet/Decode/ToonScanner.cs)
*All done in phase 1 (2026-12-17).*


| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| A1 | §12 | Remove a single leading U+FEFF before anything else (so `\uFEFF# c` is a comment); U+FEFF elsewhere is content | No BOM handling anywhere in `src/` (grep: zero hits). `StreamReader` strips a UTF-8 BOM on the byte path only; the string path keeps it as part of the first key (`{"\uFEFFa":1}`) | `d/ws#11`, `#16`, `#17` |
| A2 | §1.2 | Whitespace is SP and HTAB only; NBSP and every other Unicode space are content; decoders MUST NOT use a host whitespace test | `string.IsNullOrWhiteSpace` / `Trim()` / `TrimStart()` at ToonScanner:137,194, ToonDecoder:208, ToonParser:22,187,677,679. An NBSP-only line is silently blank (probe: `a: 1\n<NBSP>\nb: 2` → `{"a":1,"b":2}`; spec: a scalar line outside root position → error in both modes). `a:<NBSP>` and `a:<TAB>` both decode to `{"a":{}}` rather than the string value (probe), because `valueContent` is tested with `IsNullOrWhiteSpace` | `d/ob#37` + probe |
| A3 | §5, §8 | The document's first line at depth ≥ 1 is over-indented: error in both modes (no recovery applies to the root) | Accepted: `  a: 1` → `{"a":1}`, `  [2]: 1,2` → `[1,2]`, `  hello` → `"hello"` | `d/ie#23`, `d/rf#9`, `#10`, `#12` |
| A4 | §12, §14.4(3) | A tabs-only line is not blank: strict error. Non-strict: depth = T + ⌊S / indentSize⌋ counting every tab and space; a line of only spaces and tabs is blank. A `#` after a tab is not a comment (§5.1) | Tabs-only line is treated as blank in strict mode. Non-strict ignores tabs in depth, so `\t c: 1` mis-parses and `\t#x` errors (`Missing colon after key`) | `d/bl#22`, `d/ie#11`, `d/cm#11` |
| A5 | §12 | A blank line is an error only *inside* a header span — from the first item/row/entry line through the end of that scope. Blank lines between the header and the first item are ignored | `ValidateNoBlankLinesInRange` starts at the header line, so `items[2]:\n\n  - a\n  - b` throws | `d/bl#16`, `#17`, `#18` |
| A6 | §12 | Line-prep order is BOM → CR → **trailing-space strip** → comments → blank detection; so `-` followed only by spaces is the bare empty-object marker | Trailing spaces are stripped later, per token, so `  - ` becomes an item carrying `""` (see D1) | `d/ws#12` (shared with D1) |
| A7 | §1.2 | Syntax characters match as scalar values; a combining mark never hides one | `line.Content.StartsWith(Constants.ListItemPrefix)` ([ToonDecoder.cs:466](src/Toon.DotNet/Decode/ToonDecoder.cs)) is the culture-sensitive string overload: `- <U+0301>w` fails to match `"- "` under ICU. One occurrence found; use `StringComparison.Ordinal` or the char overloads | `d/dl#24` |

### B. Header grammar and line classification — [ToonParser.cs](src/Toon.DotNet/Decode/ToonParser.cs)
`ParseArrayHeaderLine` locates headers with `IndexOf('[')`, `IndexOf(']')`, `IndexOf(':')` over the raw line, with quote handling only for a leading quoted key. The spec classifies lines by scanning for the first *unquoted* `[` and first *unquoted* `:` (§5.2 class 4) where a `"` opens a quoted span anywhere in the line. Most of this group is one root cause: a real quote-aware, single-pass header tokenizer is missing.

| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| B1 | §5.2, §6 | Class 4: a line whose first unquoted `[` precedes its first unquoted `:` MUST be a valid header, else a header syntax error (`a[1:`, `a[2:]{x}`) — strict **and** non-strict (4.4 removed the key-value fall-through). A line whose first colon precedes any `[` is a key-value line (`a: [2]: x`, `a: "[1]: x"`). Quoted-token boundary: a trimmed token starting with `"` must end at its closing quote (`"a" : 1` is key `a`) | **Partly fixed in 4.1.1.2:** a `[` after the first colon no longer starts a header (`a: [2]: x` and `a: "[1]: x"` now decode as strings). Still open: Non-strict swallows header errors via `catch { return null; }`. `ParseQuotedKey` demands the colon immediately after the quote | `d/ob#44`,`#49` (`#10`–`#13` retired by 4.1.1.2); `d/rf#11`; `d/ve#16`,`#17`,`#18` |
| B2 | §6 | Bracket segment exactness: nothing between `]` and `{`/`:`; no whitespace between key and `[` (space or tab); `[#N]` length marker rejected (removed in 2.0); a length too large for `int` still forms a header (count unmet) | `foo[1][bar]: 10`, `foo[2]extra: a,b`, `items[2] : 1,2`, `foo [2]: x`, `t<TAB>[1]: x` all decode successfully. `[#2]` is accepted in all four positions. `a[99999999999999999999]: 1` falls through to a key literally named `a[99999999999999999999]` | `d/ve#11`,`#12`,`#28`,`#29`,`#30`,`#65`,`#66`,`#67`,`#72`,`#73`,`#74`,`#75`; `d/ap#16` |
| B3 | §6, §9.3, §14.2 | *Partly fixed in 4.1.1.3: brace matching honors `\"`. The rest of the row is open.* Field-list grammar: no empty list, empty entry (`{a,}`), nameless nested group (`{a,{b}}`), whitespace before a nested group, unmatched braces; duplicate field names in one list (any nesting level) are an error (non-strict: last-wins); quoted names honor `\"` escapes while matching braces | All of these decode. `FindMatchingCloseBrace` toggles `inQuotes` on every `"` without honoring backslash escapes, so `{"x\"y"}` breaks (`d/at#23`) | `d/ve#35`,`#37`,`#38`,`#39`,`#68`,`#90`,`#91`,`#92`; `d/at#23` |
| B4 | §6, §14.2 | A fields-bearing header (tabular or keyed, root or list-item) carries no inline content; anything but spaces after its colon is an error — a tab counts (§1.2) | `items[2]{a,b}: 1,2` decodes as `{"items":[1,2]}`; `m[1:]{v}: x` and `a[1:]{x}:<TAB>` are accepted | `d/ve#48`,`#60`,`#61`,`#62`,`#63`,`#64` |
| B5 | §6, §14.2 | Keyless headers: **without** a field list they are valid only at the root or as a list item; **with** a field list (keyed or not) they are valid only at the root, so root tabular arrays such as `[2]{id,name}:` stay valid (§6; `Decode_RootTabularArray_ReturnsCorrectStructure` and `Encode_RootTabularArray_ReturnsTabularWithoutKey` must stay green through phase 2). An earlier draft of this row said root headers take no fields, which would have rejected those valid documents. `[2]: 1,2` under an object field, as a later depth-0 line, or as a later list-item-object field, and `- [0]{x}:`, are errors in both modes | All accepted — as a key literally named `[2]`, or as an empty array for `- [0]{x}:` | `d/ve#54`–`#59` |
| B6 | §6, §11 | The bracket segment's delimiter symbol also splits the **field list at every nesting level** (`{sku\|qty\|price}`, `customer{name\|country}`); a field list containing a different unquoted delimiter is a header error | *Decode:* field lists are split on comma only, so tab/pipe headers read as one field named `sku\|qty\|price` — the decoder cannot read spec-conformant tab/pipe tabular or keyed output. *Encode:* `FormatFieldList` hard-codes `","` (see highest-impact #2). Quoted field names containing the delimiter (`{"a\|b"\|"c,d"}`) fail with `Unexpected characters after closing quote` | decode: `d/at#10`,`#20`; `d/dl#2`,`#3`,`#10`,`#11`,`#17`,`#21`; `d/ok#3`; `d/ve#10`,`#82`,`#83`,`#84` — encode: `e/at#10`; `e/dl#3`,`#4`,`#13`; `e/ok#4` |

**B1 consequence — ✅ fixed in 4.1.1.2 (published 2026-12-16). Kept as a record: the library could not always decode its own output, and sometimes returned corrupted data without an error.** A string *value* containing `[`…`]` followed later by `:` is read as an array header even though the encoder quotes it correctly. Probed on `4.1.1.1`, before the fix (round trip `{"a": s}` through `Toon.Encode` then `Toon.Decode`, net10.0). *Correction, same day:* the first version of this note said the `[1]: x` rows threw `KeyNotFoundException`; that exception came from the probe's own `GetProperty` call. The decoder returns the wrong data silently.

| Value `s` | Encoded as | Decode result |
|---|---|---|
| `[1]: x` | `a: "[1]: x"` | **silent corruption**: `{"a: \"": ["x\""]}` |
| `x[1]: 5` | `a: "x[1]: 5"` | **silent corruption**: `{"a: \"x": ["5\""]}` |
| `see [1]: Smith 2020` | `a: "see [1]: Smith 2020"` | **silent corruption**: `{"a: \"see": ["Smith 2020\""]}` |
| `array[3]: x,y,z` | `a: "array[3]: x,y,z"` | **silent corruption**: `{"a: \"array": ["x","y","z\""]}` |
| `[0]:`, `a[0]:` | `a: "[0]:"` | `InvalidOperationException: Unterminated or invalid quoted string` |
| `[ERROR]: disk full` | `a: "[ERROR]: disk full"` | `InvalidOperationException: Invalid array length: ERROR` |
| `[2026-12-16]: release`, `Note [2]: see below`, `[link](http://x.io)`, `[a]: b`, `[-1]: x` | quoted | `InvalidOperationException` |
| `[1]`, `[]`, `[INFO] started`, `[1] first, [2] second`, `k: v`, `12:30` | quoted | round-trips correctly |

**Where it bites:** as an object field value, a nested object's value, and a list-item object's field. The same `[1]: x` string round-tripped correctly as a root string, an inline-array item, a tabular cell, a list item in an array, and an object key. Only a bracket pair followed by a later colon triggers it; text without that pattern is unaffected.

The cause is the decode side, not the encoder: `ParseArrayHeaderLine` finds `[`, `]` and `:` over the raw line (the B1 description above), so it reads a header inside the quoted value. The published packages behave the same: `[1]: x` and `see [1]: Smith 2020` are silently corrupted identically in 3.3.2, 4.1.1, 4.1.1.1 and the deprecated 1.7.3 (published packages probed 2026-12-16), and `[link](http://x.io)` throws in 3.3.2, 4.1.1 and 4.1.1.1 (1.7.3 round-trips it). **Resolution (2026-12-16):** the owner chose a narrow patch release ahead of 4.4.0. In `ParseArrayHeaderLine`, an unquoted-key line whose first `:` precedes its first `[` is now a key-value line — the rule §6 states, so it is forward-compatible with the phase 2 B1 work. `HeaderShapedStringRoundTripTests` (175 round-trip tests, 69 failing before the fix) covers every position, and `decode/objects#10`–`#13` left the ratchet. Data already decoded and saved with a mangled key is not repaired.

Separately, an unquoted `[]` in a tabular row cell decodes as an empty array in 3.3.2, 4.1.1, 4.1.1.1 and on current `master`. This is gap E1 below (§9.1/§9.3 make it the string `"[]"`), not a new finding. The encoder quotes such strings, so the library's own output is unaffected.

### C. Decoder scope model — [ToonDecoder.cs](src/Toon.DotNet/Decode/ToonDecoder.cs)
`DecodeTabularArray` and `DecodeListArray` iterate `for (int i = 0; i < header.Length; i++)`; `DecodeObject` stops at any depth change; `DecodeValue` has one strict-only "cursor fully consumed" check. The spec is scope-driven (§1.3, §8, §9.4): a scope ends when depth falls or at the first line that isn't a member, and a line that ends a scope belongs to no scope, so §8 decides its fate (an error unless a §14.4 recovery names it). Count-driven iteration is the common cause of C1–C4 and of the special case in D2.

| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| C1 | §14.4(1) | Declared count never truncates a scope in non-strict mode: decode every inline value, item, row, entry; a legacy `[0]` header still reads its items | The list and tabular loops stop at `N`: `a[1]:\n  - 1\n  - 2` → `{"a":[1]}`; `a[0]:\n  - x` → `{"a":[]}` (inline arrays are not truncated) | `d/an#18`,`#24`; `d/at#15` |
| C2 | §9.3, §9.5, §14.1 | Row/entry width checked in both modes (non-strict does *not* recover short rows with `null`). §9.3 row disambiguation: a line with an unquoted colon before the first delimiter, or colon but no delimiter, ends the rows and then falls under §8. Keyed scope: an entry-depth line with no colon errors in both modes | Width check is strict-only and short rows are padded with `null`; extras ignored. `items[2]{a,b}:\n  1,2\n  c: 3,4` takes `c: 3,4` as a row (`{"a":"c: 3","b":4}`). Keyed entry-depth line without colon skipped in non-strict | `d/at#18`,`#19`; `d/ok#15`,`#16`; `d/ve#81`,`#98` |
| C3 | §8, §14.2, §5 | Over-indented lines (under a primitive field, after rows/entries, under a list-item field or inline array), trailing content after a complete root form, a non-`- ` line at item depth, and a bare scalar line inside an array scope all error in **both** modes | Only enforced in strict mode, by the single end-of-document cursor check in `DecodeValue`; non-strict silently drops the remaining lines (`a: 1\n  b: 2` → `{"a":1}`; `[2]: 1,2\njunk: 3` → `[1,2]`) | `d/ie#20`,`#21`,`#22`,`#28`,`#29`,`#30`,`#31`; `d/rf#6`; `d/ve#70` |
| C4 | §14.4(5), §8 | Non-strict depth-jump recovery: a first nested line at depth m > c makes m the content depth; later lines shallower than m (but ≥ c) error. Does not apply after a list-item hyphen line whose field opens no scope | Not implemented: `a:\n    b: 1` → `{"a":{}}` and the rest of the document is lost | `d/ie#24`,`#25`,`#26`,`#27` |
| C5 | §14.3 | Duplicate sibling keys error in strict mode in **every** object position, including a list-item object (first field on the hyphen line vs. later fields, and header-bearing first fields) | Check exists only in `DecodeObject`. `DecodeListArray` writes `objDict[nextKey] = …` unconditionally | `d/ve#32`,`#51` |

### D. List-item (§10) model — decode and encode
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| D1 | §5.2, §10, §12 | *Partly fixed in 4.1.1.3: a bare `-` with nothing nested under it reads as an empty object. `-` followed by spaces was fixed in phase 1 (A6).* A bare `-` (or `-` followed only by spaces) is an empty-object list item, with extra spaces after a hyphen tolerated before any item without joining a key | `- ` is required (`StartsWith("- ")`), so a bare `-` hits the misplaced-scalar error added in phase 4 of the [TOON_V4.md](TOON_V4.md) plan: `items[3]:\n  - first\n  - second\n  -` throws. Extra-space-after-hyphen already works (probe) | `d/an#1`, `d/ws#12` |
| D2 | §10 | *Partly fixed in 4.1.1.3: a nested **object** first field is read at d+2. List-form arrays, and the encoder, are unchanged.* A first field carried on a hyphen line at depth d stands at depth d+1; a scope it opens (nested object, list-form array, tabular rows, keyed entries) has content at **d+2**; the next field at d+1 closes it | Only tabular rows follow the d+2 rule (special-cased at ToonDecoder.cs:496–503 and ToonEncoder.cs:520). A nested-object first field (`- properties:`) decodes wrong; a list-form array first field's items are read/written at d+1. Encoder hard-codes `depth + 1` (ToonEncoder.cs:528,541) | decode: `d/an#2`,`#6`,`#21` — encode: `e/ao#2`,`#4` |
| D3 | §9.5, §10 | A keyed tabular header can be the first field of a list-item object, with entry rows at d+2 | Decoder returns `[{"x":"a: 1"},…]` (reads entry rows as list rows); encoder never emits it (nests instead) | `d/ok#11`; `e/ok#11` |
| D4 | §6, §9.4 | An array of objects (or non-uniform array) as a list item uses list form `- [M]:` with items below; tabular form is unavailable in this position and a keyless fields-bearing header outside the root is an error | `EncodeListItemValue` emits `- [2]{x}:` + rows (ToonEncoder.cs:452–458) — output a 4.4 decoder must reject (B5) | `e/an#11` |

### E. Primitive tokens
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| E1 | §4, §9.1, §9.3 | `[]` decodes as an empty array only in object-field (`k: []`), root, and list-item (`- []`) positions; as an inline element or a tabular/entry-row cell it is the string `"[]"` | `LiteralUtils.ParsePrimitiveToken` maps `"[]"` to an empty array everywhere, including cells and inline elements | `d/ap#15`; `d/ok#8` |
| E2 | §4 | Number tokens: exactly `/^-?(?:0\|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?$/`; `.5`, `1.`, `+1`, `Infinity`, `NaN`, `0x10`, `1_000` and non-ASCII digits are strings. Out-of-range policy must be documented | `int`/`long`/`double.TryParse` with `NumberStyles.Integer/Float` — accepts `.5`, `1.`, `+1` and a leading tab (`a: <TAB>5` → `5`) as numbers; `Infinity` and `NaN` pass `TryParse` and then crash. `1e999`/`-1e999`/`Infinity` throw `JsonReaderException` (wrong type escapes). `99999999999999999999` decodes lossily to `1E+20` (the `G17` double round-trip), where the lexeme could be preserved | `d/nu#10`,`#11`,`#12` + probe |

### F. Encoder quoting and values
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| F1 | §7.2 | Quote **only** where required: leading/trailing SP or HTAB (not NBSP or other Unicode space); controls U+0000–U+001F only (not DEL or C1); `#` only when leading; numeric-like is ASCII digits only | `char.IsWhiteSpace`, `char.IsControl` (includes U+007F–U+009F), `#` anywhere, and the regex's `\d` (matches non-ASCII digits, e.g. `٤٢`) all over-quote | `e/ws#2`; `e/pr#13`; `e/ob#30` |
| F2 | §7.2 | *Done in phase 1.* A **root** primitive string starting with U+FEFF is quoted; the same string as a field value is not | Never quoted (probe) | `e/pr#37` |
| F3 | §3, §13.1 | A string (or key) containing an unpaired surrogate is an error — never emitted or substituted | `"x\uD800y"` and key `"k\uDC00"` encode without error (probe) | none (fixtures can't express it) |
| F4 | §7.3, §9.1 | The empty string is a valid key and is quoted (`"": …`, `""[3]: …`); "no key" is distinct from "empty key" | `FormatHeader`/`FormatKeyedHeader` test `!string.IsNullOrEmpty(key)`, so the empty key vanishes and the line becomes a *root* header | `e/ap#2`,`#3`; `e/at#5` |
| F5 | §2 | Fewest significant digits that round-trip; SHOULD use lowercase `e` with an explicit exponent sign | `1e-7` encodes as `1e-07` (SHOULD deviation). On `netstandard2.0` the code deliberately uses `G17`, which by construction is not the shortest form (it would render `0.1` as `0.10000000000000001`) — a MUST deviation on that target only. **Unverified:** the net10 runner can't exercise that branch; it needs a net48/netstandard2.0 check. Decode side also routes doubles through `G17` | probe |

### G. Encoder forms
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| G1 | §9.1, §9.2 | Empty arrays: `key: []`, root `[]`, and `- [0]:` for an empty inner array (the legacy `key[0]:`/`[0]:` forms MUST NOT be emitted; decoders accept them) | `EncodeArray` emits `key[0]:` / `[0]:` (ToonEncoder.cs:181). This is a **v4.1.0** rule (MUST NOT). In spec 3.1–4.0 `key: []` was a SHOULD and `key[0]:` a permitted MAY (checked against the spec text at v3.1.0, v3.3.2, v4.0.0 and v4.1.0), so the current output is legal v3.3.2 output and a gap only under `V4`. It is therefore not a gap `TOON_V3.md`'s "all 21 fixed" could have covered | `e/an#7`; `e/ao#5`; `e/ap#1`,`#3` |
| G2 | §6 (2.0) | `[#N]` length marker removed; `lengthMarker` option removed | `EncodeOptions.LengthMarker` still exists and still emits `a[#2]: 1,2` (probe); decoder accepts it (B2) | covered by B2 fixtures |
| G3 | §11.1 | Every emitted header declares the document delimiter | List-item first-field array headers are built by hand — `"{encodedKey}[{count}]:"` at ToonEncoder.cs:525,536 — so they omit the delimiter symbol (and the length marker) | `e/dl#6` |

### H. Byte input and output
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| H1 | §4, §14.2 | *Also (found in phase 1): the stream reader removes a byte-order mark before the scanner removes one, so bytes that start with two lose both; spec §12 removes one.* Ill-formed UTF-8 in byte input errors in **both** modes; never U+FFFD (4.2 allowed the substitution in non-strict; 4.4's §14.4 does not) | Strict throws; non-strict uses `Encoding.UTF8` and returns `{"a":"x\uFFFDy"}` (probe) — [ToonStream.cs:328](src/Toon.DotNet/ToonStream.cs) | none (bytes) |
| H2 | §12 | Encoders MUST NOT emit a byte-order mark | `Toon.Encode(obj, Stream)` / `EncodeAsync` default to `Encoding.UTF8` and write `EF BB BF` (probe). `Save()` and `TextWriter` do not | none (bytes) |

### I. Versioning and documentation
| ID | Requirement | Current state |
|---|---|---|
| I1 | `Constants.SpecVersion`, README, package version, and CHANGELOG state what is actually implemented | `Constants.SpecVersion` `"4.1.1"`; README claims 3.3.2 and 4.1.1 (overstated, see Summary); all three packages are `PackageVersion` `4.1.1.3` (assembly `Version` `4.1.1`) |

### J. Observation outside the spec
- **J1 — ✅ Fixed 2026-12-15 (merged to `master` in PR #4; published in 4.1.1.1).** `System.Text.Json` bumped 10.0.12 → 10.0.16 in `Toon.DotNet.csproj`; `dotnet list package --vulnerable --include-transitive` now reports nothing for all five projects, the solution builds on every target framework, and the suite is 809/809. 10.0.16 is the first 10.x outside both advisory ranges (GHSA-jhxf: ≤ 10.0.15; GHSA-mr7c: < 10.0.16); 11.0.0 is also affected, so a move to 11.x would need 11.0.1+. **Scope of the fix:** the packaged nuspec declares `System.Text.Json` only for the `netstandard2.0` asset (net10.0/net11.0 use the runtime's in-box copy), so the bump protects netstandard2.0 consumers and this repo's own build; net10/net11 consumers need a patched runtime: 10.0.16+ on .NET 10 and 11.0.1+ on .NET 11 (11.0.0 is affected by both advisories). Original finding: `Toon.DotNet.csproj` referenced `System.Text.Json` 10.0.12, which `dotnet list package --vulnerable` flags with two High advisories ([GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg), [GHSA-mr7c-36pq-2g89](https://github.com/advisories/GHSA-mr7c-36pq-2g89)). At the time, every build warned NU1903. Unrelated to 4.4, but this is a published NuGet package — worth a separate patch release rather than waiting for the spec work.

- **J2 — ✅ Fixed 2026-12-16 (branch `fix/invariant-culture-number-text`; see the resolution at the end of this entry). Culture-dependent crash on negative integers (found 2026-12-15 by the Phase 0 culture guard; not a spec gap, not in the 127).** `LiteralUtils.TryParseNumber` parses with `InvariantCulture` but re-serializes with a bare `intValue.ToString()` / `longValue.ToString()` ([LiteralUtils.cs](src/Toon.DotNet/Shared/LiteralUtils.cs) lines 93 and 100) before handing the text to `JsonDocument.Parse`. Under a culture whose `NegativeSign` is U+2212 (sv-SE, and by the same mechanism nb-NO, fi-FI and others) the text becomes `−7` and decoding **any negative integer** throws `JsonReaderException` (`a: -7`, `-100` in a tabular row). Verified by probe under sv-SE; the invariant culture and de-DE/fr-FR/tr-TR are unaffected. The line is present in the `Version.3.3.2` and `Version.4.1.1` tags. The existing 809 tests never caught it because they run under an `en-*` culture. The fix is `CultureInfo.InvariantCulture` on both calls; phase 4 replaces this code path wholesale, but the bug is live for current users, so it is a candidate for its own patch ahead of phase 1. Tracked as `gap/culture-sv-SE` in `KnownFailures.txt`; the guard theory covers sv-SE, de-DE, fr-FR and tr-TR. **Resolution:** both calls now pass `CultureInfo.InvariantCulture`. Nine regression tests in `CultureInvariantNumberTests` (sv-SE, nb-NO, fi-FI × decode of every value position, int/long/double edges, and round trip) failed before the fix with `JsonReaderException: '0xE2'` and pass after; nb-NO and fi-FI were confirmed to crash the same way. The ratchet then demanded removal of `gap/culture-sv-SE` (now 7 gap entries). The fix shipped in 4.1.1.1 (CHANGELOG `[4.1.1.1]` → Fixed); the rebuilt `Toon.DotNet.4.1.1.1.nupkg`, installed from a clean local feed into a fresh net10 consumer, decodes negative numbers under sv-SE, and its DLL is byte-identical to the Release build. **Left alone, not verified as bugs:** `TableUtils.cs` falls back to `value.ToString()` for cell types it does not match (current culture), and `ToonExcel.cs` parses text with `DateTime.TryParse(str, null, …)` (current culture). Both are different behaviors from this crash and are untested here.

## Prior-claim reconciliation
Rows in [TOON_V4.md](TOON_V4.md) marked ✅ that the fixtures contradict, so the earlier docs can be corrected when this work lands:

| TOON_V4.md row | Claim | What the fixtures/probes show |
|---|---|---|
| Malformed headers | "already satisfied by prior v3 work" | Only the length-less `key[]:` case was pinned. B1–B5 show a dozen other malformed-header shapes decode successfully |
| Indentation | "one general check catches all three cases" | Strict-only, and the check cannot see root-level indentation (A3) or any non-strict case (C3) |
| Misplaced scalars | "fixed in both modes" | The fix rejects `- `-less lines, which also rejects the legitimate bare `-` marker (D1) |
| Unquoted keys / quoted-token boundary | "already enforced unconditionally" | `"a" : 1` and mid-token quote spans fail (B1) |
| Number grammar | partially open (acknowledged) | Wider than stated: wrong exception type escapes, lossy big integers, leading-tab acceptance (E2) |
| Phase 6 CSV/Excel | "verified clean" | Still believed true, but was verified against output that the fixtures show is non-conformant for tab/pipe and list-item shapes; re-verify after phases 3–5 (phase 7) |

`TOON_V3.md` claims all 21 v3.x gaps fixed; B6 (delimiter-separated field lists) and D2 (rows at depth +2 for a first-field tabular array) are in the v3.0.0 spec text, so that document needs the same fixture re-check. G1 is **not** one of them: it is a v4.1.0 rule (see G1). The generalization of the d+2 rule to every keyed first-field array was not traced to a version. `TOON_V3.md` was not re-read as part of this audit.

## Decisions (settled 2026-12-15)
All six were settled by taking the recommendation in each case. An interactive question to the owner went unanswered, and "settle the 6 decisions" was read as a request to decide; **these are therefore the author's choices, not explicit owner sign-offs, and any can be overturned before its phase starts.** **Update 2026-12-16: the owner has explicitly confirmed decisions 1, 2 and 3; decisions 4, 5 and 6 remain unconfirmed.** Decision 6 has since been carried out (4.1.1.1 is published), so nothing is left to reverse there. Decisions 7 and 8 were added later that day, both confirmed by the owner. Cheapest to reverse of the rest: 5 (version number). Costliest to reverse once started: 1 (decoder structure) and 3 (V3 output). Each entry gives the decision first, then the reasoning.

1. **Decoder structure — DECIDED (CONFIRMED by the owner 2026-12-16): scope-driven rewrite (phase 3), one path at a time.** Rewrite the list, tabular, keyed-tabular and list-item-object decode paths, keeping `ToonScanner`'s output shape, **in that order, one per step, with the whole suite green after each** (the ratchet entries each step fixes are removed in the same change). The legacy shapes of decision 2 that depend on indentation (4 and 5) are built and tested in the step that rewrites their path, against the saved real output. Patching the count-driven loops to satisfy C1–C4 and D1–D3 would stack more special cases like the §10 tabular one already in `DecodeListArray`. What guards the rewrite: 301 of the 404 decode fixtures pass today (encode fixtures cannot catch a decoder error), plus the rest of the suite (1571 tests in all). **Behavior change accepted by the owner:** with `Strict = false` the current decoder stops at the declared count and silently drops the extra items *and the fields that follow them* (probed on 4.1.1.2: `a[1]:` with two items then `b: 9` decodes as `{"a":[1]}`). The new decoder keeps all of it, `LegacyCompatibility` does **not** restore the truncation, and it is listed under "Breaking" in the 4.4 CHANGELOG. Strict mode (the default) errors on such input today and still will.
2. **Reading documents this library wrote earlier — DECIDED (CONFIRMED by the owner 2026-12-16): a new, separate decode option reads five shapes that Toon.DotNet wrote; `LegacyCompatibility` is not extended.** New option `DecodeOptions.AcceptLegacyToonDotNetFormats` (default `false`; name confirmed by the owner 2026-12-16). When `true` the decoder **also accepts exactly these five shapes** and nothing else: (1) comma-delimited field lists under tab/pipe brackets, `items[2|]{sku,qty}:` (B6); (2) `[#N]` length markers, `a[#2]: 1,2` (B2; written with `EncodeOptions.LengthMarker`); (3) a keyless tabular header inside a list item, `- [2]{x,y}:` (D4/B5; §6 allows it only at the root); (4) a list-form array as a list item's first field with its items at depth d+1 instead of d+2 (D2); (5) a tabular array as a list item's first field with its rows at depth d+1 instead of d+2, the shape the deprecated 1.7.x packages wrote (D2) — `4.1.1.2` already fails to read it (`Expected N tabular rows, but found 0`), so this one restores a reading that does not work today. Shapes 1–4 are what the 4.1.1.2 encoder writes and all decode today (probed 2026-12-16 on `master`; earlier 3.x versions were not probed shape by shape). Shape 5 was seen in the output of 1.7.3 (a 25-shape comparison corpus, 2026-12-16). `LegacyCompatibility` keeps only its current meaning (pre-v4 token trimming, misplaced-scalar tolerance) and on its own accepts none of the five. Every other new 4.2–4.4 rejection stays on under either option. *History:* the first version covered shape 1 only, under `LegacyCompatibility`; the owner then widened it to all five under that flag; it moved to a separate option the same day because `LegacyCompatibility` also trims non-breaking and other Unicode spaces from unquoted values (`a: <NBSP>x<NBSP>` decodes as `x`, with no error). 4.1.1.2 quotes such strings, but the 4.4 encoder will not (F1), so a caller who enabled that flag to read old files would have silently lost characters from new ones.

   **Constraints on the implementation:** (a) the new acceptance is gated strictly by `AcceptLegacyToonDotNetFormats`, which is independent of `LegacyCompatibility` and `Strict`. With it off, all five must be errors, as the spec requires (the corpus tests have to prove this, especially for shapes 4 and 5 in non-strict mode). (b) The option may only turn errors into successful decodes: every document the decoder accepts with it off must decode identically with it on (testable at any point: run every successful-decode fixture both ways and compare). (c) Before phase 2, save real output as test fixtures — 4.1.1.2 output for shapes 1–4 and 1.7.2 and 1.7.3 output for shape 5 — so the claim is proven against bytes the library really wrote, not hand-written approximations. (d) **Open design risk, not yet verified:** shapes 4 and 5 are recognized by indentation depth, and it is not yet known that they can be told apart from spec-conformant input without ambiguity. If a shape cannot be accepted within (b) — including where the decoder would accept the same text with a different meaning when the option is off — that shape stays unreadable, is documented as such, and this decision is revisited with the owner; the failing test comes first. (e) Document the option as temporary, to be removed in a later major version, and list each shape under "Breaking" in the 4.4 CHANGELOG (phase 7; but see decision 8, `V3` output depends on the option), with the migration: set `AcceptLegacyToonDotNetFormats = true`, or re-encode from source data with the fixed encoder.
3. **`ToonSpecVersion.V3` output — DECIDED (revised 2026-12-16, CONFIRMED by the owner 2026-12-16): fix empty arrays for `V4` only; `V3` keeps its output; no `V4_4` value.** *Scope of the confirmation:* the owner confirmed "fix empty arrays for V4 only; V3 keeps the `[0]:` output" and that the change lands with the 4.4 work (phase 5, package `4.4.0`), not as an earlier patch release. It does not cover the other decisions. *Revision:* the first version of this decision changed `V3` too, on the premise that `V3`'s `[0]:` "isn't v3.3.2-conformant (3.1 requires `key: []`)". That premise was wrong (Copilot's review of #4, confirmed against the spec text): in spec 3.1–4.0 `key: []` is a SHOULD and `key[0]:` an explicitly permitted MAY; the MUST NOT arrives in v4.1.0. `V3`'s documented purpose is byte-for-byte v3.3.2 output (`Types.cs`), and `[0]:` is legal v3.3.2 output, so `V3` keeps it and the default `V4` emits `key: []`, `[]` and `- [0]:`. This is a default-output change to list under "Breaking" in phase 7; a caller who needs the legacy empty-array bytes must opt into `V3`, which also gates nested field groups, keyed tabular form and the narrower numeric-like quoting, so it is not a pure empty-array switch. `ToonSpecVersion` gains no new member: the 4.2–4.4 encoder differences are quoting and number formatting, which are corrections, not a grammar a caller needs to opt out of. Callers who need the exact 4.1.1.x encoder bytes should pin the 4.1.1.3 package (same encoder output as 4.1.1, without its known decode bugs and advisories).
4. **Out-of-range numeric policy — DECIDED: preserve the lexeme.** A token matching the §4 number grammar always decodes as a JSON number carrying its exact text (so `99999999999999999999` and `1e999` survive intact); this is the lossless-first behavior the spec recommends. The cost lands on the caller, and it is **not uniform** (probed 2026-12-16 on net10.0, `JsonElement` over the preserved text): `GetInt64()` and `GetDecimal()` throw `FormatException` for values that don't fit, but `GetDouble()` does **not** throw. It returns ±Infinity for `1e999` (and `TryGetDouble` returns `true` with it) and silently rounds large integers (`99999999999999999999` → `1E+20`, `9007199254740993` → `9007199254740992`). The README and the `Decode` XML docs must therefore tell callers to check `double.IsFinite` after `GetDouble()`, or to use `GetDecimal()`/`GetRawText()`, and must not promise an exception. Strings and errors were rejected: a silent type change for large values is worse than a documented caller-side range check, and refusing valid documents is worse than both.
5. **Version number — DECIDED: `Toon.DotNet` becomes `4.4.0`, only when the acceptance criteria are met.** The core package tracks the spec version (CHANGELOG: "as of v3.3.2"). `Constants.SpecVersion` and the package version move together at the end of phase 6, not before; until then nothing claims 4.4. CSV/Excel stay on their own semver track unless phase 7 finds a behavior change in them.
6. **`System.Text.Json` advisory (J1) — DECIDED and DONE: a separate patch release (4.1.1.1, published), ahead of the 4.4 work.** It is unrelated to the spec, the package is already published with two High advisories, and bundling it would hold a security fix behind a multi-phase rewrite. Scope is a dependency bump plus a rebuild and the existing 809 tests. Nothing here is published by this document; releasing remains the owner's action. Start by checking which patched `System.Text.Json` version resolves the two GHSA ids.
7. **Phase order — DECIDED (CONFIRMED by the owner 2026-12-16): a decoder rejection ships in the same step as the matching encoder change.** Without this the default decoder would reject output the library still writes between phases 2 and 5, which conflicts with decision 1. Phase 2 is delivered as four steps (2a–2d), phase 3 carries the list-item encoder changes, and the whole suite is green after each step. See [Recommended implementation order](#recommended-implementation-order).
8. **Shapes written under `ToonSpecVersion.V3` — DECIDED (CONFIRMED by the owner 2026-12-16): `V3` keeps the two forms that older readers need.** `V3` keeps comma field lists under tab/pipe brackets (decision 2, shape 1) and a list item's first-field list array with items at d+1 (shape 4). The keyless-header fix (D4: list form inside a list item) applies to `V3` too, and `[#N]` stops being written in every mode (decision 7, step 2d). *Why* (probed 2026-12-16 on 1.7.2, 1.7.3, 3.3.2, 4.1.1, 4.1.1.2 and the 4.1.1.3 code): none of them reads the corrected tab/pipe field list (1.7.x and 3.3.2 return wrong data without an error, 4.1.1.x throws) or the d+2 list array (all throw), while all read the list form of D4. *What the spec says:* 3.0.0–3.3.2 already required the field list to use the bracket's delimiter, so the retained comma form is not v3-conformant either; 3.0.0 removed `[#N]`; 3.3.2 requires list form for D4; the 3.x text states no items depth for a list-array first field, and 4.4.0 §10 requires d+2. **Consequence:** the default 4.4 decoder rejects `V3` output that uses either retained form; reading it needs `AcceptLegacyToonDotNetFormats = true`. So that option cannot be removed while `V3` still writes these forms, which qualifies "temporary" in decision 2; settle that before removing either.

## Open issues needing an owner decision
Found by a consistency review on 2026-12-16. None is decided here.

- **O2 — the rest of what `ToonSpecVersion.V3` means.** Decisions 3 and 8 settle empty arrays, the header and list-item shapes, and `[#N]`. Still open: whether F1, F4, F5 and G3 apply under `V3` (G3 must be settled before phase 3). F2 was applied to `V3` in phase 1, because the decoder removes a leading U+FEFF whichever version wrote it (confirmed by the owner 2026-12-17). Decision 3 calls the 4.2–4.4 quoting and number changes "corrections", which suggests they would; the reasoning of decision 8 would argue against any that an older reader cannot read (not yet probed). `V3` is documented as byte-for-byte v3.3.2 output (`Types.cs`), so that description needs updating either way.
- **O3 — decision 5 (unconfirmed) has two problems.** It moves the version at the end of phase 6, "only when the acceptance criteria are met", but those include documentation agreement that phase 7 delivers. And it keeps CSV/Excel on their own version track, while all three packages have been released in lockstep (4.1.1.1, 4.1.1.2) and both depend on the core.

## Testing plan
Test-first, per the established workflow, but with the fixtures as the oracle:
- **Vendor the fixtures.** Copy `tests/fixtures/**` from spec v4.4.0 into `tests/Toon.DotNet.Tests/Fixtures/spec-4.4.0/` with the upstream MIT notice and a `VERSION` file (both repos are MIT-licensed). Add one xUnit `Theory` per direction, keyed on path+index, applying `options` (`indentSize` → `Indent`, `strict`, `delimiter`) and comparing under the spec's JSON-model equality (ordered keys; `-0 == 0`; strings by unescaped value — a raw-text comparison produced false failures in the first runner).
- **Ratchet, not a skip.** Check in `KnownFailures.txt` seeded with the 127 IDs (123 after 4.1.1.2, 119 after 4.1.1.3). The test run fails if (a) a case outside the list fails, or (b) a case *on* the list now passes — forcing its removal. The list can only shrink, and each phase below ends with a known size.
- **Cover what fixtures can't:** raw-byte decode in both modes (H1), encoder BOM (H2), unpaired surrogates (F3), `1e999`/`Infinity` and in-range `9.99`-style tokens (E2: asserts decision 4, the exact text survives, not just the exception type), exponent form (F5), `[#N]` (G2), and culture-independence of every fixture (guard theory over sv-SE/de-DE/fr-FR/tr-TR). **Not coverable from this test project:** the `netstandard2.0` `G17` branch of F5 (the test project targets net10.0 only); it still needs a net48/netstandard2.0 check in phase 5. A7's culture-sensitive `StartsWith` is covered by fixture `decode/delimiters#24`, not by the culture guard (invariant and current culture give the same wrong answer there).
- **Run the whole suite after every step** (1571 tests on 2026-12-16). Where an old test encoded lenient behavior that an option still offers (`LegacyCompatibility`'s trimming and misplaced-scalar tolerance, or one of the five shapes under `AcceptLegacyToonDotNetFormats`), split it into an explicit legacy variant; where the flag does not restore the behavior (for example the non-strict truncation of decision 1), change the assertion to the new result and list the change under Breaking changes.
- **Legacy-shape corpus (decision 2).** Before phase 2, save real 4.1.1.2 output for legacy shapes 1–4 (tab/pipe comma field lists, `[#N]`, keyless tabular header in a list item, first-field list array at d+1) and 1.7.2 and 1.7.3 output for shape 5 (first-field tabular rows at d+1) under `tests/Toon.DotNet.Tests/Fixtures/legacy-output/`. They must decode correctly with `AcceptLegacyToonDotNetFormats = true` and be rejected with `false` (each rejection assertion lands with the phase that implements the rejection); every successful-decode spec fixture must give the same result with the option on and off (constraint (b)).
- **`V3` round trips (decision 8).** From step 2b, tests that read `V3` output with a tab or pipe table, and from phase 3 those with a list-array first field, must set `AcceptLegacyToonDotNetFormats = true`. Keep one test proving the default decoder rejects each.

## Recommended implementation order
The library must be able to read its own default output after every step (decision 7): a step that makes the decoder reject a shape also changes the encoder that writes it, with the decoder change made first within the step. Fixture counts below are unique cases still failing and sum to 102 after phase 1 (127 at seeding). The labels in `KnownFailures.txt` keep the original phase numbers, so the ten encoder cases moved into phases 2 and 3 are still marked `P5` there (`e/ap#3` falls under both F4 and G1 and is counted once, in phase 5).

### Phase 0 — Harness (no behavior change)
1. ✅ **Done 2026-12-15 (branch `phase0/spec-4.4-fixtures`, since merged).** Fixtures vendored from `toon-format/spec` tag `v4.4.0` (commit `d09c3d3`, MIT licence and `VERSION` alongside); `tests/Toon.DotNet.Tests/SpecConformance/` holds the loader, ratchet and tests. `KnownFailures.txt` has 127 fixture entries (107 decode, 20 encode, each labelled with phase, gap group, section and name) plus 8 gap-test entries (7 after the J2 fix below). Results at the time: **1387 tests pass** = the original 809 + 564 fixture cases + 3 inventory checks + 7 gap tests + 4 culture guards, 0 failures, no library change. Verified, not assumed: with an empty list the harness failed exactly the same 127 ids as the independent throwaway runner; the per-phase counts derived from `map.txt` reproduce 15/57/32/3/20; and the ratchet was mutation-tested in both directions (an unlisted failure goes red; a listed case that passes goes red).
   - **Comparator note:** numbers compare as IEEE doubles (`-0 == 0`), matching the reference implementation the fixtures came from. An exact-decimal comparison flagged three extra cases (`9.99` decoded as `9.9900000000000002`: the same double, different text). That lossy text is a real gap, tracked under E2 by `gap/E2-number-tokens-keep-exact-text`, not double-counted among the fixtures. That test originally covered only out-of-range tokens, so a fix for overflow alone could have removed its ratchet entry while `9.99` stayed lossy (Copilot's review of #5); it now also asserts `9.99`, `3.14` and `0.1`, and records every token's outcome instead of stopping at the first.
   - **Controls sit outside the ratchet** (also from that review): a gap test's positive control used to run *inside* `SpecRatchet.Check`, where a broken control was swallowed as one more expected failure; demonstrated by mutation (a deliberately wrong H1 control left the test green). The controls now run before the ratchet, and the same mutation fails the test.
   - **Side finding:** J2 (above), a culture-dependent crash unrelated to the spec work.
2. ✅ The uncommitted README/csproj edits were committed (PR #4). The six decisions are settled (see above); the `System.Text.Json` bump (decision 6) was published in 4.1.1.1.

### Phase 1 — Line preparation (A1–A7) → 15 fixtures
✅ **Done 2026-12-17 (branch `phase1/line-preparation`).** 17 fixtures came off the list, 119 → 102: the 15, `decode/whitespace#12` (D1, fixed by the trailing-space strip) and `encode/primitives#37` (F2). **F2 moved up from phase 5:** once A1 removes a leading U+FEFF, a root string starting with one must be written quoted or the library misreads its own output (decision 7). The plan had not paired them. `netstandard2.0` had more culture-sensitive comparisons than the one A7 named; all are now ordinal, which also fixes a shipped `4.1.1.3` bug there (a quoted key starting with a combining mark came back with its quotes). Checked by comparing both builds with the released `4.1.1.3` on .NET 8 and .NET 10.

Rewrite the scanner's prep to the §12 order (BOM → CR → trailing spaces → comments → blank), SP/HTAB-only whitespace, tabs-only line, non-strict T+⌊S/n⌋ depth, root-indent rejection, header-span-aware blank-line check, ordinal comparisons throughout.

### Phase 2 — Header grammar (B1–B6), with the B6, D4 and G2 encoder changes → 58 fixtures
Replace the `IndexOf` approach with a single quote-aware tokenizer implementing §5.2 class 4 and the §6 ABNF. Four steps, each green before the next:

| Step | Decoder | Encoder, same step | Legacy shape added to the option | Fixtures |
|---|---|---|---|---|
| 2a | Rules the encoder does not depend on: B1, B3, B4, B2 other than `[#N]`, B5 keyless headers in other positions; remove the non-strict `catch { return null; }` fall-through | — | none | 33 |
| 2b | Field lists split on the header's delimiter (B6); add `DecodeOptions.AcceptLegacyToonDotNetFormats` | `V4` writes field lists with the document delimiter; `V3` unchanged (decision 8) | 1 | 18 (13 decode, 5 encode) |
| 2c | Reject a keyless fields-bearing header in a list item (B5) | List form there, in every mode (D4) | 3 | 3 (2 decode, 1 encode) |
| 2d | Reject `[#N]` | Stop writing it in every mode; mark `EncodeOptions.LengthMarker` `[Obsolete]` (G2) | 2 | 4 |

### Phase 3 — Scope-driven decoder (C1–C5, D1–D3, E1), with the D2, D3 and G3 encoder changes → 32 fixtures
Delivered one path at a time (decision 1): lists, then tabular, then keyed tabular, then list-item objects, each step green before the next. Restructure around "a scope ends at depth ≤ header depth or the first non-member line" with the five §14.4 recoveries as explicit, individually-tested code paths (nothing else may recover). Includes the §10 d+2 model for every first-field scope, bare-`-` empty items, the §9.3 row disambiguation, duplicate-key checks in list-item objects, and `[]` as a string in cells/inline. Under `AcceptLegacyToonDotNetFormats = true`, also accept legacy shapes 4 and 5 of decision 2 (first-field list-array items and tabular rows at d+1), subject to the ambiguity risk recorded there. In the list-item-object step the `V4` encoder moves list-array items to d+2 with the delimiter declared (D2, G3; `V3` stays at d+1, decision 8) and writes a keyed header on the hyphen line (D3), 4 of the 33 fixtures. G3 is here because it concerns the same two headers, and `e/dl#6` passes only once they have both the depth and the delimiter.

### Phase 4 — Number tokens (E2) → 3 fixtures + probes
A hand-written JSON-grammar scanner replacing `TryParse`; documented out-of-range policy (decision 4); no `JsonReaderException` can escape the decoder.

### Phase 5 — Encoder, remaining (F1, F3–F5, G1) → 9 fixtures
Exact §7.2 quoting; surrogate error; distinguish null from `""` keys; `key: []`/`[]`/`- [0]:` (under `V4`; `V3` keeps `key[0]:`/`[0]:`, decision 3); shortest-digits formatting on every TFM.

### Phase 6 — I/O and API (H1, H2, I1)
Throwing UTF-8 decode in both modes; BOM-less default for `Encode(Stream)`/`EncodeAsync` (`new UTF8Encoding(false)` — a visible change for callers who relied on the preamble); `Constants.SpecVersion` → `"4.4"`; package version → `4.4.0`.

### Phase 7 — Integration and docs
Re-verify CSV/Excel round-trips against the new output; update README, CHANGELOG (its "Breaking" list is taken from [Breaking changes](#breaking-changes-planned-for-440)), `TOON_V4.md`'s reconciled rows, and `TOON_V3.md`'s status; update the `ToonSpecVersion.V3` XML docs and README to say which `V3` output needs the legacy option (decision 8); publish.

## Breaking changes (planned for 4.4.0)
Everything below is **planned, not shipped**. The library follows the spec version, so these arrive in a minor version number (`4.4.0`): do not rely on semantic versioning to signal them. This section is the source for the CHANGELOG "Breaking" list (phase 7). Add to it whenever a change is found.

Gaps A5 and D1 are not listed because they only make the decoder accept more. "Way back" means how a caller keeps the old behavior. `Legacy option` = `DecodeOptions.AcceptLegacyToonDotNetFormats = true` (decision 2; not yet built). "None" = re-encode or correct the data, or stay on `4.1.1.3`.

### 1. Input that decodes today and will be rejected
| Gap | What becomes an error | Modes | Way back |
|---|---|---|---|
| A2 | A line holding only NBSP or other non-SP/HTAB white space (was skipped as blank), except as a root primitive | both | None |
| A3 | A first line that is indented | both | None |
| A4 | A tabs-only line | strict | None |
| B1 | A line with `[` before its first colon that is not a valid header (`a[1:`, `a[2:]{x}`) | both | None |
| B2 | Extra text or space in a bracket segment (`foo [2]: x`, `a[2]extra:`); a length too large for `int` | both | None |
| B2 | `[#N]` length markers | both | Legacy option (shape 2) |
| B3 | Malformed field lists (`{a,}`, nameless or space-preceded nested group, unmatched braces); duplicate field names | both; duplicates are last-wins when non-strict | None |
| B4 | Inline content after a tabular or keyed header | both | None |
| B5 | A keyless header outside its allowed positions | both | Legacy option for `- [N]{…}:` only (shape 3) |
| B6 | A comma field list under a tab or pipe bracket | both | Legacy option (shape 1) |
| C2 | A row or entry with too few or too many cells (today non-strict pads with `null` or ignores extras) | non-strict newly | None |
| C3 | Over-indented lines, trailing lines, stray scalar lines (today non-strict silently drops them) | non-strict newly | None, except `LegacyCompatibility`'s existing misplaced-scalar tolerance |
| C5 | Duplicate keys in a list-item object | strict | None |
| D2 | A list item's first-field array with items or rows at depth d+1 | both | Legacy option (shapes 4 and 5; ambiguity risk, decision 2) |
| H1 | Invalid UTF-8 in byte input (today non-strict substitutes U+FFFD) | non-strict newly | None |

### 2. Same input, different result, no error
These are the ones a caller is least likely to notice.

| Gap | Today → planned | Way back |
|---|---|---|
| A1 | A leading U+FEFF is part of the first key on the string path → removed. This includes a root string starting with one that `4.1.1.3` or earlier wrote unquoted | None |
| A2 | NBSP and other Unicode spaces are trimmed or treated as blank → content. A tab after `key:` or after an array header's colon is a value, not nothing (non-strict mode then drops the lines under it until C3) | Partly, by `LegacyCompatibility`'s existing trimming |
| A7 | `netstandard2.0` only: a quoted key starting with a combining mark kept its quotes → unquoted correctly | None (the old result was wrong) |
| A4 | Non-strict ignores tabs when computing depth → tabs count | None |
| A6 | `-` followed only by spaces is an item `""` → an empty object | None |
| C1 | `Strict = false` stops at the declared count and drops the rest **and the fields after it** → everything is kept (decision 1, accepted) | None |
| C4 | Non-strict depth jump yields `{}` and loses what follows → content is kept | None |
| D2, D3 | A nested object or keyed table as a list item's first field is read wrongly → read per spec | None |
| E1 | `[]` in a tabular cell or inline element is an empty array → the string `"[]"` | None |
| E2 | `.5`, `1.`, `+1`, `<TAB>5` are numbers → strings | None |
| E2 | Large numbers lose digits (`99999999999999999999` → `1E+20`) → exact text kept (decision 4, unconfirmed) | None |

### 3. Encoder output changes (bytes)
Affects anyone who compares, hashes or snapshot-tests output, or feeds it to an older decoder. **No release before 4.4 can read the new default form of tab/pipe field lists (B6) or list-array first fields (D2): upgrade readers before writers, or write `V3`.** Decisions 3 and 8 settle what `V3` does for empty arrays, B6, D2, D4 and `[#N]`; the rest is open ([Open issues](#open-issues-needing-an-owner-decision), O2).

| Gap | Change | Way back |
|---|---|---|
| G1 | Empty arrays: `key[0]:` / `[0]:` → `key: []` / `[]` (1.7.x decoders read the new form as the string `"[]"`) | `V3` (decision 3) |
| B6 | Tab/pipe field lists use the document delimiter instead of commas | `V3` (decision 8) |
| D2, D3, G3 | List-item first-field arrays and keyed tables: depth d+2, header on the hyphen line, delimiter declared | `V3` keeps list arrays at d+1 (decision 8); otherwise none |
| D4 | A keyless array of objects in a list item: tabular → list form | None (`V3` changes too, decision 8) |
| F1 | Fewer strings are quoted | None |
| F2 | A root string starting with U+FEFF is quoted, under `V3` too (phase 1) | None |
| F4 | An empty-string key is written as `""` instead of being dropped | None (the old output lost data) |
| F5 | Number text changes (exponent form; shortest digits on `netstandard2.0`) | None |
| H2 | `Encode(Stream)` / `EncodeAsync` no longer write a byte-order mark by default | Pass `Encoding.UTF8` as the `encoding` argument (only the default is planned to change) |

### 4. API and runtime behavior
| Gap | Change | Way back |
|---|---|---|
| E2 | `1e999` / `Infinity` no longer throw `JsonReaderException`: `1e999` becomes a number and `Infinity` a string. `GetDouble()` returns ±Infinity rather than throwing | Check `double.IsFinite` |
| F3 | Encoding an unpaired surrogate throws | None |
| G2 | `EncodeOptions.LengthMarker` is `[Obsolete]` and has no effect (builds that treat warnings as errors will fail) | Remove the setting |
| I1 | `Constants.SpecVersion` changes from `"4.1.1"` to `"4.4"` | None |

Already shipped, not part of 4.4: `4.1.1.1` removed .NET 8 and .NET 9 (see the CHANGELOG).

## Compatibility and risk
- Breaking changes are listed in the section above.
- **Encoder output newly interoperates with other implementations** on tab/pipe, list-item-first-field, and empty-array shapes.
- Keep the existing multi-target matrix: .NET 10/11 and `netstandard2.0` (.NET 8/9 were dropped 2026-12-15) (retain `#if NETSTANDARD2_0` guards; F5 is the one item whose behavior differs by TFM).

## Acceptance criteria
- All 564 vendored fixtures pass and `KnownFailures.txt` is empty.
- Every non-fixture gap above (A2 probe, E2, F3, F5, H1, H2; A7 is covered by fixture `decode/delimiters#24`) has a dedicated passing test.
- The whole non-fixture suite passes, with lenient-behavior assertions handled as the testing plan describes.
- No decoder path can throw anything other than the library's documented error type for malformed *text* input.
- `Constants.SpecVersion` reads `"4.4"`, and README, CHANGELOG and `TOON_V4.md` agree with what the fixtures prove.
- Decisions 1–8 are recorded in this document (done). Decisions 1, 2, 3, 7 and 8 have been explicitly confirmed by the owner (2026-12-16). Decisions 4, 5 and 6 were settled by the author on the owner's behalf and are **not** yet signed off; each must be confirmed or revised by the owner before its phase starts.
- Under `AcceptLegacyToonDotNetFormats = true`, each stored-document shape of decision 2 decodes to the same data as the source it was encoded from (a shape found ambiguous is recorded as an exception, per constraint (d)), and every successful-decode fixture gives the same result with the option on and off (constraint (b)).
