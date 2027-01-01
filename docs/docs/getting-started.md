---
title: Getting started
---

# Getting started

This page is a **cross-library tour**. It installs the Bodu packages, then for each library gives a one-minute orientation, a minimal working sample, and pointers to that library's introduction and getting-started guide. The sections follow the suite's seven topics - each topic heading links to its [topic overview](introduction.md#the-suite-in-seven-topics) page.

If you only need a single library, jump straight to its section below - each one ends with links to its dedicated **Introduction**, **Getting started**, and **Guides** pages.

## Prerequisites

- The **.NET 8 SDK** or later - every runtime package in the solution targets `net8.0` and `net10.0`. (The one exception is the build-time `Bodu.Globalization.Calendar.Build` MSBuild task package, which targets `netstandard2.0` so it loads inside any MSBuild host.)

```bash
dotnet --version
```

## Install

Each package installs independently; install only the ones you need. The packages version together, though: every Stable package ships at 1.4.0, except `Bodu.Text.Toml`, which is ahead at 1.4.1 and runs on the 1.4.0 packages, and every Preview or Experimental package at 0.7.2, so keep your other `Bodu.*` references on matching versions - [Versioning, stability, and support](versioning-and-support.md) explains the two streams. `Bodu.Core` is the common foundation and is pulled in automatically. A few packages layer on other Bodu packages - `Bodu.Financial` on `Bodu.Numerics`, `Bodu.Formats.Excel.Binary` on `Bodu.IO.Compound` and `Bodu.IO.Biff`, `Bodu.IO.Pst` on `Bodu.Collections`, every serializer on `Bodu.Text.Serialization` - and NuGet resolves those transitively too; the [package matrix](package-matrix.md) lists each package's dependencies.

```bash
# Core Foundations
dotnet add package Bodu.Core
dotnet add package Bodu.Collections
dotnet add package Bodu.Collections.Concurrent

# Hashing & Cryptography
dotnet add package Bodu.IO.Hashing
dotnet add package Bodu.Security.Cryptography

# Globalization & Calendars
dotnet add package Bodu.Globalization.Calendar
dotnet add package Bodu.Globalization.Recurrence

# Optional region-specific calendar data packs:
dotnet add package Bodu.Globalization.Calendar.Americas
dotnet add package Bodu.Globalization.Calendar.Europe
dotnet add package Bodu.Globalization.Calendar.AsiaPacific
dotnet add package Bodu.Globalization.Calendar.Africa
dotnet add package Bodu.Globalization.Calendar.MiddleEast

# Text & Serialization
dotnet add package Bodu.Text.Encoding
dotnet add package Bodu.Text.Filtering
dotnet add package Bodu.Text.Formats
dotnet add package Bodu.Text.Toml
dotnet add package Bodu.Text.Bencode
dotnet add package Bodu.Text.Yaml

# Configuration
dotnet add package Bodu.Text.Configuration
dotnet add package Bodu.Extensions.Configuration.Text

# Numerics & Financial
dotnet add package Bodu.Numerics
dotnet add package Bodu.Financial

# Optional companions:
dotnet add package Bodu.Financial.DependencyInjection

# Binary Formats & I/O
dotnet add package Bodu.IO.Compound
dotnet add package Bodu.IO.Biff
dotnet add package Bodu.Formats.Excel.Binary
dotnet add package Bodu.IO.Pst
dotnet add package Bodu.Formats.Outlook.Msg
dotnet add package Bodu.Formats.Outlook.Pst
```

## Core Foundations

The foundation of the suite - see the **[Core Foundations overview](topics/core-foundations.md)** for how every other topic builds on it.

### Bodu.Core

**Bodu.Core** is the foundation package - the calendar value sets (`DayOfWeekSet`, `MonthSet`, `HourSet`, ...), pooled buffers, async coordination primitives, railway outcomes (`Option<T>` / `Result<T>`), and date / numeric / span extensions sitting on a centralized `ThrowHelper`. It is the one package every other Bodu library depends on.

```csharp
using Bodu;

DayOfWeekSet weekdays = DayOfWeekSet.Parse("_MTWTF_");
DayOfWeekSet weekend  = DayOfWeekSet.Parse("S_____S");
DayOfWeekSet allDays  = weekdays | weekend;

bool monday = weekdays.Contains(DayOfWeek.Monday); // true
```

`DayOfWeekSet` is an immutable set of days of the week - compose with the set operators, parse from compact text, and enumerate the selected days in order. `MonthSet`, `DayOfMonthSet`, `HourSet`, `MinuteSet`, and `SecondSet` do the same for the other calendar fields.

→ **[Introduction](core/index.md)** · **[Getting started](core/getting-started.md)** · **[Guides](../guides/core/index.md)**

### Bodu.Collections

**Bodu.Collections** is the specialized collection catalogue (it depends on `Bodu.Core`; the namespaces are unchanged) - fixed-capacity rings, policy-driven caches with TTL expiry, navigable and range-keyed lookups, interval trees, graphs, tries, and probabilistic sketches.

```csharp
using Bodu.Collections.Generic;

var buffer = new CircularBuffer<int>(capacity: 4, allowOverwrite: true);

buffer.Enqueue(1);
buffer.Enqueue(2);
buffer.Enqueue(3);
buffer.Enqueue(4);
buffer.Enqueue(5); // 1 is evicted; buffer holds [2, 3, 4, 5]

int oldest = buffer.Dequeue(); // 2
```

`CircularBuffer<T>` is a fixed-capacity FIFO collection. With `allowOverwrite: true` it silently drops the oldest item when full; with `allowOverwrite: false` it throws instead.

→ **[Introduction](collections/index.md)** · **[Getting started](collections/getting-started.md)** · **[Guides](../guides/core/index.md)**

### Bodu.Collections.Concurrent

**Bodu.Collections.Concurrent** ships the thread-safe members of the catalogue (it depends on `Bodu.Collections`) - the lock-free `ConcurrentCircularBuffer<T>`, which enumerates a snapshot, the lock-free split-ordered `ConcurrentHashSet<T>`, which enumerates weakly consistently (neither throws on concurrent modification), the lock-striped `ConcurrentEvictingDictionary<TKey,TValue>` bounded cache with all six eviction policies, optional TTL, and single-flight `GetOrAdd`, and the read-optimized `ConcurrentLruCache<TKey,TValue>`, whose reads take no lock.

```csharp
using Bodu.Collections.Generic.Concurrent;

var seen = new ConcurrentHashSet<string>(StringComparer.OrdinalIgnoreCase);
string[] correlationIds = ["order-1", "order-2", "ORDER-1"];

Parallel.ForEach(correlationIds, id =>
{
    if (seen.Add(id))   // true only for the first arrival of each id
        Console.WriteLine($"first: {id}");
});
```

Every operation on the set is lock-free: `Add`, `Remove`, and `Contains` never take a lock or wait for another thread. Its enumeration is weakly consistent rather than a snapshot - it sees every element present for the whole walk, may or may not see one added or removed during it, and never throws.

→ **[Introduction](collections-concurrent/index.md)** · **[Getting started](collections-concurrent/getting-started.md)** · **[Guides](../guides/core/concurrent-collections.md)**

### Bodu.Text

The **`Bodu.Text`** namespace - shipped in the `Bodu.Core` package - adds the ergonomic, allocation-aware surface the BCL leaves out on top of `System.Text.Encoding` - byte-order-mark detection, span- and UTF-8-friendly transcoding, preamble handling, and validation. (For binary-to-text codecs such as Base64, reach for `Bodu.Text.Encoding` below.)

```csharp
using Bodu.Text;

byte[] bytes = File.ReadAllBytes("data.txt");

System.Text.Encoding encoding =
    EncodingDetection.TryDetectByPreamble(bytes, out System.Text.Encoding? detected)
        ? detected
        : System.Text.Encoding.UTF8;

string text = encoding.GetStringSkippingPreamble(bytes);

// Going the other way: encode without an intermediate byte[] when the destination is a span.
Span<byte> buffer = stackalloc byte[text.GetUtf8ByteCount()];
int written = text.EncodeUtf8To(buffer);

byte[] withBom = text.ToBytesWithPreamble(System.Text.Encoding.UTF8);
```

`EncodingDetection.TryDetectByPreamble` is non-allocating and recognises the five canonical Unicode BOMs; `GetStringSkippingPreamble` decodes the payload while dropping any leading preamble. Going the other way, `StringEncodingExtensions` sizes and writes UTF-8 (or any encoding) straight into a span or `IBufferWriter<byte>` - `GetUtf8ByteCount` / `EncodeUtf8To` above, plus `TryEncodeUtf8To`, `WriteUtf8To`, the pooled `GetUtf8BytesPooled`, and their `Encoding`-parameterised twins - and `ToBytesWithPreamble` emits the BOM the detector will recognise. The `EncodingExtensions` surface adds the chunked and `Try*` overloads for the hot paths.

→ **[Introduction](text/index.md)** · **[API reference](xref:Bodu.Text)**

## Hashing & Cryptography

One question splits the two packages - *is there an adversary?* - see the **[Hashing & Cryptography overview](topics/hashing-and-cryptography.md)** for the decision rule.

### Bodu.IO.Hashing

**Bodu.IO.Hashing** covers non-cryptographic hashing - fingerprints for hash-table keys, checksums for error detection, and check digits for human-typed identifiers. Every type shares the BCL `Append` / `GetCurrentHash` / `Reset` lifecycle, and nothing here is safe against an adversary who can choose the input.

```csharp
using System.Text;
using Bodu.IO.Hashing;
using Bodu.IO.Hashing.Checksums;

byte[] data = Encoding.UTF8.GetBytes("the quick brown fox");

var crc = new Crc(CrcStandard.CRC32_ISOHDLC);   // not IDisposable: nothing to release
crc.Append(data);
string hex = Convert.ToHexString(crc.GetCurrentHash());
```

Swap `CRC32_ISOHDLC` for any of the 112 named standards in the [CRC catalogue](../guides/io-hashing/crc-catalogue.md), or pick a fingerprint (`Fnv1a64`, `CityHash64`, `MurmurHash3_128`) for hash-table use.

→ **[Introduction](io-hashing/index.md)** · **[Getting started](io-hashing/getting-started.md)** · **[Guides](../guides/io-hashing/index.md)**

### Bodu.Security.Cryptography

**Bodu.Security.Cryptography** provides cryptographic primitives with a formal adversary model - block ciphers, AEAD modes, keyed hashes, and cryptographic digests - all on the standard `SymmetricAlgorithm` / `HashAlgorithm` contracts, so they drop into any code that already speaks .NET cryptography.

```csharp
using System.Security.Cryptography;
using System.Text;
using Bodu.Security.Cryptography;

byte[] data = Encoding.UTF8.GetBytes("the quick brown fox");
byte[] key  = RandomNumberGenerator.GetBytes(16);

using var sip = new SipHash64 { Key = key };
ulong digest = BitConverter.ToUInt64(sip.ComputeHash(data));
```

`SipHash64` derives from `System.Security.Cryptography.HashAlgorithm`, so it drops into any API that expects a standard .NET hash. For block ciphers, AEAD modes, the ASCON family, and the RFC 6962 [`MerkleTree`](../guides/cryptography/merkle-trees.md) with its inclusion and consistency proofs, see the per-library pages below.

→ **[Introduction](cryptography/index.md)** · **[Getting started](cryptography/getting-started.md)** · **[Guides](../guides/cryptography/index.md)**

## Globalization & Calendars

The notable-date runtime plus its companions and regional data packs - see the **[Globalization & Calendars overview](topics/globalization-and-calendars.md)** for how the package family composes.

### Bodu.Globalization.Calendar

**Bodu.Globalization.Calendar** resolves notable dates - public holidays, observances, religious festivals - for a date, range, or year and territory, from rule documents loaded into an immutable resource and queried through `NotableDateService`.

```csharp
using Bodu.Globalization.Calendar;

NotableDateService service = AsiaPacificCalendarData.CreateService("AU");

foreach (NotableDate d in service.Resolve(2026, "AU-NSW"))
    Console.WriteLine($"{d.Date:yyyy-MM-dd}  {d.DisplayName}");
```

For authoring rule documents, territory filtering, the observance-adjustment pipeline, working-day arithmetic, and the regional data packs, see the getting-started page below.

→ **[Introduction](calendar/index.md)** · **[Getting started](calendar/getting-started.md)** · **[Guides](../guides/calendar/index.md)**

### Bodu.Globalization.Recurrence

**Bodu.Globalization.Recurrence** answers *when does this repeat?* in four shapes - RFC 5545 `RRULE`, an `RDATE` / `EXDATE` composed `RecurrenceSet`, Vixie-style `CronExpression`, and the instant-anchored `AnchoredInterval`. It depends only on `Bodu.Core`, so it is a sibling of the calendar engine rather than a dependant, and it is pure in its arguments - no wall clock, no machine time zone.

```csharp
using Bodu.Globalization.Recurrence;

RecurrenceRule rule = RecurrenceRule.Parse("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE,FR");

var start = new DateTime(2026, 1, 5, 9, 0, 0);                      // Monday 5 Jan 2026, 09:00

// Every form answers both directions, with inclusive flags.
DateTime? next     = rule.GetNextOccurrence(start, after: new DateTime(2026, 1, 20));
DateTime? previous = rule.GetPreviousOccurrence(start, before: new DateTime(2026, 1, 20));
// next     = 2026-01-21 09:00 (Wednesday of the second fortnight)
// previous = 2026-01-19 09:00 (Monday)

foreach (DateTime occurrence in rule.GetOccurrences(start, new DateTime(2026, 2, 1), new DateTime(2026, 2, 28)))
    Console.WriteLine(occurrence);                                  // 2, 4, 6, 16, 18, 20 Feb - all 09:00
```

Build rules fluently with `RecurrenceRuleBuilder`, compose exceptions into a `RecurrenceSet`, or swap the grammar for cron - every form carries a defect-naming `TryParse(s, out result, out failureMessage)` overload.

→ **[Introduction](recurrence/index.md)** · **[Getting started](recurrence/getting-started.md)** · **[Guides](../guides/recurrence/index.md)**

## Text & Serialization

Three different jobs that all sound like "text" - see the **[Text & Serialization overview](topics/text-and-serialization.md)** for the codec / document-format / serializer disambiguation.

### Bodu.Text.Encoding

**Bodu.Text.Encoding** is a library of binary-to-text encoders - Base16, Base32, Base64, Base58, and Base85, plus Base45, Base62, and Bech32 - with span- and UTF-8-friendly overloads, `OperationStatus` streaming, and a unified `IBinaryEncoding` interface for runtime-pluggable selection, alongside the percent-encoding and quoted-printable text escapes.

```csharp
using System.Security.Cryptography;
using Bodu.Text.Encoding;

byte[] digest = SHA256.HashData("hello"u8.ToArray());

string hex      = Base16.Encode(digest);                                    // canonical lower case
string hexUpper = Base16.Encode(digest, BaseFormattingOptions.UpperCase);   // RFC 4648 §8 canonical case
string base32   = Base32.Encode(digest);                                    // RFC 4648 §6 (padded)
string base64   = Base64.Encode(digest);                                    // RFC 4648 §4 (padded)
string urlSafe  = Base64.Encode(digest, Base64Variant.UrlSafe);             // RFC 4648 §5 (no padding)
```

Pick the encoding from configuration at runtime via the unified interface:

```csharp
using Bodu.Text.Encoding;

byte[] rawBytes = [0xFB, 0xFF, 0x01];
IBinaryEncoding encoding = BinaryEncodings.Get("base64-urlsafe");
string token = encoding.Encode(rawBytes);
byte[] back  = encoding.Decode(token);
```

For lenient parsing (whitespace, `0x` prefix, missing padding), `OperationStatus` streaming, and per-variant options like MIME line wrapping or Crockford alias decoding, see the getting-started page below.

→ **[Introduction](text-encoding/index.md)** · **[Getting started](text-encoding/getting-started.md)** · **[Guides](../guides/text-encoding/index.md)**

### Bodu.Text.Filtering

**Bodu.Text.Filtering** filters lists of text values through include/exclude pattern sets - glob and regex patterns compiled once into a cost-tiered `TextFilter`, with Ant / MSBuild set semantics or gitignore-style ordered rules, and built-in telemetry reporting what matched and why.

```csharp
using Bodu.Text.Filtering;

var filter = TextFilter.Parse(
[
    "error*",       // include everything starting with "error"
    "{warn,fatal}*",
    "!*debug*",     // '!' flips the pattern to an exclude
]);

string[] lines = ["error: disk full", "warn: retrying", "info: started", "error-debug: trace"];
var kept = filter.FilterToList(lines);       // bulk filtering, source order preserved
var why  = filter.Evaluate("error-debug");   // → Excluded, decided by "!*debug*"
```

→ **[Introduction](text-filtering/index.md)** · **[Getting started](text-filtering/getting-started.md)** · **[Guides](../guides/text-filtering/index.md)**

### Bodu.Text.Formats

**Bodu.Text.Formats** parses and emits self-framing serialization formats - Delimited (CSV / TSV), DotEnv, and Ini - each through a strongly-typed value model and a span- and stream-friendly codec with `Try*` overloads.

```csharp
using Bodu.Text.Ini.Nodes;

IniObject config = IniNode.Parse("""
    ; connection settings
    [database]
    host = localhost
    port = 5432
    """u8);

config["database"].AsObject()["port"].AsValue().Value = "5433";

string text = config.ToString();   // the comment line and the entry order survive
```

The INI tree keeps comment lines and the order of sections and entries, so a `Parse` → mutate → `ToString` cycle preserves the document's shape. It does not keep inline comments or the source's spacing: the writer emits `key=value`, so `host = localhost` comes back as `host=localhost`. The Delimited and DotEnv trees share the same `Parse` / `ToString` (or `ToUtf8Bytes`) shape but carry no comments.

→ **[Introduction](formats/index.md)** · **[Getting started](formats/getting-started.md)** · **[Guides](../guides/formats/index.md)**

### Bodu.Text.Bencode, Bodu.Text.Toml, and Bodu.Text.Yaml (serializers)

**Bodu.Text.Bencode**, **Bodu.Text.Toml**, and **Bodu.Text.Yaml** are three libraries that map your own types to and from a format. They share the `Bodu.Text.Serialization` engine and a `System.Text.Json`-aligned shape, and each ships a serializer, two document object models, and a low-level `Utf8…Reader` / `Utf8…Writer` pair.

```csharp
using Bodu.Text.Toml;

string toml = TomlSerializer.Serialize(new ServerConfig { Host = "localhost", Port = 8080 });
ServerConfig config = TomlSerializer.Deserialize<ServerConfig>(toml);

public sealed class ServerConfig
{
    public string Host { get; set; } = "";
    public int Port { get; set; }
}
```

Swap `Toml` for `Bencode` (and `string` for `byte[]`) for the Bencode equivalent, or for `Yaml` for a YAML document. Bencode (BEP 3) object mapping lives here, not in `Bodu.Text.Formats`.

→ **[Introduction](serialization/index.md)** · **[Bencode](serialization/bencode/index.md)** · **[TOML](serialization/toml/index.md)** · **[YAML](serialization/yaml/index.md)** · **[Guides](../guides/serialization/index.md)**

## Configuration

Layered, EditorConfig-style configuration and its `Microsoft.Extensions.Configuration` bridge - see the **[Configuration overview](topics/configuration.md)** for the full pipeline.

### Bodu.Text.Configuration

**Bodu.Text.Configuration** layers EditorConfig-style configuration. It parses INI / EditorConfig text, resolves a preamble plus glob-anchored sections in source order for a target file path, and projects the result into a flat, colon-delimited `ConfigurationView` with typed accessors.

```csharp
using Bodu.Text.Configuration;

const string source = """
root = true

[*.cs]
format.indent.size = 4

[src/**/*.cs]
format.indent.size = 2
""";

ConfigurationView view = ConfigurationDocument
    .Parse(source)
    .Resolve("src/App/Program.cs");

int indentSize = view.GetInt32("format:indent:size");   // 2 - the last matching section wins
```

`Resolve` walks the document once in source order, layering the preamble and every glob-matching section; the flat `ConfigurationView` then exposes typed accessors - `GetInt32`, `GetBoolean`, `GetEnum<T>`, `GetValue<T>` - plus optional diagnostic collection and byte-faithful round-trip save.

→ **[Introduction](text-configuration/index.md)** · **[Getting started](text-configuration/getting-started.md)** · **[Guides](../guides/text-configuration/index.md)**

### Bodu.Extensions.Configuration.Text

**Bodu.Extensions.Configuration.Text** bridges `Bodu.Text.Configuration` into `Microsoft.Extensions.Configuration`. An `AddTextConfiguration*` builder call layers a Bodu configuration file alongside JSON, INI, XML, and environment-variable sources, with `IOptions<T>` binding and reload-on-change support.

```csharp
using Microsoft.Extensions.Configuration;
using Bodu.Extensions.Configuration.Text;

IConfiguration config = new ConfigurationBuilder()
    .AddTextConfigurationFile("app.editorconfig", optional: true, reloadOnChange: true)
    .Build();

string? indentSize = config["format:indent:size"];
```

`AddTextConfigurationFile` mirrors `AddJsonFile` - the Bodu source layers into the standard provider stack and participates in `IOptions<T>` binding, so existing `Microsoft.Extensions.Configuration` code adopts it with no learning curve.

→ **[Introduction](extensions-configuration-text/index.md)** · **[Getting started](extensions-configuration-text/getting-started.md)** · **[Guides](../guides/extensions-configuration-text/index.md)**

## Numerics & Financial

Exact arithmetic and the monetary primitives built on it - see the **[Numerics & Financial overview](topics/numerics-and-financial.md)** for how `Money` rides on `Fraction<BigInteger>`.

### Bodu.Numerics

**Bodu.Numerics** ships generic-math value types - `Fraction<T>` for exact rational arithmetic, `BigDecimal` for arbitrary-precision decimals, `Complex<T>` for complex numbers over any IEEE 754 type, and `Interval<T>` (with `DiscreteInterval<T>` and `IntervalSet<T>`) for bounded intervals - plus single-pass statistics aggregates such as `RunningStatistics<T>`. The value types implement the generic-math interfaces, so they compose with any generic-math algorithm.

```csharp
using Bodu.Numerics;

Fraction<int> total = Fraction<int>.Create(1, 3) + Fraction<int>.Create(2, 3); // 1/1

Interval<int> range = Interval<int>.Closed(1, 10);
bool containsFive = range.Contains(5); // true
```

Every `Fraction<T>` is GCD-reduced on construction and promotes to `BigInteger` for exact intermediates; `Interval<T>` expresses closed / open / half-open bounds with intersection, union, and adjacency operations.

→ **[Introduction](numerics/index.md)** · **[Getting started](numerics/getting-started.md)** · **[Guides](../guides/numerics/index.md)**

### Bodu.Financial

**Bodu.Financial** provides type-safe monetary primitives: `Money` for runtime-tagged amounts, and `Money<TCurrency>` where the currency is encoded as the type parameter so cross-currency arithmetic fails the build.

```csharp
using Bodu.Financial;
using Bodu.Financial.Currencies;

// Runtime-tagged money - currency carried as a CurrencyCode.
Money price = new Money(125.50m, CurrencyCode.AUD);
Money gst   = price * 0.10m;
Money total = price + gst;             // 138.05 AUD

// Compile-time currency safety - the currency is the type parameter.
Money<AUD> typed = new Money<AUD>(125.50m);
```

Mixing currencies on the typed form is a compile error; on the runtime form it throws. For service registration, the companion **Bodu.Financial.DependencyInjection** package wires currency lookup and monetary services into an `IServiceCollection`:

```csharp
using Bodu.Financial;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddFinancialService();
```

→ **[Introduction](financial/index.md)** · **[Getting started](financial/getting-started.md)** · **[Guides](../guides/financial/index.md)**

## Binary Formats & I/O

Legacy binary container and document formats - a read/edit/author compound-file container with narrower read-only format readers on top; see the **[Binary Formats & I/O overview](topics/binary-formats.md)** for the layered container-vs-format split.

### Bodu.IO.Compound

**Bodu.IO.Compound** reads, edits, and authors the OLE2 / Compound File Binary (CFB) container behind legacy Office documents, exposing the embedded named streams with no application-format knowledge.

```csharp
using Bodu.IO.Compound;

using CompoundFile file = CompoundFile.Open(File.OpenRead("book.xls"));

// Walk the storage hierarchy.
foreach (CompoundEntryInfo info in file.RootStorage.EnumerateEntries())
    Console.WriteLine($"{info.EntryType}: {info.Name} ({info.Length} bytes)");

// Read a named stream's bytes.
CompoundStream workbook = file.RootStorage.OpenStream("Workbook");
byte[] bytes = workbook.ReadAllBytes();
```

Open with `buffered: false` to read sectors on demand for large files; `OpenStream(name)` returns a seekable `CompoundStream` cursor. The BIFF5 and BIFF8 `.xls` reader **Bodu.Formats.Excel.Binary** is built on top of this container reader, decoding the `Workbook` stream's records through **Bodu.IO.Biff**.

→ **[Introduction](io-compound/index.md)** · **[Getting started](io-compound/getting-started.md)** · **[Guides](../guides/io-compound/index.md)**

### Bodu.IO.Biff

**Bodu.IO.Biff** is the record-stream codec beneath the `.xls` reader - a forward-only, allocation-free `ref struct` over a span. It frames every physical record, establishes the version from `BOF` and the code page from `CODEPAGE`, and decodes the structural and cell records through typed accessors. Unknown records are never an error.

```csharp
using Bodu.IO.Biff;
using Bodu.IO.Compound;

using CompoundFile container = CompoundFile.OpenRead("report.xls");
using CompoundStream workbook = container.RootStorage.OpenStream("Workbook");
byte[] bytes = new byte[workbook.Length];
workbook.ReadExactly(bytes);

var reader = new BiffReader(bytes);
while (reader.Read())
    Console.WriteLine($"{reader.RecordType,-14} id=0x{reader.RecordId:X4} length={reader.RecordLength}");
```

`BiffReaderState` resumes framing across buffers, `BiffSstReader` walks the shared string table over its `CONTINUE` records, and `BiffWriter` emits BIFF5 or BIFF8 records. There is no container dependency and no workbook model - that is the next package up.

→ **[Introduction](io-biff/index.md)** · **[Getting started](io-biff/getting-started.md)** · **[Guides](../guides/io-biff/index.md)**

### Bodu.Formats.Excel.Binary

**Bodu.Formats.Excel.Binary** is the read-only workbook reader over those two layers: raw worksheet cell values - strings, numbers, booleans, errors, and a formula cell's cached result - with each sheet's declared used range. No formula evaluation, no styling.

```csharp
using Bodu.Formats.Excel;

using ExcelBinaryWorkbook workbook = ExcelBinaryWorkbook.OpenRead("rates.xls");

foreach (ExcelWorksheetInfo sheet in workbook.Worksheets)
    Console.WriteLine($"{sheet.Index}: {sheet.Name} - {sheet.Dimensions.RowCount} × {sheet.Dimensions.ColumnCount}");
```

`OpenWorksheet(name)` returns a forward-only `ExcelWorksheetReader` for streaming, and `ReadWorksheet(name)` materializes an addressable `ExcelWorksheet` when random access is easier.

→ **[Introduction](excel/index.md)** · **[Getting started](excel/getting-started.md)** · **[Guides](../guides/excel/index.md)**

### Bodu.IO.Pst

**Bodu.IO.Pst** is the container layer for Outlook personal-folders files (Unicode and ANSI) - the node database and the LTP layer over it, with the block encodings decoded and the checksums verified. It exposes wire-typed values, not MAPI semantics, and never writes.

```csharp
using Bodu.IO.Pst;

using PstFile file = PstFile.OpenRead("archive.pst");

PstNode store = file.GetNode(PstNodeId.MessageStore);
foreach (PstPropertyValue value in store.ReadPropertyContext())
    Console.WriteLine($"0x{value.PropertyId:X4} (wire 0x{value.WireType:X4}): {value.RawData.Length} bytes");
```

`EnumerateNodes()` walks the node B-tree, and each `PstNode` offers its raw bytes, its subnodes, and the two LTP views - `ReadPropertyContext()` and `ReadTableContext()`.

→ **[Introduction](io-pst/index.md)** · **[Getting started](io-pst/getting-started.md)** · **[Guides](../guides/io-pst/index.md)**

### Bodu.Formats.Outlook

**Bodu.Formats.Outlook** is the shared MAPI value model; **Bodu.Formats.Outlook.Msg** reads a `.msg` message over `Bodu.IO.Compound`, and **Bodu.Formats.Outlook.Pst** reads a `.pst` mail store over `Bodu.IO.Pst`. Both are read-only. They share the MAPI value model and the `OutlookRecipient` type, and expose similar attachment and body members: the `.msg` reader's attachments are `OutlookAttachment`, the `.pst` reader's `OutlookMailAttachment`, and each message type carries its own `BodyText` / `BodyHtml` / `BodyRtf`.

```csharp
using Bodu.Formats.Outlook;

using var message = OutlookMessage.OpenRead("invoice.msg");

Console.WriteLine(message.Subject);
Console.WriteLine($"{message.SenderName} <{message.SenderEmailAddress}>");

foreach (OutlookRecipient recipient in message.Recipients)
    Console.WriteLine($"{recipient.RecipientType}: {recipient.DisplayName} <{recipient.EmailAddress}>");

foreach (OutlookAttachment attachment in message.Attachments)
    Console.WriteLine($"{attachment.Method}: {attachment.FileName} ({attachment.Size} bytes)");
```

`OutlookMailStore.OpenRead(path)` opens a store instead, giving `RootFolder` and streaming folder and message enumeration; `IsMsgFile` / `IsPstFile` sniff a stream when the format is not known up front.

→ **[Introduction](outlook/index.md)** · **[Getting started](outlook/getting-started.md)** · **[Guides](../guides/outlook/index.md)**

## Where to go next

- **[Introduction](introduction.md)** - what each library is for and how they fit together.
- **Topic overviews:** [Core Foundations](topics/core-foundations.md) · [Hashing & Cryptography](topics/hashing-and-cryptography.md) · [Globalization & Calendars](topics/globalization-and-calendars.md) · [Text & Serialization](topics/text-and-serialization.md) · [Configuration](topics/configuration.md) · [Numerics & Financial](topics/numerics-and-financial.md) · [Binary Formats & I/O](topics/binary-formats.md).
- **Library introductions:** [Bodu.Core](core/index.md) · [Bodu.Collections](collections/index.md) · [Bodu.Collections.Concurrent](collections-concurrent/index.md) · [Bodu.IO.Hashing](io-hashing/index.md) · [Bodu.Security.Cryptography](cryptography/index.md) · [Bodu.Globalization.Calendar](calendar/index.md) · [Bodu.Globalization.Recurrence](recurrence/index.md) · [Bodu.Text.Encoding](text-encoding/index.md) · [Bodu.Text.Filtering](text-filtering/index.md) · [Bodu.Text.Formats](formats/index.md) · [Bodu.Text.Bencode](serialization/bencode/index.md) · [Bodu.Text.Toml](serialization/toml/index.md) · [Bodu.Text.Yaml](serialization/yaml/index.md) · [Bodu.Text.Configuration](text-configuration/index.md) · [Bodu.Extensions.Configuration.Text](extensions-configuration-text/index.md) · [Bodu.Text](text/index.md) · [Bodu.Numerics](numerics/index.md) · [Bodu.Financial](financial/index.md) · [Bodu.IO.Compound](io-compound/index.md) · [Bodu.IO.Biff](io-biff/index.md) · [Bodu.Formats.Excel.Binary](excel/index.md) · [Bodu.IO.Pst](io-pst/index.md) · [Bodu.Formats.Outlook](outlook/index.md).
- **API references:** [Bodu.Collections.Generic](xref:Bodu.Collections.Generic) · [Bodu.IO.Hashing](xref:Bodu.IO.Hashing) · [Bodu.Security.Cryptography](xref:Bodu.Security.Cryptography) · [Bodu.Globalization.Calendar](xref:Bodu.Globalization.Calendar) · [Bodu.Text](xref:Bodu.Text) · [Bodu.Numerics](xref:Bodu.Numerics) · [Bodu.Financial](xref:Bodu.Financial) · [Bodu.IO.Compound](xref:Bodu.IO.Compound) · [Bodu.IO.Biff](xref:Bodu.IO.Biff) · [Bodu.Formats.Excel](xref:Bodu.Formats.Excel) · [Bodu.IO.Pst](xref:Bodu.IO.Pst) · [Bodu.Formats.Outlook](xref:Bodu.Formats.Outlook) · [Bodu.Globalization.Recurrence](xref:Bodu.Globalization.Recurrence).
