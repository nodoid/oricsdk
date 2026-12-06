using System.Text;
using Oric.Asm;

namespace Oric.Core.Tests;

internal static class TestSupport
{
    /// <summary>Assembles a snippet with no start-up stub so byte expectations stay exact.</summary>
    public static BuildResult Assemble(string source, BuildOptions? options = null) =>
        OricAssembler.BuildFromSource(source, options ?? new BuildOptions { LinkRuntime = false });

    public static BuildResult AssembleOk(string source, BuildOptions? options = null)
    {
        var result = Assemble(source, options);
        Assert.True(result.Success, Describe(result));
        return result;
    }

    public static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    public static string Describe(BuildResult result) =>
        result.Diagnostics.Count == 0
            ? "(no diagnostics)"
            : string.Join(Environment.NewLine, result.Diagnostics.Select(static d => d.ToString()));

    public static bool HasCode(BuildResult result, string code) =>
        result.Diagnostics.Any(d => d.Code == code);

    /// <summary>Creates a scratch directory that is removed when the returned scope ends.</summary>
    public static TempDirectory Temp() => new();

    internal sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "oric-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string Write(string name, string content)
        {
            var full = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content, new UTF8Encoding(false));
            return full;
        }

        public string WriteBytes(string name, byte[] content)
        {
            var full = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, content);
            return full;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // Best effort cleanup only.
            }
        }
    }
}
