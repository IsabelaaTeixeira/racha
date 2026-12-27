using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Security;
using Racha.Api.Splitting;

namespace Racha.Api.Settling;

/// <summary>
/// As rotas do acerto de um racha: as dívidas, os pagamentos marcados, a simplificação e o
/// encerramento. Como as outras do racha, todas exigem login e conferem que quem pede está no
/// racha: quem não está recebe 404. Quem pode marcar, apagar e mudar é conferido aqui, não só
/// escondido na tela.
/// </summary>
public static class SettlementEndpoints
{
    private const string GroupNotFound = "Esse racha não existe ou você não está nele.";
    private const string PaymentNotFound = "Esse pagamento não existe mais. Alguém pode ter apagado.";
    private const string MissingPeople = "Diga quem pagou e quem recebeu.";
    private const string InvalidAmount = "O valor precisa ser maior que zero.";
    private const string SamePerson = "Quem paga e quem recebe precisam ser pessoas diferentes.";
    private const string NotInGroup = "Essa pessoa não está no racha.";
    private const string NotAllowedToMark = "Só quem recebe marca como pago. Se quem recebe não tem conta, um admin marca.";
    private const string NotAllowedToDelete = "Só quem recebeu apaga o pagamento. Se quem recebeu não tem conta, um admin apaga.";
    private const string NoDebt = "Essa dívida não existe mais. Veja como ficou o acerto.";
    private const string DebtChanged = "Não dá pra desfazer: a dívida mudou desde que o pagamento foi apagado.";
    private const string NotYourChange = "Só quem fez a mudança pode desfazer.";
    private const string UndoExpired = "Não dá mais pra desfazer.";
    private const string OnlyAdmins = "Só quem administra o racha pode fazer isso.";
    private const string NotQuick = "Só o racha rápido se encerra. O racha fixo fica aberto.";
    private const string NoExpenses = "Lance uma conta antes de encerrar o racha.";
    private const string Settled = "Esse racha já está fechado: tudo pago.";
    private const string TabOpen = "A comanda está aberta: feche a conta, ou tire os pedidos, antes de encerrar o racha.";
    private const string MissingSetting = "Diga se a simplificação fica ligada ou desligada.";

    private const string TooMany = "O racha pode ter até 2.000 pagamentos.";

    private static string TooMuch(long debt) => $"O pagamento não pode passar do que falta: {Money.Format(debt)}.";

    public static RouteGroupBuilder MapSettlement(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/groups/{groupId:guid}").WithTags("settlement").RequireAuthorization();
        group.MapGet("/settlement", GetAsync);
        group.MapPost("/payments", RecordAsync);
        group.MapDelete("/payments/{paymentId:guid}", DeleteAsync);
        group.MapPost("/payments/{paymentId:guid}/undo", UndoAsync);
        group.MapPatch("/settings", SettingsAsync);
        group.MapPost("/close", CloseAsync);
        return api;
    }

    private static async Task<Results<Ok<SettlementResponse>, JsonHttpResult<ErrorResponse>>> GetAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, SettlementService service, PixService pix, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var view = await service.LoadAsync(you.Group, cancellationToken);
        // A chave de quem recebe só sai (dentro do copia e cola) para quem deve ou recebe
        var involved = view.Settlement.Debts.Where(d => d.From == you.Id || d.To == you.Id).Select(d => d.To).Distinct().ToList();
        var keys = await pix.KeysAsync(involved, cancellationToken);
        var withKey = (await pix.WithKeyAsync(groupId, cancellationToken)).ToHashSet();
        return TypedResults.Ok(SettlementResponse.From(you, view, service, keys, withKey));
    }

    private static async Task<Results<Created<PaymentResponse>, JsonHttpResult<ErrorResponse>>> RecordAsync(
        Guid groupId, PaymentRequest request, ClaimsPrincipal principal, GroupService groups, SettlementService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        if (request.From is not { } from || request.To is not { } to)
        {
            return Error(StatusCodes.Status400BadRequest, MissingPeople);
        }
        if (request.Amount is not > 0)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidAmount);
        }
        var (outcome, payment, debt) = await service.RecordAsync(you, from, to, request.Amount.Value, cancellationToken);
        return outcome switch
        {
            PaymentOutcome.Done => TypedResults.Created(
                $"/api/groups/{groupId}/payments/{payment!.Id}", PaymentResponse.Of(payment, canDelete: true, payment.UndoUntil)),
            PaymentOutcome.SamePerson => Error(StatusCodes.Status400BadRequest, SamePerson),
            PaymentOutcome.NotInGroup => Error(StatusCodes.Status400BadRequest, NotInGroup),
            PaymentOutcome.NotAllowed => Error(StatusCodes.Status403Forbidden, NotAllowedToMark),
            PaymentOutcome.NoDebt => Error(StatusCodes.Status409Conflict, NoDebt),
            PaymentOutcome.TooMuch => Error(StatusCodes.Status409Conflict, TooMuch(debt)),
            _ => Error(StatusCodes.Status409Conflict, TooMany),
        };
    }

    private static async Task<Results<Ok<PaymentUndoResponse>, JsonHttpResult<ErrorResponse>>> DeleteAsync(
        Guid groupId, Guid paymentId, ClaimsPrincipal principal, GroupService groups, SettlementService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var (outcome, payment) = await service.DeleteAsync(you, paymentId, cancellationToken);
        return outcome switch
        {
            PaymentOutcome.Done => TypedResults.Ok(new PaymentUndoResponse(payment!.UndoUntil!.Value)),
            PaymentOutcome.NotAllowed => Error(StatusCodes.Status403Forbidden, NotAllowedToDelete),
            _ => Error(StatusCodes.Status404NotFound, PaymentNotFound),
        };
    }

    // Desfazer o marcar apaga o pagamento (204); desfazer o apagar devolve o pagamento
    private static async Task<Results<Ok<PaymentResponse>, NoContent, JsonHttpResult<ErrorResponse>>> UndoAsync(
        Guid groupId, Guid paymentId, ClaimsPrincipal principal, GroupService groups, SettlementService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var (outcome, payment) = await service.UndoAsync(you, paymentId, cancellationToken);
        return outcome switch
        {
            PaymentOutcome.Done when payment is null => TypedResults.NoContent(),
            PaymentOutcome.Done => TypedResults.Ok(PaymentResponse.Of(payment!, canDelete: true, undoUntil: null)),
            PaymentOutcome.NotYourChange => Error(StatusCodes.Status403Forbidden, NotYourChange),
            PaymentOutcome.UndoExpired => Error(StatusCodes.Status409Conflict, UndoExpired),
            PaymentOutcome.TooMuch => Error(StatusCodes.Status409Conflict, DebtChanged),
            _ => Error(StatusCodes.Status404NotFound, PaymentNotFound),
        };
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> SettingsAsync(
        Guid groupId, SettingsRequest request, ClaimsPrincipal principal, GroupService groups, SettlementService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        if (request.SimplifyDebts is not { } enabled)
        {
            return Error(StatusCodes.Status400BadRequest, MissingSetting);
        }
        return await service.SetSimplifyAsync(you, enabled, cancellationToken) == SettingOutcome.Done
            ? TypedResults.NoContent()
            : Error(StatusCodes.Status403Forbidden, OnlyAdmins);
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> CloseAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, SettlementService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        return await service.CloseAsync(you, cancellationToken) switch
        {
            SettingOutcome.Done => TypedResults.NoContent(),
            SettingOutcome.NotAdmin => Error(StatusCodes.Status403Forbidden, OnlyAdmins),
            SettingOutcome.NotQuick => Error(StatusCodes.Status409Conflict, NotQuick),
            SettingOutcome.NoExpenses => Error(StatusCodes.Status409Conflict, NoExpenses),
            SettingOutcome.TabOpen => Error(StatusCodes.Status409Conflict, TabOpen),
            _ => Error(StatusCodes.Status409Conflict, Settled),
        };
    }

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);
}

/// <summary>Marcar um pagamento: quem pagou, quem recebeu e quanto, em centavos.</summary>
public sealed record PaymentRequest(Guid? From, Guid? To, long? Amount);

public sealed record SettingsRequest(bool? SimplifyDebts);

/// <summary>Depois de apagar um pagamento: até quando dá para desfazer.</summary>
public sealed record PaymentUndoResponse(DateTimeOffset UndoUntil);

/// <summary>As contas de uma pessoa no racha. <see cref="Balance"/> positivo, ela recebe; negativo, deve.</summary>
public sealed record MemberBalanceResponse(Guid MemberId, long Paid, long Consumed, long Sent, long Received, long Balance);

/// <summary>Uma dívida que falta acertar.</summary>
/// <param name="Merged">Se a simplificação juntou esta dívida (o app explica "Por que esse valor?").</param>
/// <param name="CanMark">Se você pode marcar como pago (quem recebe, ou admin no lugar de quem não tem conta).</param>
/// <param name="ReceiverHasPix">Se quem recebe tem chave Pix (só se tem; a chave não sai).</param>
/// <param name="Pix">O Pix de quem recebe, só para quem deve ou recebe esta dívida.</param>
public sealed record DebtResponse(Guid From, Guid To, long Amount, bool Merged, bool CanMark, bool ReceiverHasPix, DebtPixResponse? Pix);

/// <summary>O Pix de uma dívida: a chave mascarada para a tela e o copia e cola com o valor.</summary>
/// <param name="ChangedAt">Quando a chave trocou, só nos 7 dias seguintes: o app avisa quem vai pagar.</param>
public sealed record DebtPixResponse(string Type, string Masked, Guid? InformedById, string Payload, DateTimeOffset? ChangedAt);

/// <summary>Um pagamento marcado.</summary>
/// <param name="CanDelete">Se você pode apagar (quem pode marcar pode apagar).</param>
/// <param name="UndoUntil">Se a última mudança foi sua, até quando dá para desfazer.</param>
public sealed record PaymentResponse(
    Guid Id, Guid From, Guid To, long Amount, Guid? RecordedById, DateTimeOffset RecordedAt, bool CanDelete, DateTimeOffset? UndoUntil)
{
    public static PaymentResponse Of(Payment payment, bool canDelete, DateTimeOffset? undoUntil) => new(
        payment.Id, payment.FromMemberId, payment.ToMemberId, payment.Amount, payment.RecordedByMemberId, payment.RecordedAt, canDelete, undoUntil);
}

/// <summary>
/// O acerto do racha: em que pé está, o saldo de cada pessoa (na ordem da lista), as dívidas que
/// faltam e os pagamentos marcados, do mais recente para o mais antigo.
/// </summary>
/// <param name="Status">"open", "settled" ou "closedWithPending" (veja <see cref="SettlementStatus"/>).</param>
/// <param name="Pending">Quanto falta acertar, somando as dívidas.</param>
/// <param name="CanChangeSimplify">Se você pode ligar e desligar a simplificação (admin).</param>
/// <param name="CanClose">Se você pode encerrar o racha com pendência (admin, no rápido com dívidas).</param>
public sealed record SettlementResponse(
    string Status,
    bool SimplifyDebts,
    DateTimeOffset? ClosedAt,
    long Pending,
    IReadOnlyList<MemberBalanceResponse> Balances,
    IReadOnlyList<DebtResponse> Debts,
    IReadOnlyList<PaymentResponse> Payments,
    bool CanChangeSimplify,
    bool CanClose)
{
    public static SettlementResponse From(
        Member you, SettlementView view, SettlementService service, IReadOnlyDictionary<Guid, ReceiverKey> keys, IReadOnlySet<Guid> withKey)
    {
        var group = you.Group;
        var settlement = view.Settlement;
        var members = view.Members.ToDictionary(m => m.Id);
        var status = settlement.StatusOf(group, view.HasOpenTab);
        return new(
            status,
            group.SimplifyDebts,
            status == SettlementStatus.ClosedWithPending ? group.ClosedAt : null,
            settlement.Pending,
            [.. settlement.Balances.Select(b => new MemberBalanceResponse(b.MemberId, b.Paid, b.Consumed, b.Sent, b.Received, b.Balance))],
            [.. settlement.Debts.Select(d => new DebtResponse(
                d.From,
                d.To,
                d.Amount,
                d.Merged,
                SettlementService.CanManage(you, members[d.To]),
                withKey.Contains(d.To),
                (d.From == you.Id || d.To == you.Id) && keys.TryGetValue(d.To, out var key)
                    ? new DebtPixResponse(key.Type, key.Masked, key.InformedById, BrCode.Payload(key.Key, d.Amount, members[d.To].Name), key.ChangedAt)
                    : null))],
            [.. view.Payments.Select(p => PaymentResponse.Of(
                p, SettlementService.CanManage(you, members[p.ToMemberId]), service.CanUndo(you, p) ? p.UndoUntil : null))],
            you.IsAdmin,
            you.IsAdmin && status == SettlementStatus.Open && group.Kind == GroupKind.Quick && settlement.HasExpenses && settlement.Debts.Count > 0
                && !view.HasOpenTab);
    }
}
