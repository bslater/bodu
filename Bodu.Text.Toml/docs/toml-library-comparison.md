# TOML libraries for .NET compared with `Bodu.Text.Toml`

**Date:** 2026-12-23. The first call and the comments were measured again on 2026-12-25, after the changes under
[Speed](#speed), and the layout and the defects were brought up to date on 2026-12-27.
**Question:** where does `Bodu.Text.Toml` have fewer features than other TOML readers and writers, and where is it
slower?

## The answer

- **Slower at nothing that was measured.** The first call in a new process was the exception, by about 20 ms against
  Tomlyn and CsToml. It now takes about the same time as their generated mappers, and less than Tomlyn's reflection
  mapper.
- **Faster at every repeated task.** Reading and writing objects, reading and writing documents and reading tokens are
  quicker than in the other libraries, usually by several times and with less memory. CsToml comes closest: it takes
  about twice as long for objects and 1.5 times as long to write a document, and is close at reading documents, level
  for some of them.
- **Writing a document was the exception** until the change described under [Speed](#speed). It took Bodu 1.7 to 3.1
  times as long as CsToml. It now takes about two thirds of CsToml's time, and about the same time for a document of
  1 KB.
- **Fewer features, mostly around tooling.** There is no source generator for trimmed or NativeAOT applications. The
  full list is under [Where Bodu is behind](#where-bodu-is-behind). The layout of the output, which could not be chosen
  when this comparison was made, now can.
- **Ahead on comments, where it was last.** Bodu lost every comment when a file was read, changed and written back. It
  now keeps all 14 of 14 in place when asked to, and a program can read, add and change them. CsToml keeps 6 and gives
  no access to them. Only Tomlyn's syntax tree, which is not a document model, keeps as many. See
  [Comments](#comments).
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
- **Small, Medium, Large:** a service catalog of 2, 100 and 2,000 `[[Services]]` tables with nested tables, dates,
  numbers, string arrays and inline tables (1.2 KB, 51 KB and 1.0 MB). **LockFile** is a Cargo-style lock file of 300
  packages (73 KB).
- **Options:** each library's defaults, except that CsToml writes `[header]` tables (`TableStyle.Header`) so that its
  output has the shape of the others'. Passing Tomlyn a shared options instance made no difference.
- **Checks:** setup verifies that every mapper reads the same values and that what it writes reads back equal, and that
  every document model's output does. Tommy's does not, because it writes whole floats as integers, so its row in the
  writing table is for a document that has lost those types.
- **Machine:** 4 virtual CPUs of an Intel Xeon at 2.10 GHz, 15 GB, Linux, BenchmarkDotNet 0.15.8.
- **Passes:** each .NET 10 number is the median of separate passes run in different orders: three for the object tables,
  writing a document and the first call, two for the rest. This is a shared virtual machine, and some rows moved by up
  to a factor of two between passes, so the ratios are approximate. Wherever the text below names one library as faster
  than another, it was faster in every pass.

In every table the figure in brackets is the time relative to the first Bodu row. More than 1x means slower than Bodu.

### UTF-8 bytes to objects

| | Small | Medium | Large | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** | 5.31 us | 169 us | 3.52 ms | 109 KB |
| Tomlyn, reflection | 154 us (29x) | 1.45 ms (8.6x) | 24.6 ms (7.0x) | 369 KB |
| Tomlyn, generated | 37.2 us (7.0x) | 1.19 ms (7.0x) | 22.1 ms (6.3x) | 285 KB |
| Nett | 136 us (26x) | 8.42 ms (50x) | 358 ms (102x) | 10.2 MB |
| Tomlet | 75.1 us (14x) | 2.61 ms (15x) | 49.8 ms (14x) | 3.1 MB |
| CsToml, generated | 9.62 us (1.81x) | 317 us (1.88x) | 7.54 ms (2.1x) | 391 KB |

Tommy has no object mapper. Carbon.Toml has none either.

### Objects to UTF-8 bytes

| | Small | Medium | Large | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** | 1.82 us | 75.2 us | 1.90 ms | 0 B |
| Tomlyn, reflection | 110 us (60x) | 414 us (5.5x) | 7.59 ms (4.0x) | 271 KB |
| Tomlyn, generated | 4.98 us (2.7x) | 260 us (3.5x) | 4.42 ms (2.3x) | 234 KB |
| Nett | 66.1 us (36x) | 2.70 ms (36x) | 55.0 ms (29x) | 2.9 MB |
| Tomlet | 317 us (174x) | 13.3 ms (177x) | 323 ms (170x) | 7.2 MB |
| CsToml, generated | 4.05 us (2.2x) | 159 us (2.1x) | 3.40 ms (1.79x) | 24 B |

### Reading a document

| | Small | Medium | Large | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|---:|
| **Bodu** `TomlNode` | 5.64 us | 209 us | 4.74 ms | 216 us | 256 KB |
| **Bodu** `TomlDocument` | 2.30 us (0.41x) | 83.9 us (0.40x) | 1.80 ms (0.38x) | 73.9 us (0.34x) | 88 B |
| Tomlyn `TomlTable` | 43.0 us (7.6x) | 1.19 ms (5.7x) | 23.8 ms (5.0x) | 1.17 ms (5.4x) | 370 KB |
| Tomlyn syntax tree | 76.2 us (14x) | 3.08 ms (15x) | 67.3 ms (14x) | 2.99 ms (14x) | 3.3 MB |
| Nett `TomlTable` | 91.5 us (16x) | 6.10 ms (29x) | 315 ms (66x) | 6.19 ms (29x) | 8.3 MB |
| Tomlet `TomlDocument` | 28.7 us (5.1x) | 2.02 ms (9.7x) | 36.8 ms (7.8x) | 1.89 ms (8.7x) | 2.7 MB |
| Tommy `TomlTable` | 19.8 us (3.5x) | 848 us (4.0x) | 18.2 ms (3.8x) | 885 us (4.1x) | 1.3 MB |
| CsToml `TomlDocument` | 6.45 us (1.14x) | 254 us (1.21x) | 5.03 ms (1.06x) | 250 us (1.16x) | 350 KB |

`TomlDocument` is the fastest here partly because it does less: it checks the whole document but decodes a value only
when it is asked for, from pooled memory. The others, `TomlNode` included, build every value. Compare them with
`TomlNode`. CsToml is close to it, and was ahead in one of the two passes on the Large document.

### Writing a document

| | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** `TomlNode` | 2.43 us | 72.4 us | 68.3 us | 5.3 KB |
| **Bodu** `TomlNode`, through `TomlSerializer` | 2.42 us (1.00x) | 68.7 us (0.95x) | 62.1 us (0.91x) | 0 B |
| Tomlyn `TomlTable` | 4.68 us (1.93x) | 161 us (2.2x) | 183 us (2.7x) | 99.7 KB |
| Nett `TomlTable` | 14.1 us (5.8x) | 770 us (11x) | 1.12 ms (16x) | 1.2 MB |
| Tomlet `TomlDocument` | 15.9 us (6.5x) | 1.32 ms (18x) | 1.51 ms (22x) | 1.9 MB |
| Tommy `TomlTable` | 15.7 us (6.5x) | 919 us (13x) | 1.85 ms (27x) | 1.8 MB |
| CsToml `TomlDocument` | 3.60 us (1.48x) | 119 us (1.64x) | 111 us (1.62x) | 0 B |

Bodu was ahead of the others at every size in all three passes. The model it writes here holds no comments, where
CsToml, Nett, Tomlet and Tommy also write those they kept. The next section has Bodu keep them too.

### Keeping the comments

The same documents with Bodu told to keep their comments, against CsToml, which always keeps those it can. The Medium
document has 102 comments and the lock file one. These figures come from a later session than the tables above, so
compare them only with each other. Each is the fastest of five passes, because the other load on a shared machine only
ever adds time.

| Reading | Small | Medium | Large | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|---:|
| **Bodu** `TomlNode` | 6.08 us | 240 us | 4.65 ms | 247 us | 261 KB |
| **Bodu** `TomlNode`, comments kept | 7.06 us (1.16x) | 260 us (1.08x) | 5.16 ms (1.11x) | 245 us (0.99x) | 283 KB |
| CsToml `TomlDocument` | 7.06 us (1.16x) | 290 us (1.21x) | 5.65 ms (1.22x) | 255 us (1.03x) | 350 KB |

| Writing | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** `TomlNode` | 2.79 us | 83.2 us | 76.3 us | 5.4 KB |
| **Bodu** `TomlNode`, comments kept | 3.36 us (1.20x) | 95.6 us (1.15x) | 78.6 us (1.03x) | 16.0 KB |
| **Bodu** `TomlDocument` | 3.14 us (1.13x) | 96.1 us (1.16x) | 89.9 us (1.18x) | 5.4 KB |
| CsToml `TomlDocument` | 4.03 us (1.44x) | 137 us (1.65x) | 119 us (1.56x) | 0 B |

- **Reading** with comments costs Bodu up to 16% more than reading without them, where it cost up to 28% before the
  change described under [Speed](#speed). Bodu was ahead of CsToml on the Medium document in all five passes and on the
  Large one in four. The two are level on the Small document and the lock file.
- **Writing** with comments was faster than CsToml on the Medium document and the lock file in all five passes, and on
  the Small one in four.
- **CsToml does less here.** It drops 8 of the 14 comments in the [table below](#comments), and allows none to be read or
  changed.

### Tables of plain strings

| | Time | Allocated |
|---|---:|---:|
| **Bodu** `TomlNode` | 78.1 us | 98.7 KB |
| Tomlyn `TomlTable` | 332 us (4.2x) | 139 KB |
| Nett `TomlTable` | 2.04 ms (26x) | 2.6 MB |
| Tomlet `TomlDocument` | 319 us (4.1x) | 841 KB |
| Tommy `TomlTable` | 219 us (2.8x) | 439 KB |
| Carbon.Toml `JsonObject` | 99.1 us (1.27x) | 163 KB |
| CsToml `TomlDocument` | 78.0 us (1.00x) | 124 KB |

100 tables of basic strings and string arrays, the one shape Carbon.Toml reads correctly. Bodu and CsToml are level.

### Reading tokens

| | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| **Bodu** `Utf8TomlReader` | 2.07 us | 56.7 us | 72.0 us | 0 B |
| Tomlyn `TomlParser` | 29.4 us (14x) | 996 us (18x) | 1.14 ms (16x) | 17.4 KB |

Only Bodu and Tomlyn have a public token reader. Tomlyn's works on a string, whose decoding is part of its time.

### The first call in a process

| | Time | Allocated |
|---|---:|---:|
| **Bodu** | 56.8 ms | 2.7 KB |
| Tomlyn, reflection | 68.9 ms (1.21x) | 119 KB |
| Tomlyn, generated | 60.6 ms (1.07x) | 13.0 KB |
| Nett | 106 ms (1.87x) | 334 KB |
| Tomlet | 86.6 ms (1.52x) | 148 KB |
| CsToml, generated | 58.4 ms (1.03x) | 10.7 KB |

Reading the Small document as the first thing a new process does, over 20 processes in each of three passes. Bodu and
the two generated mappers are level: the order of the three changed from pass to pass. Bodu was ahead of the other
three, which map by reflection as it does, in every pass. It took 80.5 ms, behind both Tomlyn and CsToml, until the
change described under [Speed](#speed).

### .NET 8

The Medium document again on .NET 8, one pass.

**UTF-8 bytes to objects**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** | 225 us | 109 KB |
| Tomlyn, reflection | 1.80 ms (8.0x) | 368 KB |
| Tomlyn, generated | 1.70 ms (7.6x) | 285 KB |
| Nett | 12.6 ms (56x) | 12.6 MB |
| Tomlet | 3.14 ms (14x) | 3.3 MB |
| CsToml, generated | 355 us (1.58x) | 391 KB |

**Objects to UTF-8 bytes**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** | 101 us | 0 B |
| Tomlyn, reflection | 476 us (4.7x) | 271 KB |
| Tomlyn, generated | 294 us (2.9x) | 234 KB |
| Nett | 5.79 ms (57x) | 3.1 MB |
| Tomlet | 19.2 ms (190x) | 7.5 MB |
| CsToml, generated | 322 us (3.2x) | 24 B |

**Reading a document**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** `TomlNode` | 242 us | 256 KB |
| **Bodu** `TomlDocument` | 186 us (0.77x) | 88 B |
| Tomlyn `TomlTable` | 1.72 ms (7.1x) | 370 KB |
| Tomlyn syntax tree | 3.01 ms (12x) | 3.3 MB |
| Nett `TomlTable` | 9.00 ms (37x) | 10.5 MB |
| Tomlet `TomlDocument` | 2.61 ms (11x) | 2.9 MB |
| Tommy `TomlTable` | 976 us (4.0x) | 1.3 MB |
| CsToml `TomlDocument` | 336 us (1.39x) | 350 KB |

**Writing a document**

| | Medium | Allocated, Medium |
|---|---:|---:|
| **Bodu** `TomlNode` | 122 us | 5.3 KB |
| **Bodu** `TomlNode`, through `TomlSerializer` | 92.1 us (0.75x) | 0 B |
| Tomlyn `TomlTable` | 181 us (1.48x) | 99.7 KB |
| Nett `TomlTable` | 771 us (6.3x) | 1.2 MB |
| Tomlet `TomlDocument` | 1.92 ms (16x) | 2.1 MB |
| Tommy `TomlTable` | 1.27 ms (10x) | 1.8 MB |
| CsToml `TomlDocument` | 294 us (2.4x) | 0 B |

Bodu is first in all four tables on both frameworks. Behind it, Tomlyn and CsToml change places at writing: CsToml is
the faster of the two on .NET 10, and Tomlyn on .NET 8.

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

### What the other libraries fixed

A bug one library has fixed is one another may still have, so the release notes of twelve TOML projects were read for
their fixes: the five above other than Carbon.Toml, and seven for other languages. Each of the 1,070 fixes is recorded
in `corpus/toml/fixes/` with the input that shows it, and each of the 1,120 inputs that Bodu can be given is a test. They
found the last four of the [defects below](#defects-found-on-the-way). `corpus/toml/README.md` lists the projects and
says how each fix was classed.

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
| [Comments](#comments) survive read and write back † | all, with `PreserveComments` | most, with a metadata store | some | most | some | some |
| **Byte-for-byte rewrite** † | **no** | `SyntaxParser` | no | no | no | no |
| Number and string spellings kept † | no | with a metadata store | some | no | yes | yes |
| Key order kept † | yes | yes | yes | no | yes | yes |
| Style of tables, arrays, strings | options, attribute and writer methods | options and attributes | inline tables | inline tables, strings | per node | tables, arrays |
| Errors per document † | first | first; all with `SyntaxParser` | first | first | all | all |
| Error position as numbers † | line, column, byte offset | line, column, offset | message only | message only | line, column | line |
| Deeply nested input † | rejected at 64 | rejected at 64, adjustable | crashes | crashes | crashes | crashes |

### Comments

What is left of a document with one comment in each of these places after a model has read it and written it back
unedited †. "Moved" means the comment is still there but beside something else. Bodu's column is for a `TomlNode` parsed
with `TomlNodeOptions.PreserveComments`; without it, the default, a parse drops comments.

| Comment | Bodu | Tomlyn, metadata store | Tomlyn, syntax tree | Nett | Tomlet | Tommy | CsToml |
|---|---|---|---|---|---|---|---|
| Above the first key of the document | kept | kept | kept | kept | kept | kept | kept |
| Above a later key | kept | kept | kept | kept | kept | kept | kept |
| After a value | kept | kept | kept | kept | kept | lost | lost |
| Above an array element | kept | lost | kept | lost | lost | lost | lost |
| After an array element | kept | moved | kept | lost | lost | lost | lost |
| Above a `[table]` header | kept | kept | kept | kept | kept | kept | kept |
| After a `[table]` header | kept | kept | kept | moved | kept | lost | lost |
| Above the first key of a `[table]` | kept | kept | kept | kept | kept | kept | lost |
| Above a later key of a `[table]` | kept | kept | kept | kept | kept | kept | kept |
| Above the first `[[table]]` header | kept | kept | kept | lost | lost | moved | kept |
| After a `[[table]]` header | kept | kept | kept | lost | kept | lost | lost |
| Above the first key of a `[[table]]` | kept | kept | kept | kept | kept | kept | kept |
| Above a later `[[table]]` header | kept | moved | kept | lost | moved | moved | moved |
| At the end of the document | kept | lost | kept | lost | kept | lost | lost |
| **Kept in place, of 14** | **14** | **10** | **14** | **7** | **10** | **6** | **6** |

Tomlyn's `TomlTable` keeps none without the metadata store. What a program can do with the comments differs more than
how many survive:

| | Read, add and change them in the model | Write them from attributes |
|---|---|---|
| **Bodu** | `LeadingComments` and `InlineComment` on every node, `TrailingComments` on tables and arrays; `WriteComment` and `WriteInlineComment` on the writer | no |
| Tomlyn | `LeadingTrivia` and `TrailingTrivia` in the metadata store, or the syntax tree | no |
| Nett | `TomlObject.Comments`, `AddComment`, `ClearComments` | `TomlComment` |
| Tomlet | `TomlValue.Comments` (`PrecedingComment`, `InlineComment`), `TomlDocument.TrailingComment` | `TomlPrecedingComment`, `TomlInlineComment` |
| Tommy | `TomlNode.Comment` | no |
| CsToml | no | no |

**CsToml in detail**, from the source of the published 1.8.6:

- **Holding.** Each key and header has a list of the comment lines above it, on a node type that is internal to the
  assembly. No public member reads, adds or changes one, and `TomlDocument` cannot be edited. The comments therefore
  come back only when a document is written out as it was read.
- **Reading.** Comments on lines of their own go to the next key or header. One at the end of a line is checked for
  invalid characters and discarded, as are those inside arrays and any after the last key of the document.
- **Writing.** Two of the comments it holds go wrong. One above the first key of a `[table]` is never written. Those
  above every `[[table]]` of an array share one list, so they all come out above the first.
- **Object mapping.** Mapping to and from classes carries no comments, and the writer has no method for one.

**What Bodu does not keep** is the layout around a comment: the blank lines, the spaces before it, and the spelling of
the value beside it are the writer's own, or those a `TomlLayout` asks for. The comments of a document read into `TomlDocument` or a class are dropped.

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
| Immutable and frozen collections † | yes | immutable lists and sets | no | no | yes |
| `ISet<T>` / `IReadOnlySet<T>` † | yes / yes | yes / no | no / no | no / no | yes / yes |
| `DateOnly`, `TimeOnly` † | yes | yes | no | no | yes |
| `Queue<T>`, `Stack<T>`, `ConcurrentBag<T>` † | yes | no | no | no | yes |
| Dictionaries with integer keys † | yes | no | no | yes | yes |

## Where Bodu is behind

In a suggested order, by how many of the other libraries have the feature and how much work it looks like.

### Features

1. **No source generator.** `TomlSerializer` is marked `RequiresUnreferencedCode` and `RequiresDynamicCode`, so a
   trimmed or NativeAOT application cannot map objects without warnings. Tomlyn and CsToml can.
2. **Only the first error is reported.** Tommy, CsToml and Tomlyn's syntax tree report every error in a document, which
   matters to an editor or a linter.
3. **Polymorphism needs a custom converter.** Tomlyn has attributes and runtime mappings for it.
4. **Comments from attributes.** Nett and Tomlet write a comment that an attribute on a member gives. Bodu's serializer
   writes none.
5. **Smaller things Tomlyn has:** `Type` overloads, `TryDeserialize`, `TextReader` input, writing to a stream without
   `async`, a policy for dictionary keys, reuse of System.Text.Json attributes, and a depth limit above 64.
6. **No netstandard2.0 build.** Tomlyn, Nett, Tomlet and Tommy all run on .NET Framework.

Three gaps that this list held have been closed since the comparison was made. None made an existing operation slower or
allocate more:

- **Layout.** `TomlLayout` sets the indentation, how wide an array or an inline table may be, literal and multi-line
  strings, and the line endings, for the serializer, a writer or a node tree. `[TomlStyle]` chooses the form of one
  member, such as an octal or hexadecimal integer, and `Utf8TomlWriter` has methods for the same. The layout is a second
  pass over the finished text, so only a write that asks for one pays for it.
- **Versions.** `TomlNode.Parse` reads TOML 1.1 through `TomlNodeOptions.SpecVersion`.
- **Collections.** The serializer reads and writes `ISet<T>`, `IReadOnlySet<T>` and the immutable, frozen and read-only
  collections.

A number or string written in another form, such as `0xFF`, is still written back in the writer's own form when a node
tree is parsed and saved, unlike in CsToml and Tommy.

### Speed

No task measured here is slower in Bodu than in the fastest of the others by more than the passes differ. Three were,
for the reasons below.

**The first call in a process** took about 20 ms longer than Tomlyn's and CsToml's. Almost all of a first call is the
runtime loading assemblies and compiling methods, and Bodu made it do more of both:

1. The mapper compiled an expression tree for every property it read or wrote, which brought in the expression compiler.
   It now writes the same accessors directly, with `DynamicMethod`, when they are first needed. Where dynamic code is not
   supported it uses reflection.
2. The mapper no longer sorts and groups members with LINQ, whose generic methods were compiled for the first type
   mapped.
3. The library's check of an enum argument no longer sorts the enum's values.

In two passes of the benchmark before the change and two after it, on the same machine, Bodu went from 89.0 ms to
59.2 ms while CsToml stayed at 58.2 ms and 60.4 ms. Repeated reads and writes take the time they did. YAML and Bencode
share the mapper and have the change too. A source generator, the first item above, would still remove the trimming
warnings.

**Reading with comments** looked each comment's value up in an array that held every value of the document, and found the
tables of every section whether or not a comment ended it. Both are now done only where there is a comment, which takes
about a tenth off the time.

**Writing a document** was slower too when this comparison was first made. `Utf8TomlWriter` can render each value as it
arrives, but the document model did not let it: a writer used directly built a second tree of nodes and rendered that at
the end, and even through `TomlSerializer` an array of tables was buffered whole, because nothing said that its elements
were all tables. Three changes, now in the library, removed both:

1. `TomlArray.WriteTo` says when every element is a table.
2. `TomlObject.WriteTo` walks its entries without an allocated enumerator, and skips the check for repeated keys, which
   a table cannot have.
3. `WriteTo`, `ToUtf8Bytes` and `ToString` render as they go when they start from a new writer.

Before and after on .NET 10, three passes each in the same session, with the figure in brackets relative to CsToml:

| | Small | Medium | LockFile | Allocated, Medium |
|---|---:|---:|---:|---:|
| CsToml | 3.60 us | 119 us | 111 us | 0 B |
| Tomlyn | 4.68 us (1.30x) | 161 us (1.35x) | 183 us (1.65x) | 99.7 KB |
| Before, `WriteTo` | 6.66 us (1.85x) | 240 us (2.0x) | 316 us (2.9x) | 212 KB |
| Before, `TomlSerializer.Serialize` | 6.13 us (1.70x) | 243 us (2.0x) | 340 us (3.1x) | 210 KB |
| **Now, `WriteTo`** | 2.43 us (0.67x) | 72.4 us (0.61x) | 68.3 us (0.62x) | 5.3 KB |
| **Now, `TomlSerializer.Serialize`** | 2.42 us (0.67x) | 68.7 us (0.58x) | 62.1 us (0.56x) | 0 B |

- **Speed:** writing is 2.5 to 5.5 times as fast as before. On .NET 8 the Medium document went from 301 us to 122 us
  through `WriteTo` and from 299 us to 92 us through `TomlSerializer`, in one pass.
- **Behavior:** unchanged. The old and new libraries wrote the same bytes and threw the same exceptions for all 266
  valid toml-test documents and 36 constructed edge cases, through nine ways of writing, including using a writer again
  after a write to it had failed. The package's tests, less the on-demand tiers, pass: 6,456 on .NET 10 and 6,406 on
  .NET 8.
- **The read-only model:** `TomlElement.WriteTo`, which writes a `TomlDocument`, was still on the slow path after those
  changes, at about 350 us and 251 KB for the Medium document. It has since been given the same ones, and now takes the
  time and memory of `TomlNode`.
- **Held there by tests:** `TomlPerformanceTests` fails when one of these operations takes a larger multiple of what
  System.Text.Json needs for the same model, or allocates more, than its budget allows. CI runs it on both frameworks,
  and `YamlPerformanceTests` and `BencodePerformanceTests` do the same for the other two formats. All three also limit
  the number of methods that the first call compiles, which does not vary with the load on the machine as its time does.

### Defects found on the way

All are fixed.

- [#1423](https://github.com/bslater/bodu/issues/1423): a `KeyValuePair<TKey, TValue>` member was written correctly and
  read back empty, in the TOML, YAML and Bencode serializers.
- [#1424](https://github.com/bslater/bodu/issues/1424): an invalid number or date was reported past its end rather than
  at the invalid character.
- [#1425](https://github.com/bslater/bodu/issues/1425): a float read into a `decimal` kept only the digits a
  `double` holds.
- [#1426](https://github.com/bslater/bodu/issues/1426): writing a local `DateTime` too close to year 1 or 9999
  for its offset threw `ArgumentOutOfRangeException` rather than `TomlSerializationException`.
- Nesting past the depth limit: a document that mixed dotted keys with inline tables could pass the limit of 64
  and overflow the stack.
- [#1427](https://github.com/bslater/bodu/issues/1427): an immutable or read-only collection could not be read,
  and was written without an error, as a table of the collection's own properties.
- [#1428](https://github.com/bslater/bodu/issues/1428): a collection of its own type, such as `class Tree : List<Tree>`,
  overflowed the stack in the TOML, YAML and Bencode serializers.

## Where Bodu is ahead

- It is the only one that passes the whole corpus in both versions, keeps every value on a rewrite and survives
  deeply nested input. CsToml matches it on the first two, and Tomlyn on the last two.
- Its editable document model is the only one that keeps every comment where it was, and it gives a program access to all
  of them.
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
