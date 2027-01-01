using System.Net;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class InternalUserRolesKeyOrderIntegrationTests(AutheoFixture fixture)
{
    [Theory]
    [InlineData("?page=abc")]
    [InlineData("?pageSize=99999999999")]
    public async Task A_malformed_query_without_a_key_is_answered_403(string query)
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync("/internal/users/roles" + query);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
