# Toon V4.4 Assessment

## Summary
Spec v4.4 (published 2026-10-08) is the end of a short run of decoder-tightening releases — 4.1.2, 4.1.3, 4.2, 4.3, 4.4 landed within a week of each other — on top of the 4.1.1 baseline this library currently claims. The headline change is that **non-strict mode shrinks to exactly five named recoveries (§14.4); everything else now errors in both modes.** Encoders change less: narrower quoting (§7.2), shortest round-trip numbers (§2), no blank lines (§12), and a quoted root string that starts with U+FEFF.

The more important finding is not in the 4.1.2 → 4.4 delta. **Running the spec's own conformance fixtures against this library shows 127 of 564 failing, and 67 of those are baseline (≤ 4.0) cases** — behavior the earlier plans ([TOON_V3.md](TOON_V3.md), [TOON_V4.md](TOON_V4.md)) recorded as done. Those plans audited against prose gap lists drawn from release notes; the fixtures are the first check against the spec's actual examples. So this is a re-baselining exercise as much as a 4.4 upgrade, and the version bump should wait until the baseline is honest.

Everything in this document was established by running code, not by reading it: a throwaway runner executed every `tests/fixtures/**/*.json` case from [toon-format/spec@v4.4.0](https://github.com/toon-format/spec/tree/v4.4.0/tests) through `Toon.Encode`/`Toon.Decode`, and a second probe exercised the things fixtures cannot express (raw bytes, non-JSON inputs, number edge cases). The existing suite is green at baseline: **809/809** on net10.0.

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

Fixture IDs below use `decode/<file>#<index>` and `encode/<file>#<index>` (index is the position in the file's `tests` array, per the fixture README's "key your runner on path and index, never name"). `d/` and `e/` abbreviate the two directories; files are abbreviated `an` arrays-nested, `ap` arrays-primitive, `at` arrays-tabular, `bl` blank-lines, `cm` comments, `dl` delimiters, `ie` indentation-errors, `nu` numbers, `ok` objects-keyed, `ob` objects, `pr` primitives, `rf` root-form, `ve` validation-errors, `ws` whitespace, `ao` arrays-objects.

## Highest-impact findings
Ordered by consequence, not by group:

1. **Silent data corruption: an empty-string key is dropped on encode.** `{"": [1,2,3]}` encodes to `[3]: 1,2,3`, which decodes as a root array. `FormatHeader` tests `!string.IsNullOrEmpty(key)`, conflating "no key" with the empty key (gap F4).
2. **Tab/pipe tabular output is not interoperable.** The encoder always writes comma-separated field lists (`items[2|]{sku,qty,price}:`); the spec splits the field list on the active delimiter. The decoder has the mirror bug, so it cannot read spec-conformant tab/pipe tabular headers at all (`Expected 1 tabular row cells, but found 3`). Round-trips within this library; fails against every other implementation (gap B6).
3. **Wrong depth for arrays/objects as the first field of a list-item object**, in both directions (gap D2), plus a keyed-tabular header on the hyphen line that neither side supports (D3), and an encoder that emits a keyless tabular header inside a list item, which a 4.4 decoder must reject (D4).
4. **The wrong exception escapes the decoder.** `a: 1e999`, `a: -1e999`, and `a: Infinity` throw `JsonReaderException`, not the library's `InvalidOperationException` — the number path parses with `double.TryParse` (which accepts `Infinity`, `1.`, `.5`, `+5`, and leading tabs) and then re-feeds the result to `JsonDocument.Parse` (gap E2).
5. **Non-strict mode is far more lenient than the spec allows.** The decoder is count-driven (`for i < header.Length`), so a declared count truncates a scope, over-indented and trailing lines are silently dropped, malformed headers fall through to key-value (gap groups B/C). This is also the area where fixing it is a behavior change for existing callers.
6. **Encoders emit a BOM and accept lone surrogates.** `Toon.Encode(obj, Stream)` writes `EF BB BF` (§12 forbids it; `Save()` does not). `"x\uD800y"` encodes without error (§3 requires one). (H2, F3)
7. **Empty arrays use a form the spec says MUST NOT be emitted** since 3.1: `items[0]:` instead of `items: []` (gap G1).

## Gap list
Status: ❌ open on every row — nothing here has been fixed yet.

### A. Line preparation, whitespace, indentation — [ToonScanner.cs](src/Toon.DotNet/Decode/ToonScanner.cs)

| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| A1 | §12 | Remove a single leading U+FEFF before anything else (so `\uFEFF# c` is a comment); U+FEFF elsewhere is content | No BOM handling anywhere in `src/` (grep: zero hits). `StreamReader` strips a UTF-8 BOM on the byte path only; the string path keeps it as part of the first key (`{"\uFEFFa":1}`) | `d/ws#11`, `#16`, `#17` |
| A2 | §1.2 | Whitespace is SP and HTAB only; NBSP and every other Unicode space are content; decoders MUST NOT use a host whitespace test | `string.IsNullOrWhiteSpace` / `Trim()` / `TrimStart()` at ToonScanner:137,194, ToonDecoder:208, ToonParser:22,178,668,670. An NBSP-only line is silently blank (probe: `a: 1\n<NBSP>\nb: 2` → `{"a":1,"b":2}`; spec: a scalar line outside root position → error in both modes). `a:<NBSP>` and `a:<TAB>` both decode to `{"a":{}}` rather than the string value (probe), because `valueContent` is tested with `IsNullOrWhiteSpace` | `d/ob#37` + probe |
| A3 | §5, §8 | The document's first line at depth ≥ 1 is over-indented: error in both modes (no recovery applies to the root) | Accepted: `  a: 1` → `{"a":1}`, `  [2]: 1,2` → `[1,2]`, `  hello` → `"hello"` | `d/ie#23`, `d/rf#9`, `#10`, `#12` |
| A4 | §12, §14.4(3) | A tabs-only line is not blank: strict error. Non-strict: depth = T + ⌊S / indentSize⌋ counting every tab and space; a line of only spaces and tabs is blank. A `#` after a tab is not a comment (§5.1) | Tabs-only line is treated as blank in strict mode. Non-strict ignores tabs in depth, so `\t c: 1` mis-parses and `\t#x` errors (`Missing colon after key`) | `d/bl#22`, `d/ie#11`, `d/cm#11` |
| A5 | §12 | A blank line is an error only *inside* a header span — from the first item/row/entry line through the end of that scope. Blank lines between the header and the first item are ignored | `ValidateNoBlankLinesInRange` starts at the header line, so `items[2]:\n\n  - a\n  - b` throws | `d/bl#16`, `#17`, `#18` |
| A6 | §12 | Line-prep order is BOM → CR → **trailing-space strip** → comments → blank detection; so `-` followed only by spaces is the bare empty-object marker | Trailing spaces are stripped later, per token, so `  - ` becomes an item carrying `""` (see D1) | `d/ws#12` (shared with D1) |
| A7 | §1.2 | Syntax characters match as scalar values; a combining mark never hides one | `line.Content.StartsWith(Constants.ListItemPrefix)` ([ToonDecoder.cs:466](src/Toon.DotNet/Decode/ToonDecoder.cs)) is the culture-sensitive string overload: `- <U+0301>w` fails to match `"- "` under ICU. One occurrence found; use `StringComparison.Ordinal` or the char overloads | `d/dl#24` |

### B. Header grammar and line classification — [ToonParser.cs](src/Toon.DotNet/Decode/ToonParser.cs)
`ParseArrayHeaderLine` locates headers with `IndexOf('[')`, `IndexOf(']')`, `IndexOf(':')` over the raw line, with quote handling only for a leading quoted key. The spec classifies lines by scanning for the first *unquoted* `[` and first *unquoted* `:` (§5.2 class 4) where a `"` opens a quoted span anywhere in the line. Most of this group is one root cause: a real quote-aware, single-pass header tokenizer is missing.

| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| B1 | §5.2, §6 | Class 4: a line whose first unquoted `[` precedes its first unquoted `:` MUST be a valid header, else a header syntax error (`a[1:`, `a[2:]{x}`) — strict **and** non-strict (4.4 removed the key-value fall-through). A line whose first colon precedes any `[` is a key-value line (`a: [2]: x`, `a: "[1]: x"`). Quoted-token boundary: a trimmed token starting with `"` must end at its closing quote (`"a" : 1` is key `a`) | `[` is found anywhere on the line, so values containing bracket text parse as headers (`a: [2]: x` → `Expected 2 inline values`). Non-strict swallows header errors via `catch { return null; }`. `ParseQuotedKey` demands the colon immediately after the quote | `d/ob#10`,`#11`,`#12`,`#13`,`#44`,`#49`; `d/rf#11`; `d/ve#16`,`#17`,`#18` |
| B2 | §6 | Bracket segment exactness: nothing between `]` and `{`/`:`; no whitespace between key and `[` (space or tab); `[#N]` length marker rejected (removed in 2.0); a length too large for `int` still forms a header (count unmet) | `foo[1][bar]: 10`, `foo[2]extra: a,b`, `items[2] : 1,2`, `foo [2]: x`, `t<TAB>[1]: x` all decode successfully. `[#2]` is accepted in all four positions. `a[99999999999999999999]: 1` falls through to a key literally named `a[99999999999999999999]` | `d/ve#11`,`#12`,`#28`,`#29`,`#30`,`#65`,`#66`,`#67`,`#72`,`#73`,`#74`,`#75`; `d/ap#16` |
| B3 | §6, §9.3, §14.2 | Field-list grammar: no empty list, empty entry (`{a,}`), nameless nested group (`{a,{b}}`), whitespace before a nested group, unmatched braces; duplicate field names in one list (any nesting level) are an error (non-strict: last-wins); quoted names honor `\"` escapes while matching braces | All of these decode. `FindMatchingCloseBrace` toggles `inQuotes` on every `"` without honoring backslash escapes, so `{"x\"y"}` breaks (`d/at#23`) | `d/ve#35`,`#37`,`#38`,`#39`,`#68`,`#90`,`#91`,`#92`; `d/at#23` |
| B4 | §6, §14.2 | A fields-bearing header (tabular or keyed, root or list-item) carries no inline content; anything but spaces after its colon is an error — a tab counts (§1.2) | `items[2]{a,b}: 1,2` decodes as `{"items":[1,2]}`; `m[1:]{v}: x` and `a[1:]{x}:<TAB>` are accepted | `d/ve#48`,`#60`,`#61`,`#62`,`#63`,`#64` |
| B5 | §6, §14.2 | Keyless headers are valid only at the root (no fields) or as a list item (no fields). `[2]: 1,2` under an object field, as a later depth-0 line, or as a later list-item-object field, and `- [0]{x}:`, are errors in both modes | All accepted — as a key literally named `[2]`, or as an empty array for `- [0]{x}:` | `d/ve#54`–`#59` |
| B6 | §6, §11 | The bracket segment's delimiter symbol also splits the **field list at every nesting level** (`{sku\|qty\|price}`, `customer{name\|country}`); a field list containing a different unquoted delimiter is a header error | *Decode:* field lists are split on comma only, so tab/pipe headers read as one field named `sku\|qty\|price` — the decoder cannot read spec-conformant tab/pipe tabular or keyed output. *Encode:* `FormatFieldList` hard-codes `","` (see highest-impact #2). Quoted field names containing the delimiter (`{"a\|b"\|"c,d"}`) fail with `Unexpected characters after closing quote` | decode: `d/at#10`,`#20`; `d/dl#2`,`#3`,`#10`,`#11`,`#17`,`#21`; `d/ok#3`; `d/ve#10`,`#82`,`#83`,`#84` — encode: `e/at#10`; `e/dl#3`,`#4`,`#13`; `e/ok#4` |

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
| D1 | §5.2, §10, §12 | A bare `-` (or `-` followed only by spaces) is an empty-object list item, with extra spaces after a hyphen tolerated before any item without joining a key | `- ` is required (`StartsWith("- ")`), so a bare `-` hits the misplaced-scalar error added in phase 4 of the [TOON_V4.md](TOON_V4.md) plan: `items[3]:\n  - first\n  - second\n  -` throws. Extra-space-after-hyphen already works (probe) | `d/an#1`, `d/ws#12` |
| D2 | §10 | A first field carried on a hyphen line at depth d stands at depth d+1; a scope it opens (nested object, list-form array, tabular rows, keyed entries) has content at **d+2**; the next field at d+1 closes it | Only tabular rows follow the d+2 rule (special-cased at ToonDecoder.cs:496–503 and ToonEncoder.cs:520). A nested-object first field (`- properties:`) decodes wrong; a list-form array first field's items are read/written at d+1. Encoder hard-codes `depth + 1` (ToonEncoder.cs:528,541) | decode: `d/an#2`,`#6`,`#21` — encode: `e/ao#2`,`#4` |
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
| F2 | §7.2 | A **root** primitive string starting with U+FEFF is quoted; the same string as a field value is not | Never quoted (probe) | `e/pr#37` |
| F3 | §3, §13.1 | A string (or key) containing an unpaired surrogate is an error — never emitted or substituted | `"x\uD800y"` and key `"k\uDC00"` encode without error (probe) | none (fixtures can't express it) |
| F4 | §7.3, §9.1 | The empty string is a valid key and is quoted (`"": …`, `""[3]: …`); "no key" is distinct from "empty key" | `FormatHeader`/`FormatKeyedHeader` test `!string.IsNullOrEmpty(key)`, so the empty key vanishes and the line becomes a *root* header | `e/ap#2`,`#3`; `e/at#5` |
| F5 | §2 | Fewest significant digits that round-trip; SHOULD use lowercase `e` with an explicit exponent sign | `1e-7` encodes as `1e-07` (SHOULD deviation). On `netstandard2.0` the code deliberately uses `G17`, which by construction is not the shortest form (it would render `0.1` as `0.10000000000000001`) — a MUST deviation on that target only. **Unverified:** the net10 runner can't exercise that branch; it needs a net48/netstandard2.0 check. Decode side also routes doubles through `G17` | probe |

### G. Encoder forms
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| G1 | §9.1, §9.2 | Empty arrays: `key: []`, root `[]`, and `- [0]:` for an empty inner array (the legacy `key[0]:`/`[0]:` forms MUST NOT be emitted; decoders accept them) | `EncodeArray` emits `key[0]:` / `[0]:` (ToonEncoder.cs:181). Note this is a **3.1** rule; `TOON_V3.md`'s "all 21 fixed" does not cover it | `e/an#7`; `e/ao#5`; `e/ap#1`,`#3` |
| G2 | §6 (2.0) | `[#N]` length marker removed; `lengthMarker` option removed | `EncodeOptions.LengthMarker` still exists and still emits `a[#2]: 1,2` (probe); decoder accepts it (B2) | covered by B2 fixtures |
| G3 | §11.1 | Every emitted header declares the document delimiter | List-item first-field array headers are built by hand — `"{encodedKey}[{count}]:"` at ToonEncoder.cs:525,536 — so they omit the delimiter symbol (and the length marker) | `e/dl#6` |

### H. Byte input and output
| ID | Spec | Requirement | Current state | Fixtures |
|---|---|---|---|---|
| H1 | §4, §14.2 | Ill-formed UTF-8 in byte input errors in **both** modes; never U+FFFD (4.2 allowed the substitution in non-strict; 4.4's §14.4 does not) | Strict throws; non-strict uses `Encoding.UTF8` and returns `{"a":"x\uFFFDy"}` (probe) — [ToonStream.cs:328](src/Toon.DotNet/ToonStream.cs) | none (bytes) |
| H2 | §12 | Encoders MUST NOT emit a byte-order mark | `Toon.Encode(obj, Stream)` / `EncodeAsync` default to `Encoding.UTF8` and write `EF BB BF` (probe). `Save()` and `TextWriter` do not | none (bytes) |

### I. Versioning and documentation
| ID | Requirement | Current state |
|---|---|---|
| I1 | `Constants.SpecVersion`, README, package version, and CHANGELOG state what is actually implemented | `"4.1.1"` / README claims 4.1.1 / `Toon.DotNet` `4.1.1`. (The README ×3 / csproj ×3 edits that predated this work, incl. the `PackageVersion` 4.1.1.0 → 4.1.1.1 bump, were committed and merged in PR #4.) |

### J. Observation outside the spec
- **J1 — ✅ Fixed 2026-12-15 (merged to `master` in PR #4; NuGet publication of 4.1.1.1 is the owner's step).** `System.Text.Json` bumped 10.0.12 → 10.0.16 in `Toon.DotNet.csproj`; `dotnet list package --vulnerable --include-transitive` now reports nothing for all five projects, the solution builds on every target framework, and the suite is 809/809. 10.0.16 is the first 10.x outside both advisory ranges (GHSA-jhxf: ≤ 10.0.15; GHSA-mr7c: < 10.0.16); 11.0.0 is also affected, so a move to 11.x would need 11.0.1+. **Scope of the fix:** the packaged nuspec declares `System.Text.Json` only for the `netstandard2.0` asset (net10.0/net11.0 use the runtime's in-box copy), so the bump protects netstandard2.0 consumers and this repo's own build; net10/net11 consumers need a patched runtime: 10.0.16+ on .NET 10 and 11.0.1+ on .NET 11 (11.0.0 is affected by both advisories). Original finding: `Toon.DotNet.csproj` referenced `System.Text.Json` 10.0.12, which `dotnet list package --vulnerable` flags with two High advisories ([GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg), [GHSA-mr7c-36pq-2g89](https://github.com/advisories/GHSA-mr7c-36pq-2g89)). Every build currently warns NU1903. Unrelated to 4.4, but this is a published NuGet package — worth a separate patch release rather than waiting for the spec work.

- **J2 — ✅ Fixed 2026-12-16 (branch `fix/invariant-culture-number-text`; see the resolution at the end of this entry). Culture-dependent crash on negative integers (found 2026-12-15 by the Phase 0 culture guard; not a spec gap, not in the 127).** `LiteralUtils.TryParseNumber` parses with `InvariantCulture` but re-serializes with a bare `intValue.ToString()` / `longValue.ToString()` ([LiteralUtils.cs](src/Toon.DotNet/Shared/LiteralUtils.cs) lines 93 and 100) before handing the text to `JsonDocument.Parse`. Under a culture whose `NegativeSign` is U+2212 (sv-SE, and by the same mechanism nb-NO, fi-FI and others) the text becomes `−7` and decoding **any negative integer** throws `JsonReaderException` (`a: -7`, `-100` in a tabular row). Verified by probe under sv-SE; the invariant culture and de-DE/fr-FR/tr-TR are unaffected. The line is present in the `Version.3.3.2` and `Version.4.1.1` tags. The existing 809 tests never caught it because they run under an `en-*` culture. The fix is `CultureInfo.InvariantCulture` on both calls; phase 4 replaces this code path wholesale, but the bug is live for current users, so it is a candidate for its own patch ahead of phase 1. Tracked as `gap/culture-sv-SE` in `KnownFailures.txt`; the guard theory covers sv-SE, de-DE, fr-FR and tr-TR. **Resolution:** both calls now pass `CultureInfo.InvariantCulture`. Nine regression tests in `CultureInvariantNumberTests` (sv-SE, nb-NO, fi-FI × decode of every value position, int/long/double edges, and round trip) failed before the fix with `JsonReaderException: '0xE2'` and pass after; nb-NO and fi-FI were confirmed to crash the same way. The ratchet then demanded removal of `gap/culture-sv-SE` (now 7 gap entries). The fix is folded into the unpublished 4.1.1.1 (CHANGELOG `[4.1.1.1]` → Fixed); the rebuilt `Toon.DotNet.4.1.1.1.nupkg`, installed from a clean local feed into a fresh net10 consumer, decodes negative numbers under sv-SE, and its DLL is byte-identical to the Release build. **Left alone, not verified as bugs:** `TableUtils.cs` falls back to `value.ToString()` for cell types it does not match (current culture), and `ToonExcel.cs` parses text with `DateTime.TryParse(str, null, …)` (current culture). Both are different behaviors from this crash and are untested here.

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

`TOON_V3.md` claims all 21 v3.x gaps fixed; G1 (3.1), B6 and D2 (3.0) originate in v3.x rules, so that document needs the same fixture re-check. It was not re-read as part of this audit.

## Decisions (settled 2026-12-15)
All six were settled by taking the recommendation in each case. An interactive question to the owner went unanswered, and "settle the 6 decisions" was read as a request to decide; **these are therefore the author's choices, not explicit owner sign-offs, and any can be overturned before its phase starts.** Cheapest to reverse: 6 (release timing) and 5 (version number). Costliest to reverse once started: 1 (decoder structure) and 3 (V3 output). Each entry gives the decision first, then the reasoning.

1. **Decoder structure — DECIDED: scope-driven rewrite (phase 3).** Rewrite the list/tabular/keyed/object decode paths (phase 3), keeping `ToonScanner`'s output shape. Patching count-driven loops to satisfy C1–C4, D1–D3 would stack more special cases like the §10 tabular one already at ToonDecoder.cs:496. The 394 passing baseline fixtures plus the 809 existing tests make a rewrite safe to attempt.
2. **Scope of `LegacyCompatibility` — DECIDED: not extended, with one exception.** It keeps its current meaning (pre-v4 token trimming, misplaced-scalar tolerance). The new 4.2–4.4 rejections are *not* gated behind it — that would re-admit malformed input the spec now forbids — and are documented as breaking under default options, as the v4 plan did for strict-mode tightening. **The exception:** this library's own historic tab/pipe output (`items[2|]{sku,qty}:`, verified by probe to decode today) becomes a header error once B6 lands, because a comma field list under a pipe bracket is a §6 violation. Since those are documents *we* emitted, `LegacyCompatibility = true` accepts comma-delimited field lists under tab/pipe brackets, so stored data stays readable.
3. **`ToonSpecVersion.V3` output — DECIDED: fix it for both values; no `V4_4` value.** `V3` currently emits `[0]:` (G1), which isn't v3.3.2-conformant either (3.1 requires `key: []`), so the empty-array form is corrected for `V3` and `V4` alike rather than preserving a bug behind the flag. `ToonSpecVersion` gains no new member: the 4.2–4.4 encoder differences are quoting and number formatting, which are corrections, not a grammar a caller needs to opt out of. Callers who need the exact 4.1.1 bytes should pin the 4.1.1 package.
4. **Out-of-range numeric policy — DECIDED: preserve the lexeme.** A token matching the §4 number grammar always decodes as a JSON number carrying its exact text (so `99999999999999999999` and `1e999` survive intact); this is the lossless-first behavior the spec recommends. The cost lands on the caller: `GetDouble()`/`GetInt64()` throw for values that don't fit, so this policy must be stated in the README and the `Decode` XML docs. Strings and errors were rejected: a silent type change for large values is worse than an explicit overflow at the point of use, and refusing valid documents is worse than both.
5. **Version number — DECIDED: `Toon.DotNet` becomes `4.4.0`, only when the acceptance criteria are met.** The core package tracks the spec version (CHANGELOG: "as of v3.3.2"). `Constants.SpecVersion` and the package version move together at the end of phase 6, not before; until then nothing claims 4.4. CSV/Excel stay on their own semver track unless phase 7 finds a behavior change in them.
6. **`System.Text.Json` advisory (J1) — DECIDED: a separate patch release, ahead of the 4.4 work.** It is unrelated to the spec, the package is already published with two High advisories, and bundling it would hold a security fix behind a multi-phase rewrite. Scope is a dependency bump plus a rebuild and the existing 809 tests. Nothing here is published by this document; releasing remains the owner's action. Start by checking which patched `System.Text.Json` version resolves the two GHSA ids.

## Testing plan
Test-first, per the established workflow, but with the fixtures as the oracle:
- **Vendor the fixtures.** Copy `tests/fixtures/**` from spec v4.4.0 into `tests/Toon.DotNet.Tests/Fixtures/spec-4.4.0/` with the upstream MIT notice and a `VERSION` file (both repos are MIT-licensed). Add one xUnit `Theory` per direction, keyed on path+index, applying `options` (`indentSize` → `Indent`, `strict`, `delimiter`) and comparing under the spec's JSON-model equality (ordered keys; `-0 == 0`; strings by unescaped value — a raw-text comparison produced false failures in the first runner).
- **Ratchet, not a skip.** Check in `KnownFailures.txt` seeded with the 127 IDs. The test run fails if (a) a case outside the list fails, or (b) a case *on* the list now passes — forcing its removal. The list can only shrink, and each phase below ends with a known size.
- **Cover what fixtures can't:** raw-byte decode in both modes (H1), encoder BOM (H2), unpaired surrogates (F3), `1e999`/`Infinity` (E2: asserts decision 4, the lexeme survives, not just the exception type), exponent form (F5), `[#N]` (G2), and culture-independence of every fixture (guard theory over sv-SE/de-DE/fr-FR/tr-TR). **Not coverable from this test project:** the `netstandard2.0` `G17` branch of F5 (the test project targets net10.0 only); it still needs a net48/netstandard2.0 check in phase 5. A7's culture-sensitive `StartsWith` is covered by fixture `decode/delimiters#24`, not by the culture guard (invariant and current culture give the same wrong answer there).
- **Run the existing 809 tests after every step**; where an old test encoded lenient behavior, split it into an explicit `LegacyCompatibility` variant rather than editing the assertion in place (the pattern phases 3–5 of the v4 plan used).

## Recommended implementation order
Decoder before encoder, deliberately: the spec's changelog repeatedly advises upgrading decoders first, and here it also means the library can read every shape it will later emit. Fixture counts below are unique cases and sum to 127 (`e/ap#3` falls under both F4 and G1 and is counted once, in phase 5).

### Phase 0 — Harness (no behavior change)
1. ✅ **Done 2026-12-15 (branch `phase0/spec-4.4-fixtures`, uncommitted at time of writing).** Fixtures vendored from `toon-format/spec` tag `v4.4.0` (commit `d09c3d3`, MIT licence and `VERSION` alongside); `tests/Toon.DotNet.Tests/SpecConformance/` holds the loader, ratchet and tests. `KnownFailures.txt` has 127 fixture entries (107 decode, 20 encode, each labelled with phase, gap group, section and name) plus 8 gap-test entries (7 after the J2 fix below). Results at the time: **1387 tests pass** = the original 809 + 564 fixture cases + 3 inventory checks + 7 gap tests + 4 culture guards, 0 failures, no library change. Verified, not assumed: with an empty list the harness failed exactly the same 127 ids as the independent throwaway runner; the per-phase counts derived from `map.txt` reproduce 15/57/32/3/20; and the ratchet was mutation-tested in both directions (an unlisted failure goes red; a listed case that passes goes red).
   - **Comparator note:** numbers compare as IEEE doubles (`-0 == 0`), matching the reference implementation the fixtures came from. An exact-decimal comparison flagged three extra cases (`9.99` decoded as `9.9900000000000002`: the same double, different text). That lossy text is a real gap, tracked under E2 by `gap/E2-out-of-range-number-keeps-lexeme`, not double-counted among the fixtures.
   - **Side finding:** J2 (above), a culture-dependent crash unrelated to the spec work.
2. ✅ The uncommitted README/csproj edits were committed (PR #4). The six decisions are settled (see above); the `System.Text.Json` bump (decision 6) is merged and awaits NuGet publication as 4.1.1.1.

### Phase 1 — Line preparation (A1–A7) → 15 fixtures
Rewrite the scanner's prep to the §12 order (BOM → CR → trailing spaces → comments → blank), SP/HTAB-only whitespace, tabs-only line, non-strict T+⌊S/n⌋ depth, root-indent rejection, header-span-aware blank-line check, ordinal comparisons throughout.

### Phase 2 — Header grammar (B1–B6, decode half) → 57 fixtures
Replace the `IndexOf` approach with a single quote-aware tokenizer implementing §5.2 class 4 and the §6 ABNF: bracket-segment exactness, field-list grammar (incl. escape-aware brace matching and duplicate detection), no inline content on fields-bearing headers, keyless-header position rules, field lists split on the header's delimiter. Remove the non-strict `catch { return null; }` fall-through.

### Phase 3 — Scope-driven decoder (C1–C5, D1–D3 decode, E1) → 32 fixtures
Restructure around "a scope ends at depth ≤ header depth or the first non-member line" with the five §14.4 recoveries as explicit, individually-tested code paths (nothing else may recover). Includes the §10 d+2 model for every first-field scope, bare-`-` empty items, the §9.3 row disambiguation, duplicate-key checks in list-item objects, and `[]` as a string in cells/inline.

### Phase 4 — Number tokens (E2) → 3 fixtures + probes
A hand-written JSON-grammar scanner replacing `TryParse`; documented out-of-range policy (decision 4); no `JsonReaderException` can escape the decoder.

### Phase 5 — Encoder (D2/D3/D4 encode, B6 encode, F1, F2, F3, F4, F5, G1, G3) → 20 fixtures
Exact §7.2 quoting; root-only BOM quote; surrogate error; distinguish null from `""` keys; field lists on the document delimiter; `key: []`/`[]`/`- [0]:`; list-item first-field forms at d+2 with the delimiter declared; keyed header on the hyphen line; list form (never tabular) for keyless array items; shortest-digits formatting on every TFM.

### Phase 6 — I/O and API (H1, H2, G2, I1)
Throwing UTF-8 decode in both modes; BOM-less default for `Encode(Stream)`/`EncodeAsync` (`new UTF8Encoding(false)` — a visible change for callers who relied on the preamble); `EncodeOptions.LengthMarker` marked `[Obsolete]` and no longer emitting; `Constants.SpecVersion` → `"4.4"`; package version → `4.4.0`.

### Phase 7 — Integration and docs
Re-verify CSV/Excel round-trips against the new output; update README, CHANGELOG (list every default-behavior change under "Breaking"), `TOON_V4.md`'s reconciled rows, and `TOON_V3.md`'s status; publish.

## Compatibility and risk
- **Breaking under default options, no new flag involved:** non-strict decoding no longer tolerates over-indented lines, trailing content, malformed headers, short or long rows, `[#N]`, or invalid UTF-8; strict decoding newly rejects an indented first line, tabs-only lines, and the header shapes in B1–B5. `Encode(Stream)` stops emitting a BOM. Tab/pipe tabular output changes shape (field lists on the document delimiter) — **a byte-level change to emitted documents**, though it is the shape every other implementation reads.
- **Stored documents.** Output this library wrote earlier stays readable except for one shape: comma field lists under a tab/pipe bracket become a header error (see decision 2 for the `LegacyCompatibility` carve-out). The legacy `key[0]:` / `[0]:` empty-array forms keep decoding (§9.1 requires it); only emission changes.
- **Encoder output newly interoperates with other implementations** on tab/pipe, list-item-first-field, and empty-array shapes.
- Keep the existing multi-target matrix: .NET 10/11 and `netstandard2.0` (.NET 8/9 were dropped 2026-12-15) (retain `#if NETSTANDARD2_0` guards; F5 is the one item whose behavior differs by TFM).

## Acceptance criteria
- All 564 vendored fixtures pass and `KnownFailures.txt` is empty.
- Every non-fixture gap above (A2 probe, A7, E2, F3, F5, H1, H2) has a dedicated passing test.
- The existing 809 tests pass, with any lenient-behavior assertions split into explicit variants.
- No decoder path can throw anything other than the library's documented error type for malformed *text* input.
- `Constants.SpecVersion` reads `"4.4"`, and README, CHANGELOG and `TOON_V4.md` agree with what the fixtures prove.
- Decisions 1–6 are recorded in this document (done) and were confirmed or revised by the owner before phase 1 started — they were settled by the author on the owner's behalf, not explicitly signed off.
