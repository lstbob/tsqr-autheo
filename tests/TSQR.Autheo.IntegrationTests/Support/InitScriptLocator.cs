namespace TSQR.Autheo.IntegrationTests;

public static class InitScriptLocator
{
    public const string DirectoryVariable = "TSQR_DEPLOY_INFRA_DIR";

    public static IReadOnlyList<string> FindScripts() => FindScripts(ResolveDirectory());

    public static IReadOnlyList<string> FindScripts(string directory)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException(
                $"The autheo init script directory '{directory}' does not exist. " +
                $"Set {DirectoryVariable} to a folder with the autheo init scripts.");

        var scripts = Directory.GetFiles(directory, "*autheo*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToArray();

        if (scripts.Length == 0)
            throw new FileNotFoundException(
                $"No autheo init script (*autheo*.sql) exists in the directory '{directory}'.");

        var bundled = Path.Combine(AppContext.BaseDirectory, "Sql");
        if (Directory.Exists(bundled)
            && !string.Equals(Path.GetFullPath(bundled), Path.GetFullPath(directory), StringComparison.Ordinal))
        {
            var known = scripts.Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
            scripts = scripts
                .Concat(Directory.GetFiles(bundled, "*autheo*.sql")
                    .Where(path => !known.Contains(Path.GetFileName(path))))
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToArray();
        }

        return scripts;
    }

    public static string ResolveDirectory()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(DirectoryVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return fromEnvironment;

        return Path.Combine(AppContext.BaseDirectory, "Sql");
    }

    public static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "TSQR.Autheo.slnx")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException(
            "The repository root with TSQR.Autheo.slnx was not found above " + AppContext.BaseDirectory + ".");
    }
}
