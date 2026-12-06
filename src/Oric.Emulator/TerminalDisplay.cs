using System.Diagnostics;

namespace Oric.Emulator;

/// <summary>ANSI terminal video for the emulated 40x28 text screen, plus raw keyboard input.</summary>
public static class TerminalDisplay
{
    public static void Render(OricMachine machine)
    {
        var screen = machine.GetScreen();
        var builder = new System.Text.StringBuilder(2048);
        builder.Append("\x1b[H");

        for (var row = 0; row < OricMachine.ScreenHeight; row++)
        {
            builder.Append(screen, row * OricMachine.ScreenWidth, OricMachine.ScreenWidth);
            if (row != OricMachine.ScreenHeight - 1)
            {
                builder.Append('\n');
            }
        }

        Console.Write(builder.ToString());
    }

    public static void BeginScreen()
    {
        Console.Write("\x1b[?25l\x1b[2J\x1b[H");
    }

    public static void EndScreen()
    {
        Console.Write("\x1b[?25h\x1b[0m\n");
    }

    /// <summary>
    /// Puts the terminal in raw mode so arrow keys and space are delivered without
    /// waiting for Return. Restores the previous settings when disposed.
    /// </summary>
    public static IDisposable? EnterRawMode()
    {
        if (OperatingSystem.IsWindows() || Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            return null;
        }

        return new RawMode();
    }

    private sealed class RawMode : IDisposable
    {
        public RawMode() => Run("raw -echo");

        public void Dispose() => Run("sane");

        private static void Run(string arguments)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo("/bin/stty", arguments)
                {
                    UseShellExecute = false,
                    RedirectStandardInput = false,
                    RedirectStandardOutput = false,
                    RedirectStandardError = false,
                });
                process?.WaitForExit(1000);
            }
            catch (Exception)
            {
                // Without a tty the game still runs, keys just need Return.
            }
        }
    }
}
