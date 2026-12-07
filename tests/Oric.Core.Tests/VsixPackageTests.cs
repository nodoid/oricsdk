using System.IO.Compression;
using System.Xml.Linq;

namespace Oric.Core.Tests;

/// <summary>
/// Guards the Visual Studio extension payload: the manifest must list the files
/// that are packaged, template and snippet XML must parse, referenced files must
/// exist, and a VSIX produced by <c>build.sh</c> must contain all of them.
/// </summary>
public class VsixPackageTests
{
    private static readonly string[] ExpectedAssets =
    [
        @"ProjectTemplates\OricAssembly.zip",
        @"ProjectTemplates\OricC.zip",
        @"ItemTemplates\OricAssemblyFile.zip",
        @"ItemTemplates\OricCFile.zip",
        @"ItemTemplates\OricCHeader.zip",
        @"ItemTemplates\OricIncludeFile.zip",
        @"Snippets\OricC\OricC.pkgdef",
        @"icon.png",
        @"overview.md",
        @"LICENSE.txt",
    ];

    [Fact]
    public void ManifestListsThePackagedAssets()
    {
        var vsix = VsixDirectory();
        var manifest = XDocument.Load(Path.Combine(vsix, "source.extension.vsixmanifest"));
        var ns = manifest.Root!.Name.Namespace;

        var assets = manifest.Descendants(ns + "Asset").ToList();
        var paths = assets.Select(asset => (string)asset.Attribute("Path")!).OrderBy(path => path, StringComparer.Ordinal).ToList();

        Assert.Equal(ExpectedAssets.OrderBy(path => path, StringComparer.Ordinal), paths);
        Assert.All(assets, asset => Assert.False(string.IsNullOrWhiteSpace((string?)asset.Attribute("Type"))));
        // Marketplace listing assets (icon, overview, licence) are read from the VSIX
        // root and carry no d:TargetPath; only the payload assets are installed.
        var design = XNamespace.Get("http://schemas.microsoft.com/developer/vsx-schema-design/2011");
        Assert.All(
            assets.Where(asset => !((string)asset.Attribute("Type")!).StartsWith("Microsoft.VisualStudio.Services.", StringComparison.Ordinal)),
            asset => Assert.False(string.IsNullOrWhiteSpace((string?)asset.Attribute(design + "TargetPath"))));

        var identity = manifest.Descendants(ns + "Identity").Single();
        Assert.Equal("OricSdk.VisualStudio", (string?)identity.Attribute("Id"));
        Assert.False(string.IsNullOrWhiteSpace((string?)identity.Attribute("Version")));
        Assert.NotEmpty(manifest.Descendants(ns + "InstallationTarget"));
    }

    [Fact]
    public void TemplateXmlReferencesExistingFiles()
    {
        var vsix = VsixDirectory();
        var directories = Directory.GetDirectories(Path.Combine(vsix, "ProjectTemplates"))
            .Concat(Directory.GetDirectories(Path.Combine(vsix, "ItemTemplates")))
            .ToList();

        Assert.Equal(6, directories.Count);

        foreach (var directory in directories)
        {
            var templateFile = Directory.GetFiles(directory, "*.vstemplate").Single();
            var document = XDocument.Load(templateFile);
            var ns = document.Root!.Name.Namespace;

            Assert.Contains((string?)document.Root.Attribute("Type"), new[] { "Project", "Item" });

            var data = document.Descendants(ns + "TemplateData").Single();
            Assert.False(string.IsNullOrWhiteSpace(data.Element(ns + "Name")?.Value), templateFile);
            Assert.False(string.IsNullOrWhiteSpace(data.Element(ns + "Description")?.Value), templateFile);
            Assert.Equal("CSharp", data.Element(ns + "ProjectType")?.Value);
            Assert.False(string.IsNullOrWhiteSpace(data.Element(ns + "TemplateID")?.Value), templateFile);

            if ((string?)document.Root.Attribute("Type") == "Project")
            {
                foreach (var asset in new[] { "Icon", "PreviewImage" })
                {
                    var value = data.Element(ns + asset)?.Value;
                    Assert.False(string.IsNullOrWhiteSpace(value), $"{templateFile} has no {asset}.");
                    Assert.True(
                        File.Exists(Path.Combine(directory, value!)),
                        $"{templateFile} references missing {asset} '{value}'.");
                }
            }

            var content = document.Descendants(ns + "TemplateContent").Single();
            var files = content.Descendants(ns + "ProjectItem")
                .Select(item => item.Value.Trim())
                .Concat(content.Elements(ns + "Project")
                    .Select(project => (string?)project.Attribute("File"))
                    .Where(file => !string.IsNullOrWhiteSpace(file))
                    .Select(file => file!))
                .ToList();

            Assert.NotEmpty(files);
            // vstemplate paths use Windows separators, which are literal characters
            // on Unix, so translate before touching the file system.
            Assert.All(files, file => Assert.True(
                File.Exists(Path.Combine(directory, file.Replace('\\', Path.DirectorySeparatorChar))),
                $"{templateFile} references missing file '{file}'."));
        }
    }

    [Fact]
    public void SnippetsAndPkgdefAreWellFormed()
    {
        var snippets = Path.Combine(VsixDirectory(), "Snippets", "OricC");
        var snippetFiles = Directory.GetFiles(snippets, "*.snippet").OrderBy(path => path, StringComparer.Ordinal).ToList();

        Assert.Equal(3, snippetFiles.Count);

        foreach (var file in snippetFiles)
        {
            var document = XDocument.Load(file);
            var ns = document.Root!.Name.Namespace;

            var code = document.Descendants(ns + "Code").Single();
            Assert.Equal("C++", (string?)code.Attribute("Language"));
            Assert.False(string.IsNullOrWhiteSpace(code.Value));

            var shortcut = document.Descendants(ns + "Shortcut").Single().Value;
            Assert.Contains("oric", shortcut, StringComparison.OrdinalIgnoreCase);
            Assert.False(string.IsNullOrWhiteSpace(document.Descendants(ns + "Title").Single().Value));
        }

        var pkgdef = File.ReadAllText(Path.Combine(snippets, "OricC.pkgdef"));
        Assert.Contains(@"[$RootKey$\Languages\CodeExpansions\C/C++\Paths]", pkgdef);
        Assert.Contains(@"""Oric C""=""$PackageFolder$\Snippets\OricC""", pkgdef);

        var contentTypes = XDocument.Load(Path.Combine(VsixDirectory(), "[Content_Types].xml"));
        var extensions = contentTypes.Root!.Elements().Select(element => (string?)element.Attribute("Extension")).ToHashSet();
        Assert.Contains("pkgdef", extensions);
        Assert.Contains("snippet", extensions);
        Assert.Contains("zip", extensions);
    }

    [Fact]
    public void BuiltVsixContainsEveryDeclaredAsset()
    {
        var root = RepositoryRoot();
        var vsixPath = Path.Combine(root, "artifacts", "Oric.VisualStudio.vsix");
        if (!File.Exists(vsixPath))
        {
            // A plain 'dotnet test' without build.sh has no packaged VSIX to inspect.
            return;
        }

        using var vsix = ZipFile.OpenRead(vsixPath);
        var entries = vsix.Entries.Select(entry => entry.FullName.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("extension.vsixmanifest", entries);
        Assert.Contains("[Content_Types].xml", entries);
        Assert.All(ExpectedAssets, asset => Assert.Contains(asset.Replace('\\', '/'), entries));

        foreach (var entry in vsix.Entries.Where(entry =>
                     (entry.FullName.StartsWith("ProjectTemplates/", StringComparison.OrdinalIgnoreCase) ||
                      entry.FullName.StartsWith("ItemTemplates/", StringComparison.OrdinalIgnoreCase)) &&
                     entry.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
        {
            using var templateStream = entry.Open();
            using var template = new ZipArchive(templateStream, ZipArchiveMode.Read);
            Assert.Contains(template.Entries, item => item.FullName.EndsWith(".vstemplate", StringComparison.OrdinalIgnoreCase));
            Assert.True(template.Entries.Count(item => !item.FullName.EndsWith('/')) >= 2, entry.FullName);
        }

        foreach (var snippet in Directory.GetFiles(Path.Combine(VsixDirectory(), "Snippets", "OricC"), "*.snippet"))
        {
            Assert.Contains($"Snippets/OricC/{Path.GetFileName(snippet)}", entries);
        }
    }

    [Fact]
    public void Vs2026VsixTargetsVisualStudio2026()
    {
        var vsixPath = Path.Combine(RepositoryRoot(), "artifacts", "Oric.VisualStudio-2026.vsix");
        if (!File.Exists(vsixPath))
        {
            // A plain 'dotnet test' without build.sh has no packaged VSIX to inspect.
            return;
        }

        using var vsix = ZipFile.OpenRead(vsixPath);
        var manifestEntry = vsix.GetEntry("extension.vsixmanifest");
        Assert.NotNull(manifestEntry);

        using var stream = manifestEntry.Open();
        var manifest = XDocument.Load(stream);
        var ns = manifest.Root!.Name.Namespace;

        var targets = manifest.Descendants(ns + "InstallationTarget").ToList();
        Assert.Equal(2, targets.Count);
        Assert.All(targets, target => Assert.Equal("[18.0,19.0)", (string?)target.Attribute("Version")));

        var architectures = targets
            .Select(target => target.Element(ns + "ProductArchitecture")?.Value)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { "amd64", "arm64" }, architectures);

        var assets = manifest.Descendants(ns + "Asset")
            .Select(asset => (string)asset.Attribute("Path")!)
            .OrderBy(path => path, StringComparer.Ordinal);
        Assert.Equal(ExpectedAssets.OrderBy(path => path, StringComparer.Ordinal), assets);
    }

    private static string VsixDirectory() =>
        Path.Combine(RepositoryRoot(), "vs", "Oric.VisualStudio");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "vs", "Oric.VisualStudio", "source.extension.vsixmanifest")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the Oric SDK repository root.");
    }
}
