using System.Net;
using System.Text.Json;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class InternalUserRolesIntegrationTests(AutheoFixture fixture)
{
    private const string Path = "/internal/users/roles";

    private async Task<Guid> SeedAsync(string role, string? email = null, string fullName = "Seeded Person")
    {
        var id = Guid.NewGuid();
        await fixture.ExecuteAsync(
            """
            INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
            VALUES (@Id, @Email, 'x', @Name, @Role, TRUE, TRUE, now(), now(), NULL)
            """,
            ("Id", id),
            ("Email", email ?? TestAccounts.NewEmail()),
            ("Name", fullName),
            ("Role", role));
        return id;
    }

    private HttpClient Client(string? key = AutheoWebApplicationFactory.InternalApiKey)
    {
        var client = fixture.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Internal-Api-Key", key);
        return client;
    }

    private static async Task<(long Total, List<(string Sub, string Role)> Items)> ReadPageAsync(
        HttpClient client, int page, int pageSize)
    {
        using var response = await client.GetAsync($"{Path}?page={page}&pageSize={pageSize}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = doc.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("sub").GetString()!, i.GetProperty("role").GetString()!)).ToList();
        return (doc.RootElement.GetProperty("totalCount").GetInt64(), items);
    }

    private static async Task<List<(string Sub, string Role)>> ReadAllAsync(HttpClient client, int pageSize = 500)
    {
        var all = new List<(string, string)>();
        for (var page = 1; ; page++)
        {
            var (_, items) = await ReadPageAsync(client, page, pageSize);
            if (items.Count == 0)
                return all;
            all.AddRange(items);
        }
    }

    [Fact]
    public async Task The_listing_returns_the_users_whose_role_is_not_Regular()
    {
        var admin = await SeedAsync("Admin");
        var repairman = await SeedAsync("Repairman");
        var coordinator = await SeedAsync("LocationCoordinator");
        var regular = await SeedAsync("Regular");
        using var client = Client();

        using var response = await client.GetAsync(Path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var all = await ReadAllAsync(client);

        Assert.Contains((admin.ToString(), "Admin"), all);
        Assert.Contains((repairman.ToString(), "Repairman"), all);
        Assert.Contains((coordinator.ToString(), "LocationCoordinator"), all);
        Assert.DoesNotContain(all, i => i.Sub == regular.ToString());
        Assert.DoesNotContain(all, i => i.Role == "Regular");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key")]
    [InlineData(AutheoWebApplicationFactory.GatewayCredential)]
    public async Task A_call_without_a_valid_key_is_rejected(string? key)
    {
        var admin = await SeedAsync("Admin");
        var repairman = await SeedAsync("Repairman");
        using var client = Client(key);

        using var response = await client.GetAsync(Path);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(admin.ToString(), body);
        Assert.DoesNotContain(repairman.ToString(), body);
        Assert.DoesNotContain("\"items\"", body);
        Assert.DoesNotContain("\"sub\"", body);
    }

    [Fact]
    public async Task The_gateway_service_credential_header_alone_is_rejected()
    {
        using var client = fixture.CreateClient();
        client.DefaultRequestHeaders.Add("X-Service-Credential", AutheoWebApplicationFactory.GatewayCredential);

        using var response = await client.GetAsync(Path);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Each_item_has_only_the_sub_and_the_role_name()
    {
        var email = $"root-{Guid.NewGuid():N}@example.org";
        var name = $"Root Admin {Guid.NewGuid():N}";
        var id = await SeedAsync("Admin", email, name);
        using var client = Client();

        var raw = new List<string>();
        for (var page = 1; ; page++)
        {
            using var response = await client.GetAsync($"{Path}?page={page}&pageSize=500");
            var body = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var items = doc.RootElement.GetProperty("items").EnumerateArray().ToList();
            if (items.Count == 0)
                break;
            foreach (var item in items)
                Assert.Equal(["role", "sub"],
                    item.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
            raw.Add(body);
        }

        Assert.Contains(raw, b => b.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(raw, b => b.Contains(email) || b.Contains(name));
    }

    [Fact]
    public async Task The_pages_cover_all_users_without_overlap()
    {
        var seeded = new List<Guid>();
        for (var i = 0; i < 5; i++)
            seeded.Add(await SeedAsync(i % 2 == 0 ? "Repairman" : "Admin"));
        using var client = Client();

        var collected = new List<string>();
        var totals = new HashSet<long>();
        var page = 1;
        while (true)
        {
            var (total, items) = await ReadPageAsync(client, page, 2);
            totals.Add(total);
            if (items.Count == 0)
                break;
            Assert.True(items.Count <= 2);
            collected.AddRange(items.Select(i => i.Sub));
            page++;
        }

        foreach (var id in seeded)
            Assert.Single(collected, s => s == id.ToString());
        Assert.Equal(collected.Count, collected.Distinct().Count());
        Assert.Equal(collected.OrderBy(s => s, StringComparer.Ordinal).ToList(), collected);
        var single = Assert.Single(totals);
        Assert.Equal(collected.Count, single);
        var (_, beyond) = await ReadPageAsync(client, page + 5, 2);
        Assert.Empty(beyond);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 501)]
    public async Task An_invalid_page_request_is_refused(int page, int pageSize)
    {
        using var client = Client();

        using var response = await client.GetAsync($"{Path}?page={page}&pageSize={pageSize}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
