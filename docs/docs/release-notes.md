---
title: Release notes
---

# Release notes

Every Bodu release moves one or both of the two version streams, Stable and Preview, as [versioning, stability, and support](versioning-and-support.md) explains. This page says what to change when you upgrade and lists every release. Each release's full notes, with every fix and the issue behind it, are on its [GitHub release](https://github.com/bslater/bodu/releases).

## Upgrading to 1.4.0

1.4.0 moves every Stable package to 1.4.0 with fixes and additions, and the preview stream stays at 0.7.2. No public member is removed or changed. The [1.4.0 release notes](https://github.com/bslater/bodu/releases/tag/v1.4.0) list every fix and the issue behind it; this section covers what can need a change in your code. If you are moving from a release before 1.3.0, read the [1.3.0 release notes](https://github.com/bslater/bodu/releases/tag/v1.3.0) as well: 1.3.0 replaced `WeekPattern` with `DayOfWeekSet` and promoted ten packages to Stable.

### Update your package references

- **Move every Stable Bodu package to 1.4.0 in the same change.** No public member is removed or changed, so code that builds against 1.3.0 builds against 1.4.0.
- **`Bodu.Financial.DependencyInjection` depends on `Microsoft.Extensions.Logging.Abstractions`**, which it uses to report a monetary-context reload it rejects.
- **The IMF, Yahoo, and OFX providers stay at 0.7.2.** They depend on the 1.3.0 Stable packages and run beside the 1.4.0 ones you reference.

### Breaking changes

None.

### Behavior changes to check

These changes need no code change to compile, but they can change what your code sees at run time.

- **Look-alike letters no longer pass for ASCII ones.** Several readers of ASCII text changed the case of their input with .NET's invariant casing, which also maps U+017F LATIN SMALL LETTER LONG S (`ſ`) to `S` and U+212A KELVIN SIGN (`K`) to `k`. Text that holds either character now fails as any other character outside the format does:
  - `Bodu.Text.Encoding`: Bech32 strings, in `Decode`, `TryDecode`, `IsValid`, `DecodeToBytes`, and `TryDecodeToBytes`, and the names `BinaryEncodings.Get` resolves.
  - `Bodu.IO.Hashing`: the symbols `Crockford32` reads.
  - `Bodu.Core`: the letter masks and format strings of `DayOfWeekSet` and `MonthSet`.
  - `Bodu.Globalization.Recurrence`: cron month and day names and `@` macros, the `BYDAY` and `WKST` weekdays of an RRULE, and the designators of an `AnchoredInterval` duration.
  - `Bodu.Financial.Serialization.Json`: currency codes read under `FinancialJsonPolicy.Lenient`.
  - The five regional calendar data packs: the country codes that `LoadResource` and `CreateService` take.
- **The YAML reader rejects a `%TAG` handle that holds a letter or digit outside ASCII**, which YAML 1.2 does not allow in a named handle.
- **The YAML reader rejects a `\U` escape from `\U80000000` to `\UFFFFFFFF`** with the `YamlFormatException` that `\U7FFFFFFF` raises, since none of them names a Unicode character. It read such an escape as the character of its lowest byte, so `"\UFFFFFF41"` read as `A`.
- **`Base62.GetMaxDecodedLength` returns the character count**, a bound the decoded length never exceeds, where it returned about three-quarters of it and was too small for text that leads with `0` digits.
- **The notable-date cache resolves and stores a territory under one normalized form.** `CachingNotableDateService` trims the territory and upper-cases its ASCII letters, then resolves and caches that one form, so `" SE"` resolves Sweden's dates where it resolved none, and can no longer empty Sweden's cached year for every later caller. A territory that holds a character outside ASCII is resolved on every call and never cached. A custom `INotableDateCache` should normalize its keys the same way, as [writing a cache backend](../guides/calendar/caching/custom-backend.md) describes.
- **The non-generic `TomlStringEnumConverter`, `BencodeStringEnumConverter`, and `YamlStringEnumConverter` carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`**, because each reads an enumeration's members and creates its converter at run time, and the generic forms annotate `TEnum` to keep the enumeration's public fields. A project that runs the trim or AOT analyzers now sees IL2026 and IL3050 where it creates a non-generic converter, and IL2091 where it closes a generic one over a type parameter without the same annotation. The generic converter, registered for each enumeration, needs neither attribute.
- **A `TomlReaderState` keeps the containers it was taken in.** `Utf8TomlReader.CurrentState` returned a state that shared the reader's record of the open arrays and inline tables, which the reader kept writing to, so a state taken inside one changed as the reader read on, and a reader resumed from it could fail on valid TOML. A state now holds its own copy, so `Equals` compares the open containers by value.
- **A copy of a `Utf8BencodeReader` or `Utf8YamlReader` reads on its own.** A copy, such as an assignment makes, shared the reader's record of the containers it was in, so reading the copy moved the reader it was copied from: a converter that looked ahead on a copy lost the entries the copy read, or saw a valid document rejected. A copy now goes on from the token it was taken at and leaves the original where it was, as a copy of `Utf8JsonReader` does.
- **The TOML and YAML writers finish a write through a destination that returns short spans.** An `IBufferWriter<byte>` whose `GetSpan` returns fewer bytes than it was asked for, which the interface does not allow, now receives a TOML document, and each line of YAML, a span at a time, where 1.3.0 threw once a span was too short for what it wrote into it. A destination that returns an empty span gets the `ArgumentException` that `Span<T>.CopyTo` throws.
- **`BigDecimal` limits its scale to 1,000,000 fractional digits.** A negative scale was already limited to -1,000,000; a positive one was not, so text such as `1E-2147483647` parsed to a value whose `ToString` threw, and whose rounding and arithmetic computed a power of ten of that size, for hours. The constructor now throws `ArgumentOutOfRangeException` for a scale that is still above 1,000,000 once the unscaled value's trailing zeros are taken from it, `Parse` and `TryParse` treat text naming such a value as malformed, `Multiply` and `Pow` throw `OverflowException` for a result that would need a larger scale, and `Divide` throws `ArgumentOutOfRangeException` for a requested scale above it. `BigDecimalJsonConverter` reports a scale outside either bound as `JsonException`, where a scale below -1,000,000 escaped as the constructor's `ArgumentOutOfRangeException`. See [working with `BigDecimal`](../guides/numerics/bigdecimal.md).
- **Calendar diagnostics from XML text carry a position.** `NotableDateValidationDiagnostic.ToString()` appends `(line N, position M)` when a diagnostic has one, and two diagnostics that differ only in position no longer compare equal.
- **Exceptions change type or message.**
  - `NotableDatePluginLoader.LoadFrom` reports a plugin type that cannot be created, such as an open generic type, `void`, or a `ref struct`, as the `PluginActivationException` it documents, where an `ArgumentException` or a `NotSupportedException` escaped.
  - `Bech32.DecodeToBytes` reports a data part that does not convert to whole bytes with a message that says so, where it gave the data-alphabet message with its placeholder unfilled.

### What is new

- **Monetary contexts from configuration.** `FinancialOptions` carries a default monetary context and named ones, bound from the `Financial` configuration section, with a `MonetaryRoundingMode` that covers the five `MidpointRounding` modes and stochastic rounding. The new `IMonetaryContextResolver` (`Default`, `Get`, `TryGet`) follows `IOptionsMonitor<FinancialOptions>`, so a configuration reload changes the contexts it returns without a restart, and a reload with invalid settings is logged and leaves the previous contexts serving. See [configuring monetary contexts](../guides/financial/dependency-injection.md#configuring-monetary-contexts).
- **UTF-8, buffer-writer, and GUID overloads for Base45 and Base62**, the shapes the other five encodings of the `IBinaryEncoding` family already had: `DecodeFromUtf8`, `EncodeToUtf8`, `TryEncodeToUtf8`, `Encode` and `EncodeToUtf8` into an `IBufferWriter<T>`, and `Encode(Guid)`, `DecodeGuid`, and `TryDecodeGuid`. See [Base45](../guides/text-encoding/base45.md#utf-8-buffer-writers-and-guids) and [Base62](../guides/text-encoding/base62.md#utf-8-buffer-writers-and-guids).
- **Delimited, DotEnv, and INI input read in blocks.** `Utf8DelimitedReader`, `Utf8DotEnvReader`, and `Utf8IniReader` gain a constructor that takes an `isFinalBlock` flag and a `DelimitedReaderState`, `DotEnvReaderState`, or `IniReaderState`, with the `CurrentState` and `IsFinalBlock` properties, as `Utf8TomlReader` has, so input that arrives in pieces can be read token by token without being gathered whole first. A record, entry, or line that a block cuts short is left unread for the next block's reader, which resumes from `CurrentState`; a CRLF, a quoted field, or a character split between blocks reads as it does in one pass, and line numbers and error positions count from the start of the whole input. The existing constructors read their bytes as the whole input, as before. See [streams and token-level I/O](../guides/formats/streaming.md).
- **Calendar diagnostics point at their source.** `NotableDateValidationDiagnostic` gains `LineNumber` and `LinePosition`, counted from one. A document loaded from XML text points each diagnostic at the element or attribute it concerns, a diagnostic about an import at the loaded document's `Import` or `Use` element, and a JSON-subset syntax error at the character the reader stopped at; documents made with the builder, and `.bcal` packs, carry no position. See [validation diagnostics](../guides/calendar/validation-diagnostics.md).
- **Faster TOML, YAML, Bencode, DotEnv, INI, and Delimited, and faster Numerics and Financial JSON converters.** The serializers read an object's members into reused buffers and match each key on its UTF-8 bytes, and write straight to UTF-8 from state they keep between calls, so serializing an object allocates nothing in TOML, YAML, Bencode, DotEnv, and INI, and 256 bytes a call in Delimited. The document models and node trees hold their rows unboxed in reused buffers and decode strings and keys only when they are read, the readers scan plain text a vectorized run at a time, and YAML reads a document of block mappings and sequences in one pass, as its serializer writes them and as most configuration files are written: plain and one-line quoted scalars, comments, document markers, empty collections, and LF or CRLF line breaks. The `Bodu.Numerics.Serialization.Json` and `Bodu.Financial.Serialization.Json` converters match property names and parse their values on the token's UTF-8 in place, and write without intermediate strings. Every result, error, and byte of output is the same as before, except through a destination that returns shorter spans than it was asked for, as [Behavior changes to check](#behavior-changes-to-check) describes. In our benchmarks on .NET 10, a 1 MB catalog serializes in 0.17 to 0.21 times as long as with 1.3.0 in TOML, YAML, and Bencode, deserializes in 0.13 to 0.53 times, and parses into a `TomlDocument`, `YamlDocument`, or `BencodeDocument` in 0.06 to 0.40 times, the TOML and YAML documents allocating 128 bytes or less where they allocated 16 MB and 29 MB; the Financial converters read their object forms in 0.24 to 0.85 times the time, the Numerics ones in 0.76 to 0.88 times. Set against `System.Text.Json`'s reflection-based serializer reading and writing the same data as JSON, Bencode takes 0.73 to 1.06 times its time, TOML 0.79 to 1.15 times, YAML 0.78 to 1.31 times, DotEnv and INI 0.94 to 1.07 times, and Delimited 0.61 to 1.02 times. The gains on .NET 8 are of the same order.
- **`Bodu.IO.Compound`, `Bodu.Text.Encoding`, `Bodu.Text.Toml`, `Bodu.Text.Bencode`, and `Bodu.Text.Yaml` are declared AOT-compatible**, so the trim and AOT analyzers check them on every build. The TOML, Bencode, and YAML readers, writers, and node and document models raise no warning, and the reflection-based serializers keep the attributes they already carried. See [trimming and native AOT](topics/trimming-and-native-aot.md).

## Release history

| Release | Published | What it shipped |
|---|---|---|
| 1.4.0 | This release | Every Stable package at 1.4.0, with the fixes and additions above. |
| [1.3.0](https://github.com/bslater/bodu/releases/tag/v1.3.0) | 2026-10-16 | Every Stable package at 1.3.0, ten packages promoted to Stable, and the Experimental providers at 0.7.2. |
| [`Bodu.Globalization.Calendar` 1.0.1](https://github.com/bslater/bodu/releases/tag/Bodu.Globalization.Calendar-1.0.1) | 2026-10-01 | Out of band: working-day lookups no longer overflow the stack. |
| [`Bodu.Core` 1.0.1](https://github.com/bslater/bodu/releases/tag/Bodu.Core-1.0.1) and [`Bodu.Security.Cryptography` 1.2.0](https://github.com/bslater/bodu/releases/tag/Bodu.Security.Cryptography-1.2.0) | 2026-10-01 | Out of band: further cryptography speed-ups, with the `Bodu.Core` internals they call. |
| [`Bodu.Security.Cryptography` 1.1.0](https://github.com/bslater/bodu/releases/tag/Bodu.Security.Cryptography-1.1.0) | 2026-09-29 | Out of band: Argon2 and cryptography speed-ups, and two conformance fixes after which data that AES-256-GCM-SIV sealed, and that AES-SIV sealed with an empty plaintext, in earlier releases does not decrypt. See [AEAD modes](../guides/cryptography/aead-modes.md). |
| [1.0.0](https://github.com/bslater/bodu/releases/tag/v1.0.0) | 2026-09-24 | The Stable stream at 1.0.0 and the preview stream at 0.7.1; every library targets `net8.0` and `net10.0`; `ArrayExtensions.Reverse` is renamed `ToReversed`. |
| [0.7.0](https://github.com/bslater/bodu/releases/tag/v0.7.0) | 2026-09-24 | 14 packages: the exchange-rate infrastructure, its dependency injection, nine providers, and the three caching packages. |
| [0.6.0](https://github.com/bslater/bodu/releases/tag/v0.6.0) | 2026-09-24 | 17 packages: the financial core, the calendar engine with its data packs and companions, recurrence, and the configuration bridge. |
| [0.5.0](https://github.com/bslater/bodu/releases/tag/v0.5.0) | 2026-09-23 | 25 packages: the foundation libraries, the format and text libraries, and the `.pst` readers. |

## Where to go next

- **[Versioning, stability, and support](versioning-and-support.md)** - the two streams, the tiers, and which releases receive fixes.
- **[Package matrix](package-matrix.md)** - every package with its tier and version.
- **[Getting started](getting-started.md)** - install commands and a first sample from each library.
