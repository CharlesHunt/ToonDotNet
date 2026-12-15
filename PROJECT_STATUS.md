# Project Status

This repository contains ToonFormat for .NET: a compact serializer library for the TOON format, with support for core encoding/decoding plus optional Excel and CSV integrations.

## Current shape
- Solution: ToonFormat.sln
- Core library: src/Toon.DotNet
- Excel integration: src/Toon.DotNet.Excel
- CSV integration: src/Toon.DotNet.CSV
- Tests: tests/Toon.DotNet.Tests
- Samples: examples/Toon.DotNet.Example

## Snapshot
- The package targets .NET Standard 2.0 and modern .NET targets (.NET 10 and .NET 11; .NET 8 and .NET 9 were dropped when they went out of support).
- The public surface is centered on the Toon API and its encode/decode helpers.
- The test project is the main regression safety net for behavior changes.