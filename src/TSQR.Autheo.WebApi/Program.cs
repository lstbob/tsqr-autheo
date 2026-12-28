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

var jwtSection = builder.Configuration.GetSection("Jwt");
builder.Services.Configure<JwtOptions>(jwtSection);
builder.Services.AddOptions<JwtOptions>().ValidateOnStart();
builder.Services.AddOptions<JwtOptions>()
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
builder.Services.AddOptions<RateLimitingOptions>()
    .Bind(builder.Configuration.GetSection(RateLimitingOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();
builder.Services.AddRateLimiter(_ => { });
builder.Services.AddOptions<RateLimiterOptions>()
    .Configure<IOptions<RateLimitingOptions>>((options, limits) =>
        AuthRateLimitPolicies.Configure(options, limits.Value));

builder.Services.AddOptions<ServiceCredentialOptions>()
    .Bind(builder.Configuration.GetSection(ServiceCredentialOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<ServiceCredentialOptions>, ServiceCredentialOptionsValidator>();
builder.Services.AddSingleton<ServiceCallerAuthenticator>();

builder.Services.Configure<IdentityServiceOptions>(
    builder.Configuration.GetSection(IdentityServiceOptions.SectionName));
if (builder.Configuration.GetValue<bool>("Identity:UseRoleGrants"))
{
    builder.Services.AddHttpClient<IRoleGrantSource, IdentityRoleGrantSource>(client =>
    {
        var baseUrl = builder.Configuration["Identity:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(baseUrl))
            client.BaseAddress = new Uri(baseUrl);

        client.Timeout = TimeSpan.FromSeconds(3);
    });
}
else
{
    builder.Services.AddSingleton<IRoleGrantSource, StaticRoleGrantSource>();
}

builder.Services.AddOptions<AccountLockoutOptions>()
    .Bind(builder.Configuration.GetSection(AccountLockoutOptions.SectionName));
builder.Services.AddAutheoApplication();

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.Replace(ServiceDescriptor.Singleton<ILoginAttemptTracker>(sp =>
    new DapperLoginAttemptTracker(
        connectionString,
        sp.GetRequiredService<AccountLockoutOptions>(),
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
builder.Services.Configure<AccountConfirmedBackfillOptions>(
    builder.Configuration.GetSection(AccountConfirmedBackfillOptions.SectionName));
if (bool.TryParse(builder.Configuration[$"{AccountConfirmedBackfillOptions.SectionName}:Enabled"], out var backfillEnabled) && backfillEnabled)
    builder.Services.AddHostedService<AccountConfirmedBackfillService>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();

if (!string.IsNullOrWhiteSpace(builder.Configuration["RabbitMq:Host"]))
{
    builder.Services.AddTsqrIntegrationEventConsumer(builder.Configuration);
    builder.Services.AddIntegrationEventHandler<MemberJoinedCommunity, MemberJoinedCommunityHandler>();
    builder.Services.AddIntegrationEventHandler<MemberLeftCommunity, MemberLeftCommunityHandler>();
    builder.Services.AddScoped<IInboxUnitOfWork, SqlInboxUnitOfWork>();
    builder.Services.AddTsqrRabbitMqTransport(builder.Configuration);
    builder.Services.MakeConsumerStartResilient();
    builder.Services.AddHostedService<OutboxPublisherService>();
}

var emailOptions = builder.Configuration.GetSection("Email").Get<EmailOptions>() ?? new EmailOptions();
builder.Services.AddSingleton(emailOptions);
if (!string.IsNullOrWhiteSpace(emailOptions.SmtpHost))
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
else
    builder.Services.AddScoped<IEmailSender, LoggingEmailSender>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseTsqrApiDefaults();
app.Run();

public partial class Program;
