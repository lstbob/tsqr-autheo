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
                $"Check out tsqr-deploy next to tsqr-autheo or set {DirectoryVariable}.");

        var scripts = Directory.GetFiles(directory, "*autheo*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToArray();

        if (scripts.Length == 0)
            throw new FileNotFoundException(
                $"No autheo init script (*autheo*.sql) exists in the directory '{directory}'.");

        return scripts;
    }

    public static string ResolveDirectory()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(DirectoryVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return fromEnvironment;

        var root = FindRepositoryRoot();
        return Path.GetFullPath(Path.Combine(root, "..", "tsqr-deploy", "infra"));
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
