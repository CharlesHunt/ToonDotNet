# Legacy output corpus

Real output of published `Toon.DotNet` packages, saved for decision 2 of
[TOON_V4_4.md](../../../../TOON_V4_4.md). **Do not edit or regenerate it to make a test pass:**
its value is that the library really wrote these bytes.

`corpus.json` holds one record per line:

| Field | Meaning |
|---|---|
| `name` | `<case>__<encoder options>`, with `__4.1` or `__1.7` added where the two families wrote different text |
| `writers` | The package versions that wrote exactly this text |
| `shapes` | Which of the five shapes of decision 2 the text contains |
| `input` | The data that was encoded |
| `toon` | The encoder's output (line breaks as `\n`) |

## Shapes

1. A comma field list under a tab or pipe bracket.
2. A `[#N]` length marker.
3. A keyless tabular header inside a list item (4.1.x only).
4. A list-form array as a list item's first field, items at depth d+1.
5. A tabular array as a list item's first field, rows at depth d+1 (1.7.x only).

## How it was made (2026-12-16)

Each case was encoded from the NuGet packages 1.7.2, 1.7.3, 4.1.1.2 and 4.1.1.3 (net10.0) with
these options: default, tab, pipe, `LengthMarker = '#'`, marker with pipe, and on 4.1.x also
`SpecVersion = V3` with each delimiter. A record was kept only if its text contains the shape
the case was written for. 4.1.1.2 and 4.1.1.3 wrote identical text, as did 1.7.2 and 1.7.3.

**Left out:** the `marker-list-and-nested` case as written by 1.7.x. That line drops a nested
array of arrays while encoding, so its output does not hold the input.

## What the decoder does with it today

Shapes 1 and 3 are rejected by default and decode to `input` with
`DecodeOptions.AcceptLegacyToonDotNetFormats = true`. Shapes 2 and 4 still decode by default. Shape 5
does not decode. `LegacyOutputCorpusTests` pins all three, and each step of the phase order
(decision 7) moves the shape it covers to the first group.
