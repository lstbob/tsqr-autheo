using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAutheoApplication(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher>(_ => new Pbkdf2PasswordHasher());
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ILoginAttemptTracker>(sp => new InMemoryLoginAttemptTracker(
            sp.GetRequiredService<IOptions<AccountLockoutOptions>>().Value,
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IJwksService, JwksService>();

        services.AddScoped<AccountEmails>();
        services.AddScoped<IInteractor<RegisterCommand, Result>, RegisterHandler>();
        services.AddScoped<IInteractor<LoginCommand, Result<AuthTokenResponse>>, LoginHandler>();
        services.AddScoped<IInteractor<RefreshCommand, Result<AuthTokenResponse>>, RefreshHandler>();
        services.AddScoped<IInteractor<RevokeCommand, Result>, RevokeHandler>();
        services.AddScoped<IInteractor<ChangePasswordCommand, Result>, ChangePasswordHandler>();
        services.AddScoped<IInteractor<ChangeEmailCommand, Result>, ChangeEmailHandler>();
        services.AddScoped<IInteractor<MeQuery, Result<UserInfo>>, MeHandler>();
        services.AddScoped<IInteractor<ForgotPasswordCommand, Result>, ForgotPasswordHandler>();
        services.AddScoped<IInteractor<ResetPasswordCommand, Result>, ResetPasswordHandler>();
        services.AddScoped<IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>, PublishAccountConfirmedForExistingUsersHandler>();
        return services;
    }
}