# Bodu TOML release-note fix catalogue

`fixes/` holds, for each of twelve TOML projects, every defect fix its release notes list, each turned into one or
more rows that run against `Bodu.Text.Toml`. A fix one library had to make is a scenario every TOML reader and
writer can get wrong, so each row asks whether Bodu gets it right, or records why the fix cannot apply to Bodu.

There is one file per library, `fixes/<library>-fixes.csv`, and for toml-rs one per crate. Each file's header names
the repository, what was read (a changelog at a commit with its SHA-256, or a GitHub Releases listing with the pages
and the date it was read), the versions covered and the licence, followed by notes on what was and was not
catalogued.

## Sources

| Library | Repository | Language | Read | Versions | Licence |
|---|---|---|---|---|---|
| `tomli` | https://github.com/hukkin/tomli | Python | `CHANGELOG.md` at `43a86ade8b` | 0.1.0 to 2.5.0 | MIT |
| `tomllib` | https://github.com/python/cpython | Python | `Misc/NEWS.d` at `685037b25d`, and `git log --grep=tomllib` | 3.11.0a7 to 3.16.0a3 | PSF-2.0 |
| `toml` | https://github.com/toml-rs/toml | Rust | `crates/toml/CHANGELOG.md` at `4e78d0dd50`; before 0.5.8, the commit history | 0.1.0 to 1.2.3 | MIT OR Apache-2.0 |
| `toml_edit` | https://github.com/toml-rs/toml | Rust | `crates/toml_edit/CHANGELOG.md` at `4e78d0dd50` | 0.2.0 to 0.25.22 | MIT OR Apache-2.0 |
| `toml_datetime` | https://github.com/toml-rs/toml | Rust | `crates/toml_datetime/CHANGELOG.md` at `4e78d0dd50` | 0.5.0 to 1.1.3 | MIT OR Apache-2.0 |
| `toml_parser` | https://github.com/toml-rs/toml | Rust | `crates/toml_parser/CHANGELOG.md` at `4e78d0dd50` | 1.0.0 to 1.1.7 | MIT OR Apache-2.0 |
| `toml_writer` | https://github.com/toml-rs/toml | Rust | `crates/toml_writer/CHANGELOG.md` at `4e78d0dd50` | 0.1.0 to 1.2.0 | MIT OR Apache-2.0 |
| `serde_spanned` | https://github.com/toml-rs/toml | Rust | `crates/serde_spanned/CHANGELOG.md` at `4e78d0dd50` | 0.6.0 to 1.1.3 | MIT OR Apache-2.0 |
| `burntsushi` | https://github.com/BurntSushi/toml | Go | GitHub Releases, pages 1 and 2; the commit history from v0.1.0 to v0.3.1, which have no notes | v0.1.0 to v1.6.0 | MIT |
| `go-toml` | https://github.com/pelletier/go-toml | Go | GitHub Releases, pages 1 to 6, the v1 and v2 lines | v0.2.1 to v2.4.3 | MIT |
| `tomlyn` | https://github.com/xoofx/Tomlyn | C# | the historical `changelog.md` at `b8b60d2c32`, and GitHub Releases, pages 1 to 6 | 0.1.1 to 2.11.6 | BSD-2-Clause |
| `tomlet` | https://github.com/SamboyCoding/Tomlet | C# | `CHANGELOG.md` at `2bc983ba4b` (the project publishes no GitHub Releases) | 1.0.0 to 7.0.0 | MIT |
| `cstoml` | https://github.com/prozolic/CsToml | C# | GitHub Releases, pages 1 to 4; the commit history for v1.0.1 to v1.0.6, which have no release, and for v1.1.1 to v1.1.4 and v1.1.6, whose entries only name the version | v1.0.1 to v1.8.6 | MIT |
| `nett` | https://github.com/paiden/Nett | C# | `RELEASENOTES.md` at `21539040827a` (the project publishes no GitHub Releases); the commit history for v0.9.1 and v0.9.2, which have no notes | v0.4.0 to v0.15.0 | MIT |
| `tommy` | https://github.com/dezhidki/Tommy | C# | GitHub Releases; the commit history for v2.0.0 and v3.0.0, whose notes only summarize their fixes | v1.0.0.0 to v3.1.2 | MIT |
| `smol-toml` | https://github.com/squirrelchat/smol-toml | JavaScript | GitHub Releases, pages 1 to 3, and the advisories they cite | v1.0.0 to v1.9.1 | BSD-3-Clause |
| `tomlplusplus` | https://github.com/marzer/tomlplusplus | C++ | the Fixes sections of `CHANGELOG.md` at `5b86d1a82b` | v0.2.0 to v3.5.2 | MIT |

Every source was read on 2026-12-23. The SHA-256 of every changelog read is in its file's header.
Each fix's scenario was then found in its commit or pull request, usually as the regression test it added, read from
a blobless clone (`git show`); where a fix added no test, the issue it closes or the commit itself gave the scenario.

No upstream file is committed, and no upstream text is copied beyond a short summary in the catalogue's own words.
Inputs restate a few lines of a permissively licensed regression test, naming it in `reason`, or are written for the
row (`expectation` `derived`, with the working in `reason`). Every library here is permissively licensed.

## What is catalogued

Every entry, in every release, that fixes a defect or addresses an issue, security advisories included. New
features, TOML-version support, performance work, refactors and documentation fixes are not, and neither are CI and
build changes that never reached a published package. Each file's header says what it left out. Three rules decide
the remaining cases:

* **A port and its original are not independent evidence.** `tomllib` is `tomli` vendored into CPython (PEP 680):
  its file holds only the two changes CPython made itself, and the two tomllib entries that are tomli fixes are
  catalogued once, under `tomli`. None of the other libraries is a port of another. go-toml v2 is a rewrite of v1 in
  the same repository and both lines are one file; Tomlyn 1.0 is a redesign and its notes are catalogued like any
  other release's.
* **The toml-rs crates share one parser and writer.** A fix in several crates' changelogs is listed in each crate's
  file, as its notes list it, and counted once below: 38 fixes appear in more than one crate,
  with 52 extra listings.
* **Shared test suites are one lineage.** Many fixes in many libraries are toml-test cases that started to pass. A
  row restating a toml-test case cites it; two libraries fixing the same toml-test case are one piece of evidence.

Fix commits that no release note lists yet (go-toml #1111, #1113 and #1114; smol-toml #76; CsToml PR #130 and later;
Tommy #35) are not catalogued, and the headers say so. CsToml, Nett and Tommy published some versions with no notes,
or with notes that only summarize their fixes; for those the commits between the tags were read instead. Neither are the fixes listed for a library's first release (Tomlyn 0.1.0), since no earlier
release had the defect.

## Classes

| Class | Rows | Meaning |
|---|---:|---|
| `applies` | 1,187 | The row carries the fix's scenario and runs: Bodu must do what the fix established |
| `dialect` | 69 | The row runs, asserting Bodu's documented behaviour where it deliberately differs; `reason` cites the Bodu document or the TOML specification section |
| `n/a` | 447 | The fix concerns an API Bodu does not have, the library's language or runtime, a platform, packaging, performance only, or exception message text; `reason` says which |
| `unknown` | 3 | No scenario could be found; `reason` names what was read |

That is 1,070 fix listings, 1,018 distinct fixes, in 1,706 rows.

| Library | Fixes | Rows | applies | dialect | n/a | unknown |
|---|---:|---:|---:|---:|---:|---:|
| tomli | 27 | 61 | 47 | 6 | 8 | 0 |
| tomllib | 2 | 2 | 0 | 0 | 2 | 0 |
| toml | 118 | 173 | 129 | 14 | 28 | 2 |
| toml_edit | 107 | 143 | 85 | 11 | 47 | 0 |
| toml_datetime | 8 | 18 | 12 | 3 | 3 | 0 |
| toml_parser | 18 | 30 | 21 | 1 | 8 | 0 |
| toml_writer | 1 | 2 | 2 | 0 | 0 | 0 |
| serde_spanned | 1 | 1 | 0 | 0 | 1 | 0 |
| burntsushi | 64 | 103 | 73 | 4 | 26 | 0 |
| go-toml | 183 | 273 | 197 | 10 | 66 | 0 |
| tomlyn | 93 | 166 | 128 | 5 | 32 | 1 |
| tomlet | 53 | 116 | 103 | 1 | 12 | 0 |
| cstoml | 54 | 110 | 92 | 1 | 17 | 0 |
| nett | 48 | 79 | 67 | 3 | 9 | 0 |
| tommy | 34 | 70 | 64 | 1 | 5 | 0 |
| smol-toml | 35 | 67 | 52 | 4 | 11 | 0 |
| tomlplusplus | 224 | 292 | 115 | 5 | 172 | 0 |
| **Total** | **1,070** | **1,706** | **1,187** | **69** | **447** | **3** |

Some kinds of fix are classed the same way throughout:

* **Exception message wording** is `n/a`: the input was rejected before and after the fix. An **error position**
  that Bodu also reports is a `unit` row: `TomlFormatException.LineNumber`, `ColumnNumber` and the byte-true
  `Offset`, and `TomlSerializationException.LineNumber`, `ColumnNumber` and `Path`.
* **Comments** are kept by a node tree parsed with `TomlNodeOptions.PreserveComments`, so a fix about a comment that
  was lost, moved or repeated is a `roundtrip` row with the option `PreserveComments=True`, or a `unit` row.
* **Format-preserving editing** beyond comments (whitespace, the radix or quoting an integer or string was written
  in) is `n/a`: Bodu writes one normalized layout. So is a writer's **layout choice** (blank lines, indentation, line
  wrapping) where the fix changes no data.
* **Language specifics** are `n/a`: Go struct tags, embedded structs and pointers; C++ compilers, linkage, memory
  safety and the exceptions-disabled mode; JavaScript numbers beyond 2^53 and Temporal objects; Python versions.
  Where Bodu's serializer has the same concern (a type mismatch, an ignored member, a null value, a recursive model),
  the row is a `unit` row in Bodu's terms.
* **A writer's choice between equivalent spellings** (literal or basic strings, inline or header tables, `+inf` or
  `inf`) is checked as Bodu documents it: `Utf8TomlWriter` writes basic-quoted strings, bare or basic-quoted keys,
  `inf`, `-inf` and `nan`, inline tables only as array elements, and every sub-table under a header. Where the fix is
  about a property of the output (the value survives), the row is a `roundtrip`.

## Row format

Each file is printable ASCII with LF line endings: the header lines, then
`library,version,reference,summary,class,case,kind,options,input,expected,expectation,reason`, quoted as RFC 4180.
`reference` is an issue (`#123`), a pull request (`PR #123`), a commit (ten hex digits) or empty; a security
advisory's id is in the summary. A fix that needs several rows numbers them in `case`; the rows of one fix share its
version, reference and summary.

`input` and `expected` use the escapes `\n`, `\r`, `\t`, `\0`, `\\`, `\xHH` (one byte) and `\u{H...}` (a scalar's
UTF-8 bytes); every other character stands for itself. The decoded bytes are what the reader sees, so invalid UTF-8,
a byte order mark or a bare CR is written with `\x`. Tagged JSON that contains a JSON escape doubles its backslash in
the field (`"a\\nb"` in the CSV is the JSON string `a\nb`).

| Kind | `input` | `expected` |
|---|---|---|
| `parse` | the TOML document | its toml-test tagged JSON, compact |
| `reject` | the TOML document | `TomlFormatException` |
| `write` | the value as tagged JSON | the exact text `Utf8TomlWriter` writes |
| `write-reject` | the value as tagged JSON | the exception type the writer throws |
| `roundtrip` | the TOML document | empty, or the exact text written |
| `unit` | `<TestClass>.<MethodName>` of the typed test to write | empty |

| Option | Maps to | Values |
|---|---|---|
| `SpecVersion` | `TomlReaderOptions.SpecVersion`, `TomlDocumentOptions.SpecVersion` and, with `PreserveComments`, `TomlNodeOptions.SpecVersion` | `V1_0` (Bodu's default, used when the option is absent) or `V1_1` |
| `PreserveComments` | `TomlNodeOptions.PreserveComments`; `roundtrip` rows only | `True`, or absent |
| `MaxDepth` | the reader, document and writer `MaxDepth` | an integer; no row needs it today |

`TomlWriterOptions.SpecVersion` is not mapped: the writer always emits text valid under both versions
(`TomlSpecVersion.cs` remarks). A fix that only TOML 1.1.0 allows has a `SpecVersion=V1_1` row and, where Bodu's
TOML 1.0.0 default answers differently, a `dialect` row for the default.

`expectation` says where `expected` comes from: `upstream` (the fix's own test), `spec` (TOML 1.0.0 or 1.1.0, or a
toml-test case), `derived` (worked out, with the working in `reason`) or `oracle:tomllib-3.11` (Python 3.11.15's
`tomllib`, a TOML 1.0.0 reader, run over the row's input).

## How the rows run

`TomlReleaseNoteCorpusTests` in `Bodu.Text.Toml.Test` runs the rows, in the Regression tier, from copies of these
files embedded under `Fixtures/ReleaseNotes/`. It pins the counts above and checks that the copies match these files
and that each `unit` row names a test that exists.

* **`parse`** reads `input` with `TomlDocumentReader`, builds a model of tables, arrays and typed leaves from its
  token stream, and compares it with `expected` semantically, as `TomlTestCorpusTests.AssertMatches` and
  `AssertLeaf` do: integers by value, floats by value with `nan`, `inf` and `-inf` by kind, offset date-times by
  instant, local kinds by value, every fraction truncated to the 100-nanosecond tick Bodu keeps. A `parse` or
  `reject` row was also run through `TomlDocument.Parse` and, at the default version, `TomlNode.Parse`; every surface
  agreed.
* **`reject`** passes when the reader throws exactly `TomlFormatException`; any other exception fails.
* **`write`** builds the tagged JSON with `Utf8TomlWriter` calls (`WriteStartTable`, `WritePropertyName`, the typed
  `Write*` methods, `WriteStartArray`) in the JSON's own order, and compares the bytes written with `expected`.
* **`roundtrip`** reads `input` with `TomlDocument.Parse`, writes `RootElement.WriteTo(Utf8TomlWriter)`, reads that
  again, and compares the two readings; a non-empty `expected` must also equal the text written. With
  `PreserveComments=True` it goes through `TomlNode.Parse` and `TomlNode.WriteTo` instead, and every comment in
  `input` must also be in the text written.
* Each row has a 10-second timeout, so a parser that loops forever fails rather than hangs, and the nesting rows
  (up to 10,001 levels) check that Bodu rejects deep input cleanly instead of overflowing the stack.

Of the 1,706 rows, 1,120 run this way, and 136 are `unit` rows that describe a typed test. The `n/a` and `unknown`
rows run nothing but keep the record.

## What the catalogue found

**All 1,120 runnable rows pass**, and so do the typed tests the 136 `unit` rows name. The first run against Bodu found
these defects, each fixed test first:

- **#826 and #827** (fixed by #830). `[Include]` on a property with no public accessor was ignored (Tomlyn 2.4.0 #121),
  and `ObjectCreationHandling.Populate` dropped what was read into a get-only object member. The Tomlyn 2.2.1 row
  (`2ea74fc`, case 2) now writes with get-only populated members.
- **#831.** A finite float outside the `float` or `Half` range read as an infinity (go-toml v1.8.0, PR #388). It is now
  a serialization error, as an integer overflow is; `inf`, `-inf` and `nan` read as before. #910, found while fixing
  it, applies the same range check to `TomlValue.TryGetValue<float>` and `Utf8TomlReader.TryGetSingle`.
- **#832.** An error about a key was reported at its value (go-toml v2.4.0, PR #1069). A redefined key, a dotted key
  over a value, and a dotted key that extends an inline table or a header's table are now reported where the key
  starts.
- **#857.** A type that hides a base field, or a base property of another type, with `new` was rejected as mapping two
  members to one key (tomlet 1.3.5, `30044159ba`). Only the most derived declaration of a name is now a member, in
  the Bencode and YAML serializers too.
- **#858.** A missing required member's `TomlSerializationException.Path` stopped at the member that holds it (Tomlyn
  1.0.0, `ed08af40e2`). It now names the member, `Name` at the root and `Inner.Name` below it, in YAML too.
  `BencodeSerializationException` has no `Path`, so the fix does not apply to Bencode.
- **#859.** A delegate member was serialized as an object of its own members and failed on `MethodInfo`
  (BurntSushi/toml v0.4.0, `e9b5b17cf9`). Delegates, reflection types and pointers now fail with
  `NotSupportedException` naming the member's type, in Bencode and YAML too. The row now names
  `TomlSerializerTests.Serialize_WhenMemberTypeIsUnsupported_ShouldThrowNotSupportedException`.
- **#860.** A misplaced digit separator was reported past the end of the number (toml 1.0.2, toml_edit 0.25.2 and
  toml_parser 1.0.9, `5a7b742018`). It is now reported at the separator, in integers of every radix and in floats.
- **#861.** A case-insensitive `TomlNode.Parse` kept only the second of two keys that differ only in case (toml 1.1.7,
  `ee71246d38`, case 1). It now throws `TomlFormatException` where the second key starts; `BencodeNode.Parse` had the
  same defect and the same fix.
- **#862.** A `TomlObject` that rejected a duplicate key left the values it was given attached to it (toml 1.1.7,
  `ee71246d38`, case 2). A failed add or construction now leaves every value with the parent it had, and so does a
  `BencodeObject`. #909, found while fixing it, does the same for an insert or construction of a `TomlArray` or
  `BencodeArray`.
- **#863.** A float literal beyond the binary64 range reads as an infinity, which no Bodu document said. The
  `GetDouble` remarks and the `double` row of `builtin-converters.md` now say so, and toml 0.4.2 (`3322bcd086`,
  case 2) and toml_edit 0.18.0 (`234025daea`), which reject `a = 9e99999`, became `dialect` rows that expect `inf`,
  citing the remarks of `TomlDocumentReader.GetDouble`.
- **#1425.** A float read into a `decimal` member kept 15 significant digits (CsToml v1.8.6, PR #115). It now keeps
  every digit of the literal that a `decimal` can hold.
- **#1426.** A local `DateTime` within the machine's offset of either end of the calendar failed with
  `ArgumentOutOfRangeException` on write (Nett v0.12.0, #25). It is now a serialization error. An unset member, which
  is what Nett's fix is about, was always written.
- **Nesting past the limit.** The tables of headers and dotted keys were counted apart from inline tables and arrays, so
  a document could nest far past 64 levels and overflow the stack (toml++ v3.5.0, #242, cases 5 and 6). Every level now
  counts from the root of the document.

One finding is open:

- **#1427.** Immutable and read-only collections, which the serializers do not support, are written as tables of their
  properties rather than refused (CsToml v1.8.0, PR #76). The row is `n/a` until Bodu maps these types.

Every other difference from a fix is a documented dialect difference: leap seconds, year 0000, offsets beyond 14
hours, the nesting limit of 64, integers outside the signed 64-bit range, the sign of `nan`, a float beyond the
binary64 range, TOML 1.1.0 syntax under the TOML 1.0.0 default, no integer-to-double conversion in the serializer,
and the writer's single layout.
