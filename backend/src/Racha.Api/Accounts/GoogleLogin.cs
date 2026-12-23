using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Npgsql;
using Racha.Api.Data;

namespace Racha.Api.Accounts;

/// <summary>
/// O cliente OAuth do Google, da seção "Authentication:Google". Em desenvolvimento fica nos
/// segredos do usuário (dotnet user-secrets), fora do repositório; em produção, no ambiente.
/// Sem os dois valores, o login com Google fica desligado e o site mostra só o e-mail.
/// </summary>
public sealed class GoogleOptions
{
    public const string Section = "Authentication:Google";

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>
/// Acha ou cria a conta de quem entrou com o Google. A conta é a mesma do login pelo e-mail
/// quando o e-mail é o mesmo: o Google só entrega e-mails que a pessoa provou que são dela
/// (email_verified), assim como o link do e-mail prova.
/// </summary>
public sealed class GoogleLoginService(RachaDbContext db, TimeProvider time)
{
    /// <summary>A conta, ou null se o Google não confirmou o e-mail.</summary>
    public async Task<LoginResult?> SignInAsync(
        string subject, string? email, bool emailVerified, string? name, CancellationToken cancellationToken)
    {
        var normalizedEmail = LoginLinkService.NormalizeEmail(email);
        if (!emailVerified || normalizedEmail is null || string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        var bySubject = await db.Users.SingleOrDefaultAsync(u => u.GoogleSubject == subject, cancellationToken);
        if (bySubject is not null)
        {
            return new LoginResult(bySubject, Created: false);
        }

        var byEmail = await db.Users.SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);
        if (byEmail is not null)
        {
            byEmail.GoogleSubject = subject;
            byEmail.Name ??= ShortName(name);
            await db.SaveChangesAsync(cancellationToken);
            return new LoginResult(byEmail, Created: false);
        }

        var now = time.GetUtcNow();
        var user = new User
        {
            Id = Guid.CreateVersion7(now),
            Email = normalizedEmail,
            Name = ShortName(name),
            GoogleSubject = subject,
            CreatedAt = now,
            TermsAcceptedAt = now,
        };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new LoginResult(user, Created: true);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A mesma conta nasceu ao mesmo tempo por outro caminho: tenta de novo, agora achando
            db.Entry(user).State = EntityState.Detached;
            return await SignInAsync(subject, email, emailVerified, name, cancellationToken);
        }
    }

    // O nome do Google pode ser longo (nome completo): corta no limite, no último espaço antes
    // dele para não partir uma palavra. A pessoa pode mudar depois no perfil.
    internal static string? ShortName(string? name)
    {
        var trimmed = name?.Trim();
        if (trimmed is { Length: > User.NameMaxLength })
        {
            var cut = trimmed[..User.NameMaxLength];
            var lastSpace = cut.LastIndexOf(' ');
            trimmed = lastSpace > 0 ? cut[..lastSpace] : cut;
        }
        return AccountsEndpoints.NormalizeName(trimmed);
    }
}

/// <summary>O login com Google (OpenID Connect). Só funciona com o cliente configurado.</summary>
public static class GoogleLogin
{
    public const string SchemeName = "Google";
    public const string CallbackPath = "/api/auth/google/callback";
    public const string FailurePath = "/entrar?erro=google";

    public static AuthenticationBuilder AddGoogleLogin(
        this AuthenticationBuilder authentication, IConfiguration configuration, IHostEnvironment environment)
    {
        authentication.Services.AddOptions<GoogleOptions>().Bind(configuration.GetSection(GoogleOptions.Section));
        authentication.Services.AddScoped<GoogleLoginService>();

        // O cliente é lido só quando o login com Google é usado (e não no registro), para valer
        // sempre a configuração final. Sem cliente, a rota que começa o login responde 404 e o
        // esquema fica parado; os valores "desligado" só existem porque o ASP.NET exige algum.
        authentication.Services.AddOptions<OpenIdConnectOptions>(SchemeName)
            .Configure<IOptions<GoogleOptions>>((options, google) =>
            {
                var client = google.Value;
                options.ClientId = client.IsConfigured ? client.ClientId : "desligado";
                options.ClientSecret = client.IsConfigured ? client.ClientSecret : "desligado";
            });

        return authentication.AddOpenIdConnect(SchemeName, options =>
        {
            options.Authority = "https://accounts.google.com";
            options.CallbackPath = CallbackPath;

            // Fluxo de código com PKCE: o código que volta do Google só vale junto com um segredo
            // que nunca saiu da API. O state e o nonce, conferidos pelo ASP.NET, impedem que a
            // resposta de um login seja usada em outro.
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.UsePkce = true;
            // A resposta volta por GET (query), e não por um POST vindo do Google: assim os
            // cookies de controle podem ser SameSite=Lax, e a proteção contra CSRF continua valendo.
            options.ResponseMode = OpenIdConnectResponseMode.Query;
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("email");
            options.Scope.Add("profile");
            options.MapInboundClaims = false;
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = false;

            // Cookies que só existem durante a ida e volta ao Google
            var secure = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = secure;
            options.NonceCookie.SameSite = SameSiteMode.Lax;
            options.NonceCookie.SecurePolicy = secure;

            options.Events.OnRedirectToIdentityProvider = context =>
            {
                // Quem tem mais de uma conta Google escolhe qual usar
                context.ProtocolMessage.Prompt = "select_account";
                return Task.CompletedTask;
            };
            options.Events.OnTicketReceived = OpenSessionAsync;
            options.Events.OnRemoteFailure = context =>
            {
                // A pessoa cancelou no Google, ou a resposta não passou nas conferências
                context.Response.Redirect(FailurePath);
                context.HandleResponse();
                return Task.CompletedTask;
            };
        });
    }

    // O Google confirmou quem é a pessoa: abre uma sessão do Racha (o mesmo cookie do login pelo
    // e-mail) e volta para o site. O ASP.NET não guarda nada do Google além disso.
    private static async Task OpenSessionAsync(TicketReceivedContext context)
    {
        var principal = context.Principal!;
        var services = context.HttpContext.RequestServices;
        var cancellationToken = context.HttpContext.RequestAborted;

        var login = await services.GetRequiredService<GoogleLoginService>().SignInAsync(
            principal.FindFirst("sub")?.Value ?? "",
            principal.FindFirst("email")?.Value,
            string.Equals(principal.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase),
            principal.FindFirst("name")?.Value,
            cancellationToken);
        if (login is null)
        {
            context.Response.Redirect(FailurePath);
            context.HandleResponse();
            return;
        }

        var sessions = services.GetRequiredService<SessionService>();
        if (context.HttpContext.User.SessionId() is { } previous)
        {
            await sessions.RevokeAsync(previous, cancellationToken);
        }
        var (session, token) = await sessions.CreateAsync(login.User.Id, cancellationToken);
        services.GetRequiredService<SessionCookie>().Append(context.Response, token, session.ExpiresAt);
        context.Response.Redirect(login.User.Name is null ? "/perfil/nome" : "/");
        context.HandleResponse();
    }

    /// <summary>GET /api/auth/google: começa o login, mandando a pessoa para o Google.</summary>
    public static IResult Start(IOptions<GoogleOptions> google) =>
        google.Value.IsConfigured
            ? TypedResults.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [SchemeName])
            : TypedResults.NotFound();
}
