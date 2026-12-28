namespace TSQR.Autheo.IntegrationTests;

public static class InfraScripts
{
    public const string MigrationsFolder = "tsqr_autheo";

    public static IReadOnlyList<string> FindInfraScripts() => InitScriptLocator.FindScripts();

    public static IReadOnlyList<string> FindMigrationScripts()
    {
        var directory = ResolveMigrationsDirectory();
        return Directory.GetFiles(directory, "*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToArray();
    }

    public static IReadOnlyList<string> FindAll() => [.. FindInfraScripts(), .. FindMigrationScripts()];

    public static string ResolveMigrationsDirectory()
    {
        var candidates = new List<string>();
        var fromEnvironment = Environment.GetEnvironmentVariable(InitScriptLocator.DirectoryVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            candidates.Add(Path.GetFullPath(Path.Combine(fromEnvironment, "..", "migrations", MigrationsFolder)));
        candidates.Add(Path.GetFullPath(Path.Combine(
            InitScriptLocator.FindRepositoryRoot(), "..", "tsqr-deploy", "migrations", MigrationsFolder)));

        var found = candidates.FirstOrDefault(Directory.Exists);
        return found ?? throw new DirectoryNotFoundException(
            "The autheo migrations folder was not found. Looked in: " + string.Join(", ", candidates) +
            $". Set {InitScriptLocator.DirectoryVariable} to the infra folder of a tsqr-deploy checkout.");
    }
}
