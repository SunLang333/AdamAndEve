using System.Globalization;

namespace AdamAndEve.Cli;

/// <summary>
/// A deliberately small argument parser. The CLI has four commands and
/// a couple of dozen flags, which is not enough to justify a package —
/// and packages aren't available here anyway — but it is enough that
/// hand-rolling index arithmetic in every command would be a mess.
///
/// It accepts <c>--name value</c>, <c>--name=value</c> and bare boolean
/// flags, keeps repeats so <c>--expression smile --expression
/// brow-raise=0.5</c> works, and complains about flags it doesn't know
/// rather than ignoring a typo and rendering the wrong thing.
/// </summary>
internal sealed class CommandLine
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _flags = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _known;

    public List<string> Positional { get; } = new();

    private CommandLine(IEnumerable<string> known) =>
        _known = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);

    public static CommandLine Parse(
        string[] args, IEnumerable<string> valued, IEnumerable<string> boolean)
    {
        var valuedSet = new HashSet<string>(valued, StringComparer.OrdinalIgnoreCase);
        var booleanSet = new HashSet<string>(boolean, StringComparer.OrdinalIgnoreCase);
        var result = new CommandLine(valuedSet.Concat(booleanSet));

        for (var i = 0; i < args.Length; i++)
        {
            var argument = args[i];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                result.Positional.Add(argument);
                continue;
            }

            var body = argument[2..];
            var equals = body.IndexOf('=');
            var name = equals >= 0 ? body[..equals] : body;
            var inline = equals >= 0 ? body[(equals + 1)..] : null;

            if (booleanSet.Contains(name))
            {
                if (inline is not null && !bool.TryParse(inline, out var on))
                    throw new UsageException($"--{name} is a switch, so it takes no value");
                else if (inline is null || bool.Parse(inline))
                    result._flags.Add(name);
                continue;
            }

            if (!valuedSet.Contains(name))
                throw new UsageException(
                    $"unknown option --{name}" + Suggest(name, result._known));

            var value = inline;
            if (value is null)
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException($"--{name} needs a value");
                value = args[++i];
            }
            if (!result._values.TryGetValue(name, out var list))
                result._values[name] = list = new List<string>();
            list.Add(value);
        }
        return result;
    }

    private static string Suggest(string name, IEnumerable<string> known)
    {
        var close = known
            .OrderBy(candidate => Distance(name.ToLowerInvariant(), candidate.ToLowerInvariant()))
            .FirstOrDefault();
        return close is not null && Distance(name, close) <= 4
            ? $". Did you mean --{close}?"
            : ". Run 'adamandeve --help' for the full list.";
    }

    private static int Distance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            previous = current;
        }
        return previous[b.Length];
    }

    public bool Has(string name) => _flags.Contains(name) || _values.ContainsKey(name);

    public string? Get(string name) =>
        _values.TryGetValue(name, out var list) ? list[^1] : null;

    public IReadOnlyList<string> GetAll(string name) =>
        _values.TryGetValue(name, out var list) ? list : Array.Empty<string>();

    public string Require(string name, string example) =>
        Get(name) ?? throw new UsageException($"--{name} is required, for example {example}");

    public int GetInt(string name, int fallback)
    {
        var text = Get(name);
        if (text is null) return fallback;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new UsageException($"--{name} wants a whole number, not '{text}'");
    }

    public int? GetIntOrNull(string name) => Get(name) is null ? null : GetInt(name, 0);

    public double GetDouble(string name, double fallback)
    {
        var text = Get(name);
        if (text is null) return fallback;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new UsageException($"--{name} wants a number, not '{text}'");
    }

    public double? GetDoubleOrNull(string name) => Get(name) is null ? null : GetDouble(name, 0);
}

/// <summary>A mistake in how the command was typed, as opposed to a
/// failure while running it. The difference is worth an exit code and a
/// shorter message.</summary>
internal sealed class UsageException(string message) : Exception(message);
