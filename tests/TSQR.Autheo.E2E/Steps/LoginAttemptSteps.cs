using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Reqnroll;
using TSQR.Autheo.E2E.Support;

namespace TSQR.Autheo.E2E.Steps;

[Binding]
public sealed class LoginAttemptSteps(ScenarioState state)
{
    private const string LoginPath = "api/auth/login";
    private const string RegisterPath = "api/auth/register";
    private const string WrongPassword = "Wrong-Test-Pass-99!";
    private const string InvalidMessage = "Invalid email or password.";

    private string? _unknownEmail;
    private bool _scaled;
    private readonly List<(int Status, string Message)> _answers = [];
    private readonly List<(int Status, string Message)> _sixth = [];

    [AfterScenario]
    public void RestoreSingleInstance()
    {
        if (_scaled)
        {
            Compose("up", "-d", "--no-recreate", "--no-deps", "--wait", "--scale", "autheo=1", "autheo");
        }
    }

    [Given("a registered user")]
    public async Task GivenARegisteredUser()
    {
        state.Email = $"e2e-{Guid.NewGuid():N}@townssquare.local";
        state.Password = "E2e-Test-Pass-123!";
        state.FullName = "E2E User";
        var (status, _) = await Post(RegisterPath, new { email = state.Email, password = state.Password, fullName = state.FullName });
        Assert.Equal(200, status);
    }

    [Given("a registered user whose email is locked after {int} failed sign-ins")]
    public async Task GivenARegisteredUserWhoseEmailIsLocked(int failures)
    {
        await GivenARegisteredUser();
        await FailSignIns(state.Email!, failures);
    }

    [Given("a registered user with {int} failed sign-ins")]
    public async Task GivenARegisteredUserWithFailedSignIns(int failures)
    {
        await GivenARegisteredUser();
        await FailSignIns(state.Email!, failures);
    }

    [Given("an email without an account with {int} failed sign-ins")]
    public async Task GivenAnEmailWithoutAnAccountWithFailedSignIns(int failures)
    {
        _unknownEmail = $"e2e-none-{Guid.NewGuid():N}@townssquare.local";
        await FailSignIns(_unknownEmail, failures);
    }

    [Given("two autheo instances that share one database")]
    public void GivenTwoAutheoInstancesThatShareOneDatabase()
    {
        Compose("up", "-d", "--no-recreate", "--no-deps", "--wait", "--scale", "autheo=2", "autheo");
        _scaled = true;
    }

    [When("someone signs in as the user with a wrong password")]
    public async Task WhenSomeoneSignsInWithAWrongPassword() =>
        await SignIn(state.Email!, WrongPassword);

    [When("the user signs in with the correct password on a newly started autheo instance")]
    public async Task WhenTheUserSignsInOnANewlyStartedInstance()
    {
        Compose("restart", "autheo");
        await WaitForHealth();
        await SignIn(state.Email!, state.Password!);
    }

    [When("the user signs in with the correct password")]
    public async Task WhenTheUserSignsInWithTheCorrectPassword()
    {
        await SignIn(state.Email!, state.Password!);
        Assert.Equal(200, (int)state.Response!.StatusCode);
    }

    [When("{int} sign-ins with a wrong password for the user arrive in parallel, split over both instances")]
    public async Task WhenSignInsArriveInParallel(int count)
    {
        var results = await Task.WhenAll(Enumerable.Range(0, count).Select(_ => Post(LoginPath, new { email = state.Email, password = WrongPassword })));
        _answers.AddRange(results.Select(r => (r.Status, Message(r.Body))));
    }

    [When("a sixth sign-in is sent for each email")]
    public async Task WhenASixthSignInIsSentForEachEmail()
    {
        foreach (var email in new[] { state.Email!, _unknownEmail! })
        {
            var (status, body) = await Post(LoginPath, new { email, password = WrongPassword });
            _sixth.Add((status, Message(body)));
        }
    }

    [Then("the login_attempts table holds {int} failure for the user's email")]
    public void ThenTheTableHoldsFailures(int failures) =>
        Assert.Equal(failures.ToString(), Psql($"SELECT failures FROM login_attempts WHERE email_key = '{state.Email!.ToLowerInvariant()}'"));

    [Then("the login_attempts table holds no row for the user's email")]
    public void ThenTheTableHoldsNoRow() =>
        Assert.Equal(string.Empty, Psql($"SELECT 1 FROM login_attempts WHERE email_key = '{state.Email!.ToLowerInvariant()}'"));

    [Then("exactly {int} answers say {string}")]
    public void ThenExactlyAnswersSay(int count, string message) =>
        Assert.Equal(count, _answers.Count(a => a.Message == message));

    [Then("{int} answers say {string}")]
    public void ThenAnswersSay(int count, string message) =>
        Assert.Equal(count, _answers.Count(a => a.Message == message));

    [Then("both sixth answers have status {int}")]
    public void ThenBothSixthAnswersHaveStatus(int status)
    {
        Assert.Equal(2, _sixth.Count);
        Assert.All(_sixth, a => Assert.Equal(status, a.Status));
    }

    [Then("both error messages are {string}")]
    public void ThenBothErrorMessagesAre(string message)
    {
        Assert.Equal(2, _sixth.Count);
        Assert.All(_sixth, a => Assert.Equal(message, a.Message));
    }

    private async Task FailSignIns(string email, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var (status, body) = await Post(LoginPath, new { email, password = WrongPassword });
            Assert.Equal(400, status);
            Assert.Equal(InvalidMessage, Message(body));
        }
    }

    private async Task SignIn(string email, string password)
    {
        state.Response?.Dispose();
        state.Response = await state.Api.PostAsync(
            LoginPath,
            new StringContent(JsonSerializer.Serialize(new { email, password }), Encoding.UTF8, "application/json"));
        state.Body = await state.Response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
    }

    private async Task<(int Status, string Body)> Post(string path, object payload)
    {
        using var response = await state.Api.PostAsync(
            path,
            new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static string Message(string body)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("message").GetString() ?? string.Empty;
    }

    private async Task WaitForHealth()
    {
        for (var i = 0; i < 60; i++)
        {
            try
            {
                using var response = await state.Api.GetAsync("api/auth/health");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(1000);
        }

        throw new InvalidOperationException("autheo did not become healthy after the restart.");
    }

    private static string Psql(string sql) =>
        Compose("exec", "-T", "postgres", "sh", "-c", "psql -U \"$POSTGRES_USER\" -d tsqr_autheo -tA -c \"$0\"", sql).Trim();

    private static string Compose(params string[] args)
    {
        var project = Required("BISHOP_COMPOSE_PROJECT");
        var deploy = Required("BISHOP_DEPLOY_DIR");
        var info = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in new[]
                 {
                     "compose", "-p", project,
                     "-f", Path.Combine(deploy, "docker-compose.yml"),
                     "-f", Path.Combine(deploy, "e2e", "compose.e2e.yml"),
                     "--env-file", Required("BISHOP_DEPLOY_ENV"),
                 }.Concat(args))
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"docker compose {string.Join(' ', args)} failed: {error.Result}");
        return output;
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"The environment variable {name} is not set.");
}
