using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Racha.Api.Security;

namespace Racha.Api.Accounts;

/// <summary>Registra o login, as sessões e os limites de tentativas.</summary>
public static class AccountsSetup
{
    public static IServiceCollection AddAccounts(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<AccountsOptions>()
            .Bind(configuration.GetSection(AccountsOptions.Section))
            .Validate(
                o => o.PublicUrl is { IsAbsoluteUri: true } url && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp),
                "Falta o endereço do site: defina Accounts__PublicUrl (ex.: https://racha.dev).")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SessionCookie>();
        services.AddScoped<SessionService>();
        services.AddScoped<LoginLinkService>();
        services.AddSingleton<LoginCodes>();

        // O link no terminal existe só no desenvolvimento. Em produção, até o serviço de e-mail
        // ser escolhido, pedir um link responde que o envio está indisponível.
        if (environment.IsDevelopment())
        {
            services.AddSingleton<ILoginEmailSender, DevelopmentLoginEmailSender>();
        }
        else
        {
            services.AddSingleton<ILoginEmailSender, UnavailableLoginEmailSender>();
        }

        services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, null)
            .AddGoogleLogin(configuration, environment);
        services.AddAuthorization();

        services.AddSingleton<ExpiredRecordsCleanup>();
        services.AddHostedService(provider => provider.GetRequiredService<ExpiredRecordsCleanup>());

        // Limite por IP para pedir links e para usá-los. O limite por e-mail fica no
        // LoginLinkService, porque depende do que está no banco.
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (rejected, cancellationToken) =>
                new ValueTask(rejected.HttpContext.Response.WriteAsJsonAsync(
                    new ErrorResponse("Muitas tentativas seguidas. Espere uns minutos e tente de novo."),
                    cancellationToken));
            limiter.AddPolicy(AccountsEndpoints.LinkRateLimit, context => PerIp(context, o => o.LinkRequestsPerIp));
            limiter.AddPolicy(AccountsEndpoints.VerifyRateLimit, context => PerIp(context, o => o.VerifyRequestsPerIp));
            limiter.AddPolicy(AccountsEndpoints.InviteRateLimit, context => PerIp(context, o => o.InviteRequestsPerIp));
        });

        return services;
    }

    private static RateLimitPartition<string> PerIp(HttpContext context, Func<AccountsOptions, int> permits)
    {
        var settings = context.RequestServices.GetRequiredService<IOptions<AccountsOptions>>().Value;
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits(settings),
            Window = settings.IpWindow,
            QueueLimit = 0,
        });
    }
}
