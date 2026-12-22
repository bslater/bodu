# TOML libraries for .NET compared with `Bodu.Text.Toml`

**Date:** 2026-12-22.
**Question:** where does `Bodu.Text.Toml` have fewer features than other TOML readers and writers, and where is it
slower?

## The answer

- **Slower at one repeated task: writing a document.** Writing a `TomlNode` tree takes Bodu about twice as long as Tomlyn
  or CsToml. The cause is known. In a trial of the fix, described under [Speed](#speed), Bodu wrote the larger
  documents faster than both.
- **Slower on the first call** in a new process, by about 15 to 30 ms against Tomlyn and CsToml.
- **Faster at the rest.** Reading objects, writing objects, reading documents and reading tokens are quicker than in the
  other libraries, usually by several times and with less memory. Only CsToml comes close: it takes about twice as long
  for objects, and is level with Bodu at reading documents made mostly of strings.
- **Fewer features, mostly around editing and tooling.** Comments are lost when a file is read, changed and written
  back; there is no source generator for trimmed or NativeAOT applications; the layout of the output cannot be chosen;
  and `TomlNode.Parse` cannot read TOML 1.1. The full list is under [Where Bodu is behind](#where-bodu-is-behind).
- **Level with the best on correctness.** Bodu and CsToml are the only two that pass the whole toml-test corpus for both
  versions of the language.

## The libraries

The five most downloaded TOML parsers on NuGet, from its search results for "toml" on the date above, plus CsToml, which
has fewer downloads but is the only other one built for speed over UTF-8. Two packages with more downloads than CsToml
are left out because they adapt a parser to `Microsoft.Extensions.Configuration` and are not one themselves:
Alexinea.Extensions.Configuration.Toml and Tomlyn.Extensions.Configuration.

| Library | Version | Downloads | Released | Frameworks |
|---|---|---:|---|---|
| Tomlyn (with Tomlyn.Signed) | 2.11.6 | 34,951,547 | 2026-12-19 | net10.0, net8.0, netstandard2.0 |
| Nett | 0.15.0 | 9,130,832 | 2020-03-02 | net40, netstandard2.0 |
| Tomlet (Samboy063.Tomlet) | 7.0.0 | 695,573 | 2026-12-21 | net11.0, net10.0, net35, netstandard2.0 |
| Tommy | 3.1.2 | 202,099 | 2022-01-11 | net35, netstandard2.0 |
| Carbon.Toml | 0.36.0 | 105,256 | 2026-10-08 | net11.0 |
| CsToml | 1.8.6 | 41,791 | 2026-08-15 | net10.0, net9.0, net8.0 |
| **Bodu.Text.Toml** | this tree | 3,548 | 2026-12-04 (1.4.0) | net10.0, net8.0 |

Carbon.Toml 0.36.0 targets only .NET 11, so the .NET 10 runs use 0.35.1 and the .NET 8 runs 0.34.0. It reads tables,
basic strings and arrays of them, and turns every other scalar into a string, so it appears in one benchmark and in none
of the tables below.

## Performance

### What was measured

- **Deserialize and serialize:** UTF-8 bytes to a class, and a class to UTF-8 bytes in a reused buffer. A library that
  takes or returns only strings pays for the conversion, because a program reading a file does too.
- **Parse and write a document:** the same through each library's own document model.
- **Small, Medium, Large:** a service catalog of 2, 100 and 2,000 `[[service]]` tables with nested tables, dates,
  numbers, string arrays and inline tables (1.2 KB, 51 KB and 1.0 MB). **LockFile** is a Cargo-style lock file of 300
  packages (73 KB).
- **Options:** each library's defaults, except that CsToml writes `[header]` tables (`TableStyle.Header`) so that its
  output has the shape of the others'. Passing Tomlyn a shared options instance made no difference.
- **Checks:** setup verifies that every mapper reads the same values and that what it writes reads back equal, and that
  every document model's output does. Tommy's does not, because it writes whole floats as integers, so its row in the
  writing table is for a document that has lost those types.
- **Machine:** 4 virtual CPUs of an Intel Xeon at 2.10 GHz, 15 GB, Linux, BenchmarkDotNet 0.15.8.
- **Passes:** each .NET 10 number is the median of separate passes run in different orders: three for the object tables
  and the first call, two for the rest. The one exception is Bodu's document writing through `TomlSerializer`, which has
  one. This is a shared virtual machine, and rows in the object tables moved by up to a factor of two between passes, so
  the ratios are approximate. Which library was faster never changed from one pass to another, wherever the text below
  names one as faster.

In every table the figure in brackets is the time relative to the first Bodu row. More than 1x means slower than Bodu.

### UTF-8 bytes to objects

| | Small | Medium | Large | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** | 4.90 us | 187 us | 3.74 ms | 109 KB |
| Tomlyn, reflection | 206 us (42x) | 1.74 ms (9.3x) | 28.8 ms (7.7x) | 369 KB |
| Tomlyn, generated | 48.6 us (9.9x) | 1.29 ms (6.9x) | 27.3 ms (7.3x) | 285 KB |
| Nett | 145 us (30x) | 11.0 ms (59x) | 404 ms (108x) | 10.2 MB |
| Tomlet | 80.3 us (16x) | 3.14 ms (17x) | 53.9 ms (14x) | 3.1 MB |
| CsToml, generated | 9.09 us (1.86x) | 334 us (1.79x) | 7.41 ms (2.0x) | 391 KB |

Tommy has no object mapper. Carbon.Toml has none either.

### Objects to UTF-8 bytes

| | Small | Medium | Large | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** | 2.15 us | 86.4 us | 1.83 ms | 0 B |
| Tomlyn, reflection | 155 us (72x) | 399 us (4.6x) | 6.93 ms (3.8x) | 271 KB |
| Tomlyn, generated | 5.63 us (2.6x) | 249 us (2.9x) | 5.06 ms (2.8x) | 234 KB |
| Nett | 78.2 us (36x) | 3.17 ms (37x) | 72.3 ms (39x) | 2.9 MB |
| Tomlet | 359 us (167x) | 14.5 ms (168x) | 351 ms (192x) | 7.2 MB |
| CsToml, generated | 4.68 us (2.2x) | 197 us (2.3x) | 5.72 ms (3.1x) | 24 B |

### Reading a document

| | Small | Medium | Large | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|---:|
| **Bodu** `TomlNode` | 6.30 us | 231 us | 4.54 ms | 249 us | 256 KB |
| **Bodu** `TomlDocument` | 2.47 us (0.39x) | 95.1 us (0.41x) | 1.96 ms (0.43x) | 87.3 us (0.35x) | 88 B |
| Tomlyn `TomlTable` | 44.6 us (7.1x) | 1.36 ms (5.9x) | 25.3 ms (5.6x) | 1.30 ms (5.2x) | 370 KB |
| Tomlyn syntax tree | 73.6 us (12x) | 2.76 ms (12x) | 66.9 ms (15x) | 2.69 ms (11x) | 3.3 MB |
| Nett `TomlTable` | 105 us (17x) | 5.56 ms (24x) | 304 ms (67x) | 5.65 ms (23x) | 8.3 MB |
| Tomlet `TomlDocument` | 31.7 us (5.0x) | 2.32 ms (10x) | 40.0 ms (8.8x) | 1.70 ms (6.8x) | 2.7 MB |
| Tommy `TomlTable` | 22.8 us (3.6x) | 908 us (3.9x) | 18.3 ms (4.0x) | 846 us (3.4x) | 1.3 MB |
| CsToml `TomlDocument` | 7.39 us (1.17x) | 286 us (1.24x) | 5.38 ms (1.19x) | 253 us (1.01x) | 350 KB |

`TomlDocument` is the fastest here partly because it does less: it checks the whole document but decodes a value only
when it is asked for, from pooled memory. The others, `TomlNode` included, build every value. Compare them with
`TomlNode`.

### Writing a document

| | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** `TomlNode` | 7.00 us | 261 us | 374 us | 212 KB |
| **Bodu** `TomlNode`, through `TomlSerializer` | 6.37 us (0.91x) | 261 us (1.00x) | 361 us (0.97x) | 210 KB |
| Tomlyn `TomlTable` | 5.35 us (0.76x) | 147 us (0.56x) | 191 us (0.51x) | 99.7 KB |
| Nett `TomlTable` | 15.5 us (2.2x) | 756 us (2.9x) | 1.09 ms (2.9x) | 1.2 MB |
| Tomlet `TomlDocument` | 16.3 us (2.3x) | 1.20 ms (4.6x) | 1.36 ms (3.6x) | 1.8 MB |
| Tommy `TomlTable` | 16.4 us (2.3x) | 931 us (3.6x) | 1.83 ms (4.9x) | 1.8 MB |
| CsToml `TomlDocument` | 3.63 us (0.52x) | 147 us (0.56x) | 128 us (0.34x) | 0 B |

This is the one repeated task at which Bodu is slower. See [Speed](#speed) for the cause.

### Tables of plain strings

| | Time | Allocated |
|---|---:|---:|
| **Bodu** `TomlNode` | 82.9 us | 98.7 KB |
| Tomlyn `TomlTable` | 388 us (4.7x) | 139 KB |
| Nett `TomlTable` | 1.90 ms (23x) | 2.6 MB |
| Tomlet `TomlDocument` | 355 us (4.3x) | 841 KB |
| Tommy `TomlTable` | 200 us (2.4x) | 439 KB |
| Carbon.Toml `JsonObject` | 101 us (1.22x) | 163 KB |
| CsToml `TomlDocument` | 75.7 us (0.91x) | 124 KB |

100 tables of basic strings and string arrays, the one shape Carbon.Toml reads correctly. Bodu and CsToml are level.

### Reading tokens

| | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** `Utf8TomlReader` | 1.73 us | 74.9 us | 65.5 us | 0 B |
| Tomlyn `TomlParser` | 37.8 us (22x) | 989 us (13x) | 1.09 ms (17x) | 17.4 KB |

Only Bodu and Tomlyn have a public token reader. Tomlyn's works on a string, whose decoding is part of its time.

### The first call in a process

| | Time | Allocated |
|---|---:|---:|
| **Bodu** | 87.1 ms | 2.7 KB |
| Tomlyn, reflection | 72.3 ms (0.83x) | 119 KB |
| Tomlyn, generated | 65.6 ms (0.75x) | 13.0 KB |
| Nett | 130 ms (1.49x) | 334 KB |
| Tomlet | 93.2 ms (1.07x) | 148 KB |
| CsToml, generated | 57.7 ms (0.66x) | 10.7 KB |

Reading the Small document as the first thing a new process does, over 20 processes in each pass. CsToml and Tomlyn
were ahead of Bodu in all three. Bodu builds its member accessors from expression trees, which are compiled on first
use; the generated mappers have none to compile.

### .NET 8

The Medium document again on .NET 8, one pass.

**UTF-8 bytes to objects**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** | 219 us | 109 KB |
| Tomlyn, reflection | 1.91 ms (8.7x) | 368 KB |
| Tomlyn, generated | 1.66 ms (7.6x) | 285 KB |
| Nett | 9.35 ms (43x) | 12.6 MB |
| Tomlet | 2.97 ms (14x) | 3.3 MB |
| CsToml, generated | 401 us (1.83x) | 391 KB |

**Objects to UTF-8 bytes**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** | 103 us | 0 B |
| Tomlyn, reflection | 440 us (4.3x) | 271 KB |
| Tomlyn, generated | 262 us (2.5x) | 234 KB |
| Nett | 4.11 ms (40x) | 3.1 MB |
| Tomlet | 17.5 ms (171x) | 7.5 MB |
| CsToml, generated | 244 us (2.4x) | 24 B |

**Reading a document**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** `TomlNode` | 251 us | 256 KB |
| **Bodu** `TomlDocument` | 116 us (0.46x) | 88 B |
| Tomlyn `TomlTable` | 1.51 ms (6.0x) | 370 KB |
| Tomlyn syntax tree | 2.86 ms (11x) | 3.3 MB |
| Nett `TomlTable` | 6.01 ms (24x) | 10.5 MB |
| Tomlet `TomlDocument` | 1.62 ms (6.5x) | 2.9 MB |
| Tommy `TomlTable` | 936 us (3.7x) | 1.3 MB |
| CsToml `TomlDocument` | 321 us (1.28x) | 350 KB |

**Writing a document**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** `TomlNode` | 319 us | 212 KB |
| **Bodu** `TomlNode`, through `TomlSerializer` | 330 us (1.04x) | 210 KB |
| Tomlyn `TomlTable` | 168 us (0.53x) | 99.7 KB |
| Nett `TomlTable` | 673 us (2.1x) | 1.2 MB |
| Tomlet `TomlDocument` | 1.64 ms (5.1x) | 2.1 MB |
| Tommy `TomlTable` | 947 us (3.0x) | 1.8 MB |
| CsToml `TomlDocument` | 217 us (0.68x) | 0 B |

The ranking is the same on both frameworks.

## Correctness

The benchmark project runs each library over the toml-test corpus this repository vendors. "Accepted" counts valid
documents read with the right value in every place, "refused" counts invalid documents rejected, and "rewritten" counts
valid documents the library read correctly and then wrote so that they still hold the same values. A library without a
version switch is judged against both versions with the one behavior it has.

| | 1.0 accepted | 1.0 refused | 1.0 rewritten | 1.1 accepted | 1.1 refused | 1.1 rewritten |
|---|---:|---:|---:|---:|---:|---:|
| **Bodu** | 209/209 | 495/495 | 209/209 | 218/218 | 488/488 | 218/218 |
| Tomlyn | 209/209 | 486/495 | 209/209 | 218/218 | 488/488 | 218/218 |
| CsToml | 209/209 | 495/495 | 209/209 | 218/218 | 488/488 | 218/218 |
| Tomlet | 209/209 | 489/495 | 194/209 | 218/218 | 482/488 | 202/218 |
| Tommy | 208/209 | 462/495 | 182/209 | 207/218 | 453/488 | 180/218 |
| Nett | 165/209 | 429/495 | 152/209 | 165/218 | 421/488 | 152/218 |

- Tomlyn's nine misses are TOML 1.1 syntax, which it cannot be told to refuse.
- Tomlet's six are invalid UTF-8, which its caller's decoder has already replaced, since it takes strings.
- Rewriting changes data in three of them. Tomlet turns local dates into date-times and large whole floats into
  integers. Tommy turns whole floats into integers and drops empty tables. Nett writes `inf` and `nan` in a form it
  cannot read, and shortens long floats.
- Nett, Tomlet, Tommy and CsToml end the process with a stack overflow on an array nested 100,000 deep, about 200 KB of
  input. Bodu and Tomlyn throw an exception. This matters for any program that reads TOML it did not write.

## Features side by side

"Yes" means the published package does it, checked against its assembly or by running it. The rows marked † come from
running `features` or `conformance` in the benchmark project (see [Reproducing this](#reproducing-this)).
Carbon.Toml is left out of these tables: it has none of these features beyond reading.

### Reading and writing

| | Bodu | Tomlyn | Nett | Tomlet | Tommy | CsToml |
|---|---|---|---|---|---|---|
| TOML versions | 1.0 (default), 1.1 | 1.1 only | 0.5 era | 1.1 (default), 1.0 | 1.0 | 1.0 (default), 1.1 |
| Input it parses | UTF-8 bytes, sequence, stream, string | string, stream, `TextReader` | string, stream, file | string, file | `TextReader` | UTF-8 bytes, sequence, stream |
| Low-level reader | `Utf8TomlReader`, resumable | `TomlLexer`, `TomlParser` | no | no | no | no |
| Low-level writer | `Utf8TomlWriter` | converters only | no | no | no | formatters only |
| Read-only document model | `TomlDocument` | no | no | no | no | `TomlDocument` |
| Editable document model | `TomlNode` | `TomlTable` | `TomlTable` | `TomlDocument` | `TomlTable` | no |
| **Comments survive read and write back** † | **no** | with a metadata store | yes | yes | leading ones | leading ones on keys |
| **Byte-for-byte rewrite** † | **no** | `SyntaxParser` | no | no | no | no |
| Number and string spellings kept † | no | with a metadata store | some | no | yes | yes |
| Key order kept † | yes | yes | yes | no | yes | yes |
| **Style of tables, arrays, strings** | **no control** | options and attributes | inline tables | inline tables, strings | per node | tables, arrays |
| Errors per document † | first | first; all with `SyntaxParser` | first | first | all | all |
| Error position as numbers † | line, column, byte offset | line, column, offset | message only | message only | line, column | line |
| Deeply nested input † | rejected at 64 | rejected at 64, adjustable | crashes | crashes | crashes | crashes |

### Object mapping

Tommy has no object mapper.

| | Bodu | Tomlyn | Nett | Tomlet | CsToml |
|---|---|---|---|---|---|
| **Source generator (trimming, NativeAOT)** | **no** | in the package | no | no | separate package, and the only way to map |
| Maps a type without attributes | yes | yes | yes | yes | no |
| **`Type` overloads** | **no** | yes | no | yes | no |
| **`TryDeserialize`** | **no** | yes | no | no | no |
| Async | yes, buffers in full | no | no | no | yes |
| **Polymorphism** | **custom converter** | attributes, runtime mappings | no | no | no |
| Naming policy | yes | yes | key generator | per member | per type |
| **Dictionary key policy** | **no** | yes | no | no | no |
| **Reuses System.Text.Json attributes** | **no** | yes | no | no | no |
| Required members, extension data, callbacks | yes | yes | no | no | no |
| Unknown keys can be rejected | yes | no | callback | no | no |
| Comments from attributes | no | no | yes | yes | no |
| Immutable and frozen collections † | no | immutable lists and sets | no | no | yes |
| `ISet<T>` / `IReadOnlySet<T>` † | no / no | yes / no | no / no | no / no | yes / yes |
| `DateOnly`, `TimeOnly` † | yes | yes | no | no | yes |
| `Queue<T>`, `Stack<T>`, `ConcurrentBag<T>` † | yes | no | no | no | yes |
| Dictionaries with integer keys † | yes | no | no | yes | yes |

## Where Bodu is behind

In a suggested order, by how many of the other libraries have the feature and how much work it looks like.

### Features

1. **Comments are lost on a round trip.** Reading a file into `TomlNode`, changing one value and writing it back drops
   every comment. All five other libraries keep at least some, and Tomlyn's syntax tree keeps the file byte for byte.
   `Utf8TomlReader` already reports comments, so the missing parts are a place for them on the nodes and a writer
   method. The INI package's `IniNode` is a precedent.
2. **No source generator.** `TomlSerializer` is marked `RequiresUnreferencedCode` and `RequiresDynamicCode`, so a
   trimmed or NativeAOT application cannot map objects without warnings. Tomlyn and CsToml can.
3. **No control over layout.** `TomlWriterOptions` holds only a depth limit. The others offer some of: inline or header
   tables, multi-line arrays, literal strings, hexadecimal integers, indentation.
4. **`TomlNode.Parse` reads TOML 1.0 only.** `TomlNodeOptions` has no version, although `TomlDocument`, the reader and
   the serializer all accept 1.1. `TomlSerializer.Deserialize<TomlNode>` with `SpecVersion = V1_1` is the way round it.
5. **Collection types.** `ISet<T>`, `IReadOnlySet<T>`, and the immutable and frozen collections cannot be read. CsToml
   reads them all.
6. **Only the first error is reported.** Tommy, CsToml and Tomlyn's syntax tree report every error in a document, which
   matters to an editor or a linter.
7. **Polymorphism needs a custom converter.** Tomlyn has attributes and runtime mappings for it.
8. **Smaller things Tomlyn has:** `Type` overloads, `TryDeserialize`, `TextReader` input, writing to a stream without
   `async`, a policy for dictionary keys, reuse of System.Text.Json attributes, and a depth limit above 64.
9. **No netstandard2.0 build.** Tomlyn, Nett, Tomlet and Tommy all run on .NET Framework.

### Speed

**Writing a document.** `Utf8TomlWriter` has two modes. A writer the serializer drives renders each value as it arrives.
A writer used directly first builds a second tree of nodes and renders it at the end. The document model lands in the
slow mode twice over:

- `TomlNode.WriteTo`, `ToUtf8Bytes` and `ToString` use a writer directly, so they always build that second tree.
- Even through `TomlSerializer`, `TomlArray.WriteTo` never says that its elements are all tables. The writer cannot know
  that until the array ends, so it buffers the array and everything in it.

The serializer's own converters avoid both, through internal members the document model does not call. Three changes
would make it call them:

1. `TomlArray.WriteTo` starts an array whose elements are all tables with the existing `WriteStartArrayOfTables`.
2. `TomlObject.WriteTo` walks its entries directly rather than through an allocated enumerator, and writes keys with the
   existing `WriteDistinctPropertyName`, since a table's keys cannot repeat.
3. `WriteTo`, `ToUtf8Bytes` and `ToString` render as they go when they start from a new writer.

They are not in the library. A trial on a copy of this tree gave, on .NET 10, with the figure in brackets relative to
CsToml:

| | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| CsToml | 3.71 us | 148 us | 130 us | 0 B |
| Tomlyn | 5.44 us (1.47x) | 160 us (1.08x) | 202 us (1.55x) | 99.7 KB |
| Bodu today, `TomlSerializer.Serialize` | 6.37 us (1.72x) | 261 us (1.76x) | 361 us (2.8x) | 210 KB |
| Bodu today, `WriteTo` | 7.00 us (1.89x) | 261 us (1.77x) | 374 us (2.9x) | 212 KB |
| Change 1, `TomlSerializer.Serialize` | 2.65 us (0.71x) | 105 us (0.71x) | 86.7 us (0.67x) | 28.3 KB |
| Changes 1 and 2, `TomlSerializer.Serialize` | 2.16 us (0.58x) | 67.9 us (0.46x) | 114 us (0.88x) | 0 B |
| **All three changes, `TomlSerializer.Serialize`** | 2.23 us (0.60x) | 90.2 us (0.61x) | 77.7 us (0.60x) | 0 B |
| **All three changes, `WriteTo`** | 3.51 us (0.95x) | 99.4 us (0.67x) | 82.6 us (0.64x) | 5.3 KB |

The rows for all three changes are the median of three passes, and the CsToml and Tomlyn rows of those three and the two
earlier ones. The rows for the first changes alone are one pass each, so compare those only roughly. What the trial
shows:

- **Through `TomlSerializer`,** a document is written about three to five times as fast as today and takes about 0.6 of
  CsToml's time, with no allocation. Change 1 is a few lines and brings most of that by itself.
- **Through `WriteTo`,** it takes all three changes. Bodu is then ahead of CsToml on the two larger documents and level
  with it on the small one.
- **On .NET 8,** the Medium document went from 330 us to 80 us through `TomlSerializer` and from 319 us to 112 us through
  `WriteTo`, in one pass.

The output was byte for byte what it is today for all 266 valid toml-test documents and 36 constructed edge cases,
through each way of writing. The package's test suite, less its on-demand tiers, passed on both frameworks: 6,437 tests
on .NET 10 and 6,387 on .NET 8. Changes 1 and 2 also left every exception as it was. Change 3 altered one. When a write
to a writer the caller supplied has failed and the caller uses that writer again, it reports that its document is
complete, where today the exception depends on where the first write stopped. `ToUtf8Bytes` and `ToString` create their
own writer, so they cannot show it.

**The first call in a process.** Bodu's reflection mapper compiles its accessors on first use. A source generator, the
second item above, would leave nothing to compile there and would also remove the trimming warnings.

### Defects found on the way

- [#1423](https://github.com/bslater/bodu/issues/1423): a `KeyValuePair<TKey, TValue>` member is written correctly and
  read back empty, in the TOML, YAML and Bencode serializers.
- [#1424](https://github.com/bslater/bodu/issues/1424): an invalid number or date is reported past its end rather than
  at the invalid character.

## Where Bodu is ahead

- It is the only one that passes the whole corpus in both versions, keeps every value on a rewrite and survives
  deeply nested input. CsToml matches it on the first two, and Tomlyn on the last two.
- `Utf8TomlReader` and `Utf8TomlWriter` are the only public low-level pair over UTF-8, and the reader can resume across
  buffers.
- It can reject keys that match no member, and is the only one that reads `Queue<T>`, `Stack<T>` and
  `ConcurrentBag<T>` without attributes.

## Reproducing this

From `Bodu.Text.Toml/bench`, with the SDK `global.json` pins and the .NET 8 runtime installed:

```bash
dotnet build -c Release
dll=bin/Release/net10.0/Bodu.Text.Toml.Benchmarks.dll

# The timing tables, about 20 minutes a pass. Use bin/Release/net8.0 for .NET 8.
dotnet $dll --filter '*Deserialize*' '*Serialize*' '*Document*' '*StringTable*' '*TokenRead*' \
  --warmupCount 20 --iterationCount 12 --iterationTime 250
dotnet $dll --filter '*FirstCall*'

# The conformance table, with every failure listed.
dotnet $dll conformance ../test/TomlTestCorpus --failures

# The rows marked † in the feature tables.
dotnet $dll features
```

Keep the 20 warm-up iterations. With four, the just-in-time compiler was still replacing Bodu's code part-way through
the measurements, and the Large document took 25 ms at the start of a run and 7 ms at the end.

`TomlynContext` sits in the `Bodu.Benchmarks` namespace because Tomlyn's generated code names `TomlSerializerOptions`
without qualification, and inside `Bodu.Text.Toml` that resolves to Bodu's type. A project that uses both libraries
meets the same error.
