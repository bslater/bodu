# Bodu.Text.Serialization

> **API stability - Stable.** The public API surface is committed: breaking changes are reserved for a major-version bump per [SemVer](https://semver.org), except a deliberate break that is recorded in the release notes and in the package's `CompatibilitySuppressions.xml`. See [versioning and support](https://bslater.github.io/bodu/docs/versioning-and-support.html).

The shared serialization core for the Bodu `System.Text.Json`-shaped text serializers ([Bencode](https://www.nuget.org/packages/Bodu.Text.Bencode), [TOML](https://www.nuget.org/packages/Bodu.Text.Toml), [YAML](https://www.nuget.org/packages/Bodu.Text.Yaml), [Delimited](https://www.nuget.org/packages/Bodu.Text.Delimited), [DotEnv](https://www.nuget.org/packages/Bodu.Text.DotEnv), [INI](https://www.nuget.org/packages/Bodu.Text.Ini)). It carries the format-agnostic pieces those libraries have in common: the declarative attribute family, the shaping enums, the serialization callback interfaces, and the property naming policies - all in the single `Bodu.Text.Serialization` namespace, so one `[PropertyName]` or `NamingPolicy.CamelCase` works identically across every format.

## Installation

```shell
dotnet add package Bodu.Text.Serialization
```

Targets `net8.0` and `net10.0`. You rarely install this package directly - each per-format serializer package references it, so it arrives transitively with `Bodu.Text.Toml`, `Bodu.Text.Yaml`, and their siblings. Reference it directly only when a model assembly should carry the mapping attributes without depending on any specific format.

## API shape

| Type(s) | Role |
|---|---|
| `[PropertyName]` / `[Ignore]` / `[Converter]` / `[PropertyOrder]` / `[Required]` / `[Include]` / `[ExtensionData]` / `[Constructor]` / `[ObjectCreationHandling]` / `[NamingPolicy]` / `[UnmappedMemberHandling]` / `[StringEnumMemberName]` | The declarative member-shaping attribute family, rooted at `SerializationAttribute`. Applied once on a model, honored by every Bodu text serializer. |
| `IgnoreCondition`, `ObjectCreationHandling`, `UnmappedMemberHandling`, `KnownNamingPolicy` | The shaping enums the attributes and per-format options share (conditional omission, replace-vs-populate on read, unknown-key policy, attribute-addressable naming policies). |
| `IOnSerializing` / `IOnSerialized` / `IOnDeserializing` / `IOnDeserialized` | Serialization lifecycle callbacks a model opts into by implementing the interface. |
| `NamingPolicy` (with `CamelCase`, `SnakeCaseLower` / `SnakeCaseUpper`, `KebabCaseLower` / `KebabCaseUpper`) | Property naming policies converting CLR member names to wire keys. |

```csharp
using Bodu.Text.Serialization;

public sealed class Profile
{
    [PropertyName("display-name")]
    public string DisplayName { get; set; } = "Ada";

    [Ignore(Condition = IgnoreCondition.WhenWritingNull)]
    public string? Comment { get; set; }
}

// The same model serializes consistently through any sibling:
//   TomlSerializer.Serialize(profile)   ->  display-name = "Ada"
//   YamlSerializer.Serialize(profile)   ->  display-name: Ada
```

## Shared engine source

Beyond the compiled assembly, the package's repository folder also hosts the `shared/**` engine source - the metadata resolver (`MetadataResolver` / `TypeMetadata` / `PropertyMetadata`), the structural converter factories (nullable / dictionary / collection / object) with the binding and materialization code of their converters, the per-thread buffers an object's members and a collection's elements are read into (`MemberBuffer`, `ElementListCache<T>`), the enumeration converters' name table, which Bencode and TOML match on the UTF-8 bytes of a name, the public converter base classes, the serializer defaults enumeration, the per-thread write stack TOML and YAML share, and the converter pipeline - which the per-format packages compile into themselves under their format symbol (`BENCODE`, `TOML`, `YAML`, …). Its `shared/Dom/` folder holds the document-model code the formats have in common: the node array and the document element's array and object enumerators of Bencode and TOML, guarded by `BENCODE || TOML`, and the per-parse key cache through which TOML and YAML decode each distinct key once (`KeyStringCache`), guarded by `TOML || YAML`; YAML's document model, which resolves aliases, keeps its own. That source is a repository-level implementation detail: it ships inside each format assembly, not in this package, so this package stays a small attribute/contract library whose only dependency is `Bodu.Core`.

The line formats ([Delimited](https://www.nuget.org/packages/Bodu.Text.Delimited), [DotEnv](https://www.nuget.org/packages/Bodu.Text.DotEnv), [INI](https://www.nuget.org/packages/Bodu.Text.Ini)) wire every value as a string, so they share a smaller body of source instead, kept apart from `shared/**` in `flat/src/`: the member discovery and descriptors, the scalar classification and invariant scalar text (`InvariantScalarCodec`), the typed codecs that parse each scalar type from, and format it to, UTF-8 as `InvariantScalarCodec` does (`FlatScalarCodec<T>`), the typed member accessors (`FlatMemberAccessor<T>`, which fall back to reflection where dynamic code is not supported), the lookup that matches a key to its member on its UTF-8 bytes (`FlatNameLookup`), the exact reader of round-trip dates and times that the codecs, and YAML's date converters, try before the lenient parse (`RoundTripDateTimeParser`), the binder helpers DotEnv and INI share, the UTF-8 line cursor the three readers scan line endings and the byte-order mark with, and the output sink the three writers write through. Each line format compiles every file in it; the tests for it live once in `flat/test/`, compiled into each line format's test project.

## Building and testing

To build this package from source and run its tests, see [CONTRIBUTING.md](https://github.com/bslater/bodu/blob/master/CONTRIBUTING.md).

## License

MIT. © Bodu Pty. Ltd.
