using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class RegistrationIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task Registration_stores_a_regular_user_with_a_hashed_password()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(email, TestAccounts.Password, "Integration User"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var role = await fixture.ScalarAsync<string>(
            "SELECT RoleName FROM Users WHERE Email = @Email", ("Email", email));
        var hash = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Email = @Email", ("Email", email));
        Assert.Equal("Regular", role);
        Assert.False(string.IsNullOrWhiteSpace(hash));
        Assert.NotEqual(TestAccounts.Password, hash);
        Assert.DoesNotContain(TestAccounts.Password, hash);
    }

    [Fact]
    public async Task A_second_registration_with_the_same_email_returns_400()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);

        var response = await client.PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(account.Email, TestAccounts.Password, "Other User"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var count = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM Users WHERE Email = @Email", ("Email", account.Email));
        Assert.Equal(1, count);
    }
}
