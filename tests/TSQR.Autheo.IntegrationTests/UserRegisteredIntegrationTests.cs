using System.Net;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class UserRegisteredIntegrationTests(AutheoFixture fixture)
{
    private const string FirstPassword = "dummy-Passw0rd1!";

    private AutheoWebApplicationFactory Factory => fixture.ProjectionFactory;

    private Task<long> Count(string table, Guid userId) =>
        fixture.ScalarAsync<long>($"SELECT COUNT(*) FROM {table} WHERE UserId = @Id", ("Id", userId));

    private Task<long> Accounts(Guid userId) =>
        fixture.ScalarAsync<long>("SELECT COUNT(*) FROM Users WHERE Id = @Id", ("Id", userId));

    private static async Task WaitForSettledFailuresAsync(CapturingEmailSender sender)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (sender.FailedAttempts < 1)
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The delivery never reached the sender.");
            await Task.Delay(100);
        }

        var last = -1;
        var stableSince = DateTime.UtcNow;
        while (DateTime.UtcNow - stableSince < TimeSpan.FromSeconds(3))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The failed delivery kept coming back.");
            var now = sender.FailedAttempts;
            if (now != last)
            {
                last = now;
                stableSince = DateTime.UtcNow;
            }

            await Task.Delay(100);
        }
    }

    private static string NewEmail() => TestAccounts.NewEmail();

    [Fact]
    public async Task The_event_creates_the_account_and_the_link_that_sets_the_first_password_and_signs_in()
    {
        var userId = Guid.NewGuid();
        var email = NewEmail();
        var occurredOn = DateTime.UtcNow.AddHours(-2);
        var registered = Registered(userId, email.ToUpperInvariant(), " Ada Lovelace ", occurredOn);

        await HandleAsync(Factory, registered);

        Assert.Equal(email, await fixture.ScalarAsync<string>("SELECT Email FROM Users WHERE Id = @Id", ("Id", userId)));
        Assert.False(await fixture.ScalarAsync<bool>("SELECT IsEmailConfirmed FROM Users WHERE Id = @Id", ("Id", userId)));
        Assert.Equal("Regular", await fixture.ScalarAsync<string>("SELECT RoleName FROM Users WHERE Id = @Id", ("Id", userId)));
        Assert.True(await InboxRowExistsAsync(Factory.ConnectionString, registered.EventId));
        var link = Assert.Single(Factory.EmailSender.RegistrationLinks, s => s.Email == email);
        Assert.True(Math.Abs((link.ExpiresAt - occurredOn.AddHours(24)).TotalSeconds) < 2);
        Assert.Equal(1, await Count("PasswordResetTokens", userId));

        using var client = fixture.CreateProjectionClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await TestAccounts.LoginRawAsync(client, email, FirstPassword)).StatusCode);
        (await TestAccounts.SetPasswordRawAsync(client, link.Token, FirstPassword)).EnsureSuccessStatusCode();
        Assert.True(await fixture.ScalarAsync<bool>("SELECT IsEmailConfirmed FROM Users WHERE Id = @Id", ("Id", userId)));
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginRawAsync(client, email, FirstPassword)).StatusCode);
    }

    [Fact]
    public async Task A_failing_sender_rolls_back_the_account_the_link_and_the_inbox_row_and_a_second_delivery_succeeds()
    {
        var userId = Guid.NewGuid();
        var email = NewEmail();
        var registered = Registered(userId, email);
        Factory.EmailSender.SendException = new InvalidOperationException("smtp down");
        try
        {
            await PublishAsync(Factory, registered);
            await WaitForSettledFailuresAsync(Factory.EmailSender);

            Assert.Equal(0, await Accounts(userId));
            Assert.Equal(0, await Count("PasswordResetTokens", userId));
            Assert.False(await InboxRowExistsAsync(Factory.ConnectionString, registered.EventId));
            Assert.Equal(0, await fixture.ScalarAsync<long>(
                "SELECT COUNT(*) FROM OutboxMessages WHERE Payload::text ILIKE '%' || @Id || '%'",
                ("Id", userId.ToString())));
        }
        finally
        {
            Factory.EmailSender.SendException = null;
        }

        await HandleAsync(Factory, registered);

        Assert.Equal(1, await Accounts(userId));
        Assert.Single(Factory.EmailSender.RegistrationLinks, s => s.Email == email);
        Assert.True(await InboxRowExistsAsync(Factory.ConnectionString, registered.EventId));
    }

    [Fact]
    public async Task The_same_event_twice_leaves_one_account_and_one_link()
    {
        var userId = Guid.NewGuid();
        var email = NewEmail();
        var registered = Registered(userId, email);

        await HandleAsync(Factory, registered);
        await HandleAsync(Factory, registered);

        Assert.Equal(1, await Accounts(userId));
        Assert.Equal(1, await Count("PasswordResetTokens", userId));
        Assert.Single(Factory.EmailSender.RegistrationLinks, s => s.Email == email);
    }

    [Fact]
    public async Task A_confirmed_holder_of_the_email_leaves_the_database_unchanged()
    {
        var holder = await fixture.RegisterAccountAsync();
        var userId = Guid.NewGuid();
        var before = Factory.EmailSender.RegistrationLinks.Count;

        await HandleAsync(Factory, Registered(userId, holder.Email));

        Assert.Equal(0, await Accounts(userId));
        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM Users WHERE Email = @E AND Id = @Id AND IsEmailConfirmed", ("E", holder.Email), ("Id", holder.Id)));
        Assert.Equal(before, Factory.EmailSender.RegistrationLinks.Count);
    }

    [Fact]
    public async Task An_event_older_than_24_hours_creates_no_account_and_sends_no_link()
    {
        var userId = Guid.NewGuid();
        var email = NewEmail();

        await HandleAsync(Factory, Registered(userId, email, occurredOn: DateTime.UtcNow.AddHours(-25)));

        Assert.Equal(0, await Accounts(userId));
        Assert.DoesNotContain(Factory.EmailSender.RegistrationLinks, s => s.Email == email);
    }
}
