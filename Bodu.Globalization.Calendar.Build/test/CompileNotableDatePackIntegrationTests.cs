// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CompileNotableDatePackIntegrationTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text.Json;
using Bodu.Globalization.Calendar;

namespace Bodu.Globalization.Calendar.Build;

/// <summary>
/// End-to-end tests driving <c>dotnet build</c> over a fixture project that consumes the package's
/// <c>.targets</c>: packs compile, rebuilds are incremental, edits recompile, and invalid documents fail the build.
/// </summary>
[TestClass]
public sealed class CompileNotableDatePackIntegrationTests
{
    /// <summary>A valid document the fixture compiles.</summary>
    private const string ValidXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <NotableDateResource xmlns="urn:bodu:globalization:calendar" schemaVersion="1.0" resourceId="build.fixture">
          <NotableDates>
            <NotableDate id="new-years-day" displayName="New Year's Day" category="PublicHoliday">
              <Rules><Rule id="x"><Strategy><Fixed month="January" day="1" /></Strategy></Rule></Rules>
            </NotableDate>
          </NotableDates>
        </NotableDateResource>
        """;

    /// <summary>The scratch directory holding the fixture project, unique per run.</summary>
    private static readonly string Scratch = Path.Combine(Path.GetTempPath(), "bodu-calendar-build-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>The repository root, resolved from the test assembly location.</summary>
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    /// <summary>
    /// Creates the scratch directory.
    /// </summary>
    /// <param name="context">The test context.</param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        _ = context;
        _ = Directory.CreateDirectory(Scratch);
    }

    /// <summary>
    /// Removes the scratch directory.
    /// </summary>
    [ClassCleanup]
    public static void ClassCleanup()
    {
        if (Directory.Exists(Scratch))
            Directory.Delete(Scratch, recursive: true);
    }

    /// <summary>
    /// Writes a fixture project consuming the repository's .targets with the task and tool paths pointed at the
    /// built outputs.
    /// </summary>
    /// <param name="projectDir">The fixture project directory.</param>
    /// <param name="documentXml">The rule document content.</param>
    /// <param name="taskAssembly">
    /// The task assembly path the fixture imports the task from, or <see langword="null" /> for the one the repository
    /// built.
    /// </param>
    private static void WriteFixtureProject(string projectDir, string documentXml, string? taskAssembly = null)
    {
        _ = Directory.CreateDirectory(Path.Combine(projectDir, "rules"));
        File.WriteAllText(Path.Combine(projectDir, "rules", "holidays.xml"), documentXml);

        string configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
        taskAssembly ??= Path.Combine(RepoRoot, "Bodu.Globalization.Calendar.Build", "src", "bin", configuration, "netstandard2.0", "Bodu.Globalization.Calendar.Build.dll");
        string toolDll = Path.Combine(RepoRoot, "Bodu.Globalization.Calendar.Tool", "src", "bin", configuration, "net8.0", "Bodu.Globalization.Calendar.Tool.dll");
        string targets = Path.Combine(RepoRoot, "Bodu.Globalization.Calendar.Build", "build", "Bodu.Globalization.Calendar.Build.targets");

        File.WriteAllText(Path.Combine(projectDir, "Fixture.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <BoduCalendarTaskAssembly>{taskAssembly}</BoduCalendarTaskAssembly>
                <BoduCalendarToolDll>{toolDll}</BoduCalendarToolDll>
              </PropertyGroup>
              <ItemGroup>
                <NotableDatePack Include="rules\holidays.xml" />
              </ItemGroup>
              <Import Project="{targets}" />
            </Project>
            """);
    }

    /// <summary>
    /// Runs <c>dotnet build</c> in the fixture directory.
    /// </summary>
    /// <param name="projectDir">The fixture project directory.</param>
    /// <returns>The exit code and combined output.</returns>
    private static (int ExitCode, string Output) DotnetBuild(string projectDir)
    {
        ProcessStartInfo start = new("dotnet", "build -v m --nologo -nodeReuse:false")
        {
            WorkingDirectory = projectDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["DOTNET_ROLL_FORWARD"] = "LatestMajor";

        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output);
    }

    /// <summary>
    /// Runs a design-time build of the fixture project, as Visual Studio runs one for every project it loads, through
    /// the <c>GetCopyToOutputDirectoryItems</c> target that its up-to-date check collects the copied items from.
    /// </summary>
    /// <param name="projectDir">The fixture project directory.</param>
    /// <returns>
    /// The exit code, the standard output, which holds the target's result as JSON, and the standard error, which holds
    /// the build's errors.
    /// </returns>
    private static (int ExitCode, string Output, string Errors) DotnetDesignTimeBuild(string projectDir)
    {
        ProcessStartInfo start = new(
            "dotnet",
            "msbuild Fixture.csproj -restore -nologo -nodeReuse:false -t:GetCopyToOutputDirectoryItems -p:DesignTimeBuild=true -p:BuildingProject=false -getTargetResult:GetCopyToOutputDirectoryItems")
        {
            WorkingDirectory = projectDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["DOTNET_ROLL_FORWARD"] = "LatestMajor";

        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        string errors = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output, errors);
    }

    /// <summary>
    /// Writes a fixture project whose task assembly does not exist, as a project that the active solution
    /// configuration does not build sees it.
    /// </summary>
    /// <param name="projectDir">The fixture project directory.</param>
    private static void WriteFixtureProjectWithoutTaskAssembly(string projectDir) =>
        WriteFixtureProject(projectDir, ValidXml, Path.Combine(projectDir, "missing", "Bodu.Globalization.Calendar.Build.dll"));

    /// <summary>
    /// Verifies the full lifecycle: the first build compiles a loadable pack into the output directory, a second
    /// build skips the up-to-date target, and touching the document recompiles.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Build_WhenFixtureConsumesTargets_ShouldCompileIncrementally()
    {
        string projectDir = Path.Combine(Scratch, "lifecycle");
        WriteFixtureProject(projectDir, ValidXml);

        (int firstExit, string firstOutput) = DotnetBuild(projectDir);
        Assert.AreEqual(0, firstExit, $"First build failed:\n{firstOutput}");

        string pack = Path.Combine(projectDir, "bin", "Debug", "net8.0", "holidays.bcal");
        Assert.IsTrue(File.Exists(pack), $"Pack not produced:\n{firstOutput}");

        using (FileStream stream = File.OpenRead(pack))
        {
            NotableDateResource resource = NotableDateResourceLoader.LoadBinary(stream);
            Assert.AreEqual("build.fixture", resource.ResourceId);
        }

        // Second build: the compile target's (input, output) pair is up to date, so the pack is not rewritten.
        DateTime compiledAt = File.GetLastWriteTimeUtc(pack);
        (int secondExit, string secondOutput) = DotnetBuild(projectDir);
        Assert.AreEqual(0, secondExit, $"Second build failed:\n{secondOutput}");
        Assert.AreEqual(compiledAt, File.GetLastWriteTimeUtc(pack), "An up-to-date pack must not be recompiled.");

        // Touching the document invalidates the pair and recompiles.
        File.SetLastWriteTimeUtc(Path.Combine(projectDir, "rules", "holidays.xml"), DateTime.UtcNow);
        (int thirdExit, string thirdOutput) = DotnetBuild(projectDir);
        Assert.AreEqual(0, thirdExit, $"Rebuild failed:\n{thirdOutput}");
        Assert.IsTrue(File.GetLastWriteTimeUtc(pack) > compiledAt, "An edited document must recompile its pack.");
    }

    /// <summary>
    /// Verifies that an invalid document fails the build with the tool's stable diagnostic code in the log.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Build_WhenDocumentIsInvalid_ShouldFailWithDiagnosticCode()
    {
        const string invalidXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <NotableDateResource xmlns="urn:bodu:globalization:calendar" schemaVersion="1.0" resourceId="build.invalid">
              <NotableDates>
                <NotableDate id="mystery-day" displayName="Mystery Day" category="Observance">
                  <Rules><Rule id="x"><Strategy><Algorithm key="no-such-algorithm" /></Strategy></Rule></Rules>
                </NotableDate>
              </NotableDates>
            </NotableDateResource>
            """;

        string projectDir = Path.Combine(Scratch, "invalid");
        WriteFixtureProject(projectDir, invalidXml);

        (int exitCode, string output) = DotnetBuild(projectDir);

        Assert.AreNotEqual(0, exitCode, "An invalid document must fail the build.");
        Assert.IsTrue(output.Contains("BODU-CAL-ALGORITHM", StringComparison.Ordinal), $"The diagnostic code must surface in the build log:\n{output}");
    }

    /// <summary>
    /// Verifies that a design-time build neither loads the task assembly nor compiles a pack, so that it succeeds when
    /// the task assembly has not been built, where it failed with MSB4062.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void DesignTimeBuild_WhenTaskAssemblyIsMissing_ShouldSucceedWithoutCompilingPacks()
    {
        string projectDir = Path.Combine(Scratch, "design-time-compile");
        WriteFixtureProjectWithoutTaskAssembly(projectDir);

        (int exitCode, _, string errors) = DotnetDesignTimeBuild(projectDir);

        Assert.AreEqual(0, exitCode, $"The design-time build failed:\n{errors}");
        Assert.IsFalse(File.Exists(Path.Combine(projectDir, "obj", "Debug", "net8.0", "bcal", "holidays.bcal")), "A design-time build must not compile a pack.");
    }

    /// <summary>
    /// Verifies that a design-time build still lists each pack among the items copied to the output directory, so that
    /// Visual Studio's up-to-date check tracks the packs although the design-time build does not compile them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void DesignTimeBuild_WhenTaskAssemblyIsMissing_ShouldListPacksForCopyToOutput()
    {
        string projectDir = Path.Combine(Scratch, "design-time-items");
        WriteFixtureProjectWithoutTaskAssembly(projectDir);

        (int exitCode, string output, string errors) = DotnetDesignTimeBuild(projectDir);
        Assert.AreEqual(0, exitCode, $"The design-time build failed:\n{errors}");

        using JsonDocument result = JsonDocument.Parse(output);
        List<string?> targetPaths = result.RootElement
            .GetProperty("TargetResults")
            .GetProperty("GetCopyToOutputDirectoryItems")
            .GetProperty("Items")
            .EnumerateArray()
            .Select(item => item.GetProperty("TargetPath").GetString())
            .ToList();

        Assert.Contains("holidays.bcal", targetPaths, $"The pack must be listed for copying to the output directory:\n{output}");
    }
}
