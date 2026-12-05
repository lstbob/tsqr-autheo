namespace TSQR.Autheo.Tests;

public class DockerfileRuntimeUserTests
{
    private const string ExpectedUser = "$APP_UID";

    [Fact]
    public void The_runtime_stage_sets_a_non_root_user_before_the_entrypoint()
    {
        var runtime = RuntimeStage();
        var userIndex = IndexOfInstruction(runtime, "USER");
        var entrypointIndex = IndexOfInstruction(runtime, "ENTRYPOINT");

        Assert.True(entrypointIndex >= 0, "The runtime stage has no ENTRYPOINT instruction.");
        Assert.True(userIndex >= 0, "The runtime stage has no USER instruction.");
        Assert.True(userIndex < entrypointIndex, "The USER instruction comes after the ENTRYPOINT instruction.");
        Assert.Equal(ExpectedUser, ValueOf(runtime[userIndex], "USER"));
    }

    [Fact]
    public void The_user_is_not_root_and_not_uid_0()
    {
        var runtime = RuntimeStage();
        var userIndex = IndexOfInstruction(runtime, "USER");

        Assert.True(userIndex >= 0, "The runtime stage has no USER instruction.");
        var user = ValueOf(runtime[userIndex], "USER");
        Assert.NotEqual("root", user, StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual("0", user);
    }

    [Fact]
    public void Build_stage_has_no_user_instruction()
    {
        Assert.Equal(-1, IndexOfInstruction(BuildStage(), "USER"));
    }

    private static IReadOnlyList<string> RuntimeStage()
    {
        var lines = ReadDockerfile();
        return lines.Skip(FindFromLine(lines, "runtime")).ToList();
    }

    private static IReadOnlyList<string> BuildStage()
    {
        var lines = ReadDockerfile();
        var start = FindFromLine(lines, "build");
        var end = FindFromLine(lines, "runtime");
        return lines.Skip(start).Take(end - start).ToList();
    }

    private static int FindFromLine(IReadOnlyList<string> lines, string stageName)
    {
        var index = lines.ToList().FindIndex(line =>
            line.StartsWith("FROM ", StringComparison.OrdinalIgnoreCase)
            && line.EndsWith(" AS " + stageName, StringComparison.OrdinalIgnoreCase));

        Assert.True(index >= 0, $"The Dockerfile has no stage named \"{stageName}\".");
        return index;
    }

    private static int IndexOfInstruction(IReadOnlyList<string> stage, string instruction) =>
        stage.ToList().FindIndex(line => line.StartsWith(instruction + " ", StringComparison.OrdinalIgnoreCase));

    private static string ValueOf(string line, string instruction) =>
        line[instruction.Length..].Trim();

    private static IReadOnlyList<string> ReadDockerfile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TSQR.Autheo.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return File.ReadAllLines(Path.Combine(directory.FullName, "Dockerfile"))
            .Select(line => line.Trim())
            .ToList();
    }
}
