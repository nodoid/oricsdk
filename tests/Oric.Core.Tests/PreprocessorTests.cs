using Oric.Asm;
using static Oric.Core.Tests.TestSupport;

namespace Oric.Core.Tests;

public class PreprocessorTests
{
    private static BuildOptions WithDefines(params (string Name, string Value)[] defines) => new()
    {
        LinkRuntime = false,
        Defines = defines.ToDictionary(static d => d.Name, static d => d.Value, StringComparer.Ordinal),
    };

    [Fact]
    public void IfdefIncludesBranchWhenDefined()
    {
        const string source = """
            #ifdef FEATURE
              lda #1
            #else
              lda #2
            #endif
            """;

        Assert.Equal("A901", Hex(AssembleOk(source, WithDefines(("FEATURE", "1"))).Image));
        Assert.Equal("A902", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void IfndefWorksInverted()
    {
        const string source = """
            #ifndef FEATURE
              lda #2
            #else
              lda #1
            #endif
            """;

        Assert.Equal("A902", Hex(AssembleOk(source).Image));
        Assert.Equal("A901", Hex(AssembleOk(source, WithDefines(("FEATURE", "1"))).Image));
    }

    [Fact]
    public void NumericIfSkipsFalseBlocks()
    {
        const string source = """
            #if 0
              lda #1
            #endif
              rts
            """;

        Assert.Equal("60", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void DefinedOperatorWorksInIf()
    {
        const string source = """
            #if defined(FEATURE)
              lda #1
            #else
              lda #2
            #endif
            """;

        Assert.Equal("A901", Hex(AssembleOk(source, WithDefines(("FEATURE", "1"))).Image));
        Assert.Equal("A902", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void NestedConditionalsAreEvaluated()
    {
        const string source = """
            #ifdef OUTER
            #ifdef INNER
              lda #1
            #else
              lda #2
            #endif
            #else
              lda #3
            #endif
            """;

        Assert.Equal("A901", Hex(AssembleOk(source, WithDefines(("OUTER", "1"), ("INNER", "1"))).Image));
        Assert.Equal("A902", Hex(AssembleOk(source, WithDefines(("OUTER", "1"))).Image));
        Assert.Equal("A903", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void UndefRemovesDefinition()
    {
        const string source = """
            #define FOO $10
            #undef FOO
            #ifdef FOO
              lda #1
            #else
              lda #2
            #endif
            """;

        Assert.Equal("A902", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void MacrosExpandInOperands()
    {
        const string source = """
            #define SCREEN $BB80
              lda SCREEN
            """;

        Assert.Equal("AD80BB", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void MacrosDoNotExpandInsideStrings()
    {
        const string source = """
            #define NAME "AB"
              .text "NAME"
            """;

        Assert.Equal("4E414D45", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void IncludeInlinesAnotherFile()
    {
        using var temp = Temp();
        temp.Write("defs.inc", "#define PORT $0300\n");
        var main = temp.Write("main.s", "#include \"defs.inc\"\n  lda PORT\n");

        var result = OricAssembler.BuildFromFiles([main], new BuildOptions { LinkRuntime = false });

        Assert.True(result.Success, Describe(result));
        Assert.Equal("AD0003", Hex(result.Image));
    }

    [Fact]
    public void IncludeSearchesConfiguredDirectories()
    {
        using var temp = Temp();
        var library = Path.Combine(temp.Path, "lib");
        Directory.CreateDirectory(library);
        File.WriteAllText(Path.Combine(library, "const.inc"), "#define PORT $0310\n");
        var main = temp.Write("main.s", "#include \"const.inc\"\n  lda PORT\n");

        var result = OricAssembler.BuildFromFiles(
            [main],
            new BuildOptions { LinkRuntime = false, IncludePaths = [library] });

        Assert.True(result.Success, Describe(result));
        Assert.Equal("AD1003", Hex(result.Image));
    }

    [Fact]
    public void DotIncludeIsAlsoSupported()
    {
        using var temp = Temp();
        temp.Write("defs.inc", "#define PORT $0301\n");
        var main = temp.Write("main.s", ".include \"defs.inc\"\n  lda PORT\n");

        var result = OricAssembler.BuildFromFiles([main], new BuildOptions { LinkRuntime = false });

        Assert.True(result.Success, Describe(result));
        Assert.Equal("AD0103", Hex(result.Image));
    }

    [Fact]
    public void MissingIncludeIsReported()
    {
        var result = Assemble("#include \"nope.inc\"\n");
        Assert.True(HasCode(result, "ORIC006"), Describe(result));
    }

    [Fact]
    public void RecursiveIncludeIsReported()
    {
        using var temp = Temp();
        temp.Write("a.inc", "#include \"b.inc\"\n");
        temp.Write("b.inc", "#include \"a.inc\"\n");
        var main = temp.Write("main.s", "#include \"a.inc\"\n");

        var result = OricAssembler.BuildFromFiles([main], new BuildOptions { LinkRuntime = false });

        Assert.True(HasCode(result, "ORIC023"), Describe(result));
    }

    [Fact]
    public void UnterminatedConditionalIsReported()
    {
        var result = Assemble("#ifdef FOO\n  nop\n");
        Assert.True(HasCode(result, "ORIC021"), Describe(result));
    }

    [Fact]
    public void StrayElseIsReported()
    {
        var result = Assemble("#else\n  nop\n");
        Assert.True(HasCode(result, "ORIC024"), Describe(result));
    }

    [Fact]
    public void ErrorDirectiveIsReported()
    {
        var result = Assemble("#error unsupported configuration\n");
        Assert.True(HasCode(result, "ORIC026"), Describe(result));
    }

    [Fact]
    public void DefineWithoutValueDefaultsToOne()
    {
        const string source = """
            #define FLAG
            #if FLAG
              lda #1
            #endif
            """;

        Assert.Equal("A901", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void ExpandsParameterizedMacros()
    {
        const string source = """
            .macro LOAD16 value
                lda #<value
                ldx #>value
            .endm
                lda #0
                LOAD16 $BB80
                rts
            """;

        Assert.Equal("A900A980A2BB60", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void MacrosDefinedInIncludesStayVisible()
    {
        using var temp = new TempDirectory();
        temp.Write("macros.inc", ".macro LOAD16 value\n  lda #<value\n  ldx #>value\n.endm\n");
        var main = temp.Write("main.s", "#include \"macros.inc\"\n  LOAD16 $1234\n  rts\n");

        var result = OricAssembler.BuildFromFiles([main], new BuildOptions { LinkRuntime = false });

        Assert.True(result.Success, Describe(result));
        Assert.Equal("A934A21260", Hex(result.Image));
    }

    [Fact]
    public void MacroArgumentCountIsChecked()
    {
        const string source = """
            .macro P value
              lda #value
            .endm
              P
            """;

        var result = Assemble(source);

        Assert.True(HasCode(result, "ORIC035"), Describe(result));
    }

    [Fact]
    public void UnterminatedMacroIsReported()
    {
        var result = Assemble(".macro LOOP\n  nop\n");
        Assert.True(HasCode(result, "ORIC032"), Describe(result));
    }
}
