namespace ServiceFlow.IntegrationTests.Architecture;

internal static class ProjectGraphRules
{
    public static IReadOnlyList<string> Validate(
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> actual,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> allowed)
    {
        var violations = new List<string>();

        foreach (var pair in allowed)
        {
            if (!actual.TryGetValue(pair.Key, out var references))
            {
                violations.Add($"Missing project: {pair.Key}");
                continue;
            }

            foreach (var reference in references.Except(pair.Value, StringComparer.Ordinal))
            {
                violations.Add($"{pair.Key} -> {reference}");
            }

            foreach (var reference in pair.Value.Except(references, StringComparer.Ordinal))
            {
                violations.Add($"{pair.Key} missing -> {reference}");
            }
        }

        foreach (var project in actual.Keys.Except(allowed.Keys, StringComparer.Ordinal))
        {
            violations.Add($"Unexpected project: {project}");
        }

        return violations;
    }
}
