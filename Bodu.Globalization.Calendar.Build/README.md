# Bodu.Globalization.Calendar.Build


> **API stability - Preview.** The MSBuild surface - the `NotableDatePack` item and the
> properties that configure it - is largely settled but is still being finalized ahead of the 1.0
> release and may change; breaking changes can land in a minor version until then.
>
> This package is **not published to nuget.org** - see the
> [package matrix](../docs/docs/package-matrix.md#not-published-to-nugetorg). Pack it from a clone
> into a local feed, or import its `.targets` from the clone; a `ProjectReference` alone compiles
> nothing. The [MSBuild integration guide](../docs/guides/calendar/tooling/msbuild-integration.md)
> shows both routes.

MSBuild integration for Bodu notable-date rule packs: `NotableDatePack` items compile XML/JSON
documents to sealed `.bcal` binary packs during build, incrementally, via the `bodu-calendar` tool.

```xml
<ItemGroup>
  <NotableDatePack Include="rules\holidays.xml" />
  <NotableDatePack Include="rules\corporate.json" ResolverDir="rules\shared" />
</ItemGroup>
```

Each item compiles to `<Filename>.bcal` under the intermediate output path and is copied beside the
application output, ready for `NotableDateResourceLoader.LoadBinary`. Compilation is incremental -
an unchanged document is never recompiled, and the format's byte-stable output keeps downstream
up-to-date checks sound. An invalid document fails the build with the tool's stable `BODU-CAL-*`
diagnostic lines in the log. A design-time build, which Visual Studio runs for every project it
loads, compiles nothing: it lists each pack for copying to the output directory, and the next build
compiles it.

| Override | Purpose |
|---|---|
| `NotableDatePackOutputPath` | The directory receiving compiled packs (default: `$(IntermediateOutputPath)bcal\`). |
| `NotableDatePackCopyToOutput` | Set `false` to keep packs out of the project output directory. |
| `ResolverDir` (item metadata) | A directory whose `<name>.xml` / `<name>.json` files satisfy the document's imports. |
| `BoduCalendarTaskAssembly` / `BoduCalendarToolDll` | Advanced: repoint the task or tool assemblies (used by the repository's own integration tests). |

The package ships as build tooling only (`DevelopmentDependency`): the task assembly under
`tasks/`, the `.targets` under `build/`, and the framework-dependent `bodu-calendar` binaries under
`tools/`, invoked through `dotnet exec --roll-forward Major` so any newer installed runtime works.
See the [binary rule packs guide](../docs/guides/calendar/binary-rule-packs.md) for the format
contract.

## Building and testing

To build this package from source and run its tests, see [CONTRIBUTING.md](https://github.com/bslater/bodu/blob/master/CONTRIBUTING.md).

## License

MIT. © Bodu Pty. Ltd.
