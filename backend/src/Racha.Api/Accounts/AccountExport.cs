using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Data;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Settling;
using Racha.Api.Tabs;

namespace Racha.Api.Accounts;

/// <summary>
/// Exportar os dados (decisão de 22/12/2026): um arquivo JSON, baixado na hora pelo perfil, com
/// o que a pessoa vê no app. Não pede login de novo, porque não mostra nada além do que ela já
/// vê: a chave Pix sai mascarada, como na tela, e nenhum token ou hash sai do banco.
/// </summary>
public sealed class AccountExportService(
    RachaDbContext db,
    ExpenseService expenses,
    SettlementService settlements,
    TabService tabs,
    PixService pix,
    TimeProvider time)
{
    public const int FormatVersion = 1;

    /// <summary>
    /// JSON indentado e com acentos legíveis, para quem abrir o arquivo num editor de texto. Os
    /// caracteres que mudam o sentido em HTML (&lt;, &gt;, &amp;, aspas) continuam escapados.
    /// </summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    private const string About =
        "Os seus dados no Racha. Valores em centavos de real (1990 = R$ 19,90). Datas e horas em UTC. " +
        "Em cada racha, as pessoas aparecem pelo identificador (id) da lista “members”, e “you” é você. " +
        "A chave Pix sai escondida em parte, como no app.";

    /// <summary>O nome do arquivo baixado, com a data (em UTC) da exportação.</summary>
    public string FileName() => $"racha-dados-{time.GetUtcNow():yyyy-MM-dd}.json";

    public async Task<AccountExport> BuildAsync(User user, Guid? currentSessionId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var key = pix.OwnKey(user);
        var account = new AccountData(
            user.Email,
            user.Name,
            user.CreatedAt,
            user.TermsAcceptedAt,
            user.GoogleSubject is not null,
            key is null ? null : new PixKeyData(key.Type, key.Masked, user.PixUpdatedAt));
        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => s.UserId == user.Id && s.ExpiresAt > now)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(s => new SessionData(s.CreatedAt, s.ExpiresAt, s.Id == currentSessionId))
            .ToListAsync(cancellationToken);
        var memberships = await db.Members.AsNoTracking().Include(m => m.Group)
            .Where(m => m.UserId == user.Id)
            .OrderBy(m => m.Group.CreatedAt).ThenBy(m => m.GroupId)
            .ToListAsync(cancellationToken);
        var groups = new List<GroupData>(memberships.Count);
        foreach (var you in memberships)
        {
            groups.Add(await GroupAsync(you, cancellationToken));
        }
        return new AccountExport(About, FormatVersion, now, account, sessions, groups);
    }

    private async Task<GroupData> GroupAsync(Member you, CancellationToken cancellationToken)
    {
        var group = you.Group;
        var members = await db.Members.AsNoTracking()
            .Where(m => m.GroupId == group.Id)
            .OrderBy(m => m.NameKey)
            .Select(m => new MemberData(m.Id, m.Name, m.UserId != null, m.IsAdmin, m.AddedAt))
            .ToListAsync(cancellationToken);
        // Da mais antiga para a mais recente, como um extrato
        var groupExpenses = (await expenses.ListAsync(group.Id, cancellationToken))
            .OrderBy(e => e.Date).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .Select(ExpenseData.From)
            .ToList();
        var view = await settlements.LoadAsync(group, cancellationToken);
        var payments = view.Payments
            .OrderBy(p => p.RecordedAt).ThenBy(p => p.Id)
            .Select(p => new PaymentData(p.Id, p.FromMemberId, p.ToMemberId, p.Amount, p.RecordedByMemberId, p.RecordedAt))
            .ToList();
        var orders = (await tabs.ListAsync(group.Id, cancellationToken))
            .Select(o => new OrderData(
                o.Id, o.Description, o.Amount, [.. o.Consumers.OrderBy(c => c.Position).Select(c => c.MemberId)], o.CreatedByMemberId, o.CreatedAt))
            .ToList();
        var history = await db.GroupEvents.AsNoTracking()
            .Where(e => e.GroupId == group.Id)
            .OrderBy(e => e.Sequence)
            .ToListAsync(cancellationToken);
        return new GroupData(
            group.Id,
            group.Name,
            GroupsEndpoints.KindName(group.Kind),
            group.Currency,
            group.CreatedAt,
            group.ClosedAt,
            group.SimplifyDebts,
            you.Id,
            members,
            groupExpenses,
            payments,
            orders,
            [.. view.Settlement.Debts.Select(d => new DebtData(d.From, d.To, d.Amount))],
            [.. history.Select(HistoryEntryResponse.From)]);
    }
}

/// <summary>O arquivo exportado. <see cref="Version"/> muda se o formato mudar.</summary>
public sealed record AccountExport(
    string About, int Version, DateTimeOffset ExportedAt, AccountData Account, IReadOnlyList<SessionData> Sessions, IReadOnlyList<GroupData> Groups);

/// <param name="GoogleLinked">Se a conta já entrou com o Google (o identificador do Google não sai).</param>
public sealed record AccountData(
    string Email, string? Name, DateTimeOffset CreatedAt, DateTimeOffset? TermsAcceptedAt, bool GoogleLinked, PixKeyData? PixKey);

public sealed record PixKeyData(string Type, string Masked, DateTimeOffset? UpdatedAt);

/// <summary>Um aparelho conectado: quando entrou e até quando vale (o token não sai).</summary>
public sealed record SessionData(DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, bool ThisDevice);

public sealed record GroupData(
    Guid Id,
    string Name,
    string Kind,
    string Currency,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt,
    bool SimplifyDebts,
    Guid You,
    IReadOnlyList<MemberData> Members,
    IReadOnlyList<ExpenseData> Expenses,
    IReadOnlyList<PaymentData> Payments,
    IReadOnlyList<OrderData> OpenTab,
    IReadOnlyList<DebtData> Debts,
    IReadOnlyList<HistoryEntryResponse> History);

public sealed record MemberData(Guid Id, string Name, bool HasAccount, bool IsAdmin, DateTimeOffset AddedAt);

public sealed record ExpenseData(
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
    DateTimeOffset UpdatedAt)
{
    public static ExpenseData From(Expense expense) => new(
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
        expense.UpdatedAt);
}

public sealed record PaymentData(Guid Id, Guid From, Guid To, long Amount, Guid? RecordedById, DateTimeOffset RecordedAt);

public sealed record OrderData(Guid Id, string? Description, long Amount, IReadOnlyList<Guid> Consumers, Guid? CreatedById, DateTimeOffset CreatedAt);

public sealed record DebtData(Guid From, Guid To, long Amount);
