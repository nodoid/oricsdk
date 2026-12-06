namespace Oric.C;

public sealed class CParser
{
    private static readonly HashSet<string> TypeWords = new(StringComparer.Ordinal)
    {
        "void", "char", "int", "short", "long", "unsigned", "signed",
        "const", "static", "extern", "register", "volatile",
    };

    private readonly List<CToken> _tokens;
    private int _position;
    private CFunction? _function;

    private CParser(List<CToken> tokens) => _tokens = tokens;

    public static CTranslationUnit Parse(string text) => new CParser(CLexer.Tokenise(text)).ParseUnit();

    private CToken Current => _tokens[_position];

    private CToken Peek(int offset) => _tokens[Math.Min(_position + offset, _tokens.Count - 1)];

    private bool Match(string text)
    {
        if (!Current.Is(text))
        {
            return false;
        }

        _position++;
        return true;
    }

    private void Expect(string text)
    {
        if (!Match(text))
        {
            throw new CCompileException(Current.Line, $"Expected '{text}' but found '{Current.Text}'.");
        }
    }

    private string ExpectIdentifier()
    {
        if (Current.Kind != CTokenKind.Identifier)
        {
            throw new CCompileException(Current.Line, $"Expected an identifier but found '{Current.Text}'.");
        }

        var name = Current.Text;
        _position++;
        return name;
    }

    private static bool IsTypeStart(CToken token) =>
        token.Kind == CTokenKind.Identifier && TypeWords.Contains(token.Text);

    private CTranslationUnit ParseUnit()
    {
        var unit = new CTranslationUnit();

        while (Current.Kind != CTokenKind.End)
        {
            if (Match(";"))
            {
                continue;
            }

            var baseType = ParseType();

            while (true)
            {
                var declarator = ParseDeclarator(baseType);

                if (declarator.IsFunction)
                {
                    var function = new CFunction
                    {
                        ReturnType = declarator.Type,
                        Name = declarator.Name,
                        Parameters = declarator.Parameters,
                    };

                    if (Match(";"))
                    {
                        unit.Functions.Add(function);
                        break;
                    }

                    _function = function;
                    foreach (var parameter in function.Parameters)
                    {
                        function.Locals.Add(parameter);
                    }

                    function.Body = ParseBlock();
                    _function = null;
                    unit.Functions.Add(function);
                    break;
                }

                var variable = new CVariableDeclaration { Type = declarator.Type, Name = declarator.Name };
                if (Match("="))
                {
                    ParseInitializer(variable);
                }

                unit.Globals.Add(variable);

                if (!Match(","))
                {
                    Expect(";");
                    break;
                }
            }
        }

        return unit;
    }

    private sealed record Declarator(
        string Name,
        CType Type,
        bool IsFunction,
        List<CVariableDeclaration> Parameters);

    private Declarator ParseDeclarator(CType baseType)
    {
        var type = baseType;
        while (Match("*"))
        {
            type = CType.Pointer(type);
        }

        var name = ExpectIdentifier();

        if (Match("("))
        {
            var parameters = ParseParameterList();
            return new Declarator(name, type, true, parameters);
        }

        while (Match("["))
        {
            var length = 0;
            if (!Match("]"))
            {
                length = (int)ConstEval(ParseExpression());
                Expect("]");
            }

            type = CType.Array(type, length);
        }

        return new Declarator(name, type, false, []);
    }

    private List<CVariableDeclaration> ParseParameterList()
    {
        var parameters = new List<CVariableDeclaration>();

        if (Match(")"))
        {
            return parameters;
        }

        if (Current.Is("void") && Peek(1).Is(")"))
        {
            _position += 2;
            return parameters;
        }

        while (true)
        {
            var type = ParseType();
            while (Match("*"))
            {
                type = CType.Pointer(type);
            }

            var name = Current.Kind == CTokenKind.Identifier ? ExpectIdentifier() : $"arg{parameters.Count}";
            while (Match("["))
            {
                if (!Current.Is("]"))
                {
                    ConstEval(ParseExpression());
                }

                Expect("]");
                type = CType.Pointer(type);
            }

            parameters.Add(new CVariableDeclaration { Type = type, Name = name });

            if (Match(")"))
            {
                break;
            }

            Expect(",");
        }

        return parameters;
    }

    private CType ParseType()
    {
        var unsigned = false;

        while (Current.Kind == CTokenKind.Identifier && TypeWords.Contains(Current.Text))
        {
            switch (Current.Text)
            {
                case "unsigned":
                    unsigned = true;
                    break;
                case "char":
                    _position++;
                    return CType.Char;
                case "int":
                    _position++;
                    return CType.Int;
                case "short":
                case "long":
                    _position++;
                    return CType.Int;
                case "void":
                    _position++;
                    return CType.Void;
            }

            _position++;
        }

        if (unsigned)
        {
            return CType.Int;
        }

        throw new CCompileException(Current.Line, $"Expected a type but found '{Current.Text}'.");
    }

    private void ParseInitializer(CVariableDeclaration variable)
    {
        if (Match("{"))
        {
            var values = new List<CExpr>();
            if (!Match("}"))
            {
                while (true)
                {
                    values.Add(ParseExpression());
                    if (Match("}"))
                    {
                        break;
                    }

                    Expect(",");
                    if (Match("}"))
                    {
                        break;
                    }
                }
            }

            variable.InitializerList = values;
            return;
        }

        variable.Initializer = ParseExpression();
    }

    private CBlock ParseBlock()
    {
        var line = Current.Line;
        Expect("{");
        var statements = new List<CStatement>();

        while (!Match("}"))
        {
            if (Current.Kind == CTokenKind.End)
            {
                throw new CCompileException(line, "Unterminated block.");
            }

            statements.Add(ParseStatement());
        }

        return new CBlock(line, statements);
    }

    private CStatement ParseStatement()
    {
        var line = Current.Line;

        if (Current.Is("{"))
        {
            return ParseBlock();
        }

        if (Match(";"))
        {
            return new CEmptyStatement(line);
        }

        if (Match("if"))
        {
            Expect("(");
            var condition = ParseExpression();
            Expect(")");
            var whenTrue = ParseStatement();
            var whenFalse = Match("else") ? ParseStatement() : null;
            return new CIfStatement(line, condition, whenTrue, whenFalse);
        }

        if (Match("while"))
        {
            Expect("(");
            var condition = ParseExpression();
            Expect(")");
            return new CWhileStatement(line, condition, ParseStatement());
        }

        if (Match("do"))
        {
            var body = ParseStatement();
            Expect("while");
            Expect("(");
            var condition = ParseExpression();
            Expect(")");
            Expect(";");
            return new CDoWhileStatement(line, body, condition);
        }

        if (Match("for"))
        {
            Expect("(");
            var init = Current.Is(";") ? null : ParseExpression();
            Expect(";");
            var condition = Current.Is(";") ? null : ParseExpression();
            Expect(";");
            var step = Current.Is(")") ? null : ParseExpression();
            Expect(")");
            return new CForStatement(line, init, condition, step, ParseStatement());
        }

        if (Match("return"))
        {
            var value = Current.Is(";") ? null : ParseExpression();
            Expect(";");
            return new CReturnStatement(line, value);
        }

        if (Match("break"))
        {
            Expect(";");
            return new CBreakStatement(line);
        }

        if (Match("continue"))
        {
            Expect(";");
            return new CContinueStatement(line);
        }

        if (IsTypeStart(Current))
        {
            return ParseLocalDeclaration();
        }

        var expression = ParseExpression();
        Expect(";");
        return new CExpressionStatement(line, expression);
    }

    private CStatement ParseLocalDeclaration()
    {
        var line = Current.Line;
        var baseType = ParseType();
        var statements = new List<CStatement>();

        if (_function is null)
        {
            throw new CCompileException(line, "Local declaration outside a function.");
        }

        while (true)
        {
            var declarator = ParseDeclarator(baseType);
            var variable = new CVariableDeclaration { Type = declarator.Type, Name = declarator.Name };

            if (Match("="))
            {
                ParseInitializer(variable);
            }

            if (_function.Locals.Any(v => v.Name == variable.Name))
            {
                throw new CCompileException(line, $"'{variable.Name}' is already declared in this function.");
            }

            _function.Locals.Add(variable);
            statements.Add(new CDeclarationStatement(line, variable));

            if (!Match(","))
            {
                break;
            }
        }

        Expect(";");
        return statements.Count == 1 ? statements[0] : new CBlock(line, statements);
    }

    private CExpr ParseExpression()
    {
        var left = ParseConditional();

        if (Current.Kind == CTokenKind.Punctuation &&
            Current.Text is "=" or "+=" or "-=" or "*=" or "/=" or "%=" or "&=" or "|=" or "^=" or "<<=" or ">>=")
        {
            var op = Current.Text;
            var line = Current.Line;
            _position++;
            return new CAssignment(line, op, left, ParseExpression());
        }

        return left;
    }

    private CExpr ParseConditional()
    {
        var condition = ParseLogicalOr();
        if (!Match("?"))
        {
            return condition;
        }

        var line = Current.Line;
        var whenTrue = ParseExpression();
        Expect(":");
        return new CConditional(line, condition, whenTrue, ParseConditional());
    }

    private CExpr ParseLogicalOr()
    {
        var left = ParseLogicalAnd();
        while (Match("||"))
        {
            left = new CBinary(Current.Line, "||", left, ParseLogicalAnd());
        }

        return left;
    }

    private CExpr ParseLogicalAnd()
    {
        var left = ParseBitwiseOr();
        while (Match("&&"))
        {
            left = new CBinary(Current.Line, "&&", left, ParseBitwiseOr());
        }

        return left;
    }

    private CExpr ParseBitwiseOr()
    {
        var left = ParseBitwiseXor();
        while (Match("|"))
        {
            left = new CBinary(Current.Line, "|", left, ParseBitwiseXor());
        }

        return left;
    }

    private CExpr ParseBitwiseXor()
    {
        var left = ParseBitwiseAnd();
        while (Match("^"))
        {
            left = new CBinary(Current.Line, "^", left, ParseBitwiseAnd());
        }

        return left;
    }

    private CExpr ParseBitwiseAnd()
    {
        var left = ParseEquality();
        while (Match("&"))
        {
            left = new CBinary(Current.Line, "&", left, ParseEquality());
        }

        return left;
    }

    private CExpr ParseEquality()
    {
        var left = ParseRelational();
        while (Current.Is("==") || Current.Is("!="))
        {
            var op = Current.Text;
            var line = Current.Line;
            _position++;
            left = new CBinary(line, op, left, ParseRelational());
        }

        return left;
    }

    private CExpr ParseRelational()
    {
        var left = ParseShift();
        while (Current.Is("<") || Current.Is("<=") || Current.Is(">") || Current.Is(">="))
        {
            var op = Current.Text;
            var line = Current.Line;
            _position++;
            left = new CBinary(line, op, left, ParseShift());
        }

        return left;
    }

    private CExpr ParseShift()
    {
        var left = ParseAdditive();
        while (Current.Is("<<") || Current.Is(">>"))
        {
            var op = Current.Text;
            var line = Current.Line;
            _position++;
            left = new CBinary(line, op, left, ParseAdditive());
        }

        return left;
    }

    private CExpr ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (Current.Is("+") || Current.Is("-"))
        {
            var op = Current.Text;
            var line = Current.Line;
            _position++;
            left = new CBinary(line, op, left, ParseMultiplicative());
        }

        return left;
    }

    private CExpr ParseMultiplicative()
    {
        var left = ParseUnary();
        while (Current.Is("*") || Current.Is("/") || Current.Is("%"))
        {
            var op = Current.Text;
            var line = Current.Line;
            _position++;
            left = new CBinary(line, op, left, ParseUnary());
        }

        return left;
    }

    private CExpr ParseUnary()
    {
        var line = Current.Line;

        if (Current.Is("(") && IsTypeStart(Peek(1)))
        {
            _position++;
            var type = ParseType();
            while (Match("*"))
            {
                type = CType.Pointer(type);
            }

            Expect(")");
            return new CCast(line, type, ParseUnary());
        }

        if (Match("++"))
        {
            return new CIncrement(line, prefix: true, 1, ParseUnary());
        }

        if (Match("--"))
        {
            return new CIncrement(line, prefix: true, -1, ParseUnary());
        }

        if (Match("sizeof"))
        {
            if (Current.Is("(") && IsTypeStart(Peek(1)))
            {
                _position++;
                var type = ParseType();
                while (Match("*"))
                {
                    type = CType.Pointer(type);
                }

                Expect(")");
                return new CSizeOfType(line, type);
            }

            return new CSizeOfExpr(line, ParseUnary());
        }

        if (Match("&"))
        {
            return new CUnary(line, "&", ParseUnary());
        }

        if (Match("*"))
        {
            return new CUnary(line, "*", ParseUnary());
        }

        if (Match("-"))
        {
            return new CUnary(line, "-", ParseUnary());
        }

        if (Match("+"))
        {
            return ParseUnary();
        }

        if (Match("!"))
        {
            return new CUnary(line, "!", ParseUnary());
        }

        if (Match("~"))
        {
            return new CUnary(line, "~", ParseUnary());
        }

        return ParsePostfix();
    }

    private CExpr ParsePostfix()
    {
        var expression = ParsePrimary();

        while (true)
        {
            var line = Current.Line;
            if (Match("["))
            {
                var index = ParseExpression();
                Expect("]");
                expression = new CIndex(line, expression, index);
            }
            else if (Match("++"))
            {
                expression = new CIncrement(line, prefix: false, 1, expression);
            }
            else if (Match("--"))
            {
                expression = new CIncrement(line, prefix: false, -1, expression);
            }
            else
            {
                break;
            }
        }

        return expression;
    }

    private CExpr ParsePrimary()
    {
        var token = Current;

        switch (token.Kind)
        {
            case CTokenKind.Number:
            case CTokenKind.Character:
                _position++;
                return new CNumber(token.Line, token.Value);

            case CTokenKind.String:
                {
                    var builder = new System.Text.StringBuilder();
                    while (Current.Kind == CTokenKind.String)
                    {
                        builder.Append(Current.Text);
                        _position++;
                    }

                    return new CStringLiteral(token.Line, builder.ToString());
                }

            case CTokenKind.Identifier:
                {
                    var name = ExpectIdentifier();
                    if (Match("("))
                    {
                        var arguments = new List<CExpr>();
                        if (!Match(")"))
                        {
                            while (true)
                            {
                                arguments.Add(ParseExpression());
                                if (Match(")"))
                                {
                                    break;
                                }

                                Expect(",");
                            }
                        }

                        return new CCall(token.Line, name, arguments);
                    }

                    return new CVariable(token.Line, name);
                }
        }

        if (Match("("))
        {
            var expression = ParseExpression();
            Expect(")");
            return expression;
        }

        throw new CCompileException(token.Line, $"Unexpected token '{token.Text}'.");
    }

    /// <summary>Evaluates a compile time constant expression (numbers and sizeof).</summary>
    private static long ConstEval(CExpr expression) => expression switch
    {
        CNumber number => number.Value,
        CSizeOfType size => size.Type.Size,
        CSizeOfExpr size => 0,
        CUnary { Op: "-" } unary => -ConstEval(unary.Operand),
        CUnary { Op: "+" } unary => ConstEval(unary.Operand),
        CUnary { Op: "~" } unary => ~ConstEval(unary.Operand),
        CBinary binary => binary.Op switch
        {
            "+" => ConstEval(binary.Left) + ConstEval(binary.Right),
            "-" => ConstEval(binary.Left) - ConstEval(binary.Right),
            "*" => ConstEval(binary.Left) * ConstEval(binary.Right),
            "/" => ConstEval(binary.Right) == 0 ? 0 : ConstEval(binary.Left) / ConstEval(binary.Right),
            "%" => ConstEval(binary.Right) == 0 ? 0 : ConstEval(binary.Left) % ConstEval(binary.Right),
            "<<" => ConstEval(binary.Left) << (int)ConstEval(binary.Right),
            ">>" => ConstEval(binary.Left) >> (int)ConstEval(binary.Right),
            "&" => ConstEval(binary.Left) & ConstEval(binary.Right),
            "|" => ConstEval(binary.Left) | ConstEval(binary.Right),
            "^" => ConstEval(binary.Left) ^ ConstEval(binary.Right),
            _ => throw new CCompileException(binary.Line, "Not a constant expression."),
        },
        _ => throw new CCompileException(expression.Line, "Not a constant expression."),
    };
}
