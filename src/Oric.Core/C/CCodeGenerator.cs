using System.Text;

namespace Oric.C;

/// <summary>
/// Generates 6502 assembly for the C subset. Values live in A (low byte) and X (high
/// byte); binary operators spill the left operand to the 6502 hardware stack. Locals
/// and parameters are static storage per function, so recursion is not supported.
/// </summary>
public sealed class CCodeGenerator
{
    private readonly CTranslationUnit _unit;
    private readonly StringBuilder _assembly = new();
    private readonly List<(string Label, string Value)> _strings = [];
    private readonly Dictionary<string, CVariableDeclaration> _globals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CFunction> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _stringLabels = new(StringComparer.Ordinal);
    private readonly List<string> _breakLabels = [];
    private readonly List<string> _continueLabels = [];
    private const int MaxArguments = 8;
    private readonly string _entrySymbol;
    private readonly HashSet<string> _reachable = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedGlobals = new(StringComparer.Ordinal);
    private readonly bool _pruneUnused;
    private CFunction? _current;
    private Dictionary<string, CVariableDeclaration> _locals = new(StringComparer.Ordinal);
    private bool _pruned;
    private bool _needsTest;
    private bool _needsMul;
    private bool _needsDivu;
    private bool _needsDivs;
    private bool _needsModu;
    private bool _needsMods;
    private bool _needsShl;
    private bool _needsShr;
    private bool _needsSar;
    private int _labelCounter;
    private int _stringCounter;

    private CCodeGenerator(CTranslationUnit unit, string entrySymbol, bool pruneUnused)
    {
        _unit = unit;
        _entrySymbol = entrySymbol;
        _pruneUnused = pruneUnused;
    }

    public static string Generate(CTranslationUnit unit, string entrySymbol = "main", bool pruneUnused = true) =>
        new CCodeGenerator(unit, entrySymbol, pruneUnused).Run();

    /// <summary>Functions to emit: every definition, or only those reachable from the entry.</summary>
    private IEnumerable<CFunction> EmittedFunctions =>
        _unit.Functions.Where(f => f.Body is not null && (!_pruned || _reachable.Contains(f.Name)));

    private string Run()
    {
        foreach (var global in _unit.Globals)
        {
            global.Label = $"__g_{global.Name}";
            _globals[global.Name] = global;
        }

        foreach (var function in _unit.Functions.Where(static f => f.Body is not null))
        {
            if (_functions.ContainsKey(function.Name))
            {
                throw new CCompileException(1, $"Function '{function.Name}' is defined more than once.");
            }

            if (function.Parameters.Count > MaxArguments)
            {
                throw new CCompileException(
                    1,
                    $"Function '{function.Name}' has more than {MaxArguments} parameters.");
            }

            _functions[function.Name] = function;

            foreach (var local in function.Locals)
            {
                local.Label = $"__l_{function.Name}_{local.Name}";
            }
        }

        ComputeReachability();

        _assembly.AppendLine(".zero");
        EmitTemporaries();
        _assembly.AppendLine();
        _assembly.AppendLine(".text");

        // Emit code first: Resolve() records which globals are really used, so
        // unreferenced globals (and those only used by pruned functions) are not
        // allocated. The assembler resolves the forward references.
        foreach (var function in EmittedFunctions)
        {
            _current = function;
            _locals = function.Locals.ToDictionary(static l => l.Name, StringComparer.Ordinal);
            _assembly.AppendLine($"{function.Name}");
            _assembly.AppendLine("    lda #0");
            _assembly.AppendLine("    ldx #0");
            EmitParameterCopy(function);
            EmitStatement(function.Body!);
            _assembly.AppendLine($"{function.ReturnLabel}");
            _assembly.AppendLine("    rts");
            _assembly.AppendLine();
        }

        _current = null;

        foreach (var global in _unit.Globals)
        {
            if (!_pruned || _usedGlobals.Contains(global.Name))
            {
                EmitStorage(global);
            }
        }

        foreach (var function in EmittedFunctions)
        {
            foreach (var local in function.Locals)
            {
                EmitStorage(local);
            }
        }

        foreach (var (label, value) in _strings)
        {
            _assembly.AppendLine($"{label}");
            foreach (var b in Encoding.Latin1.GetBytes(value))
            {
                _assembly.AppendLine($"    .byte {b}");
            }

            _assembly.AppendLine("    .byte 0");
        }

        _assembly.AppendLine();
        EmitRuntime();
        return _assembly.ToString();
    }

    private void EmitParameterCopy(CFunction function)
    {
        for (var i = 0; i < function.Parameters.Count; i++)
        {
            var parameter = function.Parameters[i];
            var low = $"__arg{i * 2}";

            if (parameter.Type.Kind == CTypeKind.Char)
            {
                O($"lda {low}");
                O($"sta {parameter.Label}");
            }
            else
            {
                O($"lda {low}");
                O($"sta {parameter.Label}");
                O($"lda __arg{i * 2 + 1}");
                O($"sta {parameter.Label}+1");
            }
        }
    }

    private void EmitTestAx()
    {
        _needsTest = true;
        O("jsr __testax");
    }

    private void ComputeReachability()
    {
        if (!_pruneUnused || !_functions.TryGetValue(_entrySymbol, out var entry))
        {
            return;
        }

        _pruned = true;
        _reachable.Add(entry.Name);
        var queue = new Queue<CFunction>();
        queue.Enqueue(entry);

        while (queue.Count > 0)
        {
            var calls = new HashSet<string>(StringComparer.Ordinal);
            CollectCalls(queue.Dequeue(), calls);

            foreach (var name in calls)
            {
                if (_functions.TryGetValue(name, out var callee) && _reachable.Add(name))
                {
                    queue.Enqueue(callee);
                }
            }
        }
    }

    private static void CollectCalls(CFunction function, HashSet<string> calls)
    {
        if (function.Body is not null)
        {
            CollectCalls(function.Body, calls);
        }
    }

    private static void CollectCalls(CStatement statement, HashSet<string> calls)
    {
        switch (statement)
        {
            case CBlock block:
                foreach (var child in block.Statements)
                {
                    CollectCalls(child, calls);
                }

                break;
            case CExpressionStatement expression:
                CollectCalls(expression.Expression, calls);
                break;
            case CDeclarationStatement declaration:
                if (declaration.Declaration.Initializer is { } initializer)
                {
                    CollectCalls(initializer, calls);
                }

                if (declaration.Declaration.InitializerList is { } values)
                {
                    foreach (var value in values)
                    {
                        CollectCalls(value, calls);
                    }
                }

                break;
            case CIfStatement condition:
                CollectCalls(condition.Condition, calls);
                CollectCalls(condition.WhenTrue, calls);
                if (condition.WhenFalse is not null)
                {
                    CollectCalls(condition.WhenFalse, calls);
                }

                break;
            case CWhileStatement loop:
                CollectCalls(loop.Condition, calls);
                CollectCalls(loop.Body, calls);
                break;
            case CDoWhileStatement loop:
                CollectCalls(loop.Body, calls);
                CollectCalls(loop.Condition, calls);
                break;
            case CForStatement loop:
                if (loop.Init is not null)
                {
                    CollectCalls(loop.Init, calls);
                }

                if (loop.Condition is not null)
                {
                    CollectCalls(loop.Condition, calls);
                }

                if (loop.Step is not null)
                {
                    CollectCalls(loop.Step, calls);
                }

                CollectCalls(loop.Body, calls);
                break;
            case CReturnStatement { Value: { } value }:
                CollectCalls(value, calls);
                break;
        }
    }

    private static void CollectCalls(CExpr expression, HashSet<string> calls)
    {
        switch (expression)
        {
            case CCall call:
                calls.Add(call.Name);
                foreach (var argument in call.Arguments)
                {
                    CollectCalls(argument, calls);
                }

                break;
            case CBinary binary:
                CollectCalls(binary.Left, calls);
                CollectCalls(binary.Right, calls);
                break;
            case CUnary unary:
                CollectCalls(unary.Operand, calls);
                break;
            case CAssignment assignment:
                CollectCalls(assignment.Target, calls);
                CollectCalls(assignment.Value, calls);
                break;
            case CIncrement increment:
                CollectCalls(increment.Target, calls);
                break;
            case CIndex index:
                CollectCalls(index.Target, calls);
                CollectCalls(index.Index, calls);
                break;
            case CCast cast:
                CollectCalls(cast.Value, calls);
                break;
            case CConditional conditional:
                CollectCalls(conditional.Condition, calls);
                CollectCalls(conditional.WhenTrue, calls);
                CollectCalls(conditional.WhenFalse, calls);
                break;
            case CSizeOfExpr size:
                CollectCalls(size.Value, calls);
                break;
        }
    }

    private void EmitTemporaries()
    {
        foreach (var (name, size) in new[]
                 {
                     ("__t0", 1), ("__t1", 1), ("__t2", 1), ("__t3", 1), ("__t4", 1), ("__t5", 1),
                     ("__t6", 1), ("__t7", 1), ("__cnt", 1), ("__r0", 1), ("__r1", 1), ("__q0", 1),
                     ("__q1", 1), ("__m0", 1), ("__m1", 1), ("__m2", 1), ("__m3", 1), ("__sign", 1),
                     ("__signr", 1), ("__ptr", 2), ("__a0", 1), ("__a1", 1), ("__v0", 2), ("__v1", 2),
                     ("__arg0", 1), ("__arg1", 1), ("__arg2", 1), ("__arg3", 1), ("__arg4", 1),
                     ("__arg5", 1), ("__arg6", 1), ("__arg7", 1), ("__arg8", 1), ("__arg9", 1),
                     ("__arg10", 1), ("__arg11", 1), ("__arg12", 1), ("__arg13", 1),
                     ("__arg14", 1), ("__arg15", 1),
                 })
        {
            _assembly.AppendLine($"{name} .dsb {size}");
        }
    }

    private void EmitStorage(CVariableDeclaration declaration)
    {
        if (declaration.Type.Kind == CTypeKind.Array && declaration.Type.Length == 0)
        {
            var length = declaration.InitializerList?.Count
                         ?? (declaration.Initializer is CStringLiteral text ? text.Value.Length + 1 : 0);
            if (length == 0)
            {
                throw new CCompileException(1, $"Array '{declaration.Name}' has no size.");
            }

            declaration.Type = CType.Array(declaration.Type.Element!, length);
        }

        _assembly.AppendLine(declaration.Label);

        if (declaration.Type.Kind == CTypeKind.Array)
        {
            EmitArrayBytes(declaration);
            return;
        }

        if (declaration.Initializer is CNumber number)
        {
            if (declaration.Type.Kind == CTypeKind.Char)
            {
                _assembly.AppendLine($"    .byte {number.Value & 0xFF}");
            }
            else
            {
                _assembly.AppendLine($"    .byte {number.Value & 0xFF}, {(number.Value >> 8) & 0xFF}");
            }

            return;
        }

        if (declaration.Initializer is CStringLiteral pointerText && declaration.Type.Kind == CTypeKind.Pointer)
        {
            _assembly.AppendLine($"    .word {StringLabel(pointerText)}");
            return;
        }

        _assembly.AppendLine($"    .dsb {declaration.Type.Size}");
    }

    private void EmitArrayBytes(CVariableDeclaration declaration)
    {
        if (declaration.Initializer is CStringLiteral text)
        {
            foreach (var b in Encoding.Latin1.GetBytes(text.Value))
            {
                _assembly.AppendLine($"    .byte {b}");
            }

            for (var i = text.Value.Length; i < declaration.Type.Length; i++)
            {
                _assembly.AppendLine("    .byte 0");
            }

            return;
        }

        if (declaration.InitializerList is { } values)
        {
            foreach (var value in values)
            {
                var number = value is CNumber n ? n.Value : 0;
                if (declaration.Type.Element!.Kind == CTypeKind.Char)
                {
                    _assembly.AppendLine($"    .byte {number & 0xFF}");
                }
                else
                {
                    _assembly.AppendLine($"    .byte {number & 0xFF}, {(number >> 8) & 0xFF}");
                }
            }

            var emitted = values.Count * declaration.Type.Element!.Size;
            for (var i = emitted; i < declaration.Type.Size; i++)
            {
                _assembly.AppendLine("    .byte 0");
            }

            return;
        }

        _assembly.AppendLine($"    .dsb {declaration.Type.Size}");
    }

    private string StringLabel(CStringLiteral literal)
    {
        if (_stringLabels.TryGetValue(literal.Value, out var existing))
        {
            literal.Label = existing;
            return existing;
        }

        var label = $"__s{_stringCounter++}";
        _stringLabels[literal.Value] = label;
        literal.Label = label;
        _strings.Add((label, literal.Value));
        return label;
    }

    private string NewLabel() => $"__L{_labelCounter++}";

    private void O(string line) => _assembly.AppendLine($"    {line}");

    /// <summary>Branches through an absolute jump so long bodies stay in range.</summary>
    private void Branch(string mnemonic, string label)
    {
        var complement = mnemonic switch
        {
            "beq" => "bne",
            "bne" => "beq",
            "bcc" => "bcs",
            "bcs" => "bcc",
            "bmi" => "bpl",
            "bpl" => "bmi",
            "bvc" => "bvs",
            "bvs" => "bvc",
            _ => throw new CCompileException(0, $"Unsupported branch '{mnemonic}'."),
        };

        var skip = NewLabel();
        O($"{complement} {skip}");
        O($"jmp {label}");
        L(skip);
    }

    private void L(string label) => _assembly.AppendLine($"{label}:");

    // ------------------------------------------------------------------ types

    private CType TypeOf(CExpr expression) => expression switch
    {
        CNumber => CType.Int,
        CStringLiteral => CType.Pointer(CType.Char),
        CVariable variable => Resolve(variable.Name).Type,
        CIndex index => TypeOf(index.Target).Decay().Element!,
        CCast cast => cast.Type,
        CCall call => LookupFunction(call.Name).ReturnType,
        CUnary { Op: "&" } address => CType.Pointer(TypeOf(address.Operand)),
        CUnary { Op: "*" } deref => TypeOf(deref.Operand).Decay().Element!,
        CAssignment assignment => TypeOf(assignment.Target),
        CIncrement increment => TypeOf(increment.Target),
        CBinary { Op: "==" or "!=" or "<" or "<=" or ">" or ">=" or "&&" or "||" } => CType.Int,
        CBinary { Op: "+" or "-" } binary when TypeOf(binary.Left).IsPointer => TypeOf(binary.Left).Decay(),
        CBinary binary => TypeOf(binary.Left).Kind == CTypeKind.Char && TypeOf(binary.Right).Kind == CTypeKind.Char
            ? CType.Int
            : CType.Int,
        CConditional => CType.Int,
        CSizeOfType or CSizeOfExpr => CType.Int,
        _ => CType.Int,
    };

    // -------------------------------------------------------------- symbols

    private CVariableDeclaration Resolve(string name)
    {
        if (_locals.TryGetValue(name, out var local))
        {
            return local;
        }

        if (_globals.TryGetValue(name, out var global))
        {
            _usedGlobals.Add(name);
            return global;
        }

        throw new CCompileException(1, $"Unknown variable '{name}'.");
    }

    private CFunction LookupFunction(string name)
    {
        if (_functions.TryGetValue(name, out var function))
        {
            return function;
        }

        var prototype = _unit.Functions.FirstOrDefault(f => f.Name == name);
        return prototype ?? throw new CCompileException(1, $"Unknown function '{name}'.");
    }

    // ------------------------------------------------------------ expressions

    private void EmitExpression(CExpr expression)
    {
        switch (expression)
        {
            case CNumber number:
                O($"lda #${number.Value & 0xFF:X2}");
                O($"ldx #${(number.Value >> 8) & 0xFF:X2}");
                return;

            case CStringLiteral literal:
                O($"lda #<{StringLabel(literal)}");
                O($"ldx #>{StringLabel(literal)}");
                return;

            case CVariable variable:
                {
                    var declaration = Resolve(variable.Name);
                    if (declaration.Type.Kind == CTypeKind.Array)
                    {
                        O($"lda #<{declaration.Label}");
                        O($"ldx #>{declaration.Label}");
                    }
                    else
                    {
                        EmitLoadDirect(declaration);
                    }

                    return;
                }

            case CIndex index:
                EmitAddress(index);
                EmitLoadIndirect(TypeOf(index));
                return;

            case CUnary unary:
                EmitUnary(unary);
                return;

            case CBinary binary:
                EmitBinary(binary);
                return;

            case CAssignment assignment:
                EmitAssignment(assignment);
                return;

            case CIncrement increment:
                EmitIncrement(increment);
                return;

            case CCall call:
                EmitCall(call);
                return;

            case CCast cast:
                EmitExpression(cast.Value);
                if (cast.Type.Kind is CTypeKind.Char)
                {
                    O("ldx #0");
                }
                else if (cast.Type.Kind == CTypeKind.Void)
                {
                    O("lda #0");
                    O("ldx #0");
                }

                return;

            case CSizeOfType size:
                O($"lda #${size.Type.Size & 0xFF:X2}");
                O($"ldx #${(size.Type.Size >> 8) & 0xFF:X2}");
                return;

            case CSizeOfExpr size:
                O($"lda #${TypeOf(size.Value).Size & 0xFF:X2}");
                O($"ldx #${(TypeOf(size.Value).Size >> 8) & 0xFF:X2}");
                return;

            case CConditional conditional:
                {
                    var whenFalse = NewLabel();
                    var done = NewLabel();
                    EmitExpression(conditional.Condition);
                    EmitTestAx();
                    Branch("beq", whenFalse);
                    EmitExpression(conditional.WhenTrue);
                    O($"jmp {done}");
                    L(whenFalse);
                    EmitExpression(conditional.WhenFalse);
                    L(done);
                    return;
                }

            default:
                throw new CCompileException(expression.Line, "Unsupported expression.");
        }
    }

    private void EmitUnary(CUnary unary)
    {
        switch (unary.Op)
        {
            case "+":
                EmitExpression(unary.Operand);
                return;

            case "-":
                EmitExpression(unary.Operand);
                O("sta __t0");
                O("stx __t1");
                O("lda #0");
                O("sec");
                O("sbc __t0");
                O("pha");
                O("lda #0");
                O("sbc __t1");
                O("tax");
                O("pla");
                return;

            case "~":
                EmitExpression(unary.Operand);
                O("eor #$FF");
                O("pha");
                O("txa");
                O("eor #$FF");
                O("tax");
                O("pla");
                return;

            case "!":
                {
                    var whenFalse = NewLabel();
                    var done = NewLabel();
                    EmitExpression(unary.Operand);
                    EmitTestAx();
                    Branch("beq", whenFalse);
                    O("lda #0");
                    O($"jmp {done}");
                    L(whenFalse);
                    O("lda #1");
                    L(done);
                    O("ldx #0");
                    return;
                }

            case "&":
                EmitAddress(unary.Operand);
                return;

            case "*":
                EmitExpression(unary.Operand);
                O("sta __a0");
                O("stx __a1");
                EmitLoadIndirect(TypeOf(unary));
                return;

            default:
                throw new CCompileException(unary.Line, $"Unsupported unary operator '{unary.Op}'.");
        }
    }

    private void EmitBinary(CBinary binary)
    {
        if (binary.Op is "&&" or "||")
        {
            EmitLogical(binary);
            return;
        }

        EmitExpression(binary.Left);
        O("pha");
        O("txa");
        O("pha");
        EmitExpression(binary.Right);
        O("sta __t2");
        O("stx __t3");
        O("pla");
        O("sta __t1");
        O("pla");
        O("sta __t0");

        var leftType = TypeOf(binary.Left).Decay();
        var rightType = TypeOf(binary.Right).Decay();

        switch (binary.Op)
        {
            case "+":
            case "-":
                if (leftType.IsPointer && rightType.IsInteger)
                {
                    ScaleTemps(operandIsLeft: false, leftType.Element!.Size);
                }
                else if (binary.Op == "+" && leftType.IsInteger && rightType.IsPointer)
                {
                    ScaleTemps(operandIsLeft: true, rightType.Element!.Size);
                }

                if (binary.Op == "+")
                {
                    O("clc");
                    O("lda __t0");
                    O("adc __t2");
                    O("pha");
                    O("lda __t1");
                    O("adc __t3");
                    O("tax");
                    O("pla");
                }
                else
                {
                    O("sec");
                    O("lda __t0");
                    O("sbc __t2");
                    O("pha");
                    O("lda __t1");
                    O("sbc __t3");
                    O("tax");
                    O("pla");
                }

                return;

            case "*":
                _needsMul = true;
                EmitRuntimeArgs();
                O("jsr __mul16");
                return;

            case "/":
                EmitRuntimeArgs();
                if (leftType.Kind == CTypeKind.Int || rightType.Kind == CTypeKind.Int)
                {
                    _needsDivs = true;
                    O("jsr __divs16");
                }
                else
                {
                    _needsDivu = true;
                    O("jsr __divu16");
                }

                return;

            case "%":
                EmitRuntimeArgs();
                if (leftType.Kind == CTypeKind.Int || rightType.Kind == CTypeKind.Int)
                {
                    _needsMods = true;
                    O("jsr __mods16");
                }
                else
                {
                    _needsModu = true;
                    O("jsr __modu16");
                }

                return;

            case "&":
            case "|":
            case "^":
                {
                    var mnemonic = binary.Op switch { "&" => "and", "|" => "ora", _ => "eor" };
                    O($"lda __t0");
                    O($"{mnemonic} __t2");
                    O("pha");
                    O($"lda __t1");
                    O($"{mnemonic} __t3");
                    O("tax");
                    O("pla");
                    return;
                }

            case "<<":
                _needsShl = true;
                O("lda __t2");
                O("sta __cnt");
                O("jsr __shl16");
                return;

            case ">>":
                O("lda __t2");
                O("sta __cnt");
                if (leftType.Kind == CTypeKind.Int)
                {
                    _needsSar = true;
                    O("jsr __sar16");
                }
                else
                {
                    _needsShr = true;
                    O("jsr __shr16");
                }

                return;

            case "==":
            case "!=":
            case "<":
            case "<=":
            case ">":
            case ">=":
                EmitComparison(binary.Op, leftType.Kind == CTypeKind.Int || rightType.Kind == CTypeKind.Int);
                return;

            default:
                throw new CCompileException(binary.Line, $"Unsupported operator '{binary.Op}'.");
        }
    }

    private void EmitRuntimeArgs()
    {
        O("lda __t0");
        O("sta __m0");
        O("lda __t1");
        O("sta __m1");
        O("lda __t2");
        O("sta __m2");
        O("lda __t3");
        O("sta __m3");
    }

    private void ScaleTemps(bool operandIsLeft, int size)
    {
        if (size <= 1)
        {
            return;
        }

        var low = operandIsLeft ? "__t0" : "__t2";
        var high = operandIsLeft ? "__t1" : "__t3";

        for (var i = 1; i < size; i *= 2)
        {
            O($"asl {low}");
            O($"rol {high}");
        }
    }

    private void EmitLogical(CBinary binary)
    {
        var jump = NewLabel();
        var done = NewLabel();

        EmitExpression(binary.Left);
        EmitTestAx();

        if (binary.Op == "&&")
        {
            Branch("beq", jump);
            EmitExpression(binary.Right);
            EmitTestAx();
            Branch("beq", jump);
            O("lda #1");
            O($"jmp {done}");
        }
        else
        {
            Branch("bne", jump);
            EmitExpression(binary.Right);
            EmitTestAx();
            Branch("bne", jump);
            O("lda #0");
            O($"jmp {done}");
        }

        L(jump);
        O(binary.Op == "&&" ? "lda #0" : "lda #1");
        L(done);
        O("ldx #0");
    }

    private void EmitComparison(string op, bool signed)
    {
        var trueLabel = NewLabel();
        var done = NewLabel();

        if (op is "==" or "!=")
        {
            O("lda __t0");
            O("cmp __t2");
            var mismatch = NewLabel();
            Branch("bne", mismatch);
            O("lda __t1");
            O("cmp __t3");
            Branch("bne", mismatch);
            O(op == "==" ? "lda #1" : "lda #0");
            O($"jmp {done}");
            L(mismatch);
            O(op == "==" ? "lda #0" : "lda #1");
            L(done);
            O("ldx #0");
            return;
        }

        // Compare (x - y); the carry tells us which side is greater.
        var swap = op is ">" or "<=";
        var xLow = swap ? "__t2" : "__t0";
        var xHigh = swap ? "__t3" : "__t1";
        var yLow = swap ? "__t0" : "__t2";
        var yHigh = swap ? "__t1" : "__t3";

        if (signed)
        {
            O($"lda {xHigh}");
            O("eor #$80");
            O("sta __t6");
            O($"lda {yHigh}");
            O("eor #$80");
            O("sta __t7");
        }

        O($"lda {xLow}");
        O($"cmp {yLow}");
        O($"lda {(signed ? "__t6" : xHigh)}");
        O($"sbc {(signed ? "__t7" : yHigh)}");

        var wantCarrySet = op is ">=" or "<=";
        Branch(wantCarrySet ? "bcs" : "bcc", trueLabel);
        O("lda #0");
        O($"jmp {done}");
        L(trueLabel);
        O("lda #1");
        L(done);
        O("ldx #0");
    }

    private void EmitAssignment(CAssignment assignment)
    {
        if (assignment.Op != "=")
        {
            var op = assignment.Op[..^1];
            EmitAssignment(new CAssignment(
                assignment.Line,
                "=",
                assignment.Target,
                new CBinary(assignment.Line, op, assignment.Target, assignment.Value)));
            return;
        }

        if (assignment.Target is CVariable variable)
        {
            var declaration = Resolve(variable.Name);
            if (declaration.Type.Kind == CTypeKind.Array)
            {
                throw new CCompileException(assignment.Line, $"Cannot assign to array '{variable.Name}'.");
            }

            EmitExpression(assignment.Value);
            EmitStoreDirect(declaration);
            return;
        }

        EmitAddress(assignment.Target);
        O("pha");
        O("txa");
        O("pha");
        EmitExpression(assignment.Value);
        O("sta __v0");
        O("stx __v1");
        O("pla");
        O("sta __a1");
        O("pla");
        O("sta __a0");
        EmitStoreIndirect(TypeOf(assignment.Target));
    }

    private void EmitIncrement(CIncrement increment)
    {
        if (increment.Target is not CVariable variable)
        {
            EmitAssignment(new CAssignment(
                increment.Line,
                "=",
                increment.Target,
                new CBinary(increment.Line, "+", increment.Target, new CNumber(increment.Line, increment.Delta))));
            return;
        }

        var declaration = Resolve(variable.Name);
        EmitLoadDirect(declaration);

        if (!increment.Prefix)
        {
            O("pha");
            O("txa");
            O("pha");
            EmitLoadDirect(declaration);
        }

        O("sta __t0");
        O("stx __t1");
        O("clc");
        O("lda __t0");
        O($"adc #${increment.Delta & 0xFF:X2}");
        O("sta __t0");
        O("lda __t1");
        O($"adc #${(increment.Delta < 0 ? 0xFF : 0x00):X2}");
        O("sta __t1");
        O("lda __t0");
        O("ldx __t1");
        EmitStoreDirect(declaration);

        if (!increment.Prefix)
        {
            O("pla");
            O("sta __t1");
            O("pla");
            O("sta __t0");
            O("lda __t0");
            O("ldx __t1");
        }
    }

    private void EmitCall(CCall call)
    {
        var function = LookupFunction(call.Name);
        if (function.Parameters.Count != call.Arguments.Count)
        {
            throw new CCompileException(
                call.Line,
                $"'{call.Name}' expects {function.Parameters.Count} argument(s) but got {call.Arguments.Count}.");
        }

        if (call.Arguments.Count > MaxArguments)
        {
            throw new CCompileException(
                call.Line,
                $"'{call.Name}' has more than {MaxArguments} arguments; the C ABI passes at most {MaxArguments}.");
        }

        // Evaluate every argument first and park it on the hardware stack, so a
        // call made while evaluating a later argument cannot clobber an earlier
        // argument register. Then fill __arg0..__arg15 (16 bit, little endian).
        foreach (var argument in call.Arguments)
        {
            EmitExpression(argument);
            O("pha");
            O("txa");
            O("pha");
        }

        for (var i = call.Arguments.Count - 1; i >= 0; i--)
        {
            O("pla");
            O($"sta __arg{i * 2 + 1}");
            O("pla");
            O($"sta __arg{i * 2}");
        }

        O($"jsr {function.Name}");
    }

    private void EmitLoadDirect(CVariableDeclaration declaration)
    {
        if (declaration.Type.Kind == CTypeKind.Char)
        {
            O($"lda {declaration.Label}");
            O("ldx #0");
        }
        else
        {
            O($"lda {declaration.Label}");
            O($"ldx {declaration.Label}+1");
        }
    }

    private void EmitStoreDirect(CVariableDeclaration declaration)
    {
        if (declaration.Type.Kind == CTypeKind.Char)
        {
            O($"sta {declaration.Label}");
        }
        else
        {
            O($"sta {declaration.Label}");
            O($"stx {declaration.Label}+1");
        }
    }

    private void EmitLoadIndirect(CType type)
    {
        O("sta __ptr");
        O("stx __ptr+1");
        O("ldy #0");
        O("lda (__ptr),y");

        if (type.Size == 2)
        {
            O("pha");
            O("iny");
            O("lda (__ptr),y");
            O("tax");
            O("pla");
        }
        else
        {
            O("ldx #0");
        }
    }

    private void EmitStoreIndirect(CType type)
    {
        O("lda __a0");
        O("sta __ptr");
        O("lda __a1");
        O("sta __ptr+1");
        O("ldy #0");
        O("lda __v0");
        O("sta (__ptr),y");

        if (type.Size == 2)
        {
            O("iny");
            O("lda __v1");
            O("sta (__ptr),y");
        }
    }

    private void EmitAddress(CExpr expression)
    {
        switch (expression)
        {
            case CVariable variable:
                {
                    var declaration = Resolve(variable.Name);
                    O($"lda #<{declaration.Label}");
                    O($"ldx #>{declaration.Label}");
                    return;
                }

            case CIndex index:
                {
                    EmitExpression(index.Target);
                    O("sta __a0");
                    O("stx __a1");
                    EmitExpression(index.Index);
                    ScaleAx(TypeOf(index.Target).Decay().Element!.Size);
                    O("sta __t0");
                    O("stx __t1");
                    O("lda __a0");
                    O("clc");
                    O("adc __t0");
                    O("sta __a0");
                    O("lda __a1");
                    O("adc __t1");
                    O("sta __a1");
                    O("lda __a0");
                    O("ldx __a1");
                    return;
                }

            case CUnary { Op: "*" } deref:
                EmitExpression(deref.Operand);
                return;

            default:
                throw new CCompileException(expression.Line, "Not an lvalue.");
        }
    }

    private void ScaleAx(int size)
    {
        if (size <= 1)
        {
            return;
        }

        O("sta __t0");
        O("stx __t1");
        for (var i = 1; i < size; i *= 2)
        {
            O("asl __t0");
            O("rol __t1");
        }

        O("lda __t0");
        O("ldx __t1");
    }

    // ------------------------------------------------------------- statements

    private void EmitStatement(CStatement statement)
    {
        switch (statement)
        {
            case CBlock block:
                foreach (var child in block.Statements)
                {
                    EmitStatement(child);
                }

                return;

            case CEmptyStatement:
                return;

            case CExpressionStatement expression:
                EmitExpression(expression.Expression);
                return;

            case CDeclarationStatement declaration:
                EmitLocalInitializer(declaration.Declaration);
                return;

            case CIfStatement condition:
                {
                    var whenFalse = NewLabel();
                    var done = NewLabel();
                    EmitExpression(condition.Condition);
                    EmitTestAx();
                    Branch("beq", whenFalse);
                    EmitStatement(condition.WhenTrue);
                    O($"jmp {done}");
                    L(whenFalse);
                    if (condition.WhenFalse is not null)
                    {
                        EmitStatement(condition.WhenFalse);
                    }

                    L(done);
                    return;
                }

            case CWhileStatement loop:
                {
                    var start = NewLabel();
                    var done = NewLabel();
                    L(start);
                    EmitExpression(loop.Condition);
                    EmitTestAx();
                    Branch("beq", done);
                    _breakLabels.Add(done);
                    _continueLabels.Add(start);
                    EmitStatement(loop.Body);
                    _breakLabels.RemoveAt(_breakLabels.Count - 1);
                    _continueLabels.RemoveAt(_continueLabels.Count - 1);
                    O($"jmp {start}");
                    L(done);
                    return;
                }

            case CDoWhileStatement loop:
                {
                    var start = NewLabel();
                    var done = NewLabel();
                    var check = NewLabel();
                    L(start);
                    _breakLabels.Add(done);
                    _continueLabels.Add(check);
                    EmitStatement(loop.Body);
                    _breakLabels.RemoveAt(_breakLabels.Count - 1);
                    _continueLabels.RemoveAt(_continueLabels.Count - 1);
                    L(check);
                    EmitExpression(loop.Condition);
                    EmitTestAx();
                    Branch("bne", start);
                    L(done);
                    return;
                }

            case CForStatement loop:
                {
                    var start = NewLabel();
                    var step = NewLabel();
                    var done = NewLabel();
                    if (loop.Init is not null)
                    {
                        EmitExpression(loop.Init);
                    }

                    L(start);
                    if (loop.Condition is not null)
                    {
                        EmitExpression(loop.Condition);
                        EmitTestAx();
                        Branch("beq", done);
                    }

                    _breakLabels.Add(done);
                    _continueLabels.Add(step);
                    EmitStatement(loop.Body);
                    _breakLabels.RemoveAt(_breakLabels.Count - 1);
                    _continueLabels.RemoveAt(_continueLabels.Count - 1);
                    L(step);
                    if (loop.Step is not null)
                    {
                        EmitExpression(loop.Step);
                    }

                    O($"jmp {start}");
                    L(done);
                    return;
                }

            case CReturnStatement { Value: null }:
                O("lda #0");
                O("ldx #0");
                O($"jmp {_current!.ReturnLabel}");
                return;

            case CReturnStatement { Value: { } value }:
                EmitExpression(value);
                O($"jmp {_current!.ReturnLabel}");
                return;

            case CBreakStatement:
                if (_breakLabels.Count == 0)
                {
                    throw new CCompileException(statement.Line, "break outside a loop.");
                }

                O($"jmp {_breakLabels[^1]}");
                return;

            case CContinueStatement:
                if (_continueLabels.Count == 0)
                {
                    throw new CCompileException(statement.Line, "continue outside a loop.");
                }

                O($"jmp {_continueLabels[^1]}");
                return;

            default:
                throw new CCompileException(statement.Line, "Unsupported statement.");
        }
    }

    private void EmitLocalInitializer(CVariableDeclaration declaration)
    {
        if (declaration.Initializer is null && declaration.InitializerList is null)
        {
            return;
        }

        if (declaration.Type.Kind == CTypeKind.Array)
        {
            if (declaration.Initializer is CStringLiteral text)
            {
                var offset = 0;
                foreach (var b in Encoding.Latin1.GetBytes(text.Value + "\0"))
                {
                    O($"lda #${b:X2}");
                    O($"sta {declaration.Label}+{offset}");
                    offset++;
                }

                return;
            }

            if (declaration.InitializerList is { } values)
            {
                var offset = 0;
                foreach (var value in values)
                {
                    EmitExpression(value);
                    EmitStoreDirect(new CVariableDeclaration
                    {
                        Type = declaration.Type.Element!,
                        Name = declaration.Name,
                        Label = $"{declaration.Label}+{offset}",
                    });
                    offset += declaration.Type.Element!.Size;
                }

                return;
            }

            return;
        }

        EmitExpression(declaration.Initializer!);
        EmitStoreDirect(declaration);
    }

    private void EmitRuntime()
    {
        foreach (var block in System.Text.RegularExpressions.Regex.Split(Runtime, "\r?\n\r?\n"))
        {
            var text = block.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            var label = text.Split('\n')[0].Trim().TrimEnd('\r');
            if (EmitRuntimeBlock(label))
            {
                _assembly.AppendLine(text.Replace("\r", string.Empty));
            }
        }
    }

    private bool EmitRuntimeBlock(string label) => label switch
    {
        "__testax" => _needsTest,
        "__mul16" => _needsMul,
        "__divu16" => _needsDivu || _needsDivs || _needsModu || _needsMods,
        "__modu16" => _needsModu,
        "__negt" or "__negt2" => _needsDivs || _needsMods,
        "__negax" or "__divs16" => _needsDivs,
        "__mods16" => _needsMods,
        "__shl16" => _needsShl,
        "__shr16" => _needsShr,
        "__sar16" => _needsSar,
        _ => true,
    };

    private const string Runtime = """
        __testax
            stx __t7
            ora __t7
            rts

        __mul16
            lda #0
            sta __r0
            sta __r1
            ldx #16
        __mloop
            lsr __m3
            ror __m2
            bcc __mno
            lda __r0
            clc
            adc __m0
            sta __r0
            lda __r1
            adc __m1
            sta __r1
        __mno
            asl __m0
            rol __m1
            dex
            bne __mloop
            lda __r0
            ldx __r1
            rts

        __divu16
            lda #0
            sta __q0
            sta __q1
            sta __r0
            sta __r1
            ldx #16
        __dloop
            asl __q0
            rol __q1
            asl __r0
            rol __r1
            asl __t0
            rol __t1
            bcc __dnocarry
            inc __r0
        __dnocarry
            lda __r0
            cmp __t2
            lda __r1
            sbc __t3
            bcc __dless
            lda __r0
            sec
            sbc __t2
            sta __r0
            lda __r1
            sbc __t3
            sta __r1
            inc __q0
            bne __dless
            inc __q1
        __dless
            dex
            bne __dloop
            lda __q0
            ldx __q1
            rts

        __modu16
            jsr __divu16
            lda __r0
            ldx __r1
            rts

        __negt
            lda #0
            sec
            sbc __t0
            sta __t0
            lda #0
            sbc __t1
            sta __t1
            rts

        __negt2
            lda #0
            sec
            sbc __t2
            sta __t2
            lda #0
            sbc __t3
            sta __t3
            rts

        __negax
            sta __t0
            stx __t1
            jsr __negt
            lda __t0
            ldx __t1
            rts

        __divs16
            lda __t1
            eor __t3
            sta __sign
            lda __t1
            bpl __dabs1
            jsr __negt
        __dabs1
            lda __t3
            bpl __dabs2
            jsr __negt2
        __dabs2
            jsr __divu16
            sta __t0
            stx __t1
            lda __sign
            bpl __dsdone
            jsr __negt
        __dsdone
            lda __t0
            ldx __t1
            rts

        __mods16
            lda __t1
            sta __signr
            lda __t1
            bpl __mabs1
            jsr __negt
        __mabs1
            lda __t3
            bpl __mabs2
            jsr __negt2
        __mabs2
            jsr __divu16
            lda __signr
            bpl __msdone
            lda __r0
            sta __t0
            lda __r1
            sta __t1
            jsr __negt
            lda __t0
            ldx __t1
            rts
        __msdone
            lda __r0
            ldx __r1
            rts

        __shl16
            ldy __cnt
            beq __shldone
        __shlloop
            asl __t0
            rol __t1
            dey
            bne __shlloop
        __shldone
            lda __t0
            ldx __t1
            rts

        __shr16
            ldy __cnt
            beq __shrdone
        __shrloop
            lsr __t1
            ror __t0
            dey
            bne __shrloop
        __shrdone
            lda __t0
            ldx __t1
            rts

        __sar16
            ldy __cnt
            beq __sardone
        __sarloop
            lda __t1
            cmp #$80
            ror __t1
            ror __t0
            dey
            bne __sarloop
        __sardone
            lda __t0
            ldx __t1
            rts
        """;
}
