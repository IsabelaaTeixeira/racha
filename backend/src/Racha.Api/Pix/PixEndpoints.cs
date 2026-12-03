using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Data;
using Racha.Api.Groups;
using Racha.Api.Security;

namespace Racha.Api.Pix;

/// <summary>
/// As rotas das chaves Pix: a própria (/api/me/pix) e a de quem não tem conta
/// (/api/groups/{id}/members/{pessoa}/pix). A resposta traz a chave sempre mascarada.
/// </summary>
public static class PixEndpoints
{
    private const string GroupNotFound = "Esse racha não existe ou você não está nele.";
    private const string MemberNotFound = "Essa pessoa não está no racha.";
    private const string Reauthenticate = "Por segurança, entre de novo antes de trocar a chave Pix.";
    private const string NotAdmin = "Só quem administra o racha informa a chave Pix de quem não tem conta.";
    private const string HasAccount = "Essa pessoa tem conta: ela mesma cadastra a chave Pix, no perfil.";
    private const string NotAuthorized = "Confirme que a pessoa te passou esta chave para receber.";

    private static readonly Dictionary<string, string> InvalidKey = new()
    {
        [PixKeyTypes.Cpf] = "Esse CPF não é válido. Confira os números.",
        [PixKeyTypes.Phone] = "Esse celular não é válido. Use o DDD e o número, como (11) 98765-4321.",
        [PixKeyTypes.Email] = "Esse e-mail não é válido.",
        [PixKeyTypes.Random] = "A chave aleatória tem 32 letras e números, separados por traços. Confira se ela veio inteira.",
    };

    private const string ChooseType = "Escolha o tipo da chave Pix.";

    public static RouteGroupBuilder MapPix(this RouteGroupBuilder api)
    {
        var me = api.MapGroup("/me/pix").WithTags("pix").RequireAuthorization();
        me.MapGet("/", GetOwnAsync);
        me.MapPut("/", SetOwnAsync);
        me.MapDelete("/", RemoveOwnAsync);
        var member = api.MapGroup("/groups/{groupId:guid}/members/{memberId:guid}/pix").WithTags("pix").RequireAuthorization();
        member.MapGet("/", GetInformedAsync);
        member.MapPut("/", SetInformedAsync);
        member.MapDelete("/", RemoveInformedAsync);
        return api;
    }

    private static async Task<Results<Ok<PixKeyResponse>, NoContent, UnauthorizedHttpResult>> GetOwnAsync(
        ClaimsPrincipal principal, RachaDbContext db, PixService service, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }
        return service.OwnKey(user) is { } key ? TypedResults.Ok(PixKeyResponse.From(key)) : TypedResults.NoContent();
    }

    private static async Task<Results<Ok<PixKeyResponse>, JsonHttpResult<ReauthResponse>, JsonHttpResult<ErrorResponse>, UnauthorizedHttpResult>> SetOwnAsync(
        PixKeyRequest request, ClaimsPrincipal principal, RachaDbContext db, PixService service, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        var session = principal.SessionId() is { } sessionId
            ? await db.Sessions.AsNoTracking().SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken)
            : null;
        if (user is null || session is null)
        {
            return TypedResults.Unauthorized();
        }
        var (outcome, key) = await service.SetOwnAsync(user, session.CreatedAt, request.Type, request.Value, cancellationToken);
        return outcome switch
        {
            PixOutcome.Done => TypedResults.Ok(PixKeyResponse.From(key!)),
            PixOutcome.Reauthenticate => TypedResults.Json(new ReauthResponse(Reauthenticate, Reauth: true), statusCode: StatusCodes.Status403Forbidden),
            _ => Error(StatusCodes.Status400BadRequest, InvalidMessage(request.Type)),
        };
    }

    // Apagar a própria chave não pede login recente: sem chave, ninguém recebe Pix no lugar de ninguém
    private static async Task<Results<NoContent, UnauthorizedHttpResult>> RemoveOwnAsync(
        ClaimsPrincipal principal, RachaDbContext db, PixService service, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }
        await service.RemoveOwnAsync(user, cancellationToken);
        return TypedResults.NoContent();
    }

    // A chave informada de uma pessoa sem conta, para quem administra conferir ou trocar
    private static async Task<Results<Ok<PixKeyResponse>, NoContent, JsonHttpResult<ErrorResponse>>> GetInformedAsync(
        Guid groupId, Guid memberId, ClaimsPrincipal principal, GroupService groups, RachaDbContext db, PixService service,
        CancellationToken cancellationToken)
    {
        var (you, member, error) = await FindAsync(groupId, memberId, principal, groups, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }
        if (!you!.IsAdmin)
        {
            return Error(StatusCodes.Status403Forbidden, NotAdmin);
        }
        var keys = await service.KeysAsync([member!.Id], cancellationToken);
        return member.UserId is null && keys.TryGetValue(member.Id, out var key) ? TypedResults.Ok(PixKeyResponse.From(key)) : TypedResults.NoContent();
    }

    private static async Task<Results<Ok<PixKeyResponse>, JsonHttpResult<ErrorResponse>>> SetInformedAsync(
        Guid groupId, Guid memberId, InformedPixKeyRequest request, ClaimsPrincipal principal, GroupService groups, RachaDbContext db,
        PixService service, CancellationToken cancellationToken)
    {
        var (you, member, error) = await FindAsync(groupId, memberId, principal, groups, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }
        var (outcome, key) = await service.SetInformedAsync(you!, member!, request.Type, request.Value, request.Authorized == true, cancellationToken);
        return outcome switch
        {
            PixOutcome.Done => TypedResults.Ok(PixKeyResponse.From(key!)),
            PixOutcome.NotAdmin => Error(StatusCodes.Status403Forbidden, NotAdmin),
            PixOutcome.HasAccount => Error(StatusCodes.Status409Conflict, HasAccount),
            PixOutcome.NotAuthorized => Error(StatusCodes.Status400BadRequest, NotAuthorized),
            _ => Error(StatusCodes.Status400BadRequest, InvalidMessage(request.Type)),
        };
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> RemoveInformedAsync(
        Guid groupId, Guid memberId, ClaimsPrincipal principal, GroupService groups, RachaDbContext db, PixService service,
        CancellationToken cancellationToken)
    {
        var (you, member, error) = await FindAsync(groupId, memberId, principal, groups, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }
        return await service.RemoveInformedAsync(you!, member!, cancellationToken) switch
        {
            PixOutcome.Done => TypedResults.NoContent(),
            PixOutcome.NotAdmin => Error(StatusCodes.Status403Forbidden, NotAdmin),
            _ => Error(StatusCodes.Status409Conflict, HasAccount),
        };
    }

    private static async Task<(Member? You, Member? Member, JsonHttpResult<ErrorResponse>? Error)> FindAsync(
        Guid groupId, Guid memberId, ClaimsPrincipal principal, GroupService groups, RachaDbContext db, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return (null, null, Error(StatusCodes.Status404NotFound, GroupNotFound));
        }
        var member = await db.Members.SingleOrDefaultAsync(m => m.Id == memberId && m.GroupId == groupId, cancellationToken);
        return member is null ? (you, null, Error(StatusCodes.Status404NotFound, MemberNotFound)) : (you, member, null);
    }

    private static string InvalidMessage(string? type) => type is not null && InvalidKey.TryGetValue(type, out var message) ? message : ChooseType;

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);
}

/// <summary>A chave para cadastrar: o tipo (cpf, phone, email ou random) e a chave como foi digitada.</summary>
public sealed record PixKeyRequest(string? Type, string? Value);

/// <summary>A chave de quem não tem conta, com a confirmação de que a pessoa autorizou.</summary>
public sealed record InformedPixKeyRequest(string? Type, string? Value, bool? Authorized);

/// <summary>Uma chave Pix, sempre mascarada.</summary>
/// <param name="InformedById">Quem informou, se for a chave de quem não tem conta.</param>
public sealed record PixKeyResponse(string Type, string Masked, Guid? InformedById)
{
    public static PixKeyResponse From(ReceiverKey key) => new(key.Type, key.Masked, key.InformedById);
}

/// <summary>Trocar a chave pede um login recente: o site manda a pessoa entrar de novo.</summary>
public sealed record ReauthResponse(string Error, bool Reauth);
