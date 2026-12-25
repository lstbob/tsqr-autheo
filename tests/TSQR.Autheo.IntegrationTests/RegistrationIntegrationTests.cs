using System.Net;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class RegistrationIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task Registration_stores_an_unconfirmed_regular_user_who_cannot_sign_in()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();

        var response = await TestAccounts.RegisterRawAsync(client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        var role = await fixture.ScalarAsync<string>(
            "SELECT RoleName FROM Users WHERE Email = @Email", ("Email", email));
        var hash = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Email = @Email", ("Email", email));
        Assert.Equal("Regular", role);
        Assert.False(await IsConfirmedAsync(email));
        var login = await TestAccounts.LoginRawAsync(client, email, hash!);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
    }

    [Fact]
    public async Task The_link_confirms_the_email_and_sets_a_hashed_password()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();
        await TestAccounts.RegisterRawAsync(client, email);

        var response = await TestAccounts.SetPasswordRawAsync(client, LinkFor(email), TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await IsConfirmedAsync(email));
        var hash = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Email = @Email", ("Email", email));
        Assert.True(new Pbkdf2PasswordHasher().Verify(TestAccounts.Password, hash!));
        var login = await TestAccounts.LoginRawAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task A_registration_with_a_known_email_gives_the_same_answer_and_an_email()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();

        var response = await TestAccounts.RegisterRawAsync(client, account.Email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        Assert.Contains(account.Email, fixture.Factory.EmailSender.AccountExists);
        Assert.Equal(account.Id, await IdAsync(account.Email));
        var login = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task After_24_hours_the_address_is_free_and_the_old_link_is_dead()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();
        await TestAccounts.RegisterRawAsync(client, email);
        var oldId = await IdAsync(email);
        var oldLink = LinkFor(email);
        await fixture.ExecuteAsync(
            "UPDATE Users SET CreatedAt = CreatedAt - INTERVAL '25 hours' WHERE Id = @Id", ("Id", oldId));

        var response = await TestAccounts.RegisterRawAsync(client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(oldId, await IdAsync(email));
        var old = await TestAccounts.SetPasswordRawAsync(client, oldLink, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
        var fresh = await TestAccounts.SetPasswordRawAsync(client, LinkFor(email), TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
    }

    [Fact]
    public async Task Parallel_registrations_of_one_address_all_get_the_same_answer()
    {
        var email = TestAccounts.NewEmail();

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var client = fixture.CreateClient();
            return (await TestAccounts.RegisterRawAsync(client, email)).StatusCode;
        }));

        Assert.All(answers, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Contains(fixture.Factory.EmailSender.RegistrationLinks, s => s.Email == email);
        var count = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM Users WHERE Email = @Email", ("Email", email));
        Assert.Equal(1, count);
    }

    private string LinkFor(string email) =>
        fixture.Factory.EmailSender.RegistrationLinks.Last(s => s.Email == email).Token;

    private Task<Guid> IdAsync(string email) =>
        fixture.ScalarAsync<Guid>("SELECT Id FROM Users WHERE Email = @Email", ("Email", email));

    private Task<bool> IsConfirmedAsync(string email) =>
        fixture.ScalarAsync<bool>("SELECT IsEmailConfirmed FROM Users WHERE Email = @Email", ("Email", email));
}
