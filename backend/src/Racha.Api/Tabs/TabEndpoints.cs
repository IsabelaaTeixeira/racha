using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Racha.Api.Accounts;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Security;

namespace Racha.Api.Tabs;

/// <summary>
/// As rotas da comanda aberta (/api/groups/{id}/tab). Como as do racha, todas exigem login e
/// conferem que quem pede está no racha: quem não está recebe 404.
/// </summary>
public static class TabEndpoints
{
    private const string GroupNotFound = "Esse racha não existe ou você não está nele.";
    private const string NotQuick = "A comanda é só do racha rápido.";
    private const string NotFound = "Esse pedido não está mais na comanda. Alguém pode ter tirado, ou a conta já fechou.";
    private const string Changed = "Esse pedido mudou enquanto você editava. Veja como ele ficou.";
    private const string TabChanged = "A comanda mudou enquanto você fechava a conta. Confira os pedidos de novo.";
    private const string NoVersion = "Abra o pedido de novo antes de mudar.";
    private const string TooMany = "A comanda pode ter até 200 pedidos.";
    private const string TooManyExpenses = "O racha pode ter até 1.000 contas.";
    private const string NotYourChange = "Só quem fez a mudança pode desfazer.";
    private const string UndoExpired = "Não dá mais pra desfazer.";
    private const string MemberGone = "Não dá pra desfazer: alguém desse pedido saiu da lista do racha.";
    private const string Empty = "A comanda está vazia: anote um pedido antes de fechar a conta.";
    private const string LongDescription = "“O que chegou?” pode ter até 60 caracteres.";
    private const string InvalidAmount = "O valor precisa ser maior que zero.";
    private const string AmountTooHigh = "Um pedido pode ser de até R$ 1.000.000,00.";
    private const string ChooseConsumers = "Toque em quem pediu.";
    private const string NotInGroup = "Essa pessoa não está no racha.";

    /// <summary>O maior valor de um pedido, o mesmo de uma conta (R$ 1.000.000,00).</summary>
    public const long MaxAmount = 100_000_000;

    public static RouteGroupBuilder MapTab(this RouteGroupBuilder api)
    {
        var tab = api.MapGroup("/groups/{groupId:guid}/tab")
            .WithTags("tab")
            .RequireAuthorization()
            .WithMetadata(new ExpensesEndpoints.RequestSizeLimit(ExpensesEndpoints.MaxRequestBytes));
        tab.MapGet("/", GetAsync);
        tab.MapPost("/orders", AddAsync);
        tab.MapPut("/orders/{orderId:guid}", UpdateAsync);
        tab.MapDelete("/orders/{orderId:guid}", RemoveAsync);
        tab.MapPost("/orders/{orderId:guid}/undo", UndoAsync);
        tab.MapPost("/close", CloseAsync);
        return api;
    }

    private static async Task<Results<Ok<TabResponse>, JsonHttpResult<ErrorResponse>>> GetAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService groups, TabService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var orders = await service.ListAsync(groupId, cancellationToken);
        return TypedResults.Ok(TabResponse.From(orders, you, service));
    }

    private static async Task<Results<Created<OrderResponse>, JsonHttpResult<ErrorResponse>>> AddAsync(
        Guid groupId, OrderRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService expenses, TabService service,
        CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var members = await expenses.MembersAsync(groupId, cancellationToken);
        var (input, error) = Check(request, members);
        if (input is null)
        {
            return Error(StatusCodes.Status400BadRequest, error!);
        }
        var (outcome, order) = await service.AddAsync(you, input, members, cancellationToken);
        return outcome == TabOutcome.Done
            ? TypedResults.Created($"/api/groups/{groupId}/tab/orders/{order!.Id}", OrderResponse.From(order, you, service))
            : Failure(outcome);
    }

    private static async Task<Results<Ok<OrderResponse>, JsonHttpResult<ErrorResponse>>> UpdateAsync(
        Guid groupId, Guid orderId, OrderRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService expenses,
        TabService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        if (request.Version is not { } version)
        {
            return Error(StatusCodes.Status400BadRequest, NoVersion);
        }
        var members = await expenses.MembersAsync(groupId, cancellationToken);
        var (input, error) = Check(request, members);
        if (input is null)
        {
            return Error(StatusCodes.Status400BadRequest, error!);
        }
        var (outcome, order) = await service.UpdateAsync(you, orderId, version, input, members, cancellationToken);
        return outcome == TabOutcome.Done ? TypedResults.Ok(OrderResponse.From(order!, you, service)) : Failure(outcome);
    }

    private static async Task<Results<Ok<UndoResponse>, JsonHttpResult<ErrorResponse>>> RemoveAsync(
        Guid groupId, Guid orderId, int version, ClaimsPrincipal principal, GroupService groups, TabService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var (outcome, order) = await service.RemoveAsync(you, orderId, version, cancellationToken);
        return outcome == TabOutcome.Done ? TypedResults.Ok(new UndoResponse(order!.Version, order.UndoUntil!.Value)) : Failure(outcome);
    }

    // Desfazer o anotar tira o pedido (204); desfazer a mudança ou o tirar devolve o pedido
    private static async Task<Results<Ok<OrderResponse>, NoContent, JsonHttpResult<ErrorResponse>>> UndoAsync(
        Guid groupId, Guid orderId, VersionRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService expenses,
        TabService service, CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        var members = await expenses.MembersAsync(groupId, cancellationToken);
        var (outcome, order) = await service.UndoAsync(you, orderId, request.Version, members, cancellationToken);
        if (outcome != TabOutcome.Done)
        {
            return Failure(outcome);
        }
        return order is null ? TypedResults.NoContent() : TypedResults.Ok(OrderResponse.From(order, you, service));
    }

    // Fechar a conta: a conta é conferida como qualquer outra (a pessoa pode ter corrigido o
    // valor ou trocado a forma de dividir no fechamento)
    private static async Task<Results<Created<TabCloseResponse>, JsonHttpResult<ErrorResponse>>> CloseAsync(
        Guid groupId, TabCloseRequest request, ClaimsPrincipal principal, GroupService groups, ExpenseService expenses, TabService service,
        CancellationToken cancellationToken)
    {
        var you = await groups.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, GroupNotFound);
        }
        if (you.Group.Kind != GroupKind.Quick)
        {
            return Error(StatusCodes.Status409Conflict, NotQuick);
        }
        if (request.Expense is null || request.Orders is null || request.Orders.Count == 0)
        {
            return Error(StatusCodes.Status400BadRequest, Empty);
        }
        var members = await expenses.MembersAsync(groupId, cancellationToken);
        var (draft, error) = ExpenseDrafts.Build(request.Expense, you.Group.Kind, members, you.Id, expenses.Today, null);
        if (draft is null)
        {
            return Error(StatusCodes.Status400BadRequest, error!);
        }
        var (outcome, expense, left) = await service.CloseAsync(you, draft, request.Orders, members, cancellationToken);
        return outcome switch
        {
            TabOutcome.Done => TypedResults.Created(
                $"/api/groups/{groupId}/expenses/{expense!.Id}",
                new TabCloseResponse(ExpenseResponse.From(expense, you, expenses), [.. left.Select(o => OrderResponse.From(o, you, service))])),
            TabOutcome.Changed => Error(StatusCodes.Status409Conflict, TabChanged),
            _ => Failure(outcome),
        };
    }

    // O pedido como chegou: nome sem espaços sobrando (vazio, fica sem nome), valor e quem pediu
    private static (OrderInput? Input, string? Error) Check(OrderRequest request, IReadOnlyList<Member> members)
    {
        var description = string.Join(' ', (request.Description ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (description.Length > TabOrder.DescriptionMaxLength)
        {
            return (null, LongDescription);
        }
        if (request.Amount is not > 0)
        {
            return (null, InvalidAmount);
        }
        if (request.Amount > MaxAmount)
        {
            return (null, AmountTooHigh);
        }
        var consumers = (request.Consumers ?? []).Distinct().ToList();
        if (consumers.Count == 0)
        {
            return (null, ChooseConsumers);
        }
        var inGroup = members.Select(m => m.Id).ToHashSet();
        if (consumers.Any(id => !inGroup.Contains(id)))
        {
            return (null, NotInGroup);
        }
        return (new OrderInput(description.Length == 0 ? null : description, request.Amount.Value, consumers), null);
    }

    private static JsonHttpResult<ErrorResponse> Failure(TabOutcome outcome) => outcome switch
    {
        TabOutcome.NotFound => Error(StatusCodes.Status404NotFound, NotFound),
        TabOutcome.NotQuick => Error(StatusCodes.Status409Conflict, NotQuick),
        TabOutcome.TooMany => Error(StatusCodes.Status409Conflict, TooMany),
        TabOutcome.TooManyExpenses => Error(StatusCodes.Status409Conflict, TooManyExpenses),
        TabOutcome.NotYourChange => Error(StatusCodes.Status403Forbidden, NotYourChange),
        TabOutcome.UndoExpired => Error(StatusCodes.Status409Conflict, UndoExpired),
        TabOutcome.MemberGone => Error(StatusCodes.Status409Conflict, MemberGone),
        TabOutcome.Empty => Error(StatusCodes.Status400BadRequest, Empty),
        _ => Error(StatusCodes.Status409Conflict, Changed),
    };

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);
}

/// <summary>Um pedido para anotar ou mudar.</summary>
/// <param name="Amount">Quanto custou, em centavos.</param>
/// <param name="Version">Ao mudar, a versão do pedido que a pessoa viu.</param>
public sealed record OrderRequest(string? Description, long? Amount, IReadOnlyList<Guid>? Consumers, int? Version = null);

/// <summary>Fechar a conta: a conta, como qualquer outra, e os pedidos que a pessoa viu na tela.</summary>
public sealed record TabCloseRequest(ExpenseRequest? Expense, IReadOnlyList<OrderRef>? Orders);

/// <summary>A conta lançada e os pedidos que ficaram na comanda (anotados enquanto a pessoa fechava).</summary>
public sealed record TabCloseResponse(ExpenseResponse Expense, IReadOnlyList<OrderResponse> Left);

/// <summary>Um pedido da comanda.</summary>
/// <param name="UndoUntil">Se a última mudança foi sua, até quando dá para desfazer.</param>
public sealed record OrderResponse(
    Guid Id, string? Description, long Amount, IReadOnlyList<Guid> Consumers, Guid? CreatedById, DateTimeOffset CreatedAt, int Version, DateTimeOffset? UndoUntil)
{
    public static OrderResponse From(TabOrder order, Member you, TabService service) => new(
        order.Id,
        order.Description,
        order.Amount,
        [.. order.Consumers.OrderBy(c => c.Position).Select(c => c.MemberId)],
        order.CreatedByMemberId,
        order.CreatedAt,
        order.Version,
        service.CanUndo(you, order) ? order.UndoUntil : null);
}

/// <summary>A comanda: os pedidos, na ordem em que foram anotados, e o total até agora.</summary>
public sealed record TabResponse(IReadOnlyList<OrderResponse> Orders, long Total)
{
    public static TabResponse From(IReadOnlyList<TabOrder> orders, Member you, TabService service) =>
        new([.. orders.Select(o => OrderResponse.From(o, you, service))], orders.Sum(o => o.Amount));
}
