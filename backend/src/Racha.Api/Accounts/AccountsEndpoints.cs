using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Racha.Api.Data;
using Racha.Api.Email;
using Racha.Api.Groups;
using Racha.Api.Security;

namespace Racha.Api.Accounts;

/// <summary>As rotas do login (/api/auth) e da própria conta (/api/me).</summary>
public static class AccountsEndpoints
{
    public const string LinkRateLimit = "login-link";
    public const string VerifyRateLimit = "login-verify";
    public const string InviteRateLimit = "invite";

    private const string InvalidEmail =
        "Confere o e-mail: ele precisa de um @ e de um domínio, como voce@exemplo.com.";

    private const string TooManyLinks =
        "Você já pediu vários links. Espere uns minutos e tente de novo.";

    private const string TooManyLinksToday = "Já saíram muitos links desta rede hoje. Tente de novo amanhã";

    private const string InvalidLink =
        "Esse link não vale mais: ele expira em 15 minutos e só funciona uma vez. Peça um novo.";

    // A mesma resposta para código errado, vencido, já usado ou sem pedido: ela não revela se
    // alguém pediu login para aquele e-mail
    private const string InvalidCode =
        "Esse código não confere ou já venceu. Confira o e-mail mais recente ou peça um novo.";

    private const string CodeBlocked =
        "Muitas tentativas com código hoje. Entre pelo link do e-mail ou tente de novo amanhã.";

    private const string InvalidName = "O nome precisa ter de 1 a 60 caracteres.";

    private const string ReauthenticateToDelete = "Por segurança, entre de novo antes de excluir a conta.";

    public static RouteGroupBuilder MapAccounts(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("auth");
        auth.MapGet("/providers", (IOptions<GoogleOptions> google) => TypedResults.Ok(new ProvidersResponse(google.Value.IsConfigured)));
        auth.MapGet("/google", GoogleLogin.Start);
        auth.MapPost("/email/link", RequestLinkAsync).RequireRateLimiting(LinkRateLimit);
        auth.MapPost("/email/verify", VerifyLinkAsync).RequireRateLimiting(VerifyRateLimit);
        auth.MapPost("/email/code", VerifyCodeAsync).RequireRateLimiting(VerifyRateLimit);
        auth.MapPost("/logout", LogoutAsync);
        auth.MapPost("/logout-all", LogoutAllAsync).RequireAuthorization();

        var me = api.MapGroup("/me").WithTags("me").RequireAuthorization();
        me.MapGet("/", GetMeAsync);
        me.MapPatch("/", UpdateMeAsync);
        me.MapDelete("/", DeleteMeAsync);
        me.MapGet("/deletion", PreviewDeletionAsync);
        me.MapGet("/export", ExportAsync);
        return api;
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> RequestLinkAsync(
        LinkRequest request, HttpContext context, LoginLinkService links, LoginEmailQuota quota, IOptions<GoogleOptions> google, CancellationToken cancellationToken)
    {
        var email = LoginLinkService.NormalizeEmail(request.Email);
        if (email is null)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidEmail);
        }
        if (!quota.TryUse(context))
        {
            return Error(StatusCodes.Status429TooManyRequests, OrGoogle(TooManyLinksToday, google.Value.IsConfigured));
        }
        try
        {
            var result = await links.RequestAsync(email, cancellationToken);
            return result == LinkRequestResult.Sent
                ? TypedResults.NoContent()
                : Error(StatusCodes.Status429TooManyRequests, TooManyLinks);
        }
        catch (EmailUnavailableException unavailable)
        {
            return Error(StatusCodes.Status503ServiceUnavailable, EmailFailureMessage(unavailable.Reason, google.Value.IsConfigured));
        }
    }

    /// <summary>
    /// O que a pessoa lê quando o link não sai (decisão de 05/12/2026). A cota do dia do Resend
    /// volta à meia-noite UTC, 21h em Brasília; o Google, quando existe, é a saída na hora.
    /// </summary>
    internal static string EmailFailureMessage(EmailFailure reason, bool google)
    {
        if (reason == EmailFailure.Off)
        {
            return google ? "O envio de e-mail não está disponível. Entre com o Google." : "O envio de e-mail não está disponível.";
        }
        var message = reason switch
        {
            EmailFailure.DailyLimit => "Não deu para mandar o link agora. Tente de novo depois das 21h",
            EmailFailure.MonthlyLimit => "Não deu para mandar o link agora. Tente de novo mais tarde",
            _ => "Não deu para mandar o link agora. Tente de novo daqui a pouco",
        };
        return OrGoogle(message, google);
    }

    private static string OrGoogle(string message, bool google) => google ? $"{message} ou entre com o Google." : $"{message}.";

    private static async Task<Results<Ok<LoginResponse>, JsonHttpResult<ErrorResponse>>> VerifyLinkAsync(
        VerifyRequest request,
        HttpContext context,
        LoginLinkService links,
        SessionService sessions,
        SessionCookie cookie,
        CancellationToken cancellationToken)
    {
        var login = await links.ConsumeAsync(request.Token, cancellationToken);
        if (login is null)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidLink);
        }
        return await OpenSessionAsync(login, context, sessions, cookie, cancellationToken);
    }

    private static async Task<Results<Ok<LoginResponse>, JsonHttpResult<ErrorResponse>>> VerifyCodeAsync(
        CodeRequest request,
        HttpContext context,
        LoginLinkService links,
        SessionService sessions,
        SessionCookie cookie,
        CancellationToken cancellationToken)
    {
        var email = LoginLinkService.NormalizeEmail(request.Email);
        if (email is null)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidEmail);
        }
        var result = await links.ConsumeCodeAsync(email, request.Code, cancellationToken);
        return result switch
        {
            { Outcome: CodeOutcome.LoggedIn, Login: { } login } => await OpenSessionAsync(login, context, sessions, cookie, cancellationToken),
            { Outcome: CodeOutcome.BlockedForToday } => Error(StatusCodes.Status429TooManyRequests, CodeBlocked),
            _ => Error(StatusCodes.Status400BadRequest, InvalidCode),
        };
    }

    private static async Task<Results<Ok<LoginResponse>, JsonHttpResult<ErrorResponse>>> OpenSessionAsync(
        LoginResult login, HttpContext context, SessionService sessions, SessionCookie cookie, CancellationToken cancellationToken)
    {
        // Um login novo sempre troca a sessão: a anterior deste aparelho, se houver, deixa de valer
        if (context.User.SessionId() is { } previous)
        {
            await sessions.RevokeAsync(previous, cancellationToken);
        }
        var (session, token) = await sessions.CreateAsync(login.User.Id, cancellationToken);
        cookie.Append(context.Response, token, session.ExpiresAt);
        return TypedResults.Ok(new LoginResponse(UserResponse.From(login.User), login.Created));
    }

    private static async Task<NoContent> LogoutAsync(
        HttpContext context, SessionService sessions, SessionCookie cookie, CancellationToken cancellationToken)
    {
        if (context.User.SessionId() is { } current)
        {
            await sessions.RevokeAsync(current, cancellationToken);
        }
        cookie.Delete(context.Response);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> LogoutAllAsync(
        HttpContext context, SessionService sessions, SessionCookie cookie, CancellationToken cancellationToken)
    {
        await sessions.RevokeAllAsync(context.User.UserId(), cancellationToken);
        cookie.Delete(context.Response);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<UserResponse>, UnauthorizedHttpResult>> GetMeAsync(
        ClaimsPrincipal principal, RachaDbContext db, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        return user is null ? TypedResults.Unauthorized() : TypedResults.Ok(UserResponse.From(user));
    }

    private static async Task<Results<Ok<UserResponse>, JsonHttpResult<ErrorResponse>, UnauthorizedHttpResult>> UpdateMeAsync(
        UpdateMeRequest request, ClaimsPrincipal principal, RachaDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var name = NormalizeName(request.Name);
        if (name is null)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidName);
        }
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }
        user.Name = name;
        // A tela do nome repete a frase dos 18 anos e dos termos: quem tem conta de antes dela
        // confirma aqui
        user.TermsAcceptedAt ??= time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(UserResponse.From(user));
    }

    // O que acontece em cada racha se a pessoa excluir a conta, e se ela precisa entrar de novo antes
    private static async Task<Results<Ok<DeletionPreview>, UnauthorizedHttpResult>> PreviewDeletionAsync(
        ClaimsPrincipal principal, RachaDbContext db, AccountDeletionService deletion, CancellationToken cancellationToken)
    {
        var (user, session) = await CurrentAsync(principal, db, cancellationToken);
        if (user is null || session is null)
        {
            return TypedResults.Unauthorized();
        }
        return TypedResults.Ok(await deletion.PreviewAsync(user, session.CreatedAt, cancellationToken));
    }

    private static async Task<Results<NoContent, JsonHttpResult<ReauthResponse>, UnauthorizedHttpResult>> DeleteMeAsync(
        HttpContext context,
        ClaimsPrincipal principal,
        RachaDbContext db,
        AccountDeletionService deletion,
        SessionCookie cookie,
        CancellationToken cancellationToken)
    {
        var (user, session) = await CurrentAsync(principal, db, cancellationToken);
        if (user is null || session is null)
        {
            return TypedResults.Unauthorized();
        }
        if (await deletion.DeleteAsync(user, session.CreatedAt, cancellationToken) == DeletionOutcome.Reauthenticate)
        {
            return TypedResults.Json(new ReauthResponse(ReauthenticateToDelete, Reauth: true), statusCode: StatusCodes.Status403Forbidden);
        }
        cookie.Delete(context.Response);
        return TypedResults.NoContent();
    }

    // O arquivo vai direto para o download; no-store para nenhum cache guardar uma cópia
    private static async Task<Results<FileContentHttpResult, UnauthorizedHttpResult>> ExportAsync(
        HttpContext context, ClaimsPrincipal principal, RachaDbContext db, AccountExportService export, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }
        var data = await export.BuildAsync(user, principal.SessionId(), cancellationToken);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.File(
            JsonSerializer.SerializeToUtf8Bytes(data, AccountExportService.Json), "application/json; charset=utf-8", export.FileName());
    }

    private static async Task<(User? User, Session? Session)> CurrentAsync(
        ClaimsPrincipal principal, RachaDbContext db, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        var session = principal.SessionId() is { } sessionId
            ? await db.Sessions.AsNoTracking().SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken)
            : null;
        return (user, session);
    }

    /// <summary>O nome sem espaços nas pontas, de 1 a 60 caracteres e sem caracteres de controle.</summary>
    internal static string? NormalizeName(string? name) => MemberNames.Normalize(name, User.NameMaxLength);

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);
}

public sealed record LinkRequest(string? Email);

public sealed record VerifyRequest(string? Token);

public sealed record CodeRequest(string? Email, string? Code);

public sealed record UpdateMeRequest(string? Name);

/// <summary>Quais formas de entrar estão disponíveis (o Google, só com o cliente configurado).</summary>
public sealed record ProvidersResponse(bool Google);

public sealed record UserResponse(Guid Id, string Email, string? Name)
{
    public static UserResponse From(User user) => new(user.Id, user.Email, user.Name);
}

/// <summary>A conta que entrou e se ela acabou de ser criada (aí o site pede o nome).</summary>
public sealed record LoginResponse(UserResponse User, bool Created);

/// <summary>
/// Trocar a chave Pix e excluir a conta pedem um login recente: o site manda a pessoa entrar de
/// novo (<see cref="SessionService.RecentLogin"/>).
/// </summary>
public sealed record ReauthResponse(string Error, bool Reauth);
