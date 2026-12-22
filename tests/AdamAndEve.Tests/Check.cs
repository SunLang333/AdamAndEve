namespace AdamAndEve.Tests;

/// <summary>
/// The whole test framework. It records a name, a verdict and the
/// evidence, because "distribution sanity failed" helps nobody while
/// "head width 214 mm on seed 88, expected 110-210" tells you exactly
/// where to look.
/// </summary>
internal static class Check
{
    private static readonly List<(string Section, string Name, bool Passed, string Detail)> Results = new();
    private static string _section = "";

    public static void Section(string name)
    {
        _section = name;
        Console.WriteLine();
        Console.WriteLine(name);
    }

    public static void That(string name, bool condition, string detail = "")
    {
        Results.Add((_section, name, condition, detail));
        Console.WriteLine($"  {(condition ? "pass" : "FAIL")}  {name}" +
                          (detail.Length > 0 ? $"  ({detail})" : ""));
    }

    /// <summary>Run a check that might throw. An exception is a failure
    /// with a message, not the end of the suite.</summary>
    public static void Run(string name, Func<(bool Passed, string Detail)> body)
    {
        try
        {
            var (passed, detail) = body();
            That(name, passed, detail);
        }
        catch (Exception error)
        {
            That(name, false, $"{error.GetType().Name}: {error.Message}");
        }
    }

    public static int Summarise(TimeSpan elapsed)
    {
        var failed = Results.Where(r => !r.Passed).ToArray();
        Console.WriteLine();
        Console.WriteLine(new string('-', 72));
        if (failed.Length == 0)
        {
            Console.WriteLine(
                $"All {Results.Count} checks passed in {elapsed.TotalSeconds:0.0} s.");
            return 0;
        }
        Console.WriteLine(
            $"{failed.Length} of {Results.Count} checks failed in {elapsed.TotalSeconds:0.0} s:");
        foreach (var failure in failed)
            Console.WriteLine($"  {failure.Section} / {failure.Name}" +
                              (failure.Detail.Length > 0 ? $"  ({failure.Detail})" : ""));
        return 1;
    }
}
