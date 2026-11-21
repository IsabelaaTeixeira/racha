using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Security;

namespace Racha.Api.Expenses;

/// <summary>
/// As rotas das contas de um racha (/api/groups/{id}/expenses). Como as do racha, todas exigem
/// login e conferem que quem pede está no racha: quem não está recebe 404.
/// </summary>
public static class ExpensesEndpoints
{
    /// <summary>
    /// O maior pedido aceito. Uma conta no limite (200 itens com nome comprido, cada um com 50
    /// pessoas) fica perto de 500 kB; sem limite próprio, valeriam os 30 MB do servidor.
    /// </summary>
    public const long MaxRequestBytes = 1_000_000;

    private const string GroupNotFound = "Esse racha não existe ou você não está nele.";
    private const string NotFound = "Essa conta não existe mais. Alguém pode ter apagado.";
    private const string NotAllowed = "Só quem lançou a conta ou um admin pode mudar a conta.";
    private const string Changed = "Essa conta mudou enquanto você editava. Veja como ela ficou.";
    private const string NoVersion = "Abra a conta de novo antes de editar.";
    private const string NotYourChange = "Só quem fez a mudança pode desfazer.";
    private const string UndoExpired = "Não dá mais pra desfazer. Para voltar atrás, edite a conta.";
    private const string MemberGone = "Não dá pra desfazer: alguém dessa conta saiu da lista do racha.";
    private const string TooMany = "O racha pode ter até 1.000 contas.";

    public static RouteGroupBuilder MapExpenses(this RouteGroupBuilder api)
    {
        var expenses = api.MapGroup("/groups/{groupId:guid}/expenses")
            .WithTags("expenses")
            .RequireAuthorization()
            .WithMetadata(new RequestSizeLimit(MaxRequestBytes));
        expenses.MapGet("/", ListAsync);
        expenses.MapPost("/", CreateAsync);
        expenses.MapPost("/preview", PreviewAsync);
        expenses.MapGet("/{expenseId:guid}", GetAsync);
        expenses.MapPut("/{expenseId:guid}", UpdateAsync);
        expenses.MapDelete("/{expenseId:guid}", DeleteAsync);
        expenses.MapPost("/{expenseId:guid}/undo", UndoAsync);
        api.MapGet("/groups/{groupId:guid}/balances", BalancesAsync).WithTags("expenses").RequireAuthorization();
        return api;
    }

    // O saldo de cada pessoa do racha: quanto pagou menos quanto consumiu, somando as contas.
    // Quem pagou para quem (e marcar como pago) chega com o acerto (M4)
    private static async Task<Results<Ok<List<BalanceResponse>>, JsonHttpResult<ErrorResponse>>> BalancesAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var members = await service.MembersAsync(groupId, cancellationToken);
        var totals = await service.BalancesAsync(groupId, cancellationToken);
        return TypedResults.Ok(members
            .OrderBy(m => m.NameKey, StringComparer.Ordinal)
            .Select(m =>
            {
                var (paid, consumed) = totals.GetValueOrDefault(m.Id);
                return new BalanceResponse(m.Id, paid, consumed, paid - consumed);
            })
            .ToList());
    }

    private static async Task<Results<Ok<List<ExpenseSummaryResponse>>, JsonHttpResult<ErrorResponse>>> ListAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var expenses = await service.ListAsync(groupId, cancellationToken);
        return TypedResults.Ok(expenses.Select(e => ExpenseSummaryResponse.From(e, you)).ToList());
    }

    private static async Task<Results<Ok<ExpenseResponse>, JsonHttpResult<ErrorResponse>>> GetAsync(
        Guid groupId, Guid expenseId, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var expense = await service.FindAsync(groupId, expenseId, cancellationToken);
        return expense is null
            ? Error(StatusCodes.Status404NotFound, NotFound)
            : TypedResults.Ok(ExpenseResponse.From(expense, you, service));
    }

    // Calcula sem salvar: para o "comparar" e o resumo antes de salvar
    private static async Task<Results<Ok<PreviewResponse>, JsonHttpResult<ErrorResponse>>> PreviewAsync(
        Guid groupId, ExpenseRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var members = await service.MembersAsync(groupId, cancellationToken);
        var (draft, error) = ExpenseDrafts.Build(request, you.Group.Kind, members, you.Id, service.Today, null);
        return draft is null
            ? Error(StatusCodes.Status400BadRequest, error!)
            : TypedResults.Ok(PreviewResponse.From(draft));
    }

    private static async Task<Results<Created<ExpenseResponse>, JsonHttpResult<ErrorResponse>>> CreateAsync(
        Guid groupId, ExpenseRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var members = await service.MembersAsync(groupId, cancellationToken);
        var (draft, error) = ExpenseDrafts.Build(request, you.Group.Kind, members, you.Id, service.Today, null);
        if (draft is null)
        {
            return Error(StatusCodes.Status400BadRequest, error!);
        }
        var (outcome, expense) = await service.CreateAsync(you, draft, members, cancellationToken);
        return outcome == ExpenseOutcome.Done
            ? TypedResults.Created($"/api/groups/{groupId}/expenses/{expense!.Id}", ExpenseResponse.From(expense, you, service))
            : Error(StatusCodes.Status409Conflict, TooMany);
    }

    private static async Task<Results<Ok<ExpenseResponse>, JsonHttpResult<ErrorResponse>>> UpdateAsync(
        Guid groupId, Guid expenseId, ExpenseRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var expense = await service.FindAsync(groupId, expenseId, cancellationToken);
        if (expense is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        if (!ExpenseService.CanEdit(you, expense))
        {
            return Error(StatusCodes.Status403Forbidden, NotAllowed);
        }
        if (request.Version is not { } version)
        {
            return Error(StatusCodes.Status400BadRequest, NoVersion);
        }
        if (version != expense.Version)
        {
            return Error(StatusCodes.Status409Conflict, Changed);
        }
        var members = await service.MembersAsync(groupId, cancellationToken);
        // Os centavos que sobram continuam indo primeiro para quem lançou, não para quem edita
        var (draft, error) = ExpenseDrafts.Build(request, you.Group.Kind, members, expense.CreatedByMemberId, service.Today, expense.Date);
        if (draft is null)
        {
            return Error(StatusCodes.Status400BadRequest, error!);
        }
        var outcome = await service.UpdateAsync(you, expense, version, draft, members, cancellationToken);
        return outcome == ExpenseOutcome.Done
            ? TypedResults.Ok(ExpenseResponse.From(expense, you, service))
            : Failure(outcome);
    }

    private static async Task<Results<Ok<UndoResponse>, JsonHttpResult<ErrorResponse>>> DeleteAsync(
        Guid groupId, Guid expenseId, int version, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var expense = await service.FindAsync(groupId, expenseId, cancellationToken);
        if (expense is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        var members = await service.MembersAsync(groupId, cancellationToken);
        var outcome = await service.DeleteAsync(you, expense, version, members, cancellationToken);
        return outcome == ExpenseOutcome.Done
            ? TypedResults.Ok(new UndoResponse(expense.Version, expense.UndoUntil!.Value))
            : Failure(outcome);
    }

    // Desfazer o lançamento apaga a conta (204); desfazer a edição ou o apagar devolve a conta
    private static async Task<Results<Ok<ExpenseResponse>, NoContent, JsonHttpResult<ErrorResponse>>> UndoAsync(
        Guid groupId, Guid expenseId, VersionRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var members = await service.MembersAsync(groupId, cancellationToken);
        var (outcome, expense) = await service.UndoAsync(you, expenseId, request.Version, members, cancellationToken);
        if (outcome != ExpenseOutcome.Done)
        {
            return Failure(outcome);
        }
        return expense is null ? TypedResults.NoContent() : TypedResults.Ok(ExpenseResponse.From(expense, you, service));
    }

    private static JsonHttpResult<ErrorResponse> Failure(ExpenseOutcome outcome) => outcome switch
    {
        ExpenseOutcome.NotFound => Error(StatusCodes.Status404NotFound, NotFound),
        ExpenseOutcome.NotAllowed => Error(StatusCodes.Status403Forbidden, NotAllowed),
        ExpenseOutcome.NotYourChange => Error(StatusCodes.Status403Forbidden, NotYourChange),
        ExpenseOutcome.UndoExpired => Error(StatusCodes.Status409Conflict, UndoExpired),
        ExpenseOutcome.MemberGone => Error(StatusCodes.Status409Conflict, MemberGone),
        ExpenseOutcome.TooMany => Error(StatusCodes.Status409Conflict, TooMany),
        _ => Error(StatusCodes.Status409Conflict, Changed),
    };

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);

    private sealed class RequestSizeLimit(long bytes) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => bytes;
    }
}

public sealed record VersionRequest(int Version);

/// <summary>Depois de apagar: a versão nova e até quando dá para desfazer.</summary>
public sealed record UndoResponse(int Version, DateTimeOffset UndoUntil);

/// <summary>O saldo de uma pessoa: positivo, ela recebe; negativo, ela deve.</summary>
public sealed record BalanceResponse(Guid MemberId, long Paid, long Consumed, long Balance);

public sealed record ShareResponse(Guid MemberId, long Consumption, long Fee, long Total, long Paid, int ExtraCents);

/// <summary>Uma conta na lista: o suficiente para a aba Contas.</summary>
/// <param name="PaidBy">Quem pagou, na ordem fixa.</param>
/// <param name="YourTotal">A sua parte na conta (0 se você não consumiu).</param>
/// <param name="PaymentMethod">Como foi pago ("single", "several" ou "each"), para a linha "pago por".</param>
public sealed record ExpenseSummaryResponse(
    Guid Id,
    string Description,
    DateOnly Date,
    long Total,
    Guid? CreatedById,
    string PaymentMethod,
    IReadOnlyList<Guid> PaidBy,
    long YourTotal,
    int Version)
{
    public static ExpenseSummaryResponse From(Expense expense, Member you)
    {
        var shares = expense.Shares.OrderBy(s => s.Position).ToList();
        return new(
            expense.Id,
            expense.Description,
            expense.Date,
            expense.Total,
            expense.CreatedByMemberId,
            ExpenseService.PaymentOf(expense).Method!,
            [.. shares.Where(s => s.Paid > 0).Select(s => s.MemberId)],
            shares.SingleOrDefault(s => s.MemberId == you.Id)?.Total ?? 0,
            expense.Version);
    }
}

/// <summary>
/// Uma conta inteira: o que foi digitado (<see cref="Split"/> e <see cref="Payment"/>, para
/// editar abrir já preenchido) e a parte de cada pessoa, na ordem fixa dos centavos.
/// </summary>
/// <param name="CanEdit">Se você pode editar e apagar (quem lançou ou um admin).</param>
/// <param name="UndoUntil">Se a última mudança foi sua, até quando dá para desfazer.</param>
public sealed record ExpenseResponse(
    Guid Id,
    string Description,
    DateOnly Date,
    long Subtotal,
    int ServiceFeeBasisPoints,
    long Fee,
    long Total,
    SplitInput Split,
    PaymentInput Payment,
    IReadOnlyList<ShareResponse> Shares,
    Guid? CreatedById,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    bool CanEdit,
    DateTimeOffset? UndoUntil)
{
    public static ExpenseResponse From(Expense expense, Member you, ExpenseService service) => new(
        expense.Id,
        expense.Description,
        expense.Date,
        expense.Subtotal,
        expense.ServiceFeeBasisPoints,
        expense.Fee,
        expense.Total,
        ExpenseService.SplitOf(expense),
        ExpenseService.PaymentOf(expense),
        [.. expense.Shares.OrderBy(s => s.Position).Select(s => new ShareResponse(s.MemberId, s.Consumption, s.Fee, s.Total, s.Paid, s.ExtraCents))],
        expense.CreatedByMemberId,
        expense.CreatedAt,
        expense.UpdatedAt,
        expense.Version,
        ExpenseService.CanEdit(you, expense),
        service.CanUndo(you, expense) ? expense.UndoUntil : null);
}

/// <summary>A conta calculada, sem salvar.</summary>
public sealed record PreviewResponse(long Subtotal, long Fee, long Total, IReadOnlyList<ShareResponse> Shares)
{
    public static PreviewResponse From(ExpenseDraft draft) => new(
        draft.Result.Subtotal,
        draft.Result.Fee,
        draft.Result.Total,
        [.. draft.Result.Shares.Select(s => new ShareResponse(s.Person, s.Consumption, s.Fee, s.Total, s.Paid, s.ExtraCents))]);
}
