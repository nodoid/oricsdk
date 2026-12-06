namespace Oric.C;

public enum CTypeKind
{
    Void,
    Char,
    Int,
    Pointer,
    Array,
}

/// <summary>
/// The small C type system: 8 bit <c>char</c>, 16 bit <c>int</c>, 16 bit pointers and
/// arrays. There are no structs, unions or enums in this subset.
/// </summary>
public sealed class CType
{
    private CType(CTypeKind kind, CType? element = null, int length = 0)
    {
        Kind = kind;
        Element = element;
        Length = length;
    }

    public static CType Void { get; } = new(CTypeKind.Void);

    public static CType Char { get; } = new(CTypeKind.Char);

    public static CType Int { get; } = new(CTypeKind.Int);

    public CTypeKind Kind { get; }

    public CType? Element { get; }

    public int Length { get; }

    public static CType Pointer(CType element) => new(CTypeKind.Pointer, element);

    public static CType Array(CType element, int length) => new(CTypeKind.Array, element, length);

    public bool IsInteger => Kind is CTypeKind.Char or CTypeKind.Int;

    public bool IsPointer => Kind is CTypeKind.Pointer or CTypeKind.Array;

    public int Size => Kind switch
    {
        CTypeKind.Char => 1,
        CTypeKind.Int => 2,
        CTypeKind.Pointer => 2,
        CTypeKind.Array => Element!.Size * Length,
        _ => 0,
    };

    /// <summary>The value type after array decay.</summary>
    public CType Decay() => Kind == CTypeKind.Array ? Pointer(Element!) : this;

    public override string ToString() => Kind switch
    {
        CTypeKind.Pointer => $"{Element}*",
        CTypeKind.Array => $"{Element}[{Length}]",
        CTypeKind.Char => "char",
        CTypeKind.Int => "int",
        _ => "void",
    };
}

public sealed class CCompileException(int line, string message)
    : Exception(line > 0 ? $"line {line}: {message}" : message)
{
    public CCompileException(string message) : this(0, message) { }

    public int Line { get; } = line;
}

public abstract class CNode(int line)
{
    public int Line { get; } = line;
}

public abstract class CExpr(int line) : CNode(line);

public sealed class CNumber(int line, int value) : CExpr(line)
{
    public int Value { get; } = value;
}

public sealed class CStringLiteral(int line, string value) : CExpr(line)
{
    public string Value { get; } = value;
    public string Label { get; set; } = string.Empty;
}

public sealed class CVariable(int line, string name) : CExpr(line)
{
    public string Name { get; } = name;
}

public sealed class CCall(int line, string name, List<CExpr> arguments) : CExpr(line)
{
    public string Name { get; } = name;
    public List<CExpr> Arguments { get; } = arguments;
}

public sealed class CBinary(int line, string op, CExpr left, CExpr right) : CExpr(line)
{
    public string Op { get; } = op;
    public CExpr Left { get; } = left;
    public CExpr Right { get; } = right;
}

public sealed class CUnary(int line, string op, CExpr operand) : CExpr(line)
{
    public string Op { get; } = op;
    public CExpr Operand { get; } = operand;
}

public sealed class CAssignment(int line, string op, CExpr target, CExpr value) : CExpr(line)
{
    public string Op { get; } = op;
    public CExpr Target { get; } = target;
    public CExpr Value { get; } = value;
}

public sealed class CIncrement(int line, bool prefix, int delta, CExpr target) : CExpr(line)
{
    public bool Prefix { get; } = prefix;
    public int Delta { get; } = delta;
    public CExpr Target { get; } = target;
}

public sealed class CIndex(int line, CExpr target, CExpr index) : CExpr(line)
{
    public CExpr Target { get; } = target;
    public CExpr Index { get; } = index;
}

public sealed class CCast(int line, CType type, CExpr value) : CExpr(line)
{
    public CType Type { get; } = type;
    public CExpr Value { get; } = value;
}

public sealed class CSizeOfType(int line, CType type) : CExpr(line)
{
    public CType Type { get; } = type;
}

public sealed class CSizeOfExpr(int line, CExpr value) : CExpr(line)
{
    public CExpr Value { get; } = value;
}

public sealed class CConditional(int line, CExpr condition, CExpr whenTrue, CExpr whenFalse) : CExpr(line)
{
    public CExpr Condition { get; } = condition;
    public CExpr WhenTrue { get; } = whenTrue;
    public CExpr WhenFalse { get; } = whenFalse;
}

public abstract class CStatement(int line) : CNode(line);

public sealed class CBlock(int line, List<CStatement> statements) : CStatement(line)
{
    public List<CStatement> Statements { get; } = statements;
}

public sealed class CExpressionStatement(int line, CExpr expression) : CStatement(line)
{
    public CExpr Expression { get; } = expression;
}

public sealed class CDeclarationStatement(int line, CVariableDeclaration declaration) : CStatement(line)
{
    public CVariableDeclaration Declaration { get; } = declaration;
}

public sealed class CIfStatement(int line, CExpr condition, CStatement whenTrue, CStatement? whenFalse) : CStatement(line)
{
    public CExpr Condition { get; } = condition;
    public CStatement WhenTrue { get; } = whenTrue;
    public CStatement? WhenFalse { get; } = whenFalse;
}

public sealed class CWhileStatement(int line, CExpr condition, CStatement body) : CStatement(line)
{
    public CExpr Condition { get; } = condition;
    public CStatement Body { get; } = body;
}

public sealed class CDoWhileStatement(int line, CStatement body, CExpr condition) : CStatement(line)
{
    public CStatement Body { get; } = body;
    public CExpr Condition { get; } = condition;
}

public sealed class CForStatement(int line, CExpr? init, CExpr? condition, CExpr? step, CStatement body) : CStatement(line)
{
    public CExpr? Init { get; } = init;
    public CExpr? Condition { get; } = condition;
    public CExpr? Step { get; } = step;
    public CStatement Body { get; } = body;
}

public sealed class CReturnStatement(int line, CExpr? value) : CStatement(line)
{
    public CExpr? Value { get; } = value;
}

public sealed class CBreakStatement(int line) : CStatement(line);

public sealed class CContinueStatement(int line) : CStatement(line);

public sealed class CEmptyStatement(int line) : CStatement(line);

public sealed class CVariableDeclaration
{
    public required CType Type { get; set; }

    public required string Name { get; init; }

    public CExpr? Initializer { get; set; }

    public List<CExpr>? InitializerList { get; set; }

    public string Label { get; set; } = string.Empty;
}

public sealed class CFunction
{
    public required CType ReturnType { get; init; }

    public required string Name { get; init; }

    public required List<CVariableDeclaration> Parameters { get; init; }

    public List<CVariableDeclaration> Locals { get; } = [];

    public CBlock? Body { get; set; }

    public string ReturnLabel => $"__ret_{Name}";
}

public sealed class CTranslationUnit
{
    public List<CVariableDeclaration> Globals { get; } = [];

    public List<CFunction> Functions { get; } = [];

    /// <summary>
    /// Combines translation units for the single pass compiler. Prototypes may repeat but
    /// a function body and a global variable may be defined only once.
    /// </summary>
    public static CTranslationUnit Merge(IEnumerable<CTranslationUnit> units)
    {
        var merged = new CTranslationUnit();
        var functions = new Dictionary<string, int>(StringComparer.Ordinal);
        var globals = new HashSet<string>(StringComparer.Ordinal);

        foreach (var unit in units)
        {
            foreach (var global in unit.Globals)
            {
                if (!globals.Add(global.Name))
                {
                    throw new CCompileException($"Global variable '{global.Name}' is defined more than once.");
                }

                merged.Globals.Add(global);
            }

            foreach (var function in unit.Functions)
            {
                if (functions.TryGetValue(function.Name, out var index))
                {
                    var existing = merged.Functions[index];
                    if (existing.Body is not null && function.Body is not null)
                    {
                        throw new CCompileException($"Function '{function.Name}' is defined more than once.");
                    }

                    if (function.Body is not null)
                    {
                        merged.Functions[index] = function;
                    }

                    continue;
                }

                functions[function.Name] = merged.Functions.Count;
                merged.Functions.Add(function);
            }
        }

        return merged;
    }
}
