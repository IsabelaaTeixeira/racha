using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Data;
using Racha.Api.Security;
using Racha.Api.Settling;

namespace Racha.Api.Groups;

/// <summary>
/// As rotas dos rachas (/api/groups). Todas exigem login, e cada uma confere que quem pede
/// está no racha: quem não está recebe 404, como se o racha não existisse.
/// </summary>
public static class GroupsEndpoints
{
    private const string InvalidGroupName = "O nome do racha precisa ter de 1 a 60 caracteres.";
    private const string InvalidKind = "Escolha entre racha rápido e racha fixo.";
    private const string InvalidPersonName = "O nome precisa ter de 1 a 60 caracteres.";
    private const string NeedsPeople = "O racha precisa de pelo menos mais uma pessoa além de você.";
    private const string NoProfileName = "Diga como você quer aparecer nos rachas antes de criar um.";
    private const string NotFound = "Esse racha não existe ou você não está nele.";
    private const string PersonNotFound = "Essa pessoa não está no racha.";
    private const string NotYours = "Só a própria pessoa muda o nome dela no racha.";
    private const string OnlyAdminsRenew = "Só quem administra o racha gera um link novo.";
    private const string InvalidInvite = "Esse convite não vale mais. Peça o link novo pra quem está no racha.";
    private const string Taken = "Esse nome já foi escolhido por outra pessoa. Escolha outro ou entre como pessoa nova.";
    private const string ChooseSomeone = "Escolha o seu nome na lista ou entre como pessoa nova.";
    private const string OnlyAdmins = "Só quem administra o racha pode fazer isso.";
    private const string NoAccountAdmin = "Só quem tem conta pode ser admin.";
    private const string AdminsStay = "Um admin não tira outro admin. Cada admin deixa a função por conta própria.";
    private const string LastAdmin = "Só você é admin. Para deixar a função, torne outra pessoa admin antes.";
    private const string NotYourself = "Para sair do racha, use “Sair do racha”, na engrenagem.";
    private const string InExpenses = "Esse nome está em contas do racha, então não pode sair da lista.";
    private const string InPayments = "Esse nome está em pagamentos do racha, então não pode sair da lista.";
    private const string InOrders = "Esse nome está num pedido da comanda, então não pode sair da lista.";
    private const string HasDebts = "Ainda tem gente devendo nesse racha. Dá pra apagar quando tudo estiver pago.";

    private static readonly string Full = $"O racha pode ter até {Group.MaxMembers} pessoas.";

    private static string Duplicate(string name) => $"Já tem {name} no racha. Use outro nome, como “{name} B.”.";

    public static RouteGroupBuilder MapGroups(this RouteGroupBuilder api)
    {
        var groups = api.MapGroup("/groups").WithTags("groups").RequireAuthorization();
        groups.MapGet("/", ListAsync);
        groups.MapPost("/", CreateAsync);
        groups.MapGet("/{groupId:guid}", GetAsync);
        groups.MapGet("/{groupId:guid}/history", HistoryAsync);
        groups.MapPost("/{groupId:guid}/members", AddMemberAsync);
        groups.MapPatch("/{groupId:guid}/members/{memberId:guid}", RenameMemberAsync);
        groups.MapGet("/{groupId:guid}/invite", InviteAsync);
        groups.MapPost("/{groupId:guid}/invite", RenewInviteAsync);
        groups.MapPost("/{groupId:guid}/members/{memberId:guid}/admin", GrantAdminAsync);
        groups.MapDelete("/{groupId:guid}/members/{memberId:guid}/admin", LeaveAdminAsync);
        groups.MapDelete("/{groupId:guid}/members/{memberId:guid}", RemoveMemberAsync);
        groups.MapPost("/{groupId:guid}/leave", LeaveAsync);
        groups.MapDelete("/{groupId:guid}", DeleteAsync);

        // A página do convite abre também para quem ainda não entrou: ela mostra o nome do
        // racha e os nomes sem conta, para a pessoa escolher o dela antes de entrar
        var invites = api.MapGroup("/invites").WithTags("invites").RequireRateLimiting(AccountsEndpoints.InviteRateLimit);
        invites.MapGet("/{token}", PreviewInviteAsync);
        invites.MapPost("/{token}/join", JoinAsync).RequireAuthorization();
        return api;
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> GrantAdminAsync(
        Guid groupId, Guid memberId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        return you is null
            ? Error(StatusCodes.Status404NotFound, NotFound)
            : Outcome(await service.GrantAdminAsync(you, memberId, cancellationToken));
    }

    // Deixar de ser admin: só a própria pessoa (ninguém tira a função de outra)
    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> LeaveAdminAsync(
        Guid groupId, Guid memberId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        return memberId != you.Id
            ? Error(StatusCodes.Status403Forbidden, AdminsStay)
            : Outcome(await service.LeaveAdminAsync(you, cancellationToken));
    }

    // Com replaceLinks, o convite e o link de consulta que a pessoa conhecia param de funcionar junto
    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> RemoveMemberAsync(
        Guid groupId, Guid memberId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken, bool replaceLinks = false)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        return you is null
            ? Error(StatusCodes.Status404NotFound, NotFound)
            : Outcome(await service.RemoveMemberAsync(you, memberId, replaceLinks, cancellationToken));
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> LeaveAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        await service.LeaveAsync(you, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, JsonHttpResult<ErrorResponse>>> DeleteAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        return you is null
            ? Error(StatusCodes.Status404NotFound, NotFound)
            : Outcome(await service.DeleteAsync(you, cancellationToken));
    }

    private static Results<NoContent, JsonHttpResult<ErrorResponse>> Outcome(AdminChange change) => change switch
    {
        AdminChange.Done => TypedResults.NoContent(),
        AdminChange.NotFound => Error(StatusCodes.Status404NotFound, PersonNotFound),
        AdminChange.NotAdmin => Error(StatusCodes.Status403Forbidden, OnlyAdmins),
        AdminChange.NoAccount => Error(StatusCodes.Status409Conflict, NoAccountAdmin),
        AdminChange.OtherAdmin => Error(StatusCodes.Status403Forbidden, AdminsStay),
        AdminChange.Yourself => Error(StatusCodes.Status409Conflict, NotYourself),
        AdminChange.InExpenses => Error(StatusCodes.Status409Conflict, InExpenses),
        AdminChange.InPayments => Error(StatusCodes.Status409Conflict, InPayments),
        AdminChange.InOrders => Error(StatusCodes.Status409Conflict, InOrders),
        AdminChange.HasDebts => Error(StatusCodes.Status409Conflict, HasDebts),
        _ => Error(StatusCodes.Status409Conflict, LastAdmin),
    };

    private static async Task<Results<Ok<InviteResponse>, JsonHttpResult<ErrorResponse>>> InviteAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        return TypedResults.Ok(new InviteResponse((await service.InviteUrlAsync(you.Group, cancellationToken)).ToString()));
    }

    private static async Task<Results<Ok<InviteResponse>, JsonHttpResult<ErrorResponse>>> RenewInviteAsync(
        Guid groupId, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        if (!you.IsAdmin)
        {
            return Error(StatusCodes.Status403Forbidden, OnlyAdminsRenew);
        }
        return TypedResults.Ok(new InviteResponse((await service.RenewInviteAsync(you, cancellationToken)).ToString()));
    }

    private static async Task<Results<Ok<InvitePreviewResponse>, JsonHttpResult<ErrorResponse>>> PreviewInviteAsync(
        string token, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var group = await service.FindByInviteAsync(token, cancellationToken);
        if (group is null)
        {
            return Error(StatusCodes.Status404NotFound, InvalidInvite);
        }
        var userId = principal.OptionalUserId();
        var alreadyIn = userId is not null && group.Members.Any(m => m.UserId == userId);
        var people = group.Members
            .Where(m => m.UserId is null)
            .OrderBy(m => m.NameKey, StringComparer.Ordinal)
            .Select(m => new InviteOptionResponse(m.Id, m.Name))
            .ToList();
        // O identificador do racha só vai para quem já está nele (para abrir o racha)
        return TypedResults.Ok(new InvitePreviewResponse(group.Name, KindName(group.Kind), people, alreadyIn ? group.Id : null));
    }

    private static async Task<Results<Ok<JoinResponse>, JsonHttpResult<ErrorResponse>, UnauthorizedHttpResult>> JoinAsync(
        string token, JoinRequest request, ClaimsPrincipal principal, RachaDbContext db, GroupService service, CancellationToken cancellationToken)
    {
        var group = await service.FindByInviteAsync(token, cancellationToken);
        if (group is null)
        {
            return Error(StatusCodes.Status404NotFound, InvalidInvite);
        }
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }
        string? name = null;
        if (request.MemberId is null)
        {
            if (request.Name is null)
            {
                return Error(StatusCodes.Status400BadRequest, ChooseSomeone);
            }
            name = MemberNames.Normalize(request.Name, User.NameMaxLength);
            if (name is null)
            {
                return Error(StatusCodes.Status400BadRequest, InvalidPersonName);
            }
        }

        var result = await service.JoinAsync(group, user, request.MemberId, name, cancellationToken);
        return result.Outcome switch
        {
            JoinOutcome.Joined or JoinOutcome.AlreadyMember => TypedResults.Ok(new JoinResponse(result.GroupId)),
            JoinOutcome.Taken => Error(StatusCodes.Status409Conflict, Taken),
            JoinOutcome.Full => Error(StatusCodes.Status409Conflict, Full),
            _ => Error(StatusCodes.Status409Conflict, Duplicate(name!)),
        };
    }

    private static async Task<Ok<List<GroupSummaryResponse>>> ListAsync(
        ClaimsPrincipal principal, RachaDbContext db, SettlementService settlements, CancellationToken cancellationToken)
    {
        var userId = principal.UserId();
        var rows = await db.Members.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderByDescending(m => m.Group.CreatedAt)
            .Select(m => new
            {
                m.Group.Id,
                m.Group.Name,
                m.Group.Kind,
                m.Group.SimplifyDebts,
                m.Group.ClosedAt,
                People = m.Group.Members.Count,
                Expenses = db.Expenses.Count(e => e.GroupId == m.GroupId && e.DeletedAt == null),
                // O seu saldo no racha: o que você pagou menos o que consumiu, mais o que você já
                // pagou a alguém, menos o que já recebeu
                Balance = db.ExpenseShares
                    .Where(s => s.MemberId == m.Id && db.Expenses.Any(e => e.Id == s.ExpenseId && e.DeletedAt == null))
                    .Sum(s => s.Paid - s.Total)
                    + db.Payments.Where(p => p.FromMemberId == m.Id && p.DeletedAt == null).Sum(p => p.Amount)
                    - db.Payments.Where(p => p.ToMemberId == m.Id && p.DeletedAt == null).Sum(p => p.Amount),
                // O total da comanda aberta, para o selo "Comanda aberta: R$ 112,00"
                Tab = db.TabOrders.Where(o => o.GroupId == m.GroupId && o.DeletedAt == null && o.ClosedExpenseId == null).Sum(o => o.Amount),
                HasTab = db.TabOrders.Any(o => o.GroupId == m.GroupId && o.DeletedAt == null && o.ClosedExpenseId == null),
            })
            .ToListAsync(cancellationToken);
        var statuses = await settlements.StatusesAsync(
            [.. rows.Where(r => r.Expenses > 0).Select(r => new GroupState(r.Id, r.Kind, r.SimplifyDebts, r.ClosedAt))], cancellationToken);
        return TypedResults.Ok(rows.Select(r => new GroupSummaryResponse(
            r.Id, r.Name, KindName(r.Kind), r.People, r.Expenses, r.Balance, statuses.GetValueOrDefault(r.Id, SettlementStatus.Open),
            r.HasTab ? r.Tab : null)).ToList());
    }

    private static async Task<Results<Created<GroupResponse>, JsonHttpResult<ErrorResponse>, UnauthorizedHttpResult>> CreateAsync(
        CreateGroupRequest request, ClaimsPrincipal principal, RachaDbContext db, GroupService service, CancellationToken cancellationToken)
    {
        var name = MemberNames.Normalize(request.Name, Group.NameMaxLength);
        if (name is null)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidGroupName);
        }
        if (ParseKind(request.Kind) is not { } kind)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidKind);
        }
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == principal.UserId(), cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }
        if (user.Name is null)
        {
            return Error(StatusCodes.Status400BadRequest, NoProfileName);
        }

        var people = new List<string>();
        var keys = new HashSet<string> { MemberNames.Key(user.Name) };
        foreach (var raw in request.People ?? [])
        {
            if (MemberNames.Normalize(raw, User.NameMaxLength) is not { } person)
            {
                return Error(StatusCodes.Status400BadRequest, InvalidPersonName);
            }
            if (!keys.Add(MemberNames.Key(person)))
            {
                return Error(StatusCodes.Status400BadRequest, Duplicate(person));
            }
            people.Add(person);
        }
        if (people.Count == 0)
        {
            return Error(StatusCodes.Status400BadRequest, NeedsPeople);
        }
        if (people.Count + 1 > Group.MaxMembers)
        {
            return Error(StatusCodes.Status400BadRequest, Full);
        }

        var group = await service.CreateAsync(user, user.Name, name, kind, people, cancellationToken);
        var you = group.Members.Single(m => m.UserId == user.Id);
        return TypedResults.Created($"/api/groups/{group.Id}", GroupResponse.From(group, group.Members, you));
    }

    private static async Task<Results<Ok<GroupResponse>, JsonHttpResult<ErrorResponse>>> GetAsync(
        Guid groupId, ClaimsPrincipal principal, RachaDbContext db, GroupService service, CancellationToken cancellationToken)
    {
        var you = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (you is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        var members = await db.Members.AsNoTracking().Where(m => m.GroupId == groupId).ToListAsync(cancellationToken);
        return TypedResults.Ok(GroupResponse.From(you.Group, members, you));
    }

    private static async Task<Results<Ok<List<HistoryEntryResponse>>, JsonHttpResult<ErrorResponse>>> HistoryAsync(
        Guid groupId, ClaimsPrincipal principal, RachaDbContext db, GroupService service, CancellationToken cancellationToken)
    {
        if (await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken) is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        var events = await db.GroupEvents.AsNoTracking()
            .Where(e => e.GroupId == groupId)
            .OrderByDescending(e => e.Sequence)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(events.Select(HistoryEntryResponse.From).ToList());
    }

    private static async Task<Results<Created<MemberResponse>, JsonHttpResult<ErrorResponse>>> AddMemberAsync(
        Guid groupId, MemberNameRequest request, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var actor = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (actor is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        if (MemberNames.Normalize(request.Name, User.NameMaxLength) is not { } name)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidPersonName);
        }
        var (result, member) = await service.AddMemberAsync(actor, name, cancellationToken);
        return result switch
        {
            MemberChange.Done => TypedResults.Created($"/api/groups/{groupId}/members/{member!.Id}", MemberResponse.From(member)),
            MemberChange.Full => Error(StatusCodes.Status409Conflict, Full),
            _ => Error(StatusCodes.Status409Conflict, Duplicate(name)),
        };
    }

    private static async Task<Results<Ok<MemberResponse>, JsonHttpResult<ErrorResponse>>> RenameMemberAsync(
        Guid groupId, Guid memberId, MemberNameRequest request, ClaimsPrincipal principal, GroupService service, CancellationToken cancellationToken)
    {
        var actor = await service.FindMembershipAsync(groupId, principal.UserId(), cancellationToken);
        if (actor is null)
        {
            return Error(StatusCodes.Status404NotFound, NotFound);
        }
        if (MemberNames.Normalize(request.Name, User.NameMaxLength) is not { } name)
        {
            return Error(StatusCodes.Status400BadRequest, InvalidPersonName);
        }
        var (result, member) = await service.RenameMemberAsync(actor, memberId, name, cancellationToken);
        return result switch
        {
            MemberChange.Done => TypedResults.Ok(MemberResponse.From(member!)),
            MemberChange.NotFound => Error(StatusCodes.Status404NotFound, PersonNotFound),
            MemberChange.NotYours => Error(StatusCodes.Status403Forbidden, NotYours),
            _ => Error(StatusCodes.Status409Conflict, Duplicate(name)),
        };
    }

    internal static string KindName(GroupKind kind) => kind == GroupKind.Quick ? "quick" : "ongoing";

    internal static GroupKind? ParseKind(string? kind) => kind switch
    {
        "quick" => GroupKind.Quick,
        "ongoing" => GroupKind.Ongoing,
        _ => null,
    };

    private static JsonHttpResult<ErrorResponse> Error(int status, string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: status);
}

/// <summary>Um racha novo: o nome, o tipo ("quick" ou "ongoing") e as outras pessoas.</summary>
public sealed record CreateGroupRequest(string? Name, string? Kind, IReadOnlyList<string>? People);

public sealed record MemberNameRequest(string? Name);

public sealed record InviteResponse(string Url);

/// <summary>O que a página do convite mostra: o racha e os nomes que ainda não têm conta.</summary>
public sealed record InvitePreviewResponse(string Name, string Kind, IReadOnlyList<InviteOptionResponse> People, Guid? GroupId);

public sealed record InviteOptionResponse(Guid Id, string Name);

/// <summary>Entrar pelo convite: o nome escolhido na lista (<see cref="MemberId"/>) ou um nome novo.</summary>
public sealed record JoinRequest(Guid? MemberId, string? Name);

public sealed record JoinResponse(Guid GroupId);

/// <summary>Um racha na lista do início, com quantas contas tem, o seu saldo nele e se já se encerrou.</summary>
/// <param name="Status">"open", "settled" (rápido com tudo pago) ou "closedWithPending" (veja <see cref="SettlementStatus"/>).</param>
/// <param name="OpenTab">O total da comanda aberta, ou null sem comanda.</param>
public sealed record GroupSummaryResponse(
    Guid Id, string Name, string Kind, int People, int Expenses, long YourBalance, string Status, long? OpenTab = null);

public sealed record MemberResponse(Guid Id, string Name, bool HasAccount, bool IsAdmin)
{
    public static MemberResponse From(Member member) => new(member.Id, member.Name, member.UserId is not null, member.IsAdmin);
}

/// <summary>Um racha, com as pessoas e quem você é nele (<see cref="You"/>).</summary>
public sealed record GroupResponse(
    Guid Id, string Name, string Kind, DateTimeOffset CreatedAt, Guid You, IReadOnlyList<MemberResponse> Members)
{
    public static GroupResponse From(Group group, IEnumerable<Member> members, Member you) => new(
        group.Id,
        group.Name,
        GroupsEndpoints.KindName(group.Kind),
        group.CreatedAt,
        you.Id,
        [.. members.OrderBy(m => m.NameKey, StringComparer.Ordinal).Select(MemberResponse.From)]);
}

/// <summary>Uma linha do histórico; o texto é montado no site a partir do tipo e dos dados.</summary>
public sealed record HistoryEntryResponse(Guid Id, DateTimeOffset At, Guid? ActorId, string Type, JsonElement Data)
{
    public static HistoryEntryResponse From(GroupEvent entry)
    {
        using var data = JsonDocument.Parse(entry.Data);
        return new(entry.Id, entry.At, entry.ActorMemberId, entry.Type, data.RootElement.Clone());
    }
}
