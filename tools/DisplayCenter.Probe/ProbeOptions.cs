using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using DisplayCenter.Core.Features;

namespace DisplayCenter.Probe;

public enum ProbeCommand
{
    List,
    Watch,
    Backup,
    Restore,
    Set,
    Fps,
    Help,
}

/// <summary>The parsed command line.</summary>
/// <param name="Monitor">One-based number of the selected monitor; null means all.</param>
/// <param name="FilePath">The --json, --backup or --restore file.</param>
/// <param name="Code">The code --set writes: brightness or contrast, nothing else.</param>
/// <param name="Value">The value --set writes, or how many seconds --fps runs (0: until Ctrl+C).</param>
public sealed record ProbeOptions(
    ProbeCommand Command,
    int? Monitor = null,
    bool Demo = false,
    string? FilePath = null,
    byte Code = 0,
    uint Value = 0)
{
    public const string Usage =
        """
        DisplayCenter.Probe [--monitor <n>] [--demo] [command]

          (no command)                    list monitors and read their settings (read only)
          --json <file>                   the same, also written as JSON
          --watch                         show which codes change between presses of Enter (read only)
          --backup <file>                 save the values of the safely writable settings (read only)
          --restore <file>                write brightness and contrast back from a backup
          --set brightness|contrast <v>   write test: change, hold 3 seconds, restore (needs --monitor)
          --fps [seconds]                 frame rate of the foreground program (read only, needs permission)
          --demo                          use simulated monitors
        """;

    public static bool TryParse(
        IReadOnlyList<string> args,
        [NotNullWhen(true)] out ProbeOptions? options,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        options = null;
        var result = new ProbeOptions(ProbeCommand.List);
        bool commandGiven = false;
        int i = 0;

        bool Next([NotNullWhen(true)] out string? value)
        {
            value = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
            return value is not null;
        }

        for (; i < args.Count; i++)
        {
            string argument = args[i];
            switch (argument)
            {
                case "--help" or "-h" or "/?":
                    options = new ProbeOptions(ProbeCommand.Help);
                    error = null;
                    return true;

                case "--demo":
                    result = result with { Demo = true };
                    continue;

                case "--monitor":
                    if (!Next(out string? number)
                        || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int monitor)
                        || monitor < 1)
                    {
                        error = "--monitor needs a monitor number, starting at 1.";
                        return false;
                    }

                    result = result with { Monitor = monitor };
                    continue;
            }

            if (commandGiven)
            {
                error = $"Only one command can be given ('{argument}').";
                return false;
            }

            commandGiven = true;
            switch (argument)
            {
                case "--watch":
                    result = result with { Command = ProbeCommand.Watch };
                    break;

                case "--json" or "--backup" or "--restore":
                    if (!Next(out string? path))
                    {
                        error = $"{argument} needs a file name.";
                        return false;
                    }

                    var command = argument switch
                    {
                        "--backup" => ProbeCommand.Backup,
                        "--restore" => ProbeCommand.Restore,
                        _ => ProbeCommand.List,
                    };
                    result = result with { Command = command, FilePath = path };
                    break;

                case "--fps":
                    uint seconds = 0;
                    if (Next(out string? duration)
                        && (!uint.TryParse(duration, NumberStyles.None, CultureInfo.InvariantCulture, out seconds)
                            || seconds == 0))
                    {
                        error = $"'{duration}' is not a number of seconds.";
                        return false;
                    }

                    result = result with { Command = ProbeCommand.Fps, Value = seconds };
                    break;

                case "--set":
                    if (!Next(out string? name) || !Next(out string? text))
                    {
                        error = "--set needs a setting and a value.";
                        return false;
                    }

                    byte? code = name switch
                    {
                        "brightness" => Vcp.Brightness,
                        "contrast" => Vcp.Contrast,
                        _ => null,
                    };
                    if (code is null)
                    {
                        error = $"--set only knows brightness and contrast, not '{name}'.";
                        return false;
                    }

                    if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint value))
                    {
                        error = $"'{text}' is not a value.";
                        return false;
                    }

                    result = result with { Command = ProbeCommand.Set, Code = code.Value, Value = value };
                    break;

                default:
                    error = $"Unknown argument '{argument}'.";
                    return false;
            }
        }

        if (result.Command == ProbeCommand.Set && result.Monitor is null)
        {
            error = "--set needs --monitor <n>.";
            return false;
        }

        options = result;
        error = null;
        return true;
    }
}
