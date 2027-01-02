using System.Net.Mail;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;
using TSQR.Autheo.Infrastructure.Options;
using TSQR.Autheo.Infrastructure.Services;
using TSQR.Autheo.WebApi.Messaging;
using TSQR.Autheo.WebApi.RateLimiting;
using TSQR.Autheo.WebApi.Security;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Common.Messaging;
using TSQR.Common.Messaging.RabbitMq;
using TSQR.Common.WebApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptionsWithValidateOnStart<JwtOptions, JwtOptionsValidator>()
    .BindConfiguration(JwtOptions.SectionName)
    .PostConfigure<IHostEnvironment>((options, environment) =>
        options.AllowSymmetricKey = environment.IsDevelopment());

builder.AddTsqrApiDefaults(options =>
{
    options.ServiceName = "tsqr-autheo";
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // The API is only exposed through the gateway on the private Docker network.
    // Trust its forwarded headers so per-IP limits use the real client address.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddOptionsWithValidateOnStart<RateLimitingOptions, RateLimitingOptionsValidator>()
    .BindConfiguration(RateLimitingOptions.SectionName);
builder.Services.AddRateLimiter(_ => { });
builder.Services.AddOptions<RateLimiterOptions>()
    .Configure<IOptions<RateLimitingOptions>>((options, limits) =>
        AuthRateLimitPolicies.Configure(options, limits.Value));

builder.Services.AddOptions<ServiceCredentialOptions>()
    .BindConfiguration(ServiceCredentialOptions.SectionName);
builder.Services.AddSingleton<GatewayCallerAuthenticator>();
builder.Services.AddOptions<InternalApiOptions>()
    .BindConfiguration(InternalApiOptions.SectionName);
builder.Services.AddSingleton<InternalCallerAuthenticator>();
builder.Services.AddSingleton<InternalApiKeyFilter>();

builder.Services.AddOptionsWithValidateOnStart<IdentityServiceOptions>()
    .BindConfiguration(IdentityServiceOptions.SectionName)
    .Validate(
        options => !options.UseRoleGrants || IsHttpUrl(options.BaseUrl),
        "Identity:BaseUrl must be an absolute HTTP or HTTPS URL when Identity:UseRoleGrants is true.");
if (builder.Configuration.GetValue<bool>(
        $"{IdentityServiceOptions.SectionName}:{nameof(IdentityServiceOptions.UseRoleGrants)}"))
{
    builder.Services.AddHttpClient<IRoleGrantSource, IdentityRoleGrantSource>((sp, client) =>
    {
        client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<IdentityServiceOptions>>().Value.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(3);
    });
}
else
{
    builder.Services.AddSingleton<IRoleGrantSource, StaticRoleGrantSource>();
}

builder.Services.AddOptionsWithValidateOnStart<AccountLockoutOptions>()
    .BindConfiguration(AccountLockoutOptions.SectionName)
    .Validate(
        options => options.MaxFailedAttempts >= 1,
        "AccountLockout:MaxFailedAttempts must be at least 1.")
    .Validate(
        options => options.FailureWindow > TimeSpan.Zero,
        "AccountLockout:FailureWindow must be greater than zero.")
    .Validate(
        options => options.LockoutDuration > TimeSpan.Zero,
        "AccountLockout:LockoutDuration must be greater than zero.");
builder.Services.AddAutheoApplication();

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.Replace(ServiceDescriptor.Singleton<ILoginAttemptTracker>(sp =>
    new DapperLoginAttemptTracker(
        connectionString,
        sp.GetRequiredService<IOptions<AccountLockoutOptions>>().Value,
        sp.GetRequiredService<TimeProvider>())));
builder.Services.AddScoped<ISqlUnitOfWork>(_ => new DapperUnitOfWork(connectionString));
builder.Services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ISqlUnitOfWork>());
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<CommunityMembershipStore>();
builder.Services.AddScoped<ICommunityResolver>(sp => sp.GetRequiredService<CommunityMembershipStore>());
builder.Services.AddScoped<ICommunityMembershipProjection>(sp => sp.GetRequiredService<CommunityMembershipStore>());
builder.Services.AddScoped<IInboxStore, DapperInboxStore>();
builder.Services.AddScoped<IOutboxStore, DapperOutboxStore>();
builder.Services.AddScoped<ICrossDomainEventBus, OutboxCrossDomainEventBus>();
builder.Services.AddScoped<IConfirmedAccountReader, ConfirmedAccountReader>();
builder.Services.AddScoped<IUserRoleReader, UserRoleReader>();
builder.Services.AddOptionsWithValidateOnStart<AccountConfirmedBackfillOptions>()
    .BindConfiguration(AccountConfirmedBackfillOptions.SectionName)
    .Validate(
        options => options.BatchSize >= 1,
        "AccountConfirmedBackfill:BatchSize must be at least 1.");
if (bool.TryParse(builder.Configuration[$"{AccountConfirmedBackfillOptions.SectionName}:Enabled"], out var backfillEnabled) && backfillEnabled)
    builder.Services.AddHostedService<AccountConfirmedBackfillService>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();

if (!string.IsNullOrWhiteSpace(builder.Configuration["RabbitMq:Host"]))
{
    builder.Services.AddTsqrIntegrationEventConsumer(builder.Configuration);
    builder.Services.AddIntegrationEventHandler<MemberJoinedCommunity, MemberJoinedCommunityHandler>();
    builder.Services.AddIntegrationEventHandler<MemberLeftCommunity, MemberLeftCommunityHandler>();
    builder.Services.AddIntegrationEventHandler<UserEmailChanged, UserEmailChangedHandler>();
    builder.Services.AddIntegrationEventHandler<UserNameChanged, UserNameChangedHandler>();
    builder.Services.AddIntegrationEventHandler<UserRegistered, UserRegisteredHandler>();
    builder.Services.AddScoped<IInboxUnitOfWork, SqlInboxUnitOfWork>();
    builder.Services.AddTsqrRabbitMqTransport(builder.Configuration);
    builder.Services.MakeConsumerStartResilient();
    builder.Services.AddHostedService<OutboxPublisherService>();
}

builder.Services.AddOptionsWithValidateOnStart<EmailOptions>()
    .BindConfiguration(EmailOptions.SectionName)
    .Validate(
        options => string.IsNullOrWhiteSpace(options.PasswordResetUrl) || IsHttpUrl(options.PasswordResetUrl),
        "Email:PasswordResetUrl must be an absolute HTTP or HTTPS URL.")
    .Validate(
        options => string.IsNullOrWhiteSpace(options.SmtpHost) || options.SmtpPort is >= 1 and <= 65535,
        "Email:SmtpPort must be between 1 and 65535 when Email:SmtpHost is set.")
    .Validate(
        options => string.IsNullOrWhiteSpace(options.SmtpHost) || MailAddress.TryCreate(options.FromAddress, out _),
        "Email:FromAddress must be a valid email address when Email:SmtpHost is set.")
    .Validate<IHostEnvironment>(
        (options, environment) => !options.LogResetToken || !environment.IsProduction(),
        "Email:LogResetToken must be false in Production.");
if (!string.IsNullOrWhiteSpace(
        builder.Configuration[$"{EmailOptions.SectionName}:{nameof(EmailOptions.SmtpHost)}"]))
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
else
    builder.Services.AddScoped<IEmailSender, LoggingEmailSender>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseTsqrApiDefaults();
app.Run();

static bool IsHttpUrl(string? value) =>
    Uri.TryCreate(value, UriKind.Absolute, out var uri)
    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

public partial class Program;
