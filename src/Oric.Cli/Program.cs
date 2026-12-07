using System.Diagnostics;
using System.Globalization;
using Oric.Asm;
using Oric.Bas;
using Oric.C;
using Oric.Dsk;
using Oric.Emulator;
using Oric.Tap;

namespace Oric.Cli;

internal static class Program
{
    private const string ToolVersion = "1.0.0";

    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        args = ExpandResponseFiles(args);

        if (args.Length == 0)
        {
            PrintUsage();
            return 2;
        }

        try
        {
            return args[0] switch
            {
                "-h" or "--help" or "help" => Help(),
                "-v" or "--version" => Version(),
                "build" => Build(args[1..], tape: true),
                "asm" => Build(args[1..], tape: false),
                "targets" => ListTargets(),
                "info" => Info(args[1..]),
                "bas" => CompileBasic(args[1..]),
                "cc" => CompileC(args[1..]),
                "dsk" => MakeDisk(args[1..]),
                "boot" => MakeBootDisk(args[1..]),
                "dsk-info" => DiskInfo(args[1..]),
                "run" => Run(args[1..]),
                "play" => Play(args[1..]),
                _ => UnknownCommand(args[0]),
            };
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine($"oric: {ex.Message}");
            Console.Error.WriteLine("Run 'oric --help' for usage.");
            return 2;
        }
    }

    /// <summary>
    /// Expands '@file' arguments. MSBuild writes a response file so that values such
    /// as $0600 are never seen by a shell.
    /// </summary>
    private static string[] ExpandResponseFiles(string[] args, int depth = 0)
    {
        if (depth > 4)
        {
            return args;
        }

        var expanded = new List<string>();
        foreach (var argument in args)
        {
            if (argument.Length > 1 && argument[0] == '@')
            {
                var path = argument[1..].Trim('"');
                if (File.Exists(path))
                {
                    var nested = File.ReadAllLines(path)
                        .Where(static line => line.Length > 0 && !line.StartsWith('#'))
                        .ToArray();
                    expanded.AddRange(ExpandResponseFiles(nested, depth + 1));
                    continue;
                }
            }

            expanded.Add(argument);
        }

        return [.. expanded];
    }

    private static int Help()
    {
        PrintUsage();
        return 0;
    }

    private static int Version()
    {
        Console.WriteLine($"oric {ToolVersion} (Oric SDK for .NET)");
        return 0;
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"oric: unknown command '{command}'.");
        PrintUsage();
        return 2;
    }

    private static int Build(string[] rawArguments, bool tape)
    {
        var arguments = CommandArguments.Parse(rawArguments);

        if (arguments.Inputs.Count == 0)
        {
            throw new UsageException("At least one assembly source file is required.");
        }

        var defines = ParseDefines(arguments.Defines);
        var options = new BuildOptions
        {
            LoadAddress = ParseAddress(arguments.Option("addr") ?? "$0600", "address"),
            EntrySymbol = arguments.Option("entry") ?? "main",
            LinkRuntime = !arguments.Has("no-runtime"),
            IncludePaths = arguments.Includes.Select(Path.GetFullPath)
                .Append(CAssemblyInterop.IncludeDirectory)
                .ToList(),
            Defines = defines,
            Target = ParseTarget(arguments.Option("target")),
        };

        var result = OricAssembler.BuildFromFiles(arguments.Inputs, options);

        foreach (var diagnostic in result.Diagnostics)
        {
            Console.Error.WriteLine(diagnostic);
        }

        if (arguments.Has("map"))
        {
            Console.WriteLine(result.Map);
        }

        if (arguments.Option("map-file") is { } mapFile)
        {
            var mapPath = Path.GetFullPath(mapFile);
            Directory.CreateDirectory(Path.GetDirectoryName(mapPath)!);
            File.WriteAllText(mapPath, result.Map + Environment.NewLine);
        }

        if (!result.Success)
        {
            var errors = result.Diagnostics.Count(static d => d.IsError);
            Console.Error.WriteLine($"Build FAILED with {errors} error(s).");
            return 1;
        }

        var format = (arguments.Option("format") ?? (tape ? "tap" : "bin")).ToLowerInvariant();
        if (format is not ("tap" or "bin" or "dsk"))
        {
            throw new UsageException($"unknown output format '{format}'. Use tap, bin or dsk.");
        }

        if (format == "dsk" && !tape)
        {
            throw new UsageException("'asm' produces raw images; use 'build --format dsk' or 'oric dsk'.");
        }

        var extension = format switch
        {
            "dsk" => ".dsk",
            "bin" => ".bin",
            _ => ".tap",
        };

        var outputPath = Path.GetFullPath(
            arguments.Option("output") ??
            Path.ChangeExtension(arguments.Inputs[0], extension));

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        if (format == "dsk")
        {
            var name = arguments.Option("name") ?? Path.GetFileNameWithoutExtension(outputPath);
            var tapeFile = result.ToTapeFile(name, !arguments.Has("no-autorun"));
            var disk = SedoricDisk.Create([SedoricFile.FromTap(tapeFile)], new SedoricOptions
            {
                Label = arguments.Option("label") ?? tapeFile.Name,
                InitString = arguments.Option("init") ?? $"CLS:{tapeFile.Name}",
                Tracks = ParseTracks(arguments.Option("tracks")),
            });

            File.WriteAllBytes(outputPath, disk.Encode());
            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: {disk.Tracks} tracks, {disk.SectorsPerTrack} sectors, " +
                $"{tapeFile.Name} ${tapeFile.StartAddress:X4}-${tapeFile.EndAddress:X4} ({tapeFile.Data.Length} bytes)");
        }
        else if (tape && format == "tap")
        {
            var name = arguments.Option("name") ?? Path.GetFileNameWithoutExtension(outputPath);
            var tapFile = result.ToTapeFile(name, !arguments.Has("no-autorun"));
            File.WriteAllBytes(outputPath, TapCodec.Encode(tapFile));
            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: {tapFile.Name} ${tapFile.StartAddress:X4}-${tapFile.EndAddress:X4} " +
                $"({tapFile.Data.Length} bytes), entry ${result.EntryAddress:X4}, autorun {(tapFile.AutoRun ? "on" : "off")}");
        }
        else
        {
            File.WriteAllBytes(outputPath, result.Image);
            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: ${result.LoadAddress:X4}-${result.EndAddress:X4} " +
                $"({result.ByteCount} bytes), entry ${result.EntryAddress:X4}");
        }

        if (arguments.Has("verbose"))
        {
            Console.WriteLine(result.Map);
        }

        return 0;
    }

    private static int CompileBasic(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count != 1)
        {
            throw new UsageException("bas requires exactly one BASIC source file.");
        }

        var input = arguments.Inputs[0];
        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"oric: '{input}' was not found.");
            return 1;
        }

        var outputPath = Path.GetFullPath(
            arguments.Option("output") ??
            Path.ChangeExtension(input, ".tap"));

        try
        {
            var first = ParseNumber(arguments.Option("first"), 10, "first line number");
            var step = ParseNumber(arguments.Option("step"), 10, "line number step");

            var program = BasicCompiler.Compile(File.ReadAllText(input), new BasicCompileOptions
            {
                AutoRun = !arguments.Has("no-autorun"),
                FirstLineNumber = first,
                LineNumberStep = step,
            });

            var name = arguments.Option("name") ?? Path.GetFileNameWithoutExtension(outputPath);
            var tape = program.ToTape(name);

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllBytes(outputPath, TapCodec.Encode(tape));

            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: {tape.Name} BASIC ${program.StartAddress:X4}-${program.EndAddress:X4} " +
                $"({program.Code.Length} bytes), autorun {(tape.AutoRun ? "on" : "off")}");
            return 0;
        }
        catch (BasicCompileException ex)
        {
            Console.Error.WriteLine($"{input}: error ORIC040: {ex.Message}");
            return 1;
        }
    }

    private static int CompileC(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count == 0)
        {
            throw new UsageException("cc requires at least one C source file.");
        }

        foreach (var input in arguments.Inputs)
        {
            if (!File.Exists(input))
            {
                Console.Error.WriteLine($"oric: '{input}' was not found.");
                return 1;
            }
        }

        var sourceFiles = arguments.Inputs;
        var outputPath = Path.GetFullPath(
            arguments.Option("output") ??
            Path.ChangeExtension(sourceFiles[0], ".tap"));

        var options = new CCompilerOptions
        {
            LoadAddress = ParseAddress(arguments.Option("addr") ?? "$0600", "address"),
            EntrySymbol = arguments.Option("entry") ?? "main",
            LinkRuntime = !arguments.Has("no-runtime"),
            IncludePaths = arguments.Includes.Select(Path.GetFullPath)
                .Append(CAssemblyInterop.IncludeDirectory)
                .ToList(),
            Defines = ParseDefines(arguments.Defines),
            Target = ParseTarget(arguments.Option("target")),
        };

        try
        {
            var cSources = sourceFiles
                .Where(static file => Path.GetExtension(file).Equals(".c", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (arguments.Option("emit-asm") is { } assemblyPath)
            {
                if (cSources.Count == 0)
                {
                    throw new UsageException("--emit-asm only applies to .c sources.");
                }

                var assembly = CCompiler.GenerateAssembly(cSources, options);
                var fullAssemblyPath = Path.GetFullPath(assemblyPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullAssemblyPath)!);
                File.WriteAllText(fullAssemblyPath, assembly);
                Console.WriteLine($"Wrote {Path.GetFileName(fullAssemblyPath)}");
            }

            var result = CCompiler.CompileProject(sourceFiles, options);

            foreach (var diagnostic in result.Diagnostics)
            {
                Console.Error.WriteLine(diagnostic);
            }

            if (!result.Success)
            {
                var errors = result.Diagnostics.Count(static d => d.IsError);
                Console.Error.WriteLine($"C build FAILED with {errors} error(s).");
                return 1;
            }

            var name = arguments.Option("name") ?? Path.GetFileNameWithoutExtension(outputPath);
            var tape = result.ToTapeFile(name, !arguments.Has("no-autorun"));

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllBytes(outputPath, TapCodec.Encode(tape));

            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: {tape.Name} ${tape.StartAddress:X4}-${tape.EndAddress:X4} " +
                $"({tape.Data.Length} bytes), entry ${result.EntryAddress:X4}, autorun {(tape.AutoRun ? "on" : "off")}");
            return 0;
        }
        catch (CCompileException ex)
        {
            Console.Error.WriteLine($"{sourceFiles[0]}: error ORIC041: {ex.Message}");
            return 1;
        }
    }

    private static int ParseNumber(string? text, int fallback, string what)
    {
        if (text is null)
        {
            return fallback;
        }

        if (!int.TryParse(text, out var value) || value is < 0 or > 65535)
        {
            throw new UsageException($"'{text}' is not a valid {what}.");
        }

        return value;
    }

    private static int MakeBootDisk(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count != 1)
        {
            throw new UsageException("boot requires exactly one TAP file.");
        }

        var input = arguments.Inputs[0];
        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"oric: '{input}' was not found.");
            return 1;
        }

        var outputPath = Path.GetFullPath(
            arguments.Option("output") ??
            Path.ChangeExtension(input, ".dsk"));

        try
        {
            var files = TapCodec.Decode(File.ReadAllBytes(input));
            var wanted = arguments.Option("name");
            var file = wanted is null
                ? files[0]
                : files.FirstOrDefault(f => f.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                  ?? throw new UsageException($"'{input}' has no file named '{wanted}'.");

            if ((file.StartAddress & 0xFF) != 0)
            {
                throw new UsageException(
                    $"'{file.Name}' loads at ${file.StartAddress:X4}; a bootable disk needs a page aligned load address such as $0600.");
            }

            var tracks = ParseTracks(arguments.Option("tracks"));
            var disk = BootableDisk.Create(file.Data, new BootableDiskOptions
            {
                LoadAddress = file.StartAddress,
                Tracks = tracks,
            });

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllBytes(outputPath, disk.Encode());

            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: self-booting {file.Name} from ${file.StartAddress:X4} " +
                $"({tracks} tracks, {file.Data.Length} bytes, no DOS required)");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Console.Error.WriteLine($"oric: {ex.Message}");
            return 1;
        }
    }

    private static int MakeDisk(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count == 0)
        {
            throw new UsageException("dsk requires at least one TAP file.");
        }

        var files = new List<SedoricFile>();
        foreach (var input in arguments.Inputs)
        {
            if (!File.Exists(input))
            {
                Console.Error.WriteLine($"oric: '{input}' was not found.");
                return 1;
            }

            try
            {
                files.AddRange(TapCodec.Decode(File.ReadAllBytes(input)).Select(SedoricFile.FromTap));
            }
            catch (TapFormatException ex)
            {
                Console.Error.WriteLine($"oric: {input} is not a valid Oric tape image: {ex.Message}");
                return 1;
            }
        }

        var outputPath = Path.GetFullPath(
            arguments.Option("output") ??
            Path.ChangeExtension(arguments.Inputs[0], ".dsk"));

        try
        {
            var disk = SedoricDisk.Create(files, new SedoricOptions
            {
                Label = arguments.Option("label") ??"ORIC DISK",
                InitString = arguments.Option("init") ?? string.Empty,
                Tracks = ParseTracks(arguments.Option("tracks")),
            });

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllBytes(outputPath, disk.Encode());

            Console.WriteLine(
                $"Built {Path.GetFileName(outputPath)}: {disk.Tracks} tracks x {disk.SectorsPerTrack} sectors, " +
                $"{files.Count} file(s) from {arguments.Inputs.Count} tape image(s)");
            return 0;
        }
        catch (SedoricException ex)
        {
            Console.Error.WriteLine($"oric: {ex.Message}");
            return 1;
        }
    }

    private static int DiskInfo(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count != 1)
        {
            throw new UsageException("dsk-info requires exactly one DSK file.");
        }

        var path = arguments.Inputs[0];
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"oric: '{path}' was not found.");
            return 1;
        }

        try
        {
            var disk = DskImage.Decode(File.ReadAllBytes(path));
            Console.WriteLine($"{path}: {disk.Describe()}");

            var bitmap = disk.ReadSector(SedoricDisk.DirectoryTrack, 2);
            var free = bitmap[2] | (bitmap[3] << 8);
            var fileCount = bitmap[4] | (bitmap[5] << 8);
            Console.WriteLine($"Sedoric: {fileCount} file(s), {free} free sector(s)");

            var entries = SedoricDisk.ReadDirectory(disk);
            Console.WriteLine();
            Console.WriteLine("Name      Ext  Track Sector Sectors Size");
            Console.WriteLine("--------------------------------------------------");
            foreach (var entry in entries)
            {
                Console.WriteLine(
                    $"{entry.Name,-9} {entry.Extension,-4} {entry.Track,5} {entry.Sector,6} {entry.SectorCount,7} {entry.SizeInBytes,5}");
            }

            return 0;
        }
        catch (DskFormatException ex)
        {
            Console.Error.WriteLine($"oric: {path} is not a valid DSK image: {ex.Message}");
            return 1;
        }
        catch (SedoricException ex)
        {
            Console.Error.WriteLine($"oric: {ex.Message}");
            return 1;
        }
    }

    private static OricTarget ParseTarget(string? text)
    {
        if (text is null)
        {
            return OricTarget.Default;
        }

        return OricTarget.TryParse(text, out var target)
            ? target
            : throw new UsageException(
                $"unknown target '{text}'. Use {string.Join(", ", OricTarget.All.Select(static target => target.Id))}.");
    }

    private static int ListTargets()
    {
        Console.WriteLine("Targets (default: atmos)");
        Console.WriteLine();
        Console.WriteLine("Id          Machine         RAM   Screen  ROM");
        Console.WriteLine("---------------------------------------------------------------------");
        foreach (var target in OricTarget.All)
        {
            Console.WriteLine(
                $"{target.Id,-11} {target.Name,-14} {target.RamSize / 1024,3}K  ${target.ScreenAddress:X4}   {target.Rom}");
        }

        Console.WriteLine();
        foreach (var target in OricTarget.All)
        {
            Console.WriteLine($"{target.Name} ({target.Year}) - {target.Description}");
            Console.WriteLine($"  {target.Notes}");
            Console.WriteLine();
        }

        return 0;
    }

    private static int ParseTracks(string? text)
    {
        if (text is null)
        {
            return SedoricDisk.MinTracks;
        }

        if (!int.TryParse(text, out var tracks) || tracks < SedoricDisk.MinTracks || tracks > SedoricDisk.MaxTracks)
        {
            throw new UsageException($"track count must be between {SedoricDisk.MinTracks} and {SedoricDisk.MaxTracks}.");
        }

        return tracks;
    }

    private static int Info(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count != 1)
        {
            throw new UsageException("info requires exactly one TAP file.");
        }

        var path = arguments.Inputs[0];
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"oric: '{path}' was not found.");
            return 1;
        }

        try
        {
            var files = TapCodec.Decode(File.ReadAllBytes(path));
            Console.WriteLine(TapCodec.Catalogue(files));
            Console.WriteLine();
            Console.WriteLine($"{files.Count} file(s), {new FileInfo(path).Length} bytes on tape.");
            return 0;
        }
        catch (TapFormatException ex)
        {
            Console.Error.WriteLine($"oric: {path} is not a valid Oric tape image: {ex.Message}");
            return 1;
        }
    }

    private static int Play(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count != 1)
        {
            throw new UsageException("play requires exactly one TAP file.");
        }

        var path = Path.GetFullPath(arguments.Inputs[0]);
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"oric: '{path}' was not found. Build it first.");
            return 1;
        }

        var files = TapCodec.Decode(File.ReadAllBytes(path));
        var wanted = arguments.Option("name");
        var file = wanted is null
            ? files[0]
            : files.FirstOrDefault(f => f.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
              ?? throw new UsageException($"'{path}' has no file named '{wanted}'.");

        if (file.Kind != OricFileKind.MachineCode)
        {
            throw new UsageException($"'{file.Name}' is a BASIC program; use a machine code tape for 'oric play'.");
        }

        var instructions = ParseNumber(arguments.Option("instructions"), 3000, "instruction count");
        var headless = arguments.Has("headless") || Console.IsInputRedirected || Console.IsOutputRedirected;
        var frames = arguments.Option("frames") is { } frameText
            ? ParseNumber(frameText, 300, "frame count")
            : headless ? 300 : 0;

        var machine = OricMachine.FromTape(file, ParseTarget(arguments.Option("target")));
        machine.ClearScreen();

        // The run entry point is the generated stub at the load address; the stack
        // already holds a halt address, so a returning main() stops cleanly.
        var held = new Dictionary<(int Row, int Column), int>();
        var schedule = ParseKeyScript(arguments.Option("script"));
        var raw = headless ? null : TerminalDisplay.EnterRawMode();

        try
        {
            if (!headless)
            {
                TerminalDisplay.BeginScreen();
            }

            for (var frame = 0; ; frame++)
            {
                if (schedule.TryGetValue(frame, out var scripted))
                {
                    foreach (var cell in scripted)
                    {
                        held[cell] = 4;
                        machine.PressKey(cell.Item1, cell.Item2);
                    }
                }

                if (!headless)
                {
                    while (Console.KeyAvailable)
                    {
                        var key = Console.ReadKey(intercept: true);
                        if (key.Key is ConsoleKey.Q or ConsoleKey.Escape)
                        {
                            return 0;
                        }

                        var cell = key.Key switch
                        {
                            ConsoleKey.LeftArrow or ConsoleKey.A => (4, 5),
                            ConsoleKey.RightArrow or ConsoleKey.D => (4, 7),
                            ConsoleKey.UpArrow or ConsoleKey.W => (4, 4),
                            ConsoleKey.DownArrow or ConsoleKey.S => (4, 6),
                            _ when key.KeyChar == ' ' => (4, 0),
                            _ => ((int, int)?)null,
                        };

                        if (cell is { } pressed)
                        {
                            held[pressed] = 4;
                            machine.PressKey(pressed.Item1, pressed.Item2);
                        }
                    }
                }

                foreach (var entry in held.ToList())
                {
                    if (--held[entry.Key] <= 0)
                    {
                        held.Remove(entry.Key);
                        machine.PressKey(entry.Key.Row, entry.Key.Column, down: false);
                    }
                }

                machine.Run(instructions);

                if (machine.Cpu.Fault is not null)
                {
                    Console.Error.WriteLine($"oric: emulator stopped: {machine.Cpu.Fault}");
                    return 1;
                }

                if (headless)
                {
                    if (frame + 1 >= frames)
                    {
                        Console.Write(machine.GetScreenText());
                        return 0;
                    }

                    continue;
                }

                TerminalDisplay.Render(machine);
                Thread.Sleep(20);
            }
        }
        finally
        {
            if (!headless)
            {
                TerminalDisplay.EndScreen();
            }

            raw?.Dispose();
        }
    }

    /// <summary>
    /// Parses <c>--script "10=space,40=left"</c> into keyboard presses at given frames.
    /// </summary>
    private static Dictionary<int, List<(int Row, int Column)>> ParseKeyScript(string? text)
    {
        var schedule = new Dictionary<int, List<(int Row, int Column)>>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return schedule;
        }

        foreach (var entry in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = entry.IndexOf('=');
            if (separator <= 0 || !int.TryParse(entry[..separator], out var frame) || frame < 0)
            {
                throw new UsageException($"'{entry}' is not a 'frame=key' script entry.");
            }

            var cell = entry[(separator + 1)..].Trim().ToLowerInvariant() switch
            {
                "left" => (4, 5),
                "right" => (4, 7),
                "up" => (4, 4),
                "down" => (4, 6),
                "space" or "fire" => (4, 0),
                var key => throw new UsageException($"Unknown script key '{key}'."),
            };

            if (!schedule.TryGetValue(frame, out var list))
            {
                schedule[frame] = list = [];
            }

            list.Add(cell);
        }

        return schedule;
    }

    private static int Run(string[] rawArguments)
    {
        var arguments = CommandArguments.Parse(rawArguments);
        if (arguments.Inputs.Count != 1)
        {
            throw new UsageException("run requires exactly one TAP file.");
        }

        var tapePath = Path.GetFullPath(arguments.Inputs[0]);
        if (!File.Exists(tapePath))
        {
            Console.Error.WriteLine($"oric: '{tapePath}' was not found. Build it first.");
            return 1;
        }

        var emulator = arguments.Option("emulator") ?? Environment.GetEnvironmentVariable("ORIC_EMULATOR");
        if (string.IsNullOrWhiteSpace(emulator))
        {
            emulator = FindEmulator();
        }

        if (emulator is null)
        {
            Console.Error.WriteLine(
                "oric: no Oric emulator found. Install Oricutron or set ORIC_EMULATOR to its executable path.");
            return 1;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = emulator,
            UseShellExecute = false,
        };

        // Emulators such as Oricutron load their ROMs, fonts and menus relative to
        // their own executable, so start them there rather than in the project
        // directory. The tape path below is already absolute.
        if (Path.IsPathRooted(emulator))
        {
            var emulatorDirectory = Path.GetDirectoryName(emulator);
            if (!string.IsNullOrEmpty(emulatorDirectory) && Directory.Exists(emulatorDirectory))
            {
                startInfo.WorkingDirectory = emulatorDirectory;
            }
        }

        // macOS .app bundles are launched by name through 'open'.
        if (emulator == "open")
        {
            startInfo.ArgumentList.Add("-a");
            startInfo.ArgumentList.Add("Oricutron");
        }

        startInfo.ArgumentList.Add(tapePath);

        Console.WriteLine($"Launching {emulator} {tapePath}");
        using var process = Process.Start(startInfo);
        return process is null ? 1 : 0;
    }

    private static string? FindEmulator()
    {
        var names = OperatingSystem.IsWindows()
            ? new[] { "Oricutron.exe" }
            : ["Oricutron", "oricutron", "euphoric"];

        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        if (OperatingSystem.IsMacOS() && Directory.Exists("/Applications/Oricutron.app"))
        {
            return "open";
        }

        return null;
    }

    private static ushort ParseAddress(string text, string what)
    {
        var trimmed = text.Trim();
        var value = trimmed.StartsWith('$')
            ? int.TryParse(trimmed[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) ? hex : -1
            : trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? int.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var prefixed) ? prefixed : -1
                : int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dec) ? dec : -1;

        if (value is < 0 or > 0xFFFF)
        {
            throw new UsageException($"'{text}' is not a valid 16 bit {what}.");
        }

        return (ushort)value;
    }

    private static Dictionary<string, string> ParseDefines(IEnumerable<string> definitions)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            var separator = definition.IndexOf('=');
            if (separator < 0)
            {
                result[definition.Trim()] = "1";
            }
            else
            {
                result[definition[..separator].Trim()] = definition[(separator + 1)..].Trim();
            }
        }

        return result;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            """
            oric - Oric SDK for .NET

            Usage:
              oric build <sources...> [-o output.tap] [options]   Assemble, link and package a .tap
              oric asm   <sources...> [-o output.bin] [options]   Assemble and link a raw image
              oric targets                                        List the machines that can be targeted
              oric info  <file.tap>                                List the files on a tape image
              oric bas   <file.bas> [-o file.tap] [options]        Compile BASIC source to a tape
              oric cc    <file.c|file.s...> [-o file.tap] [options] Compile C and assembly sources to a tape
              oric dsk   <file.tap...> [-o disk.dsk] [options]      Build a Sedoric disk image
              oric boot  <file.tap> [-o disk.dsk] [options]        Build a self-booting Microdisc disk
              oric dsk-info <file.dsk>                             Show disk geometry and catalogue
              oric run   <file.tap> [--emulator path]               Launch the tape in an external emulator
              oric play  <file.tap> [options]                      Run the tape in the built-in Oric emulator

            Build options:
              -o, --output <path>    Output file (default: first source with .tap/.bin)
                  --name <name>     Tape name, max 17 characters (default: output file name)
                  --addr <address>  Link address, e.g. $600 or 0x600 (default: $600)
                  --entry <symbol>  Entry point called by the start-up stub (default: main)
                  --no-runtime      Do not emit the start-up stub; the image starts at --addr
                  --no-autorun      Clear the tape auto-run flag
              -I, --include <dir>    Add an include search directory (repeatable)
              -D, --define <NAME=?>  Define a preprocessor symbol (repeatable)
                  --map             Print the symbol map
                  --map-file <path> Write the symbol map to a file
                  --format <tap|bin|dsk> Output kind (default: tap)
                  --target <machine> Target machine: oric1, atmos, stratos or telestrat
                  --verbose         Print the symbol map after a successful build

            C options:
              --emit-asm <path>      Write the generated 6502 assembly to a file
              --addr, --entry, --target, --no-runtime, --no-autorun, -I and -D as for build

            BASIC options:
              --first <n>            First auto line number (default: 10)
              --step <n>             Line number step (default: 10)
              --no-autorun           Do not auto-RUN after loading

            Disk options:
              --label <name>         Sedoric disk label (max 21 characters)
              --init <commands>      Sedoric INIST, run at boot, e.g. "CLS:GAME"
              --tracks <n>           Minimum track count, 21 to 80 (default: 21)
              --name <name>          File to boot from the tape (default: the first)

            Play options:
              --instructions <n>     CPU instructions per frame (default: 3000)
              --frames <n>           Headless frame count, prints the final screen
              --headless             Do not read the keyboard or render live
              --script "f=key,..."   Press keys at frames, e.g. "20=space,60=left"
              --target <machine>     Machine to emulate (default: atmos)

            Environment:
              ORIC_EMULATOR          Emulator executable used by 'oric run'
            """);
    }
}

internal sealed class UsageException(string message) : Exception(message);

internal sealed class CommandArguments
{
    private static readonly HashSet<string> ValueOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "output", "name", "addr", "entry", "emulator", "map-file", "include", "define",
        "label", "init", "tracks", "format", "first", "step", "instructions", "frames", "script",
        "emit-asm", "target",
    };

    private static readonly HashSet<string> BooleanOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "no-runtime", "no-autorun", "map", "verbose", "headless",
    };

    public List<string> Inputs { get; } = [];

    public Dictionary<string, string> Options { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Includes { get; } = [];

    public List<string> Defines { get; } = [];

    public string? Option(string name) => Options.TryGetValue(name, out var value) ? value : null;

    public bool Has(string name) => Flags.Contains(name);

    public static CommandArguments Parse(string[] args)
    {
        var result = new CommandArguments();

        for (var i = 0; i < args.Length; i++)
        {
            var argument = args[i];

            if (!argument.StartsWith('-') || argument == "-")
            {
                result.Inputs.Add(argument);
                continue;
            }

            if (argument is "-o" or "--output")
            {
                result.Options["output"] = NextValue(args, ref i, argument);
                continue;
            }

            if (argument is "-I" or "-i" or "--include")
            {
                result.Includes.Add(NextValue(args, ref i, argument));
                continue;
            }

            if (argument is "-D" or "-d" or "--define")
            {
                result.Defines.Add(NextValue(args, ref i, argument));
                continue;
            }

            if (argument.StartsWith("-I", StringComparison.Ordinal) && argument.Length > 2)
            {
                result.Includes.Add(argument[2..]);
                continue;
            }

            if (argument.StartsWith("-D", StringComparison.Ordinal) && argument.Length > 2)
            {
                result.Defines.Add(argument[2..]);
                continue;
            }

            if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                var body = argument[2..];
                var equals = body.IndexOf('=');
                var name = equals >= 0 ? body[..equals] : body;
                var inlineValue = equals >= 0 ? body[(equals + 1)..] : null;

                if (BooleanOptions.Contains(name))
                {
                    if (inlineValue is not null)
                    {
                        throw new UsageException($"--{name} does not take a value.");
                    }

                    result.Flags.Add(name);
                    continue;
                }

                if (ValueOptions.Contains(name))
                {
                    result.Options[name] = inlineValue ?? NextValue(args, ref i, $"--{name}");
                    continue;
                }

                throw new UsageException($"unknown option '{argument}'.");
            }

            throw new UsageException($"unknown option '{argument}'.");
        }

        return result;
    }

    private static string NextValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
        {
            throw new UsageException($"option '{option}' requires a value.");
        }

        index++;
        return args[index];
    }
}
