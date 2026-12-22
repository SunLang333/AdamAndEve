using AdamAndEve.Core;

namespace AdamAndEve.Cli;

/// <summary>
/// Turning "adam", "eve" or "seed:123" into a person. The CLI never
/// looks inside <c>PersonParameters</c> — it carries the value from the
/// core's sampling to the core's generator, and asks the core to
/// describe whoever it made.
/// </summary>
internal static class Casting
{
    internal sealed class Person
    {
        public required string Title { get; init; }
        public required PersonParameters Parameters { get; init; }
        public string Description => People.describe(Parameters);

        public HeadModel Generate(string? name = null) =>
            Generator.generate(name ?? Title, Parameters);
    }

    public static Person Parse(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Equals("adam", StringComparison.OrdinalIgnoreCase))
            return new Person { Title = "Adam", Parameters = People.adam };
        if (trimmed.Equals("eve", StringComparison.OrdinalIgnoreCase))
            return new Person { Title = "Eve", Parameters = People.eve };

        var seedText = trimmed;
        foreach (var prefix in new[] { "seed:", "seed=", "seed-" })
            if (seedText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                seedText = seedText[prefix.Length..];

        if (int.TryParse(seedText, out var seed))
            return new Person { Title = $"Seed {seed}", Parameters = People.sample(seed) };

        throw new UsageException(
            $"'{text}' isn't a person. Use adam, eve, or a seed such as seed:123.");
    }
}
