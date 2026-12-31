# Code coverage strategy

This guide describes how Bodu measures test coverage, how to reproduce the
numbers locally, and the handful of cases where a literal "99% on one machine"
target is misleading - most importantly the SIMD/scalar split in
`Bodu.Security.Cryptography`.

## Measuring coverage

**coverlet is the authoritative basis.** The test projects reference
`coverlet.collector` (supplied centrally by `Directory.Build.targets`, gated on
`IsTestProject`), and its `line-rate` already uses the line basis this document
defines - see [Reading the numbers](#reading-the-numbers) - so the tool's number
and the project's working definition are the same number. `Microsoft.NET.Test.Sdk`
also brings the Microsoft **Code Coverage** collector; it remains available as a
secondary diagnostic, but reported figures come from coverlet.

Coverage must be collected against the **full** suite - the `regression`
tier - because the default `bvt` run deliberately excludes the exhaustive
vector tables and large sweeps that exercise many branches. `coverage.runsettings`
pairs that tier filter with a fully configured collector, so the ordinary
`regression.runsettings` run stays uninstrumented and fast. It leaves out one
part of the tier, the `Performance` tests, which time a library against
`System.Text.Json`: instrumentation slows only the library. The pair is run as:

```bash
# Collect (per project, into artifacts/coverage/raw/)
bld/collect-coverage.sh                          # every test project in bodu.slnx
bld/collect-coverage.sh --project <Project>/test/<Project>.Test.csproj
bld/collect-coverage.sh --shard 3/8              # one balanced slice, for CI

# Merge and publish
bld/merge-coverage.sh                            # -> artifacts/coverage/report/
pwsh tools/New-CoverageMatrix.ps1                # -> docs/articles/coverage-baseline.md
```

Pass the settings file, and **do not** also pass a `--collect` switch: a
command-line collector is a second, unconfigured instance whose exclusion lists
are empty, which silently readmits generated sources to the denominator.

**One framework.** Every test project targets each framework in
`$(BoduNetTargets)`, and an unrestricted `dotnet test` runs, and covers, each of
them. `bld/collect-coverage.sh` collects one, the same for every project: the
newest in `$(BoduNetTargets)` (net10.0 today), or the one `--framework` names, and
`environment.json` records it. Before it did, the script ran every leg and kept
whichever leg's file was written last, so a package's figure depended on the
finish order, and a file under a framework conditional, such as
`#if NET10_0_OR_GREATER` and its fallback, reported different line sets from
different projects, which the matrix's stale-numbering check reads as stale
data. Code compiled only for an older framework, such as a polyfill guarded by
`#if !NET9_0_OR_GREATER`, is outside the measured assembly and so outside the
denominator.

**A pull request collects what it touched.** `.github/workflows/coverage.yml`
collects every test project, in shards, on its weekly schedule and on dispatch.
On a pull request `bld/coverage-scope.sh` decides the scope from the changed
paths: each changed `<Project>/src/**` path selects that project's test project,
a diff that changes no production source collects nothing, and a change to
shared build configuration (`Directory.Build.props`, `Directory.Build.targets`,
`Directory.Packages.props`, `coverage.runsettings`, and the files under `bld/`
other than its Markdown and the artwork under `bld/artwork/` and `bld/icons/`)
or to `Bodu.Core/src/` defers the whole collection to the scheduled run, since
the per-project mapping would then be a full run in disguise. Documentation
and artwork cannot change what a test run covers, so a change to them under
`bld/` is judged like one anywhere else, by the production sources beside it
(#1376). `bld/policy/tests/test_coverage_scope.py`, which the Policy Gate runs,
holds the script to those cases.

The current measured figures live in [Coverage baseline](coverage-baseline.md).

`tools/Filter-CoverageXml.ps1` extracts a single assembly's results from a
Microsoft Code Coverage XML export for focused review.

## Reading the numbers

- **Generated code is excluded.** Microsoft Code Coverage drops `*.Designer.cs`
  resource accessors; coverlet does not. Compare like for like by filtering out
  `*.Designer.cs` before computing a percentage.
- **Partially-covered lines.** When block data is collected, Microsoft Code
  Coverage reports a line that took only some of its branches as
  *partially covered* and excludes it from `line_coverage`. The project's
  working definition of line coverage counts a line as covered when it executed
  at all, i.e. `(lines_covered + lines_partially_covered) / total`. coverlet's
  `line-rate` already uses that basis.
- **Defensive throws and closing braces.** Guard clauses that are unreachable
  through the public API (for example a validated enum's `default` switch arm,
  or a `Utf8JsonReader` "unexpected end" guard that the reader itself prevents)
  and coverlet's closing-brace artifacts will never reach 100% and are left
  uncovered by design.

## The 90% floor

Every collected package sits at or above **90% line coverage**, and
`bld/coverage-thresholds.json` holds a per-package floor at roughly its measured
rate (the measurement less the 0.5pp grace band, as
`tools/Update-CoverageThresholds.ps1` records it). The ratchet,
`tools/New-CoverageMatrix.ps1 -Check`, judges a package only when a collection
manifest names that package's own test project, `<Package>.Test`; a
shared-source unit only when every host's is named, and
`Bodu.Text.Serialization`, which has no test project of its own, only when
every format package that references it has its own named. A pull request's
run is diff-scoped, and the collected test projects load their dependencies, so
coverlet reports the few lines those tests happen to execute in `Bodu.Core` and
the like, which read as 90-point breaches of packages the run never measured
(#1371); such rows are listed as not judged instead, each with the test projects
no manifest names, the verdict says how many packages were judged, a run in
which no collected package could be judged fails rather than passing over
nothing, and an artifact whose manifests predate the project list is judged in
full. The list is only as good as the manifests: a diff-scoped job collects its
projects one invocation at a time, so a `--project` run's manifest keeps the
names of the one it replaces (#1372), and a project whose tests failed is named
by none and leaves no raw output, since the script removes its directory rather
than let the merge count the partial file coverlet wrote before the failure, so
the package is absent from the matrix as from the manifest (#1373). The ratchet
also fails for a judged package that has no floor, so a new package is gated
from its first collection. The floor is
a gate, not a target: a package well above it is not
"finished", and a package at it is not in trouble. What the invariant buys is
that a new gap has to be introduced deliberately - the ratchet is built to fail
the build before an untested subsystem can arrive quietly inside an otherwise
healthy package total. In `.github/workflows/coverage.yml` the ratchet fails
the aggregate job on a breach. It ran report-only until its floors had proven
stable on the default branch: the dispatched full run #299 and the scheduled run
#300 of 2026-11-01 both satisfied it for every collected package, and the floors
were then raised from run #300. Its outcome is written under a "Coverage
ratchet" heading in the job summary, a failure also raises an error annotation,
and the check's output is kept as `ratchet.txt` in the `coverage-report`
artifact, so a failure carries the check's own text rather than a bare exit
code.

Two consequences worth stating, because both were live questions while the floor
was being established:

- **A package total can hide an entire dead subsystem.** `Bodu.IO.Pst` read 79.9%
  overall while `PstDataTree.cs` - the `XBLOCK`/`XXBLOCK` layout every node payload
  above roughly 8&#160;KB uses - was 30 of 37 lines uncovered, because the whole
  reference corpus is small files whose nodes each fit one block. The number to
  interrogate is the shape of the gap, not the percentage.
- **Reaching the floor with unrelated lines is the failure mode the floor exists
  to prevent.** The honest fix for that package was a synthetic-container builder
  (`PstFixtureBuilder`), which authors a structurally valid PST in memory so the
  multi-block trees, the cyclic content encoding, the subnode index block and every
  validation guard can be reached at all. Where a corpus cannot produce a shape,
  author the shape; do not bank easier lines from elsewhere in the same package.

## Hardware-gated SIMD paths (the AVX512 split)

`Bodu.Security.Cryptography` ships hardware-accelerated implementations
(`ThreefishBlockCipher.{256,512,1024}.Avx512.cs`, the `Blake2bCore` /
`Blake2sCore` / `Blake3Core` `.Avx512.cs` shims, BLAKE3's 512-bit
`Blake3Core.Vector512.cs`, …) alongside scalar fallbacks. The JIT selects exactly one path per process
based on the CPU, so **no single machine can cover both**:

- On an **AVX512-capable** host the existing known-answer tests drive the
  `*.Avx512.cs` path to ~100%, and the scalar fallback drops correspondingly.
- On a host **without** AVX512 the scalar path is covered and every
  `*.Avx512.cs` file reports 0%.

These files are therefore **not a missing-test gap** - they are exercised by
the standard KAT suites; coverage simply depends on where the suite runs. The
report that prompted this work was collected on a non-AVX512 machine, which is
why those files appeared at 0%.

> **Measured correction (historical: it predates the SIMD-off assembly's linked
> known-answer suites, described under [The switch itself](#the-switch-itself)).**
> That reasoning holds for whichever path the host *can* execute, but it has been used
> to wave away both. Collected on an **AVX512-capable** host with
> `Bodu.Security.Cryptography.Simd.Test` in the merge, the split is:
>
> | Path | Covered / total | Rate |
> |---|--:|--:|
> | `*.Avx512.cs` intrinsic | 676 / 680 | 99.4% |
> | scalar reference | 327 / 993 | 32.9% |
>
> The scalar fallbacks are a **real** gap, not a hardware artifact:
> `ThreefishBlockCipher.1024.cs` sits at 8.3%, `.256.cs` at 19.0%, and `.512.cs`
> at 12.8%. The two-run merge is what should close this, but at the time
> `Bodu.Security.Cryptography.Simd.Test` ran **3 tests** against the main
> suite's 28,757 - the feature switch worked, the suite behind it was a stub. It
> now links the main suite's test infrastructure and fourteen of its known-answer
> source files.
>
> The symmetry is what makes this easy to miss: on a non-AVX512 machine the same
> gap is invisible, because there the scalar paths are the ones the KAT suite
> drives and the intrinsics read as 0% "by design". Whichever host you measure
> on, one side is under-tested and the other side's 0% supplies a ready
> explanation for it.
>
> Closing it means running the existing known-answer suites under the switch, not
> authoring new vectors.

### The dual pass - now automated

The two-run merge this section prescribes is wired into the tooling:

```bash
bld/collect-coverage.sh --project Bodu.Security.Cryptography/test/Bodu.Security.Cryptography.Test.csproj
bld/collect-coverage.sh --project Bodu.Security.Cryptography/test/Bodu.Security.Cryptography.Test.csproj --scalar
bld/merge-coverage.sh
```

`--scalar` re-runs the suite with `DOTNET_EnableAVX512F=0 DOTNET_EnableAVX512=0
DOTNET_EnableAVX2=0 DOTNET_EnableHWIntrinsic=0` into a parallel `<Name>.scalar`
directory. The two AVX-512 names are .NET 8's and .NET 10's; each runtime ignores
the other's.
ReportGenerator takes the maximum hit count per line, so merging the two yields
the union rather than either half. `.github/workflows/coverage.yml` runs the
scalar pass automatically in whichever job collected the crypto suite.

Measured effect of adding the second pass - no test code was written:

| | Intrinsic paths | Scalar paths | Package |
|---|--:|--:|--:|
| Native run only | 99.4% | 32.9% | 93.4% |
| Both passes merged | 99.4% | **99.0%** | **98.4%** |

`Bodu.Security.Cryptography` is the only package with hardware-gated dispatch, so
it is the only one that needs this; disabling intrinsics elsewhere would cost
wall clock for nothing.

**This does not retire the `n/a (hardware-gated)` classification** in
`tools/New-CoverageMatrix.ps1`. A single-pass local run on a machine without
AVX-512 still cannot execute the intrinsic files - every `*.Avx512.cs`, and the
512-bit `*.Vector512.cs` kernels, which the script classifies with them - and
reporting them as 0% there would be wrong. The classification stays for that case; after a dual pass it
simply never triggers, because neither path is unreachable any more.

The classification is decided **per package, by the host that ran that
package's own tests**. Every collection manifest records, beside the host's
`avx512Supported` and `arch`, the names of the test projects the shard
collected (`projects`; a `--project` or `--filter` run adds the names of the
manifest it replaces, since the raw directory keeps those results, #1372), and
the matrix gates a package's `*.Avx512.cs` and
`*.Vector512.cs` files on the manifest whose `projects` names `<Package>.Test`,
whatever the other shards saw. GitHub's hosted runners are a mixed fleet, and
judging AVX-512 availability across the whole fleet counted the cryptography
kernels as uncovered whenever the crypto shard landed on a runner without
AVX-512 while another shard had one, about 5pp below the floor (#1364).
`Bodu.Security.Cryptography.Simd.Test` runs with SIMD disabled and can never
reach the kernels, so it is not the deciding project. A package no manifest
names, as in an artifact written before manifests listed their projects, falls
back to the fleet-wide rule, with a warning, and the matrix's evidence section
says per package which shard decided it.

### ARM64: the AdvSimd and PMULL files

Argon2's 128-bit compression kernel is written once over portable `Vector128`
arithmetic and specialized by a five-member instruction-set shim, so nearly all
of it runs on x64. On an AVX2 host the kernel-sweep test drives the AVX2, SSSE3
and scalar kernels explicitly, whichever one dispatch picks, so one native pass
covers all three. The hybrid kernel ARM64 dispatches to is generic over the
same shim, and a test drives it over the SSSE3 shim on x64. Only the ARM64 shim,
`Argon2Core.AdvSimd.cs`, cannot run there: each of its members is an AdvSimd
instruction.

The GHASH and POLYVAL kernel behind GCM follows the same pattern. The carry-less
kernel is written once against a shim, and the GHASH tests drive every kernel
the processor supports, so an x64 pass covers the kernel, its PCLMULQDQ shim and
the scalar kernel. Only the ARM64 shim, `Ghash.PmullIsa.cs`, built on the
cryptography extension's `PMULL`, cannot run there.

scrypt's BlockMix kernel and the BLAKE2 compression kernels follow it too. Its 128-bit kernel is written once
over `Vector128` and specialized by a shim of three lane rotations; the scrypt
tests drive the SSE2 and scalar kernels explicitly on x64, so only the ARM64 shim,
`ScryptCore.AdvSimd.cs`, cannot run there. The BLAKE2 core tests likewise drive every
x64 kernel explicitly; BLAKE2b's 128-bit kernel reuses Argon2's shims, so its ARM64
shim is `Argon2Core.AdvSimd.cs` again, and BLAKE2s's is `Blake2sCore.AdvSimd.cs`.
BLAKE3's 128-bit kernels reuse the BLAKE2s shims, so on ARM64 they too run through
`Blake2sCore.AdvSimd.cs`; its 256- and 512-bit kernels are x64-only, and the
512-bit one, `Blake3Core.Vector512.cs`, is classified with the AVX-512 files.

`tools/New-CoverageMatrix.ps1` therefore treats a package's `*.AdvSimd.cs` and
`*.PmullIsa.cs` files as hardware-gated whenever the host that collected the
package's own test project is not ARM64 - judged from the `arch` field of that
shard's collection manifest, the same per-package rule as the AVX-512 files -
and reports them as `n/a (hardware-gated)` rather than 0%. As with the AVX-512
files, the rule applies only on positive evidence: a collection with no
recorded architecture reports the files as measured. The shims are not
untested: the ARM64 job in
`.github/workflows/build-test.yml` runs both cryptography suites on GitHub's
hosted ARM64 runner, where the Argon2 shim tests hold each member to its scalar
definition, the vector corpus runs through the AdvSimd kernel, the GHASH
tests hold the PMULL kernel to the RFC 8452 values and to a bit-serial reference,
and the scrypt tests hold the AdvSimd BlockMix kernel to RFC 7914's vectors and to
the scalar kernel.

### The switch itself

The dual pass closes the numbers but does not exercise the shipped `DisableSimd`
feature, which is a product contract rather than a coverage figure.
`Bodu.Security.Cryptography.Simd.Test` covers that separately: it sets the switch
through `runtimeconfig.template.json` and compiles in the published known-answer
suites for every SIMD-gated primitive, so the scalar fallbacks are held to the
same vectors as the accelerated paths.

The suites are **linked**, not duplicated, and not reached by referencing the main
test assembly - nothing there has to be unsealed or made visible. `KatCensus` is
deliberately excluded: `KatCensusTests` rewrites the committed `kat-census.txt`,
and a second writer in a second assembly would corrupt it.

Run on its own, that assembly executes the scalar implementations at 87-95% and
every Threefish `*.Avx512.cs` file at **0%** - measured proof that the switch is
engaged and the intrinsic path is not running. The BLAKE intrinsic files of the
time showed four lines of their static constructor, which initialized rotation
constants whenever the type was touched; no intrinsic compute code executed. The
BLAKE kernels have since moved to shim structs with no static state.

Adding it changed the package figure not at all, which is the point: it buys
confidence in the feature, and a second independent source of scalar coverage
should the environment-variable pass ever be removed.

## Stale paths across a folder or namespace refactor

Coverage is keyed by source-file path. When a report is collected - or several
runs are **merged** - across a commit that *moves or renames* source files, the
result silently double-counts: the old paths linger as **phantom entries at 0%**
that no longer exist on disk, sitting alongside the real entries for the renamed
files. The phantom rows drag every module aggregate down even though the live
code is well covered.

The flatten in **#528** (`Bodu.Financial.ExchangeRates.<Provider>` →
`Bodu.Financial.ExchangeRates`, moving `src/Financial.ExchangeRates.<Provider>/…`
to `src/Financial.ExchangeRates/…`) is the worked example. A report spanning that
commit listed the provider modules at 41-61% and every parser at 0%, when the
real per-file coverage was already healthy:

| File | Report (phantom path) | Actual (live path) |
|---|---|---|
| `EcbRateXmlParser` | 0% | 93.1% |
| `BoeRateCsvParser` | 0% | 93.9% |
| `RbaRateWorkbookParser` | 0% | 94.3% |
| `YahooChartResponseParser` | 0% | 87.7% |
| `OfxSpotRateHistoryResponseParser` | 0% | 94.6% |

**Remedy:** re-collect on a clean post-refactor checkout, **per project**, and
discard any row whose file path does not resolve on disk before computing a
percentage. A path that exists under two different folder spellings is the
tell-tale of a cross-refactor artifact, not a coverage gap.

The genuinely low spots this re-measurement surfaced were narrow - the
`OfxRateProvider` owned-client constructor path (now covered) and the
file-system feed/response/workbook caches' best-effort I/O swallow blocks. The
caches' `Store` `IOException` path is covered; their `UnauthorizedAccessException`
catches and `TryGet` read-fault catches are left uncovered by design per
[Reading the numbers](#reading-the-numbers) - the test process runs as root, so
permission denial cannot be forced, and a mid-read I/O fault is not reproducible
cross-platform.

## Source compiled into more than one assembly

`Bodu.Text.Serialization/shared/**` is not only shipped as its own assembly - it
is also `Compile Include`d directly into `Bodu.Text.Toml`, `Bodu.Text.Bencode`
and `Bodu.Text.Yaml`, each under its own format symbol. The `Link=` metadata
affects only IDE display, so the PDB document path - and therefore the Cobertura
`filename` - is the real on-disk path under `Bodu.Text.Serialization/shared/`.

Those lines consequently appear **once per host assembly**. ReportGenerator will
not collapse them, and it is right not to: they genuinely belong to three
different assemblies. Measured on a Toml + Bencode collection, the shared
`ConverterFactory.cs` appears twice, and summing the shared files across hosts
inflates them from 624 distinct lines to 2,360.

`tools/New-CoverageMatrix.ps1` therefore does two things no report filter can
express:

- reports the shared source once, as the synthetic unit
  **`Bodu.Text.Serialization (shared source)`**, whose coverage is the *union*
  across the hosts (a line counts as covered when any host covers it); and
- **subtracts** those files from the `Toml` / `Bencode` / `Yaml` rows, so the
  solution total does not count them once per host.

### There are six such sets, not one

The serializer core is the largest, but five more source sets are `Compile
Include`d across projects, and each gets its own synthetic unit. The table lives
at `$SharedSourceSets` in `tools/New-CoverageMatrix.ps1`; keep it in step with
the host csproj globs.

| Shared set | Synthetic unit | Compiled into |
|---|---|---|
| `Bodu.Text.Serialization/shared/**` | `Bodu.Text.Serialization (shared source)` | `Toml`, `Bencode`, `Yaml` |
| `Bodu.IO.Hashing/shared/**` (`CrcCore.cs`) | `Bodu.IO.Hashing (shared source)` | `IO.Hashing`, `IO.Pst`, `Formats.Outlook.Msg`, `Formats.Outlook.Pst` |
| `Bodu.Formats.Outlook/shared/**` (the MAPI decode layer) | `Bodu.Formats.Outlook (shared source)` | `Formats.Outlook.Msg`, `Formats.Outlook.Pst` |
| `shared/Caching/**` | `Caching (shared source)` | `Financial.ExchangeRates.Caching`, `Globalization.Calendar.Caching` |
| `Bodu.Text.Serialization/flat/src/*` (the line formats' member discovery, scalar codec, line cursor and output sink) | `Bodu.Text.Serialization (line-format shared source)` | `Delimited`, `DotEnv`, `Ini` |
| `Bodu.Financial.ExchangeRates/shared/*` (the provider plumbing each feed links file by file) | `Bodu.Financial.ExchangeRates (shared source)` | `Financial.ExchangeRates` and the `Boe`, `Ecb`, `Imf`, `Rba`, `ExchangeRateHost`, `Fixer`, `Oanda`, `Ofx`, `Xe` and `Yahoo` providers |

Attribution matters even where the totals do not move. The file map is keyed by
repo-relative path, so a shared file is never *double-counted* - but before this
table existed, the two smaller sets were attributed wholesale to whichever host
the merge happened to emit first. `Bodu.Formats.Outlook.Msg` carried all 48 lines
of `CrcCore.cs` and `Bodu.IO.Pst` showed none of it; closing a line in that file
would have moved a row that does not own it. Splitting the sets out cost
`Outlook.Msg` 1.1pp and gained `ExchangeRates.Caching` 0.3pp, with the solution
figure unchanged - a correction, not a regression, so the two `Outlook.Msg`
ratchet floors were lowered by hand to match. That, and the hardware case
below, are the only circumstances in which a floor comes down. The Outlook decode layer was the same kind of
correction when it joined the table: the merge had credited it to
`Outlook.Msg`, the first host it emits, while a collection of `Outlook.Pst`
alone credited it to that package instead (88.6% line there, against 94.0% for
the package's own code). Its unit and both readers' floors were reset by hand
from a net10.0 collection of the two readers' test projects, less the grace
band: the unit at 96.7 / 94.6, `Outlook.Msg` at 94.3 / 93.0 and `Outlook.Pst`
at 93.5 / 88.0 (line / branch).

`Bodu.Security.Cryptography` is the hardware case, a measurement correction
rather than an attribution one. Its floor of 97.9 / 93.6 was recorded from a
host with AVX-512, and the hosted runners are a mixed fleet. On a crypto shard
without AVX-512 the kernel files are excluded per package (above), but the 99
lines that select and dispatch them, the `KernelKind.Avx512` arms and the
`Vector512.IsHardwareAccelerated` paths inside the scalar files, cannot execute
either, and no file pattern names them. The floor was reset to 96.9 / 92.0, the
figure the scheduled run of 25 October 2026 reads with the exclusion applied,
so the package meets it on either kind of runner. Raised from a run whose
crypto shard had AVX-512, it would pass what a shard without AVX-512 can reach,
so that floor is raised only from a run whose crypto shard lacked AVX-512, and
the tooling applies the rule rather than leaving it to the reader (#1377).
`tools/New-CoverageMatrix.ps1` records each package's hardware-gating verdict
in its `packages.json` row as `HardwareGated`: `null` for a package with no
gated files, `excluded` when the shard that collected its own test project
could execute none of them, `counted` when it could execute some, and `unknown`
when the manifests could not say. `tools/Update-CoverageThresholds.ps1` holds
both floors of a `counted` or `unknown` row and says why, raises an `excluded`
row as any other, and warns once over rows that carry no field at all, written
before the matrix recorded it, where the rule must still be applied by hand.
The scheduled run of 1 November 2026, whose crypto shard had AVX-512, measured
the package at 97.5 / 93.3, and the tool holds its floor at 96.9 / 92.0. The
same file patterns name `Bodu.Core`'s `VectorRotation` instruction-set shims,
so its floor is held by the same rule, and raised only from a run whose Core
shard lacked AVX-512.

The last two sets joined the table the same way, from a net10.0 collection of
the 20 test projects under `Bodu.Text.Delimited`, `Bodu.Text.DotEnv`,
`Bodu.Text.Ini`, `Bodu.Text.Formats.Generators` and every
`Bodu.Financial.ExchangeRates*` project. The merge had credited each file to
the first of its hosts in name order: all of `flat/src` to `Delimited`, and
the exchange-rate files to the core package, `Boe`, `Ecb`, `ExchangeRateHost`
or `Imf`. The two units' floors are their measured rates less the grace band:
98.4 / 96.8 for the line formats' source (measured 98.9 / 97.3) and 95.2 / 90.6
for the exchange-rate source (95.7 / 91.1). The hosts whose rates fell had
their floors lowered by exactly the change the split made to their measured
rates - `Delimited` by 0.8 / 0.6, `Financial.ExchangeRates` by 0.5 line,
`Boe` by 0.1 / 0.6, `Ecb` by 0.2 / 1.1 and `ExchangeRateHost` by 0.4 / 5.0,
the last because the shared JSON reader, exercised by six providers' tests,
had lifted its branch figure - while `Imf`, whose rates rose, kept its floors.

The six sets are not alike in one respect that the stale-numbering check cares
about. `Bodu.Text.Serialization/shared/**` and `Bodu.Formats.Outlook/shared/**`
select **whole members** by format symbol (the Outlook layer throws each
reader's own exception type), so their hosts legitimately instrument different
line sets and they are exempt from that check. The other four select at most a
namespace declaration, which carries no sequence points - so if their hosts ever
disagree about which lines are instrumentable, that really is stale data and
should be reported.

The same keying - by source path and line number rather than by class - also
collapses the duplicate rows a file containing several classes would otherwise
contribute.

Read a per-package figure from the generated matrix, never from a single
project's Cobertura file: that file reports every assembly the test project
touched transitively, most of them at a near-zero rate that says nothing about
the package.

## Generated catalogues

Large generated catalogues are covered by a single reflective sweep rather than
per-item tests:

- **`Bodu.Financial.Currencies`** - `CurrencyCatalogueTests` enumerates every
  shipped `ICurrency` tag type, validates its static metadata against the
  `CurrencyRegistry`, and exercises the generated constructors. Regenerating the
  catalogue (`dotnet run --project tools/CurrencyCatalogueGenerator`) keeps the
  sweep green without new tests.

## Adding coverage tests

Follow the test conventions in `CLAUDE.md`. When a gap is a cross-cutting
behavioural contract rather than a single member, a dedicated
`<Type>CoverageTests.cs` (or `<Type>Tests.<Area>.cs`) partial is the
established home; prefer data-driven `[DataRow]`/`[DynamicData]` rows that cover
happy, edge, and exception cases together.
