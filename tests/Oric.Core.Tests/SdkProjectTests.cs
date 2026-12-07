using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;

namespace Oric.Core.Tests;

/// <summary>
/// Guards the MSBuild SDK contract that Visual Studio's project system depends on.
/// A project only loads when the standard .NET evaluation runs, a target framework
/// is resolved and <c>TargetPath</c> is absolute; losing any of them leaves the
/// project faulted in Solution Explorer even though MSBuild still builds it.
/// </summary>
public class SdkProjectTests
{
    [Fact]
    public void EvaluationExposesWhatTheProjectSystemRequires()
    {
        using var temp = TestSupport.Temp();
        temp.Write("main.s", "main\n  rts\n");
        var project = temp.Write("OricApp.csproj", $$"""
            <Project>
              <Import Project="{{Escape(SdkFile("Sdk.props"))}}" />
              <PropertyGroup>
                <AssemblyName>INVADERS</AssemblyName>
              </PropertyGroup>
              <Import Project="{{Escape(SdkFile("Sdk.targets"))}}" />
            </Project>
            """);

        var evaluation = Evaluate(project, temp.Path);

        Assert.False(
            string.IsNullOrWhiteSpace(evaluation.Property("TargetFramework")),
            "The project system needs a resolved TargetFramework to load the project.");
        Assert.False(
            string.IsNullOrWhiteSpace(evaluation.Property("TargetFrameworkIdentifier")),
            "Microsoft.NET.Sdk target framework inference did not run.");

        var targetPath = evaluation.Property("TargetPath");
        Assert.True(
            Path.IsPathRooted(targetPath),
            $"The project system requires TargetPath to be absolute, but it was '{targetPath}'.");
        Assert.Equal(
            Normalize(Path.Combine(temp.Path, "bin", "Debug", "INVADERS.tap")),
            Normalize(targetPath));

        Assert.Contains(
            evaluation.NoneItems,
            item => Normalize(item) == Normalize(Path.Combine(temp.Path, "main.s")));
    }

    [Fact]
    public void LaunchProfileRunsTheTapeThroughTheExecuteTarget()
    {
        var profile = File.ReadAllText(
            Path.Combine(RepositoryRoot(), "samples", "invaders", "Properties", "launchSettings.json"));

        using var document = JsonDocument.Parse(profile);
        var arguments = document.RootElement
            .GetProperty("profiles")
            .EnumerateObject()
            .Single()
            .Value
            .GetProperty("commandLineArgs")
            .GetString();

        Assert.Contains("-t:Execute", arguments);

        var targets = XDocument.Load(SdkFile("Sdk.targets"));
        Assert.Contains(targets.Descendants("Target"), target => (string?)target.Attribute("Name") == "Execute");
        Assert.Contains(
            targets.Descendants("ProjectCapability"),
            capability => (string?)capability.Attribute("Include") == "LaunchProfiles");
    }

    private static Evaluation Evaluate(string project, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo(DotnetHost())
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(project);
        foreach (var property in new[] { "TargetFramework", "TargetFrameworkIdentifier", "TargetPath" })
        {
            startInfo.ArgumentList.Add("-getProperty:" + property);
        }

        startInfo.ArgumentList.Add("-getItem:None");
        startInfo.ArgumentList.Add("-nologo");

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start MSBuild.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();

        var output = outputTask.GetAwaiter().GetResult();
        var error = errorTask.GetAwaiter().GetResult();

        Assert.True(
            process.ExitCode == 0,
            $"dotnet msbuild exited with {process.ExitCode}.{Environment.NewLine}{output}{Environment.NewLine}{error}");

        using var document = JsonDocument.Parse(output);
        var properties = document.RootElement.GetProperty("Properties").EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty);

        var noneItems = new List<string>();
        if (document.RootElement.TryGetProperty("Items", out var items)
            && items.TryGetProperty("None", out var none))
        {
            noneItems.AddRange(none.EnumerateArray()
                .Select(item => item.GetProperty("Identity").GetString() ?? string.Empty));
        }

        return new Evaluation(properties, noneItems);
    }

    /// <summary>The test host is started by dotnet, which also owns the MSBuild we evaluate with.</summary>
    private static string DotnetHost() =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    private static string SdkFile(string name) =>
        Path.Combine(RepositoryRoot(), "src", "Oric.Sdk", name);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "src", "Oric.Sdk", "Sdk.props")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the Oric SDK repository root.");
    }

    private static string Escape(string value) => System.Security.SecurityElement.Escape(value) ?? string.Empty;

    private static string Normalize(string path) => Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');

    private sealed record Evaluation(Dictionary<string, string> Properties, List<string> NoneItems)
    {
        public string Property(string name) => Properties.GetValueOrDefault(name) ?? string.Empty;
    }
}
