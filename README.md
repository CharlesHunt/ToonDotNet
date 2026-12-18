# Toon.DotNet - Toon Spec Version 3.3.2 & 4.1.1
---

[![.NET 11.0](https://img.shields.io/badge/.NET-11.0-blue.svg)![.NET 10.0](https://img.shields.io/badge/.NET-10.0-blue.svg)](https://dotnet.microsoft.com/download)
[![NetStandard2.0](https://img.shields.io/badge/NetStandard2.0-blue.svg)](https://docs.microsoft.com/en-us/dotnet/standard/net-standard)
[![.NET](https://github.com/CharlesHunt/ToonDotNet/actions/workflows/dotnet.yml/badge.svg)](https://github.com/CharlesHunt/ToonDotNet/actions/workflows/dotnet.yml)
[![Nuget](https://img.shields.io/badge/platform-win%20|%20unix%20|%20osx-orange.svg)](https://dotnet.microsoft.com/download)

[![NuGet](https://img.shields.io/nuget/v/Toon.DotNet.svg)](https://www.nuget.org/packages/Toon.DotNet)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Toon.DotNet.svg?label=Downloads&color=green)](https://www.nuget.org/packages/Toon.DotNet)

[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

---
Token-Oriented Object Notation (TOON) Serializer spec V3.3.2 & V4.1.1 — a compact, human-readable serialization format designed for passing structured data to Large Language Models with significantly reduced token usage. TOON shines for uniform arrays of objects and readable nested structures. Optimised for .Net 10.0 plus backwards compatible with earlier versions. RC 1 .Net 11.0 is currently available but will change in step with the upcoming .Net 11 releases.

- Implements [TOON spec v4.1.1](https://github.com/toon-format/spec/releases/tag/v4.1.1) by default (`EncodeOptions.SpecVersion.V4`), with [v3.3.2](https://github.com/toon-format/spec/releases/tag/v3.3.2) available as an explicit opt-in (`.V3`) for byte-for-byte compatibility with v3-only consumers — see [Spec compliance](#spec-compliance)
- Token-efficient alternative to JSON for LLM prompts
- Human-friendly and diff-friendly
- Strongly-typed decode support via System.Text.Json
- Strict validation options and round-trip helpers
- Direct JSON-to-TOON and TOON-to-JSON conversion methods for seamless interoperability.
- Synchronous and **async** file operations for reading and writing TOON and JSON data.
- **Stream support** — encode to and decode from any `Stream`, sync and async, all targets.
- 809 unit tests. 100% passing.
- Examples included. 

---
**Targets:** 
.NET Standard 2.0 - maximum compatibility.
.NET 10 - dependency free.
.NET 11 - RC 1 - dependency free.

---
## License
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

---
## How it works
![TOON logo with step‑by‑step guide](./og.png)
---
## Installation

Install from NuGet:

```
dotnet add package Toon.DotNet
```
---
## Compatibility
- .Net11.0 - RC 1 - dependency free
- .Net10.0 - dependency free
- .Net Standard 2.0 (.NET Framework 4.6.1+, Mono and Unity)

.NET 8 and .NET 9 are no longer built as separate targets now that they are out of support. Projects on those frameworks still install **Toon.DotNet** — NuGet resolves them to the .NET Standard 2.0 build — but that build omits the .NET 10+-only APIs noted below (e.g. `Encode(DataTable, Stream, …)`). **Toon.DotNet.CSV** and **Toon.DotNet.Excel** have no .NET Standard build, so they require .NET 10 or later.

---
## Spec compliance

**This package's version number tracks the [TOON specification](https://github.com/toon-format/spec) version it implements** — see [Versioning](#versioning) below. This is also available programmatically as `ToonFormat.Constants.SpecVersion` (currently `"4.1.1"`), so callers can log or assert which spec baseline they're running against without parsing the NuGet package version.

A full compliance audit against spec v3.0.x–v3.3.2 found 21 gaps (correctness, interop, and spec-purity) — **all 21 are fixed**, bringing the core library into full v3.3.2 conformance. See [`TOON_V3.md`](./TOON_V3.md) for the audit and the fixes.

TOON spec v4.0–v4.1.1 features are implemented and **on by default**: full-line `#` comments, nested field groups in tabular headers, keyed-tabular form for objects, the v4 strict-mode tightenings (indentation, unquoted keys, UTF-8 well-formedness), and the v4 semantic-conflict fixes (token trimming scope, misplaced-scalar rejection). **`EncodeOptions.SpecVersion`** (`V3`/`V4`, **default `V4`**) explicitly gates every encoder behavior that differs between the two spec lines — nested field groups, keyed tabular form, and leading-plus numeric-like string quoting — so callers who need byte-for-byte v3.3.2 output for a v3-only downstream consumer can opt back in with `new EncodeOptions { SpecVersion = ToonSpecVersion.V3 }`. Decoding always understands the full v4 grammar regardless of this option (a v3 document is a strict subset), except for a small number of genuine v3/v4 semantic conflicts (token trimming scope, misplaced-scalar rejection) gated behind **`DecodeOptions.LegacyCompatibility`** for callers who need the old lenient behavior.

One known gap remains at the `4.1.1` baseline: the decoder's number tokenization has not been fully audited against spec §4's normative number grammar, and out-of-range numeric literal handling is unverified. See [`TOON_V4.md`](./TOON_V4.md) for the full gap list and status.

---
## Quick start

```csharp
using ToonFormat;

var data = new {
 users = new[] {
 new { id =1, name = "Alice", role = "admin" },
 new { id =2, name = "Bob", role = "user" }
 }
};

// Encode to TOON
string toon = Toon.Encode(data);
// users[2]{id,name,role}:
//   1,Alice,admin
//   2,Bob,user

// Decode to JsonElement
var json = Toon.Decode(toon);

// Decode to a typed model
var users = Toon.Decode<UserData>(toon);

public class UserData { public User[] Users { get; set; } = Array.Empty<User>(); }
public class User { public int Id { get; set; } public string Name { get; set; } = ""; public string Role { get; set; } = ""; }
```
---
## API overview

#### Basic Serilialization methods
- `Toon.Encode(object value, EncodeOptions? options = null)`
- `Toon.Decode(string input, DecodeOptions? options = null)` → `JsonElement`
- `Toon.Encode(DataTable table, EncodeOptions? options = null)`
- `Toon.Decode<T>(string input, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null)`
#### Stream operations
- `Toon.Encode(object? value, Stream stream, EncodeOptions? options = null, Encoding? encoding = null)`
- `Toon.Decode(Stream stream, DecodeOptions? options = null, Encoding? encoding = null)` → `JsonElement`
- `Toon.Decode<T>(Stream stream, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null, Encoding? encoding = null)` → `T`
- `Toon.EncodeAsync(object? value, Stream stream, EncodeOptions? options = null, Encoding? encoding = null, CancellationToken ct = default)` → `Task`
- `Toon.DecodeAsync(Stream stream, DecodeOptions? options = null, Encoding? encoding = null, CancellationToken ct = default)` → `Task<JsonElement>`
- `Toon.DecodeAsync<T>(Stream stream, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null, Encoding? encoding = null, CancellationToken ct = default)` → `Task<T>`
- `Toon.Encode(DataTable table, Stream stream, EncodeOptions? options = null, Encoding? encoding = null)` *(.NET 10+ / not available on .NET Standard 2.0)*
#### TextWriter / TextReader operations
- `Toon.Encode(object? value, TextWriter writer, EncodeOptions? options = null)`
- `Toon.Decode(TextReader reader, DecodeOptions? options = null)` → `JsonElement`
- `Toon.Decode<T>(TextReader reader, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null)` → `T`
#### Json Conversion methods
- `Toon.FromJson(string jsonString, EncodeOptions? options = null)` - **Efficient JSON-to-TOON conversion**
- `Toon.FromJsonFile(string jsonFilePath, EncodeOptions? options = null)` - **Convert JSON files to TOON**
- `Toon.ToJson(string toonString, DecodeOptions? decodeOptions = null, JsonSerializerOptions? jsonOptions = null)` - **Efficient TOON-to-JSON conversion**
- `Toon.ToJsonFile(string toonFilePath, DecodeOptions? decodeOptions = null, JsonSerializerOptions? jsonOptions = null)` - **Convert TOON files to JSON**
- `Toon.SaveAsJson(string toonString, string jsonFilePath, DecodeOptions? decodeOptions = null, JsonSerializerOptions? jsonOptions = null)` - **Save TOON as JSON file**
#### Validation and Utilities
- `Toon.IsValid(string input, DecodeOptions? options = null)`
- `Toon.RoundTrip(object value, EncodeOptions? encodeOptions = null, DecodeOptions? decodeOptions = null)`
- `Toon.SizeComparisonPercentage<T>(T input, EncodeOptions? encodeOptions = null)`
#### File operations
- `Toon.Save(object? value, string filePath, EncodeOptions? options = null)`
- `Toon.Load<T>(string filePath, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null)`
- `Toon.Load(string filePath, DecodeOptions? options = null)`
#### Async file operations
- `Toon.SaveAsync(object? value, string filePath, EncodeOptions? options = null, CancellationToken ct = default)`
- `Toon.SaveAsync(DataTable table, string filePath, EncodeOptions? options = null, CancellationToken ct = default)` *(.NET 10+ / not available on .NET Standard 2.0)*
- `Toon.LoadAsync(string filePath, DecodeOptions? options = null, CancellationToken ct = default)` → `Task<JsonElement>`
- `Toon.LoadAsync<T>(string filePath, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null, CancellationToken ct = default)` → `Task<T>`
- `Toon.FromJsonFileAsync(string jsonFilePath, EncodeOptions? options = null, CancellationToken ct = default)` → `Task<string>`
- `Toon.ToJsonFileAsync(string toonFilePath, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null, CancellationToken ct = default)` → `Task<string>`
- `Toon.SaveAsJsonAsync(string toonString, string jsonFilePath, DecodeOptions? options = null, JsonSerializerOptions? jsonOptions = null, CancellationToken ct = default)`

---
### Stream operations

All encode and decode methods have `Stream` overloads, suitable for HTTP response bodies, `MemoryStream` pipelines, and any other stream-based scenario. Streams are always **left open** — disposal is the caller's responsibility.

```csharp
// Encode to any writable stream
using var ms = new MemoryStream();
Toon.Encode(data, ms);

// Decode from any readable stream
ms.Position = 0;
JsonElement result = Toon.Decode(ms);

// Strongly-typed decode from stream
ms.Position = 0;
var typed = Toon.Decode<UserData>(ms);

// Async variants (all targets, full CancellationToken support on .NET 10+)
using var responseStream = await httpClient.GetStreamAsync(url);
var result = await Toon.DecodeAsync(responseStream);

using var outStream = File.OpenWrite("output.toon");
await Toon.EncodeAsync(data, outStream);

// Custom encoding (default is UTF-8)
Toon.Encode(data, stream, encoding: Encoding.Unicode);
```

**Notes:**
- Default encoding is **UTF-8** for all stream methods.
- The stream's current position is read from / written to as-is; seek if necessary before calling.
- Compile-time behaviour: on .NET 10+, `EncodeAsync` uses `await using` with `DisposeAsync` for a fully async flush. On .NET Standard 2.0, a sync `Flush` is issued before dispose (the buffer write is tiny and non-blocking in practice).

---
### TextWriter / TextReader operations

`TextWriter` and `TextReader` overloads let you encode and decode directly to and from any text-based abstraction — `StringWriter`, `StreamWriter`, ASP.NET Core's `HttpResponse.Body` writer, and so on. All targets are supported, including .NET Standard 2.0.

```csharp
// Encode to any TextWriter (e.g. StringWriter, StreamWriter)
using var sw = new StringWriter();
Toon.Encode(data, sw);
string toon = sw.ToString();

// Decode from any TextReader (e.g. StringReader, StreamReader)
using var sr = new StringReader(toon);
JsonElement result = Toon.Decode(sr);

// Strongly-typed decode from a TextReader
using var sr2 = new StringReader(toon);
var typed = Toon.Decode<UserData>(sr2);

// DataTable encode direct to a Stream (.NET 10+ only)
using var ms = new MemoryStream();
Toon.Encode(dataTable, ms);
```

**Notes:**
- `Encode(object?, TextWriter, ...)` calls `Flush()` on the writer before returning; the writer itself is left open.
- `Decode(TextReader, ...)` reads the entire reader content via `ReadToEnd()` then delegates to the standard string decode path.
- `Encode(DataTable, Stream, ...)` is only available on .NET 10 and .NET 11 (not .NET Standard 2.0, which is also what .NET 8 and .NET 9 projects resolve to).

---
### Async file operations

Every file operation has a `*Async` counterpart that is safe to use in ASP.NET Core, Blazor, and any other async context. All methods accept an optional `CancellationToken`.

```csharp
// Save and load TOON files asynchronously
await Toon.SaveAsync(data, "output.toon");
JsonElement result = await Toon.LoadAsync("output.toon");
var typed = await Toon.LoadAsync<UserData>("output.toon");

// Save a DataTable to a TOON file asynchronously (.NET 10+)
var table = new DataTable();
table.Columns.Add("id", typeof(int));
table.Columns.Add("name", typeof(string));
table.Rows.Add(1, "Alice");
table.Rows.Add(2, "Bob");
await Toon.SaveAsync(table, "output.toon");

// Convert JSON files to TOON and back, asynchronously
string toon = await Toon.FromJsonFileAsync("data.json");
string json = await Toon.ToJsonFileAsync("data.toon");
await Toon.SaveAsJsonAsync(toon, "output.json");

// With cancellation
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
await Toon.SaveAsync(data, "output.toon", cancellationToken: cts.Token);
```

**Compatibility note:** All async methods compile for .NET Standard 2.0 through .NET 11. On .NET 10+ the `CancellationToken` is forwarded to `File.ReadAllTextAsync` / `File.WriteAllTextAsync`. On .NET Standard 2.0, cancellation is accepted but not observed (the underlying `StreamReader`/`StreamWriter` APIs predate cancellable overloads).

---
### JSON to TOON Conversion

The most efficient way to convert JSON to TOON format:

**Why use `FromJson`?**
- **More efficient**: Parses JSON directly to TOON without intermediate object creation
- **Memory efficient**: Single parse operation with minimal allocations
- **Faster**: Bypasses object serialization/deserialization overhead
- **Flexible**: Works with any valid JSON string or file

---
### TOON to JSON Conversion

The most efficient way to convert TOON format back to JSON:

**Why use `ToJson`?**
- **Efficient**: Direct TOON decoding to JSON string
- **Flexible output**: Control JSON formatting (compact or indented)
- **Interoperability**: Easy integration with systems that require JSON
- **Bidirectional**: Perfect complement to `FromJson` for round-trip conversions

---
### Options

`EncodeOptions`
- `Indent` — spaces per level (default:2)
- `Delimiter` — value delimiter for rows/inline arrays (default: ',')
- `LengthMarker` — obsolete and ignored: TOON spec 2.0 removed the `[#N]` length marker
- `SpecVersion` — `ToonSpecVersion.V4` (default) or `.V3`. Controls nested field groups, keyed tabular form, and leading-plus numeric-like string quoting — see [Spec compliance](#spec-compliance)

`DecodeOptions`
- `Indent` — expected spaces per level (default:2)
- `Strict` — validate lengths/row counts and forbid stray blank lines
- `LegacyCompatibility` — opt back into pre-v4 lenient decoding for token trimming scope and misplaced-scalar tolerance (default: `false`)

---
### Customization example

```csharp
var opts = new EncodeOptions {
 Indent =4,
 Delimiter = '|'
};
var toon = Toon.Encode(data, opts);
```

---
### Size comparison example

```csharp
// original data
var data = new[] {
 new { id =1, name = "Alice", role = "admin" },
 new { id =2, name = "Bob", role = "user" },
 new { id =3, name = "Charlie", role = "user" },
 new { id =4, name = "Dana", role = "admin" },
};

// encode with custom options
var encodeOptions = new EncodeOptions {  Indent = 2, Delimiter = '|' };
var toon = Toon.Encode(data, encodeOptions);
// [4|]{id,name,role}:
//   1|Alice|admin
//   2|Bob|user
//   3|Charlie|user
//   4|Dana|admin

// get size comparison percentage
var pct = Toon.SizeComparisonPercentage(data, encodeOptions);
// ⇒ 48.05 (the TOON output is ~48% of the equivalent JSON size)

```
---
## When to use TOON

- Uniform arrays of objects (tabular data)
- Human-readable prompt payloads for LLMs
- Compact, copy/paste friendly format with stable structure

For deeply nested, highly irregular data, plain JSON may be more compact.

---
## Package Dependencies

Depending on the target framework, the following dependencies are used:

- System.Text.Json (part of .NET)
- Microsoft.SourceLink.GitHub (for source linking in PDBs)
- NetStandard.Library (for .NET Standard 2.0 compatibility)

---
## Samples

See `examples/Toon.DotNet.Example` for a runnable console sample — core encode/decode, `Toon.DotNet.Excel` usage, and the v4-only features (nested field groups, keyed tabular form for objects, `EncodeOptions.SpecVersion`, full-line comments, `DecodeOptions.LegacyCompatibility`, and decoding keyed tabular form to a proper Excel worksheet).

---
## Versioning

As of `3.3.2`, the core **Toon.DotNet** package's version number tracks the [TOON specification](https://github.com/toon-format/spec) version it implements, rather than semantic versioning against its own release history — the current version, `4.1.1`, means "conforms to TOON spec v4.1.1" (with one documented exception — see [Spec compliance](#spec-compliance)). Compatibility-relevant changes are still called out explicitly in each release's notes, since the version number itself doesn't signal API stability the way semver does. The **Toon.DotNet.CSV** and **Toon.DotNet.Excel** integration packages are not implementations of the spec and continue to follow ordinary semantic versioning. See [`CHANGELOG.md`](./CHANGELOG.md) for release notes and the full versioning rationale.

---
## Contributing

Contributions are welcome. See [`CONTRIBUTING.md`](./CONTRIBUTING.md) and [`CODE_OF_CONDUCT.md`](./CODE_OF_CONDUCT.md).

---
## Security

Please see [`SECURITY.md`](./SECURITY.md) for reporting vulnerabilities.

---
## License

MIT License — see [`LICENSE`](./LICENSE).
