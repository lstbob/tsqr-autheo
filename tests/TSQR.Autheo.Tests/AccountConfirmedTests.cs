using System.Reflection;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class AccountConfirmedTests
{
    private const string NewPassword = "dummy-password-42";

    private sealed record ResetSetup(
        ResetPasswordHandler Handler,
        string RawToken,
        FakeCrossDomainEventBus Bus,
        FakeUnitOfWork Uow,
        FakeUserRepository Users);

    private static ResetSetup SetupReset(User user, bool validLink = true)
    {
        var users = new FakeUserRepository();
        users.Users.Add(user);
        var rawToken = PasswordResetTokenSecret.Create();
        var tokens = new FakePasswordResetTokenRepository();
        if (validLink)
            tokens.Tokens.Add(PasswordResetToken.Create(
                user.Id.Value, PasswordResetTokenSecret.Hash(rawToken), DateTime.UtcNow.AddHours(1)));
        var bus = new FakeCrossDomainEventBus();
        var uow = new FakeUnitOfWork();
        var handler = new ResetPasswordHandler(
            users, tokens, new FakeRefreshTokenRepository(), new FakePasswordHasher(), uow, bus, TimeProvider.System);
        return new ResetSetup(handler, rawToken, bus, uow, users);
    }

    private static User Registered(string email) =>
        User.Register(new UserId(Guid.NewGuid()), email, "Registered User").Value;

    private static User Confirmed(string email) =>
        User.Create(new UserId(Guid.NewGuid()), email, "password-hash", "Confirmed User", RoleName.Regular).Value;

    [Fact]
    public async Task First_password_from_the_registration_link_publishes_AccountConfirmed_with_id_email_and_name()
    {
        var user = Registered("  First.User@Example.COM ");
        var setup = SetupReset(user);

        var result = await setup.Handler.ExecuteAsync(new ResetPasswordCommand(setup.RawToken, NewPassword));

        Assert.True(result.IsSuccess);
        var published = Assert.IsType<AccountConfirmed>(Assert.Single(setup.Bus.Published));
        Assert.Equal(user.Id.Value, published.UserId);
        Assert.Equal("first.user@example.com", published.Email);
        Assert.Equal("Registered User", published.FullName);
        Assert.Equal(1, setup.Uow.SaveCount);
    }

    [Fact]
    public async Task Reset_by_an_already_confirmed_user_publishes_nothing()
    {
        var setup = SetupReset(Confirmed("confirmed@example.com"));

        var result = await setup.Handler.ExecuteAsync(new ResetPasswordCommand(setup.RawToken, NewPassword));

        Assert.True(result.IsSuccess);
        Assert.Empty(setup.Bus.Published);
        Assert.Equal(1, setup.Uow.SaveCount);
    }

    [Fact]
    public async Task Invalid_or_expired_link_publishes_nothing_and_does_not_save()
    {
        var unknown = SetupReset(Registered("unknown@example.com"), validLink: false);
        var unknownResult = await unknown.Handler.ExecuteAsync(
            new ResetPasswordCommand(unknown.RawToken, NewPassword));

        var expiredUser = Registered("expired@example.com");
        var setup = SetupReset(expiredUser, validLink: false);
        var rawToken = PasswordResetTokenSecret.Create();
        var expiredTokens = new FakePasswordResetTokenRepository();
        expiredTokens.Tokens.Add(PasswordResetToken.Create(
            expiredUser.Id.Value, PasswordResetTokenSecret.Hash(rawToken), DateTime.UtcNow.AddHours(-1)));
        var expiredBus = new FakeCrossDomainEventBus();
        var expiredUow = new FakeUnitOfWork();
        var expiredHandler = new ResetPasswordHandler(
            setup.Users, expiredTokens, new FakeRefreshTokenRepository(), new FakePasswordHasher(),
            expiredUow, expiredBus, TimeProvider.System);
        var expiredResult = await expiredHandler.ExecuteAsync(new ResetPasswordCommand(rawToken, NewPassword));

        Assert.True(unknownResult.IsFailure);
        Assert.Empty(unknown.Bus.Published);
        Assert.Equal(0, unknown.Uow.SaveCount);
        Assert.True(expiredResult.IsFailure);
        Assert.Empty(expiredBus.Published);
        Assert.Equal(0, expiredUow.SaveCount);
    }

    [Fact]
    public void Event_is_named_AccountConfirmed()
    {
        var attribute = typeof(AccountConfirmed).GetCustomAttributesData()
            .Single(a => a.AttributeType.Name == "IntegrationEventNameAttribute");

        Assert.Equal("AccountConfirmed", attribute.ConstructorArguments[0].Value);
        Assert.Equal("AccountConfirmed", typeof(AccountConfirmed).Name);
    }

    [Fact]
    public void Event_id_is_the_same_for_the_same_user_and_email()
    {
        var userId = Guid.NewGuid();

        var first = AccountConfirmed.For(userId, "same@example.com", "Ada Lovelace", DateTime.UtcNow);
        var second = AccountConfirmed.For(userId, "same@example.com", "Ada Lovelace", DateTime.UtcNow.AddDays(3));

        Assert.NotEqual(Guid.Empty, first.EventId);
        Assert.Equal(first.EventId, second.EventId);
        Assert.Equal(userId, first.UserId);
        Assert.Equal("same@example.com", first.Email);
    }

    [Fact]
    public void Event_id_differs_for_another_email_or_user()
    {
        var userId = Guid.NewGuid();
        var baseline = AccountConfirmed.For(userId, "one@example.com", "Ada Lovelace", DateTime.UtcNow);

        var otherEmail = AccountConfirmed.For(userId, "two@example.com", "Ada Lovelace", DateTime.UtcNow);
        var otherUser = AccountConfirmed.For(Guid.NewGuid(), "one@example.com", "Ada Lovelace", DateTime.UtcNow);

        Assert.NotEqual(baseline.EventId, otherEmail.EventId);
        Assert.NotEqual(baseline.EventId, otherUser.EventId);
    }

    private static PublishAccountConfirmedForExistingUsersHandler Backfill(
        IConfirmedAccountReader reader, FakeCrossDomainEventBus bus, FakeUnitOfWork uow, int batchSize) =>
        new(reader, bus, uow, TimeProvider.System,
            Options.Create(new AccountConfirmedBackfillOptions { BatchSize = batchSize }));

    [Fact]
    public async Task Backfill_publishes_one_event_per_confirmed_account_across_batches_and_commits_each_batch()
    {
        var accounts = Enumerable.Range(1, 5)
            .Select(i => new ConfirmedAccount(Guid.NewGuid(), $"user{i}@example.com", $"User {i}"))
            .ToList();
        var reader = new FakeConfirmedAccountReader(accounts);
        var bus = new FakeCrossDomainEventBus();
        var uow = new FakeUnitOfWork();

        var result = await Backfill(reader, bus, uow, 2)
            .ExecuteAsync(new PublishAccountConfirmedForExistingUsersCommand());

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Value);
        var events = bus.Published.Cast<AccountConfirmed>().ToList();
        Assert.Equal(5, events.Count);
        Assert.Equal(
            accounts.Select(a => (a.UserId, a.Email, a.FullName)).OrderBy(a => a.UserId),
            events.Select(e => (e.UserId, e.Email, e.FullName)).OrderBy(e => e.UserId));
        Assert.Equal(5, events.Select(e => e.EventId).Distinct().Count());
        Assert.Equal(3, uow.SaveCount);
        Assert.All(reader.Calls, c => Assert.Equal(2, c.Limit));
    }

    [Fact]
    public async Task Backfill_without_confirmed_accounts_publishes_nothing()
    {
        var bus = new FakeCrossDomainEventBus();
        var uow = new FakeUnitOfWork();

        var result = await Backfill(new FakeConfirmedAccountReader([]), bus, uow, 2)
            .ExecuteAsync(new PublishAccountConfirmedForExistingUsersCommand());

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
        Assert.Empty(bus.Published);
    }
}
