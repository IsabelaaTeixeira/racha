using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Security;
using Racha.Api.Settling;

namespace Racha.Api.Sharing;

/// <summary>
/// O link de consulta: as rotas de quem está no racha (/api/groups/{id}/link) e as que o link
/// abre sem login (/api/links/{código}), com limite de pedidos por IP, como o convite.
/// </summary>
public static class LinkEndpoints
{
    private const string GroupNotFound = "Esse racha não existe ou você não está nele.";
    private const string LinkGone = "Esse link não vale mais. Peça um link novo para alguém do racha.";
    private const string MemberNotFound = "Essa pessoa não está no racha.";
    private const string NotAdmin = "Só quem administra o racha muda o link de consulta.";
    private const string NotOngoing = "Só o link do racha fixo se renova. O do racha rápido vale até 7 dias depois de o racha encerrar.";
    private const string MissingSetting = "Diga se o link fica ligado ou desligado.";

    public static RouteGroupBuilder MapLinks(this RouteGroupBuilder api)
    {
        var link = api.MapGroup("/groups/{groupId:guid}/link").WithTags("link").RequireAuthorization();
        link.MapGet("/", GetAsync);
        link.MapPatch("/", SetEnabledAsync);
        link.MapPost("/renew", RenewAsync);
        link.MapPost("/replace", ReplaceAsync);
        var open = api.MapGroup("/links").WithTags("link").RequireRateLimiting(AccountsEndpoints.InviteRateLimit);
        open.MapGet("/{token}", ViewAsync);
        open.MapGet("/{token}/pix/{memberId:guid}", PixAsync);
        return api;
    }

    private static async Task<Results<Ok<LinkResponse>, JsonHttpResult<ErrorResponse>>> GetAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, SettlementService settlements, ViewLinkService service,
        CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        return TypedResults.Ok(await ResponseAsync(you, settlements, service, cancellationToken));
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> SetEnabledAsync(
        Guid groupId, LinkSettingsRequest request, ClaimsPrincipal principal, GroupService groups, ViewLinkService service,
        CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        if (request.Enabled is not { } enabled)
        {
            return Error(StatusCodes.Status400BadRequest, MissingSetting);
        }
        return await service.SetEnabledAsync(you, enabled, cancellationToken) == LinkOutcome.Done
            ? TypedResults.NoContent()
            : Error(StatusCodes.Status403Forbidden, NotAdmin);
    }

    private static async Task<Results<Ok<LinkResponse>, JsonHttpResult<ErrorResponse>>> RenewAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, SettlementService settlements, ViewLinkService service,
        CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        return await service.RenewAsync(you, cancellationToken) switch
        {
            LinkOutcome.Done => TypedResults.Ok(await ResponseAsync(you, settlements, service, cancellationToken)),
            LinkOutcome.NotAdmin => Error(StatusCodes.Status403Forbidden, NotAdmin),
            _ => Error(StatusCodes.Status409Conflict, NotOngoing),
        };
    }

    private static async Task<Results<Ok<LinkResponse>, JsonHttpResult<ErrorResponse>>> ReplaceAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, SettlementService settlements, ViewLinkService service,
        CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        return await service.ReplaceAsync(you, cancellationToken) == LinkOutcome.Done
            ? TypedResults.Ok(await ResponseAsync(you, settlements, service, cancellationToken))
            : Error(StatusCodes.Status403Forbidden, NotAdmin);
    }

    private static async Task<LinkResponse> ResponseAsync(Member you, SettlementService settlements, ViewLinkService service, CancellationToken cancellationToken)
    {
        var group = you.Group;
        var url = await service.UrlAsync(group, cancellationToken);
        var expiresAt = await service.ExpiresAtAsync(group, await settlements.LoadAsync(group, cancellationToken), cancellationToken);
        return new LinkResponse(
            url.ToString(),
            group.LinkEnabled,
            expiresAt,
            expiresAt < service.Now,
            you.IsAdmin,
            you.IsAdmin && group.Kind == GroupKind.Ongoing);
    }

    // O que o link mostra, sem login: nomes e valores, a comanda e quem tem chave Pix
    private static async Task<Results<Ok<LinkViewResponse>, JsonHttpResult<ErrorResponse>>> ViewAsync(
        string token, HttpContext context, ViewLinkService service, CancellationToken cancellationToken)
    {
        NoIndex(context);
        var view = await service.ViewAsync(token, cancellationToken);
        return view is null ? Error(StatusCodes.Status404NotFound, LinkGone) : TypedResults.Ok(LinkViewResponse.From(view));
    }

    // "Quem é você?": o Pix das dívidas dessa pessoa, com o copia e cola e o valor
    private static async Task<Results<Ok<List<LinkPixResponse>>, JsonHttpResult<ErrorResponse>>> PixAsync(
        string token, Guid memberId, HttpContext context, ViewLinkService service, PixService pix, CancellationToken cancellationToken)
    {
        NoIndex(context);
        var view = await service.ViewAsync(token, cancellationToken);
        if (view is null)
        {
            return Error(StatusCodes.Status404NotFound, LinkGone);
        }
        var members = view.Settlement.Members.ToDictionary(m => m.Id);
        if (!members.ContainsKey(memberId))
        {
            return Error(StatusCodes.Status404NotFound, MemberNotFound);
        }
        var debts = view.Settlement.Settlement.Debts.Where(d => d.From == memberId).ToList();
        var keys = await pix.KeysAsync([.. debts.Select(d => d.To).Distinct()], cancellationToken);
        return TypedResults.Ok(debts
            .Where(d => keys.ContainsKey(d.To))
            .Select(d => new LinkPixResponse(d.To, d.Amount, keys[d.To].Type, keys[d.To].Masked, BrCode.Payload(keys[d.To].Key, d.Amount, members[d.To].Name), keys[d.To].ChangedAt))
            .ToList());
    }

    // O link não deve aparecer em buscadores, mesmo que alguém o publique
    private static void NoIndex(HttpContext context) => context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);
}

public sealed record LinkSettingsRequest(bool? Enabled);

/// <summary>O link de consulta, para quem está no racha.</summary>
/// <param name="ExpiresAt">Até quando vale (null enquanto o Racha rápido está aberto).</param>
public sealed record LinkResponse(string Url, bool Enabled, DateTimeOffset? ExpiresAt, bool Expired, bool CanChange, bool CanRenew);

public sealed record LinkPersonResponse(Guid Id, string Name);

public sealed record LinkDebtResponse(Guid From, Guid To, long Amount, bool ReceiverHasPix);

public sealed record LinkPaymentResponse(Guid From, Guid To, long Amount);

public sealed record LinkOrderResponse(string? Description, long Amount, IReadOnlyList<Guid> Consumers);

/// <summary>A comanda aberta, só para ler: os pedidos, o total e quem anotou o primeiro.</summary>
public sealed record LinkTabResponse(IReadOnlyList<LinkOrderResponse> Orders, long Total, Guid? OpenedById);

/// <summary>O que o link de consulta mostra, sem login.</summary>
public sealed record LinkViewResponse(
    string Name,
    string Kind,
    string Status,
    DateTimeOffset? ExpiresAt,
    long Pending,
    IReadOnlyList<LinkPersonResponse> People,
    IReadOnlyList<LinkDebtResponse> Debts,
    IReadOnlyList<LinkPaymentResponse> Payments,
    LinkTabResponse? Tab)
{
    public static LinkViewResponse From(LinkView view)
    {
        var settlement = view.Settlement.Settlement;
        return new(
            view.Group.Name,
            GroupsEndpoints.KindName(view.Group.Kind),
            settlement.StatusOf(view.Group, view.Settlement.HasOpenTab),
            view.ExpiresAt,
            settlement.Pending,
            [.. view.Settlement.Members.Select(m => new LinkPersonResponse(m.Id, m.Name))],
            [.. settlement.Debts.Select(d => new LinkDebtResponse(d.From, d.To, d.Amount, view.WithPix.Contains(d.To)))],
            [.. view.Settlement.Payments.Select(p => new LinkPaymentResponse(p.FromMemberId, p.ToMemberId, p.Amount))],
            view.Orders.Count == 0
                ? null
                : new LinkTabResponse(
                    [.. view.Orders.Select(o => new LinkOrderResponse(o.Description, o.Amount, [.. o.Consumers.OrderBy(c => c.Position).Select(c => c.MemberId)]))],
                    view.Orders.Sum(o => o.Amount),
                    view.Orders[0].CreatedByMemberId));
    }
}

/// <summary>O Pix de uma dívida de quem abriu o link.</summary>
/// <param name="ChangedAt">Quando a chave trocou, só nos 7 dias seguintes: o link avisa quem vai pagar.</param>
public sealed record LinkPixResponse(Guid To, long Amount, string Type, string Masked, string Payload, DateTimeOffset? ChangedAt);
