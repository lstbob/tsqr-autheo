using System.Text;
using System.Text.Json;
using Reqnroll;
using TSQR.Autheo.E2E.Support;

namespace TSQR.Autheo.E2E.Steps;

[Binding]
public sealed class AuthSteps(ScenarioState state)
{
    private const string LoginPath = "/api/auth/login";
    private const string RegisterPath = "/api/auth/register";
    private const string RefreshPath = "/api/auth/refresh";
    private const string ForgotPasswordPath = "/api/auth/forgot-password";
    private const string ResetPasswordPath = "/api/auth/reset-password";
    private const string ChangePasswordPath = "/api/auth/change-password";
    private const string JwksPath = "/.well-known/jwks.json";

    [Given("a new user with a unique email")]
    public void GivenANewUserWithAUniqueEmail()
    {
        state.Email = $"e2e-{Guid.NewGuid():N}@townssquare.local";
        state.Password = "E2e-Pass-123!";
        state.FullName = "E2E User";
    }

    [Given("the new user is registered")]
    public Task GivenTheNewUserIsRegistered() =>
        Registration.Complete(state.Api, state.Email!, state.Password!, state.FullName!);

    [Given("I hold a refresh token of the admin")]
    public async Task GivenIHoldARefreshTokenOfTheAdmin()
    {
        await SignIn(E2EConfig.AdminEmail, E2EConfig.AdminPassword);
        Assert.Equal(200, StatusCode);
    }

    [Given("a newly registered user who is signed in")]
    public async Task GivenANewlyRegisteredUserWhoIsSignedIn()
    {
        GivenANewUserWithAUniqueEmail();
        await GivenTheNewUserIsRegistered();
        await SignIn(state.Email!, state.Password!);
        Assert.Equal(200, StatusCode);
    }

    [When("I send a password reset with any token and the new password {string}")]
    public Task WhenISendAPasswordResetWithAnyTokenAndTheNewPassword(string newPassword) =>
        PostJson(ResetPasswordPath, new { token = Guid.NewGuid().ToString("N"), newPassword });

    [When("the user changes the password to {string}")]
    public async Task WhenTheUserChangesThePasswordTo(string newPassword)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ChangePasswordPath.TrimStart('/'))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { currentPassword = state.Password, newPassword }),
                Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", state.AccessToken);

        state.Response?.Dispose();
        state.Response = await state.Api.SendAsync(request);
        state.Body = await state.Response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
        Assert.Equal(200, StatusCode);
    }

    [When("the user refreshes with the refresh token from before the change")]
    public Task WhenTheUserRefreshesWithTheRefreshTokenFromBeforeTheChange() =>
        PostJson(RefreshPath, new { refreshToken = state.RefreshToken });

    [Then("the error message is {string}")]
    public void ThenTheErrorMessageIs(string message)
    {
        Assert.True(TryResolve("message", out var element), "The response JSON has no \"message\".");
        Assert.Equal(message, element.GetString());
    }

    [When("I register the new user")]
    public Task WhenIRegisterTheNewUser() => RegisterNewUser();

    [When("I sign in as the new user")]
    public Task WhenISignInAsTheNewUser() => SignIn(state.Email!, state.Password!);

    [When("I sign in as the admin")]
    public Task WhenISignInAsTheAdmin() => SignIn(E2EConfig.AdminEmail, E2EConfig.AdminPassword);

    [When("I sign in as the admin four times at the same time")]
    public async Task WhenISignInAsTheAdminFourTimesAtTheSameTime()
    {
        var body = JsonSerializer.Serialize(new { email = E2EConfig.AdminEmail, password = E2EConfig.AdminPassword });
        var statuses = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await state.Api.PostAsync(LoginPath.TrimStart('/'), content);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }));
        state.Statuses.Clear();
        state.Statuses.AddRange(statuses.Select(r => r.Item1));
        state.ParallelBodies.Clear();
        state.ParallelBodies.AddRange(statuses.Select(r => r.Item2));
    }

    [Then("every response status is {int}")]
    public void ThenEveryResponseStatusIs(int status)
    {
        Assert.Equal(4, state.Statuses.Count);
        Assert.All(state.Statuses, s => Assert.Equal(status, s));
        if (status != 200)
        {
            return;
        }

        var refreshTokens = state.ParallelBodies.Select(body =>
        {
            using var json = JsonDocument.Parse(body);
            Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("accessToken").GetString()));
            var refresh = json.RootElement.GetProperty("refreshToken").GetString();
            Assert.False(string.IsNullOrEmpty(refresh));
            return refresh;
        }).ToList();
        Assert.Equal(refreshTokens.Count, refreshTokens.Distinct().Count());
    }

    [When("I sign in as the admin with a wrong password")]
    public Task WhenISignInAsTheAdminWithAWrongPassword() =>
        SignIn(E2EConfig.AdminEmail, E2EConfig.AdminPassword + "-wrong");

    [When("I refresh the session with my refresh token")]
    public async Task WhenIRefreshTheSessionWithMyRefreshToken()
    {
        var used = state.RefreshToken;
        await PostJson(RefreshPath, new { refreshToken = used });
        if (StatusCode == 200)
        {
            state.PreviousRefreshToken = used;
            StoreTokens();
        }
    }

    [When("I refresh the session with the refresh token that I used before")]
    public Task WhenIRefreshTheSessionWithTheRefreshTokenThatIUsedBefore() =>
        PostJson(RefreshPath, new { refreshToken = state.PreviousRefreshToken });

    [When("I request a password reset for the admin")]
    public Task WhenIRequestAPasswordResetForTheAdmin() =>
        PostJson(ForgotPasswordPath, new { email = E2EConfig.AdminEmail });

    [When("I request a password reset for the new user")]
    public Task WhenIRequestAPasswordResetForTheNewUser() =>
        PostJson(ForgotPasswordPath, new { email = state.Email });

    [When("I open the password link in the email")]
    public async Task WhenIOpenThePasswordLinkInTheEmail() =>
        state.ResetToken = await Mailbox.WaitForPasswordToken(state.Email!, Registration.LinkSubject);

    [Then("the password link is found")]
    public void ThenThePasswordLinkIsFound() =>
        Assert.False(string.IsNullOrEmpty(state.ResetToken), "No password link was found in the email.");

    [When("I open the reset link in the email")]
    public async Task WhenIOpenTheResetLinkInTheEmail() =>
        state.ResetToken = await Mailbox.WaitForPasswordToken(state.Email!, "Reset your TownsSquare password");

    [Then("the user gets the email {string}")]
    public Task ThenTheUserGetsTheEmail(string subject) => Mailbox.WaitForText(state.Email!, subject);

    [When("I set the new password {string} with the link")]
    public async Task WhenISetTheNewPasswordWithTheLink(string newPassword)
    {
        await PostJson(ResetPasswordPath, new { token = state.ResetToken, newPassword });
        if (StatusCode == 200)
        {
            state.Password = newPassword;
        }
    }

    [Then("the response JSON does not have {string}")]
    public void ThenTheResponseJsonDoesNotHave(string jsonPath) =>
        Assert.False(TryResolve(jsonPath, out _), $"The response JSON has a value at \"{jsonPath}\".");

    [Then("the answer does not come from the token exchange")]
    public void ThenTheAnswerDoesNotComeFromTheTokenExchange()
    {
        Assert.True(StatusCode is 404 or 502, $"Status was {StatusCode}.");
        Assert.NotEqual("application/json", state.Response!.Content.Headers.ContentType?.MediaType);
    }

    [Then("the access token is signed with {string}")]
    public void ThenTheAccessTokenIsSignedWith(string algorithm)
    {
        using var header = DecodeJwtPart(0);
        Assert.Equal(algorithm, header.RootElement.GetProperty("alg").GetString());
        Assert.False(
            string.IsNullOrEmpty(header.RootElement.GetProperty("kid").GetString()),
            "The access token header has an empty key id.");
    }

    [Then("the access token claim {string} is {string}")]
    public void ThenTheAccessTokenClaimIs(string claim, string value)
    {
        using var payload = DecodeJwtPart(1);
        Assert.True(payload.RootElement.TryGetProperty(claim, out var element), $"The access token has no claim \"{claim}\".");

        if (element.ValueKind == JsonValueKind.Array)
        {
            var values = element.EnumerateArray().Select(item => item.ToString()).ToList();
            Assert.Contains(value, values);
        }
        else
        {
            Assert.Equal(value, element.ToString());
        }
    }

    [Then("the access token subject is the user in the response")]
    public void ThenTheAccessTokenSubjectIsTheUserInTheResponse()
    {
        Assert.True(TryResolve("user.id", out var userId), "The response JSON has no value at \"user.id\".");
        using var payload = DecodeJwtPart(1);
        Assert.Equal(userId.GetString(), payload.RootElement.GetProperty("sub").GetString());
    }

    [Then("the access token key id is published at the JWKS endpoint")]
    public async Task ThenTheAccessTokenKeyIdIsPublishedAtTheJwksEndpoint()
    {
        string? tokenKeyId;
        using (var header = DecodeJwtPart(0))
        {
            tokenKeyId = header.RootElement.GetProperty("kid").GetString();
        }

        using var response = await state.Api.GetAsync(JwksPath.TrimStart('/'));
        Assert.Equal(200, (int)response.StatusCode);
        using var jwks = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var publishedKeyIds = jwks.RootElement.GetProperty("keys")
            .EnumerateArray()
            .Select(key => key.GetProperty("kid").GetString())
            .ToList();
        Assert.Contains(tokenKeyId, publishedKeyIds);
    }

    [Then("every published key is an RSA signing key with a key id")]
    public void ThenEveryPublishedKeyIsAnRsaSigningKeyWithAKeyId()
    {
        state.Json ??= JsonDocument.Parse(state.Body ?? string.Empty);
        var keys = state.Json.RootElement.GetProperty("keys");
        Assert.True(keys.GetArrayLength() > 0);
        foreach (var key in keys.EnumerateArray())
        {
            Assert.Equal("RSA", key.GetProperty("kty").GetString());
            Assert.Equal("sig", key.GetProperty("use").GetString());
            Assert.False(string.IsNullOrEmpty(key.GetProperty("kid").GetString()));
            Assert.False(string.IsNullOrEmpty(key.GetProperty("n").GetString()));
        }
    }

    [Then("the new refresh token differs from the old one")]
    public void ThenTheNewRefreshTokenDiffersFromTheOldOne()
    {
        Assert.False(string.IsNullOrEmpty(state.RefreshToken), "No refresh token is stored.");
        Assert.NotEqual(state.PreviousRefreshToken, state.RefreshToken);
    }

    private int StatusCode => (int)(state.Response ?? throw new InvalidOperationException("No request was sent.")).StatusCode;

    private Task RegisterNewUser() =>
        PostJson(RegisterPath, new { email = state.Email, fullName = state.FullName });

    private async Task SignIn(string email, string password)
    {
        await PostJson(LoginPath, new { email, password });
        if (StatusCode == 200)
        {
            StoreTokens();
        }
    }

    private void StoreTokens()
    {
        using var json = JsonDocument.Parse(state.Body!);
        state.AccessToken = json.RootElement.GetProperty("accessToken").GetString();
        state.RefreshToken = json.RootElement.GetProperty("refreshToken").GetString();
    }

    private async Task PostJson(string path, object payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path.TrimStart('/'))
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

        state.Response?.Dispose();
        state.Response = await state.Api.SendAsync(request);
        state.Body = await state.Response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
    }

    private JsonDocument DecodeJwtPart(int index)
    {
        Assert.True(TryResolve("accessToken", out var token), "The response JSON has no \"accessToken\".");
        var parts = token.GetString()!.Split('.');
        Assert.Equal(3, parts.Length);

        var encoded = parts[index].Replace('-', '+').Replace('_', '/');
        encoded = encoded.PadRight(encoded.Length + (4 - encoded.Length % 4) % 4, '=');
        return JsonDocument.Parse(Convert.FromBase64String(encoded));
    }

    private bool TryResolve(string jsonPath, out JsonElement element)
    {
        if (string.IsNullOrWhiteSpace(state.Body))
        {
            element = default;
            return false;
        }

        state.Json ??= JsonDocument.Parse(state.Body);
        element = state.Json.RootElement;
        foreach (var segment in jsonPath.Split('.'))
        {
            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(segment, out var child))
            {
                element = child;
            }
            else if (element.ValueKind == JsonValueKind.Array
                     && int.TryParse(segment, out var index)
                     && index >= 0
                     && index < element.GetArrayLength())
            {
                element = element[index];
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
