namespace TSQR.Autheo.IntegrationTests;

public static class InfraScripts
{
    public const string MigrationsFolder = "tsqr_autheo";

    public static IReadOnlyList<string> FindInfraScripts() =>
        InitScriptLocator.FindScripts(ResolveInfraDirectory());

    public static IReadOnlyList<string> FindMigrationScripts()
    {
        var directory = ResolveMigrationsDirectory();
        return Directory.GetFiles(directory, "*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToArray();
    }

    public static IReadOnlyList<string> FindAll() => [.. FindInfraScripts(), .. FindMigrationScripts()];

    public static string ResolveInfraDirectory()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(InitScriptLocator.DirectoryVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return Path.GetFullPath(fromEnvironment);

        return Path.GetFullPath(Path.Combine(
            InitScriptLocator.FindRepositoryRoot(), "..", "tsqr-deploy", "infra"));
    }

    public static string ResolveMigrationsDirectory()
    {
        var directory = Path.GetFullPath(Path.Combine(
            ResolveInfraDirectory(), "..", "migrations", MigrationsFolder));
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException(
                $"The autheo migrations folder '{directory}' does not exist. " +
                $"Set {InitScriptLocator.DirectoryVariable} to the infra folder of a tsqr-deploy checkout.");
        return directory;
    }
}
