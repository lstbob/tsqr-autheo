using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class UserProfileEventsIntegrationTests(AutheoFixture fixture)
{
    private AutheoWebApplicationFactory Factory => fixture.ProjectionFactory;

    private Task<string> EmailOf(Guid id) =>
        fixture.ScalarAsync<string>("SELECT Email FROM Users WHERE Id = @Id", ("Id", id))!;

    private Task<int> EmailVersionOf(Guid id) =>
        fixture.ScalarAsync<int>("SELECT EmailVersion FROM Users WHERE Id = @Id", ("Id", id));

    [Fact]
    public async Task New_email_signs_in_and_old_email_is_refused()
    {
        var account = await fixture.RegisterAccountAsync();
        var newEmail = TestAccounts.NewEmail();

        await HandleAsync(Factory, EmailChanged(account.Id, newEmail, 1));

        using var client = fixture.CreateProjectionClient();
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginRawAsync(client, newEmail, TestAccounts.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TestAccounts.LoginRawAsync(client, account.Email, TestAccounts.Password)).StatusCode);
    }

    [Fact]
    public async Task Late_email_event_does_not_bring_back_an_old_email()
    {
        var account = await fixture.RegisterAccountAsync();
        var v2 = TestAccounts.NewEmail();

        await HandleAsync(Factory, EmailChanged(account.Id, v2, 2));
        await HandleAsync(Factory, EmailChanged(account.Id, TestAccounts.NewEmail(), 1));

        Assert.Equal(v2, await EmailOf(account.Id));
        Assert.Equal(2, await EmailVersionOf(account.Id));
    }

    [Fact]
    public async Task Email_of_another_user_is_rejected_through_the_outbox()
    {
        var a = await fixture.RegisterAccountAsync();
        var b = await fixture.RegisterAccountAsync();

        await HandleAsync(Factory, EmailChanged(a.Id, b.Email, 1));

        Assert.Equal(a.Email, await EmailOf(a.Id));
        Assert.Equal(0, await EmailVersionOf(a.Id));
        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType = 'UserEmailChangeRejected' AND Payload::text ILIKE '%' || @Id || '%'",
            ("Id", a.Id.ToString())));
        var payload = await fixture.ScalarAsync<string>(
            "SELECT Payload::text FROM OutboxMessages WHERE EventType = 'UserEmailChangeRejected' AND Payload::text ILIKE '%' || @Id || '%'",
            ("Id", a.Id.ToString()));
        using var json = System.Text.Json.JsonDocument.Parse(Assert.IsType<string>(payload));
        var fields = json.RootElement.EnumerateObject()
            .ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(a.Id, fields["UserId"].GetGuid());
        Assert.Equal(b.Email, fields["RejectedEmail"].GetString());
        Assert.Equal(1, fields["EmailVersion"].GetInt32());
    }

    [Fact]
    public async Task Next_token_carries_the_new_name()
    {
        var account = await fixture.RegisterAccountAsync();
        using var client = fixture.CreateProjectionClient();
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        await HandleAsync(Factory, NameChanged(account.Id, "Augusta Ada King", 1));

        var response = await TestAccounts.RefreshRawAsync(client, tokens.RefreshToken);
        response.EnsureSuccessStatusCode();
        var refreshed = (await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>())!;
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(refreshed.AccessToken);
        Assert.Equal("Augusta Ada King", jwt.Claims.Single(c => c.Type == "name").Value);
    }

    [Fact]
    public async Task Late_name_event_does_not_bring_back_the_old_name()
    {
        var account = await fixture.RegisterAccountAsync();

        await HandleAsync(Factory, NameChanged(account.Id, "Augusta Ada King", 2));
        await HandleAsync(Factory, NameChanged(account.Id, "Ada Byron", 1));

        Assert.Equal("Augusta Ada King", await fixture.ScalarAsync<string>(
            "SELECT FullName FROM Users WHERE Id = @Id", ("Id", account.Id)));
    }
}
