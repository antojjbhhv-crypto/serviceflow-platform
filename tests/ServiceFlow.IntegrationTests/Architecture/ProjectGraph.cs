using System.Xml.Linq;

namespace ServiceFlow.IntegrationTests.Architecture;

internal sealed class ProjectGraph
{
    private ProjectGraph(IReadOnlyDictionary<string, IReadOnlyCollection<string>> references)
    {
        References = references;
    }

    public IReadOnlyDictionary<string, IReadOnlyCollection<string>> References { get; }

    public static ProjectGraph Load(string root)
    {
        var result = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal);
        var sourceRoot = Path.Combine(root, "src");
        var testsRoot = Path.Combine(root, "tests");

        var projectFiles = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !IsGenerated(path))
            .Where(path => IsUnder(path, sourceRoot) || IsUnder(path, testsRoot));

        foreach (var file in projectFiles)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var document = XDocument.Load(file);
            var references = document.Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => (string?)element.Attribute("Include"))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => Path.GetFileNameWithoutExtension(value!.Replace('\\', '/').Split('/').Last()))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Cast<string>()
                .ToHashSet(StringComparer.Ordinal);

            result[name] = references;
        }

        return new ProjectGraph(result);
    }

    private static bool IsUnder(string path, string directory) =>
        path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool IsGenerated(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
}
