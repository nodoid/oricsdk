using System.Text;

namespace Oric.Asm;

internal enum Section
{
    Text,
    ZeroPage,
    Bss,
}

/// <summary>
/// A single pass over the flattened source. Passes are repeated by
/// <see cref="OricAssembler"/> until symbol values stop changing, which is what makes
/// forward references and zero-page versus absolute mode selection converge.
/// </summary>
internal sealed class AssemblyPass
{
    private readonly BuildOptions _options;
    private readonly IReadOnlyList<IReadOnlyList<SourceLine>> _files;
    private readonly IReadOnlyDictionary<string, ushort> _previous;
    private readonly int _bssStart;

    private readonly byte[] _memory = new byte[0x10000];
    private readonly bool[] _written = new bool[0x10000];

    private readonly Dictionary<string, ushort> _globals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ushort> _locals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SourceLocation> _globalLocations = new(StringComparer.Ordinal);
    private readonly List<(string File, int Start, int End)> _fileRanges = [];

    private int _fileIndex;
    private string _scope = string.Empty;
    private Section _section = Section.Text;
    private int _textPc;
    private int _zeroPc;
    private int _bssPc;
    private int _fileStart = int.MaxValue;
    private int _fileEnd = -1;
    private bool _ended;

    public AssemblyPass(
        BuildOptions options,
        IReadOnlyList<IReadOnlyList<SourceLine>> files,
        IReadOnlyDictionary<string, ushort> previous,
        int bssStart)
    {
        _options = options;
        _files = files;
        _previous = previous;
        _bssStart = bssStart;
    }

    public DiagnosticBag Diagnostics { get; } = new();

    public IReadOnlyDictionary<string, ushort> Globals => _globals;

    public IReadOnlyDictionary<string, SourceLocation> GlobalLocations => _globalLocations;

    public IReadOnlyList<(string File, int Start, int End)> FileRanges => _fileRanges;

    public int TextHighWater { get; private set; }

    public int ImageStart { get; private set; } = -1;

    public int ImageEnd { get; private set; } = -1;

    /// <summary>First address available to <c>.bss</c> once text is emitted.</summary>
    public int NextBssStart => ImageEnd >= 0 ? ImageEnd + 1 : _options.LoadAddress;

    /// <summary>One past the last address reserved by <c>.bss</c>; zero when there is none.</summary>
    public int BssHighWater { get; private set; }

    public void Run()
    {
        _textPc = _options.LoadAddress;
        _zeroPc = _options.ZeroPageStart;
        _bssPc = _bssStart;

        for (var file = 0; file < _files.Count; file++)
        {
            _fileIndex = file;
            _scope = string.Empty;
            _ended = false;
            _fileStart = int.MaxValue;
            _fileEnd = -1;
            TextHighWater = Math.Max(TextHighWater, _textPc);

            foreach (var line in _files[file])
            {
                if (_ended)
                {
                    break;
                }

                var statement = StatementParser.Parse(line);
                if (statement is not null)
                {
                    Execute(statement);
                }
            }

            var name = _files[file].Count > 0 ? _files[file][0].Location.File : $"<file {file}>";
            if (_fileEnd >= _fileStart)
            {
                _fileRanges.Add((name, _fileStart, _fileEnd));
            }
        }

        TextHighWater = Math.Max(TextHighWater, _textPc);

        for (var address = 0; address < 0x10000; address++)
        {
            if (!_written[address])
            {
                continue;
            }

            if (ImageStart < 0)
            {
                ImageStart = address;
            }

            ImageEnd = address;
        }
    }

    public byte[] BuildImage()
    {
        if (ImageStart < 0 || ImageEnd < ImageStart)
        {
            return [];
        }

        var image = new byte[ImageEnd - ImageStart + 1];
        Array.Copy(_memory, ImageStart, image, 0, image.Length);
        return image;
    }

    /// <summary>All symbols, with local labels keyed by file and scope.</summary>
    public Dictionary<string, ushort> SnapshotSymbols()
    {
        var snapshot = new Dictionary<string, ushort>(_globals, StringComparer.Ordinal);
        foreach (var (key, value) in _locals)
        {
            snapshot[key] = value;
        }

        return snapshot;
    }

    public string BuildMap()
    {
        var builder = new StringBuilder();
        builder.AppendLine("Symbol map");
        builder.AppendLine("----------");

        foreach (var (name, address) in _globals
                     .Where(static kv => kv.Key.Length > 0 && !char.IsDigit(kv.Key[0]))
                     .OrderBy(static kv => kv.Value)
                     .ThenBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            var location = _globalLocations.TryGetValue(name, out var loc) && loc.IsKnown
                ? $"{Path.GetFileName(loc.File)}:{loc.Line}"
                : string.Empty;
            builder.AppendLine($"${address:X4}  {name,-24} {location}");
        }

        builder.AppendLine();
        builder.AppendLine("Code ranges");
        builder.AppendLine("-----------");
        foreach (var (file, start, end) in _fileRanges)
        {
            builder.AppendLine($"{Path.GetFileName(file),-24} ${start:X4}-${end:X4}  {end - start + 1} bytes");
        }

        return builder.ToString().TrimEnd();
    }

    private int CurrentPc => _section switch
    {
        Section.ZeroPage => _zeroPc,
        Section.Bss => _bssPc,
        _ => _textPc,
    };

    private void Execute(Statement statement)
    {
        var location = statement.Location;

        if (statement.IsEquate)
        {
            if (statement.Label is null)
            {
                Diagnostics.Error("ORIC001", "Missing label before '='.", location);
                return;
            }

            DefineSymbol(statement.Label, Evaluate(statement.Operand, location), location, changesScope: false);
            return;
        }

        // '.equ'/'.set' take their value from the operand, so the label must not be
        // defined at the program counter first.
        if (IsEquateOperation(statement.Op))
        {
            if (statement.Label is null)
            {
                Diagnostics.Error("ORIC001", $"'{statement.Op}' requires a label.", location);
                return;
            }

            DefineSymbol(statement.Label, Evaluate(statement.Operand, location), location, changesScope: false);
            return;
        }

        if (statement.Label is not null)
        {
            DefineSymbol(statement.Label, CurrentPc, location, changesScope: true);
        }

        if (statement.Op.Length == 0)
        {
            return;
        }

        var op = statement.Op;

        if (op.StartsWith("*=", StringComparison.Ordinal))
        {
            var expression = op[2..];
            if (!string.IsNullOrEmpty(statement.Operand))
            {
                expression += " " + statement.Operand;
            }

            SetProgramCounter(Evaluate(expression, location), location);
            return;
        }

        if (op == "*")
        {
            var operand = statement.Operand?.TrimStart();
            if (operand is null || operand.Length == 0 || operand[0] != '=')
            {
                Diagnostics.Error("ORIC031", "Expected '* = expression' to set the program counter.", location);
                return;
            }

            SetProgramCounter(Evaluate(operand[1..], location), location);
            return;
        }

        if (op.StartsWith('.'))
        {
            Directive(op[1..].ToLowerInvariant(), statement, location);
            return;
        }

        if (op.Equals("equ", StringComparison.OrdinalIgnoreCase) || op.Equals("set", StringComparison.OrdinalIgnoreCase))
        {
            if (statement.Label is null)
            {
                Diagnostics.Error("ORIC001", $"'.{op}' requires a label.", location);
                return;
            }

            DefineSymbol(statement.Label, Evaluate(statement.Operand, location), location, changesScope: false);
            return;
        }

        Instruction(op, statement.Operand, location);
    }

    private void DefineSymbol(string label, int value, SourceLocation location, bool changesScope)
    {
        if (value is < 0 or > 0xFFFF)
        {
            Diagnostics.Error("ORIC004", $"Symbol '{label}' value {value} is outside $0000-$FFFF.", location);
            return;
        }

        var address = (ushort)value;
        if (IsLocalLabel(label))
        {
            var key = LocalKey(label);
            if (!_locals.TryAdd(key, address))
            {
                Diagnostics.Error("ORIC010", $"Local label '{label}' is defined twice in this scope.", location);
            }

            return;
        }

        if (!_globals.TryAdd(label, address))
        {
            Diagnostics.Error("ORIC010", $"Symbol '{label}' is already defined.", location);
            return;
        }

        _globalLocations[label] = location;
        if (changesScope)
        {
            _scope = label;
        }
    }

    private static bool IsEquateOperation(string op) =>
        op.Equals("equ", StringComparison.OrdinalIgnoreCase) ||
        op.Equals("set", StringComparison.OrdinalIgnoreCase) ||
        op.Equals(".equ", StringComparison.OrdinalIgnoreCase) ||
        op.Equals(".set", StringComparison.OrdinalIgnoreCase);

    private static bool IsLocalLabel(string label) => label.Length > 0 && label[0] is '.' or '@';

    private string LocalKey(string label) => $"{_fileIndex}|{_scope}|{label}";

    private int Evaluate(string? expression, SourceLocation location)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            Diagnostics.Error("ORIC001", "Missing expression.", location);
            return 0;
        }

        var lookup = new PassLookup(this);
        var value = ExpressionParser.Evaluate(expression, lookup, out var error, out var undefined);

        if (error is not null)
        {
            Diagnostics.Error("ORIC001", error, location);
        }
        else if (undefined is not null)
        {
            Diagnostics.Error("ORIC002", $"Undefined symbol '{undefined}'.", location);
        }

        return value;
    }

    private void SetProgramCounter(int value, SourceLocation location)
    {
        if (value is < 0 or > 0xFFFF)
        {
            Diagnostics.Error("ORIC004", $"Program counter ${value:X} is outside $0000-$FFFF.", location);
            return;
        }

        switch (_section)
        {
            case Section.ZeroPage:
                if (value > 0xFF)
                {
                    Diagnostics.Error("ORIC004", $"Zero page address ${value:X2} must be below $0100.", location);
                }

                _zeroPc = value;
                break;

            case Section.Bss:
                _bssPc = value;
                break;

            default:
                _textPc = value;
                break;
        }
    }

    private void Directive(string name, Statement statement, SourceLocation location)
    {
        switch (name)
        {
            case "org":
                SetProgramCounter(Evaluate(statement.Operand, location), location);
                return;

            case "byte":
            case "byt":
            case "db":
            case "dcb":
                EmitByteList(statement.Operand, location);
                return;

            case "word":
            case "dw":
                EmitWordList(statement.Operand, location);
                return;

            case "text":
            case "asc":
            case "ascii":
                if (string.IsNullOrWhiteSpace(statement.Operand))
                {
                    SetSection(Section.Text);
                }
                else
                {
                    EmitString(statement.Operand, terminate: false, location);
                }

                return;

            case "asciiz":
            case "asciz":
            case "str":
            case "strz":
                EmitString(statement.Operand ?? string.Empty, terminate: true, location);
                return;

            case "zero":
                SetSection(Section.ZeroPage);
                return;

            case "bss":
                SetSection(Section.Bss);
                return;

            case "dsb":
            case "fill":
            case "ds":
                EmitReserve(statement.Operand, location);
                return;

            case "align":
                EmitAlign(statement.Operand, location);
                return;

            case "incbin":
                EmitIncBin(statement.Operand, location);
                return;

            case "include":
                // #include and .include are expanded by the preprocessor.
                return;

            case "equ":
            case "set":
                if (statement.Label is null)
                {
                    Diagnostics.Error("ORIC001", $"'.{name}' requires a label.", location);
                    return;
                }

                DefineSymbol(statement.Label, Evaluate(statement.Operand, location), location, changesScope: false);
                return;

            case "export":
            case "global":
            case "globl":
            case "public":
            case "list":
            case "nolist":
            case "title":
                return;

            case "end":
                _ended = true;
                return;

            case "error":
                Diagnostics.Error("ORIC032", string.IsNullOrWhiteSpace(statement.Operand) ? ".error" : statement.Operand, location);
                return;

            case "if":
            case "else":
            case "endif":
                Diagnostics.Error("ORIC033", "Use #if / #else / #endif for conditional assembly.", location);
                return;

            default:
                Diagnostics.Error("ORIC034", $"Unknown directive '.{name}'.", location);
                return;
        }
    }

    private void SetSection(Section section)
    {
        _section = section;
        if (section == Section.Bss)
        {
            _bssPc = Math.Max(_bssPc, _bssStart);
        }
    }

    private void EmitByteList(string? operand, SourceLocation location)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            Diagnostics.Error("ORIC001", "Missing byte values.", location);
            return;
        }

        foreach (var part in StatementParser.SplitOperands(operand))
        {
            if (part.Length == 0)
            {
                Diagnostics.Error("ORIC001", "Empty value in byte list.", location);
                continue;
            }

            if (part[0] == '"')
            {
                var bytes = ParseStringLiteral(part, location);
                foreach (var b in bytes)
                {
                    EmitByte(b, location);
                }
            }
            else
            {
                EmitByte(Evaluate(part, location), location);
            }
        }
    }

    private void EmitWordList(string? operand, SourceLocation location)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            Diagnostics.Error("ORIC001", "Missing word values.", location);
            return;
        }

        foreach (var part in StatementParser.SplitOperands(operand))
        {
            var value = Evaluate(part, location);
            if (value is < -32768 or > 0xFFFF)
            {
                Diagnostics.Error("ORIC004", $"Word value {value} is outside the 16 bit range.", location);
            }

            EmitByte(value & 0xFF, location);
            EmitByte((value >> 8) & 0xFF, location);
        }
    }

    private void EmitString(string operand, bool terminate, SourceLocation location)
    {
        var bytes = ParseStringLiteral(operand.Trim(), location);
        foreach (var b in bytes)
        {
            EmitByte(b, location);
        }

        if (terminate)
        {
            EmitByte(0, location);
        }
    }

    private List<byte> ParseStringLiteral(string text, SourceLocation location)
    {
        var bytes = new List<byte>();
        var end = text.Length > 1 && text[^1] == '"' ? text.Length - 1 : text.Length;
        var i = text.Length > 0 && text[0] == '"' ? 1 : 0;

        if (text.Length == 0 || text[0] != '"')
        {
            Diagnostics.Error("ORIC001", "Expected a quoted string.", location);
            return bytes;
        }

        if (end == text.Length && !text.EndsWith('"'))
        {
            Diagnostics.Error("ORIC001", "Unterminated string literal.", location);
        }

        while (i < end)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < end)
            {
                i++;
                bytes.Add(text[i] switch
                {
                    'n' or 'r' => 13,
                    't' => 9,
                    '0' => 0,
                    '\\' => (byte)'\\',
                    '"' => (byte)'"',
                    var other => (byte)other,
                });
                i++;
                continue;
            }

            bytes.Add(c <= 0x7F ? (byte)c : (byte)'?');
            i++;
        }

        return bytes;
    }

    private void EmitReserve(string? operand, SourceLocation location)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            Diagnostics.Error("ORIC001", "Missing byte count.", location);
            return;
        }

        var parts = StatementParser.SplitOperands(operand);
        var count = Evaluate(parts[0], location);
        var fill = parts.Count > 1 ? Evaluate(parts[1], location) : 0;

        if (count is < 0 or > 0x10000)
        {
            Diagnostics.Error("ORIC004", $"Reserve count {count} is out of range.", location);
            return;
        }

        for (var i = 0; i < count; i++)
        {
            EmitByte(fill, location);
        }
    }

    private void EmitAlign(string? operand, SourceLocation location)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            Diagnostics.Error("ORIC001", "Missing alignment boundary.", location);
            return;
        }

        var parts = StatementParser.SplitOperands(operand);
        var boundary = Evaluate(parts[0], location);
        var fill = parts.Count > 1 ? Evaluate(parts[1], location) : 0;

        if (boundary <= 0 || (boundary & (boundary - 1)) != 0)
        {
            Diagnostics.Error("ORIC004", $"Alignment boundary {boundary} must be a power of two.", location);
            return;
        }

        var padding = (boundary - (CurrentPc % boundary)) % boundary;
        for (var i = 0; i < padding; i++)
        {
            EmitByte(fill, location);
        }
    }

    private void EmitIncBin(string? operand, SourceLocation location)
    {
        if (string.IsNullOrWhiteSpace(operand))
        {
            Diagnostics.Error("ORIC001", "Expected a file name after .incbin.", location);
            return;
        }

        var parts = StatementParser.SplitOperands(operand);
        var spec = parts[0].Trim().Trim('"', '<', '>');
        var path = ResolveBinary(spec, location.File);

        if (path is null)
        {
            Diagnostics.Error("ORIC006", $"Binary file '{spec}' was not found.", location);
            return;
        }

        var content = File.ReadAllBytes(path);
        var offset = parts.Count > 1 ? Evaluate(parts[1], location) : 0;
        var length = parts.Count > 2 ? Evaluate(parts[2], location) : content.Length - offset;

        if (offset < 0 || offset > content.Length || length < 0 || offset + length > content.Length)
        {
            Diagnostics.Error("ORIC004", $"'.incbin' range is outside '{spec}' ({content.Length} bytes).", location);
            return;
        }

        for (var i = 0; i < length; i++)
        {
            EmitByte(content[offset + i], location);
        }
    }

    private string? ResolveBinary(string spec, string sourceFile)
    {
        if (Path.IsPathRooted(spec))
        {
            return File.Exists(spec) ? spec : null;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(sourceFile));
        if (directory is not null)
        {
            var candidate = Path.GetFullPath(Path.Combine(directory, spec));
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        foreach (var includePath in _options.IncludePaths)
        {
            var candidate = Path.GetFullPath(Path.Combine(includePath, spec));
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return File.Exists(spec) ? Path.GetFullPath(spec) : null;
    }

    private void EmitByte(int value, SourceLocation location)
    {
        if (value is < -128 or > 0xFF)
        {
            Diagnostics.Error("ORIC004", $"Byte value {value} is outside $00-$FF.", location);
        }

        var address = CurrentPc;
        if (address is < 0 or > 0xFFFF)
        {
            Diagnostics.Error("ORIC012", "Program exceeds the 64K address space.", location);
            return;
        }

        if (_section == Section.Text)
        {
            if (_written[address])
            {
                Diagnostics.Error("ORIC011", $"Address ${address:X4} is written twice.", location);
            }

            _memory[address] = (byte)value;
            _written[address] = true;
            _fileStart = Math.Min(_fileStart, address);
            _fileEnd = Math.Max(_fileEnd, address);
        }

        // .zero and .bss reserve addresses; nothing is stored in the tape image for them.
        Advance(1, location);
    }

    private void Advance(int count, SourceLocation location)
    {
        switch (_section)
        {
            case Section.ZeroPage:
                _zeroPc += count;
                if (_zeroPc > 0x100)
                {
                    Diagnostics.Error("ORIC012", $"Zero page allocation overflows past $00FF (${_zeroPc:X}).", location);
                }

                break;

            case Section.Bss:
                _bssPc += count;
                BssHighWater = Math.Max(BssHighWater, _bssPc);
                if (_bssPc > 0x10000)
                {
                    Diagnostics.Error("ORIC012", "BSS allocation overflows past $FFFF.", location);
                }

                break;

            default:
                _textPc += count;
                TextHighWater = Math.Max(TextHighWater, _textPc);
                if (_textPc > 0x10000)
                {
                    Diagnostics.Error("ORIC012", "Program exceeds the 64K address space.", location);
                }

                break;
        }
    }

    private void Instruction(string mnemonic, string? operandText, SourceLocation location)
    {
        if (!OpcodeTable.IsKnownMnemonic(mnemonic))
        {
            Diagnostics.Error("ORIC001", $"Unknown mnemonic '{mnemonic}'.", location);
            return;
        }

        var operand = operandText?.Trim() ?? string.Empty;

        if (operand.Length == 0)
        {
            if (OpcodeTable.TryGet(mnemonic, AddressingMode.Implied, out var implied))
            {
                EmitByte(implied, location);
                return;
            }

            if (OpcodeTable.TryGet(mnemonic, AddressingMode.Accumulator, out var accumulator))
            {
                EmitByte(accumulator, location);
                return;
            }

            Diagnostics.Error("ORIC005", $"'{mnemonic}' requires an operand.", location);
            return;
        }

        if (operand.Equals("A", StringComparison.OrdinalIgnoreCase) &&
            OpcodeTable.TryGet(mnemonic, AddressingMode.Accumulator, out var accOpcode))
        {
            EmitByte(accOpcode, location);
            return;
        }

        var mode = ResolveMode(mnemonic, operand, location, out var value, out var known);
        if (mode is null)
        {
            Diagnostics.Error("ORIC005", $"'{mnemonic}' does not support the operand '{operand}'.", location);
            return;
        }

        if (!OpcodeTable.TryGet(mnemonic, mode.Value, out var opcode))
        {
            Diagnostics.Error("ORIC005", $"'{mnemonic}' does not support {DescribeMode(mode.Value)} addressing.", location);
            return;
        }

        EmitByte(opcode, location);

        switch (mode.Value)
        {
            case AddressingMode.Implied:
            case AddressingMode.Accumulator:
                break;

            case AddressingMode.Relative:
                var offset = value - (CurrentPc + 1);
                if (known && (offset is < -128 or > 127))
                {
                    Diagnostics.Error("ORIC003", $"Branch target is out of range ({offset} bytes, limit -128..127).", location);
                }

                EmitByte(offset & 0xFF, location);
                break;

            case AddressingMode.Immediate:
                if (known && value is < -128 or > 0xFF)
                {
                    Diagnostics.Error("ORIC004", $"Immediate value {value} does not fit in a byte.", location);
                }

                EmitByte(value & 0xFF, location);
                break;

            case AddressingMode.ZeroPage:
            case AddressingMode.ZeroPageX:
            case AddressingMode.ZeroPageY:
            case AddressingMode.IndexedIndirect:
            case AddressingMode.IndirectIndexed:
                if (known && value > 0xFF)
                {
                    Diagnostics.Error("ORIC004", $"Zero page address ${value:X4} must be below $0100.", location);
                }

                EmitByte(value & 0xFF, location);
                break;

            default:
                EmitByte(value & 0xFF, location);
                EmitByte((value >> 8) & 0xFF, location);
                break;
        }
    }

    private AddressingMode? ResolveMode(string mnemonic, string operand, SourceLocation location, out int value, out bool known)
    {
        value = 0;
        known = true;

        if (operand[0] == '#')
        {
            value = Evaluate(operand[1..], location);
            known = IsResolved(operand[1..]);
            return AddressingMode.Immediate;
        }

        if (!TrySplitIndexSuffix(operand, out var body, out var indexRegister))
        {
            Diagnostics.Error("ORIC001", $"Malformed operand '{operand}'.", location);
            return null;
        }

        if (body.Length > 1 && body[0] == '(' && body[^1] == ')')
        {
            var inner = body[1..^1].Trim();
            if (inner.Length == 0)
            {
                Diagnostics.Error("ORIC001", $"Empty indirect operand '{operand}'.", location);
                return null;
            }

            // '(zp,x)' carries its index inside the parentheses.
            if (TrySplitIndexSuffix(inner, out var innerExpression, out var innerIndex) && innerIndex == 'x')
            {
                value = Evaluate(innerExpression, location);
                known = IsResolved(innerExpression);
                return AddressingMode.IndexedIndirect;
            }

            value = Evaluate(inner, location);
            known = IsResolved(inner);

            return indexRegister == 'y' ? AddressingMode.IndirectIndexed : AddressingMode.Indirect;
        }

        value = Evaluate(body, location);
        known = IsResolved(body);

        if (indexRegister == 'x')
        {
            return PickIndexed(mnemonic, AddressingMode.ZeroPageX, AddressingMode.AbsoluteX, value, known);
        }

        if (indexRegister == 'y')
        {
            return PickIndexed(mnemonic, AddressingMode.ZeroPageY, AddressingMode.AbsoluteY, value, known);
        }

        if (OpcodeTable.TryGet(mnemonic, AddressingMode.Relative, out _))
        {
            return AddressingMode.Relative;
        }

        if (OpcodeTable.TryGet(mnemonic, AddressingMode.ZeroPage, out _) && known && value <= 0xFF)
        {
            return AddressingMode.ZeroPage;
        }

        if (OpcodeTable.TryGet(mnemonic, AddressingMode.Absolute, out _))
        {
            return AddressingMode.Absolute;
        }

        if (OpcodeTable.TryGet(mnemonic, AddressingMode.ZeroPage, out _))
        {
            return AddressingMode.ZeroPage;
        }

        return null;
    }

    private AddressingMode? PickIndexed(string mnemonic, AddressingMode zeroPage, AddressingMode absolute, int value, bool known)
    {
        var hasZeroPage = OpcodeTable.TryGet(mnemonic, zeroPage, out _);
        var hasAbsolute = OpcodeTable.TryGet(mnemonic, absolute, out _);

        if (hasZeroPage && known && value <= 0xFF)
        {
            return zeroPage;
        }

        if (hasAbsolute)
        {
            return absolute;
        }

        if (hasZeroPage)
        {
            return zeroPage;
        }

        return null;
    }

    /// <summary>True when the expression contained no forward or missing references.</summary>
    private bool IsResolved(string expression)
    {
        var lookup = new PassLookup(this);
        ExpressionParser.Evaluate(expression, lookup, out _, out var undefined);
        return undefined is null;
    }

    private static bool TrySplitIndexSuffix(string operand, out string body, out char indexRegister)
    {
        body = operand.Trim();
        indexRegister = '\0';

        if (body.Length < 2)
        {
            return true;
        }

        var last = body[^1];
        if (last is not ('x' or 'X' or 'y' or 'Y') || body[^2] != ',')
        {
            return true;
        }

        // The suffix only counts when the comma is outside parentheses.
        var depth = 0;
        for (var i = 0; i < body.Length - 2; i++)
        {
            if (body[i] == '(')
            {
                depth++;
            }
            else if (body[i] == ')')
            {
                depth--;
            }
        }

        if (depth != 0)
        {
            return true;
        }

        indexRegister = char.ToLowerInvariant(last);
        body = body[..^2].Trim();
        return true;
    }

    private static string DescribeMode(AddressingMode mode) => mode switch
    {
        AddressingMode.Implied => "implied",
        AddressingMode.Accumulator => "accumulator",
        AddressingMode.Immediate => "immediate",
        AddressingMode.ZeroPage => "zero page",
        AddressingMode.ZeroPageX => "zero page,X",
        AddressingMode.ZeroPageY => "zero page,Y",
        AddressingMode.Absolute => "absolute",
        AddressingMode.AbsoluteX => "absolute,X",
        AddressingMode.AbsoluteY => "absolute,Y",
        AddressingMode.Indirect => "indirect",
        AddressingMode.IndexedIndirect => "(indirect,X)",
        AddressingMode.IndirectIndexed => "(indirect),Y",
        AddressingMode.Relative => "relative",
        _ => mode.ToString(),
    };

    private sealed class PassLookup(AssemblyPass pass) : ISymbolLookup
    {
        public ushort CurrentAddress => (ushort)Math.Clamp(pass.CurrentPc, 0, 0xFFFF);

        public bool TryGetSymbol(string name, out ushort value)
        {
            if (IsLocalLabel(name))
            {
                var key = pass.LocalKey(name);
                if (pass._locals.TryGetValue(key, out value))
                {
                    return true;
                }

                if (pass._previous.TryGetValue(key, out value))
                {
                    return true;
                }
            }

            if (pass._globals.TryGetValue(name, out value))
            {
                return true;
            }

            return pass._previous.TryGetValue(name, out value);
        }
    }
}
