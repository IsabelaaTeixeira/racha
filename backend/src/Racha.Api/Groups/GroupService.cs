using Microsoft.EntityFrameworkCore;
using Npgsql;
using Racha.Api.Accounts;
using Racha.Api.Data;
using Racha.Api.Settling;

namespace Racha.Api.Groups;

public enum MemberChange
{
    Done,
    DuplicateName,
    Full,
    NotFound,

    /// <summary>Mudar o nome de outra pessoa que tem conta: só ela muda o próprio nome.</summary>
    NotYours,
}

public enum JoinOutcome
{
    Joined,
    AlreadyMember,

    /// <summary>O nome escolhido já foi assumido por outra pessoa (ou não está no racha).</summary>
    Taken,
    DuplicateName,
    Full,
}

public sealed record JoinResult(JoinOutcome Outcome, Guid GroupId);

public enum AdminChange
{
    Done,
    NotFound,

    /// <summary>Quem pede não é admin.</summary>
    NotAdmin,

    /// <summary>Só quem tem conta pode ser admin.</summary>
    NoAccount,

    /// <summary>Um admin não tira outro admin (decisão de 20/11/2026).</summary>
    OtherAdmin,

    /// <summary>Tirar a si mesmo: para isso existe "Sair do racha".</summary>
    Yourself,

    /// <summary>O racha ficaria sem admin.</summary>
    LastAdmin,

    /// <summary>O nome está em alguma conta: sem ele, a conta deixaria de fechar.</summary>
    InExpenses,

    /// <summary>O nome está em algum pagamento marcado.</summary>
    InPayments,

    /// <summary>O nome está num pedido da comanda aberta.</summary>
    InOrders,

    /// <summary>Alguém ainda deve no racha.</summary>
    HasDebts,
}

/// <summary>
/// As regras dos rachas e das pessoas deles. Toda mudança entra no histórico do racha, na
/// mesma gravação que a mudança.
/// </summary>
public sealed class GroupService(RachaDbContext db, TimeProvider time, InviteLinks invites, SettlementService settlements)
{
    /// <summary>
    /// A pessoa que o usuário é naquele racha, ou null se ele não está no racha (ou o racha não
    /// existe: as duas respostas são iguais, para não revelar quais rachas existem).
    /// </summary>
    public Task<Member?> FindMembershipAsync(Guid groupId, Guid userId, CancellationToken cancellationToken) =>
        db.Members.Include(m => m.Group).SingleOrDefaultAsync(m => m.GroupId == groupId && m.UserId == userId, cancellationToken);

    /// <summary>
    /// Cria o racha com quem o criou (admin, com o nome do perfil) e as outras pessoas, só com
    /// o nome. Os nomes já chegam limpos e sem repetição.
    /// </summary>
    public async Task<Group> CreateAsync(
        User creator, string creatorName, string name, GroupKind kind, IReadOnlyList<string> people, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var group = new Group { Id = Guid.CreateVersion7(now), Name = name, Kind = kind, CreatedAt = now };
        group.InviteTokenHash = invites.Hash(group.Id, group.InviteVersion);
        var you = NewMember(group, creatorName, now);
        you.UserId = creator.Id;
        you.IsAdmin = true;
        group.Members.Add(you);
        foreach (var person in people)
        {
            group.Members.Add(NewMember(group, person, now));
        }
        db.Groups.Add(group);
        Record(group.Id, you.Id, GroupEventTypes.Created, new { people }, now);
        await db.SaveChangesAsync(cancellationToken);
        return group;
    }

    /// <summary>Acrescenta uma pessoa só com o nome (qualquer pessoa do racha com conta pode).</summary>
    public async Task<(MemberChange Result, Member? Member)> AddMemberAsync(
        Member actor, string name, CancellationToken cancellationToken)
    {
        var members = await db.Members.Where(m => m.GroupId == actor.GroupId).Select(m => m.NameKey).ToListAsync(cancellationToken);
        if (members.Count >= Group.MaxMembers)
        {
            return (MemberChange.Full, null);
        }
        if (members.Contains(MemberNames.Key(name)))
        {
            return (MemberChange.DuplicateName, null);
        }

        var now = time.GetUtcNow();
        var member = NewMember(actor.Group, name, now);
        db.Members.Add(member);
        Record(actor.GroupId, actor.Id, GroupEventTypes.MemberAdded, new { memberId = member.Id, name }, now);
        return await SaveOrDuplicateAsync(member, cancellationToken);
    }

    /// <summary>
    /// Corrige o nome de uma pessoa do racha. O de quem não tem conta, qualquer pessoa do racha
    /// corrige; o de quem tem conta, só ela mesma.
    /// </summary>
    public async Task<(MemberChange Result, Member? Member)> RenameMemberAsync(
        Member actor, Guid memberId, string name, CancellationToken cancellationToken)
    {
        var member = await db.Members.SingleOrDefaultAsync(m => m.Id == memberId && m.GroupId == actor.GroupId, cancellationToken);
        if (member is null)
        {
            return (MemberChange.NotFound, null);
        }
        if (member.UserId is not null && member.UserId != actor.UserId)
        {
            return (MemberChange.NotYours, null);
        }
        if (member.Name == name)
        {
            return (MemberChange.Done, member);
        }
        var key = MemberNames.Key(name);
        if (await db.Members.AnyAsync(m => m.GroupId == actor.GroupId && m.Id != member.Id && m.NameKey == key, cancellationToken))
        {
            return (MemberChange.DuplicateName, null);
        }

        var now = time.GetUtcNow();
        Record(actor.GroupId, actor.Id, GroupEventTypes.MemberRenamed, new { memberId = member.Id, from = member.Name, to = name }, now);
        member.Name = name;
        member.NameKey = key;
        return await SaveOrDuplicateAsync(member, cancellationToken);
    }

    /// <summary>O link de convite atual do racha (qualquer pessoa do racha pode copiar).</summary>
    public async Task<Uri> InviteUrlAsync(Group group, CancellationToken cancellationToken)
    {
        // Um racha de antes do convite existir ganha o hash do link na primeira vez
        if (group.InviteTokenHash is null)
        {
            group.InviteTokenHash = invites.Hash(group.Id, group.InviteVersion);
            await db.SaveChangesAsync(cancellationToken);
        }
        return invites.Url(group.Id, group.InviteVersion);
    }

    /// <summary>Gera um link novo (só admin): o antigo para de valer, caso tenha vazado.</summary>
    public async Task<Uri> RenewInviteAsync(Member admin, CancellationToken cancellationToken)
    {
        var group = admin.Group;
        invites.ReplaceInvite(group);
        Record(group.Id, admin.Id, GroupEventTypes.InviteRenewed, new { }, time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return invites.Url(group.Id, group.InviteVersion);
    }

    /// <summary>O racha de um link de convite, com as pessoas, ou null se o link não vale.</summary>
    public async Task<Group?> FindByInviteAsync(string? token, CancellationToken cancellationToken)
    {
        var hash = InviteLinks.HashOf(token);
        if (hash is null)
        {
            return null;
        }
        return await db.Groups.Include(g => g.Members).SingleOrDefaultAsync(g => g.InviteTokenHash == hash, cancellationToken);
    }

    /// <summary>
    /// Entra no racha pelo convite: assumindo um nome sem conta (na hora, sem aprovação, e com
    /// registro no histórico, decisão de 20/11/2026) ou como pessoa nova, com o nome digitado.
    /// </summary>
    public async Task<JoinResult> JoinAsync(Group group, User user, Guid? memberId, string? newName, CancellationToken cancellationToken)
    {
        if (group.Members.Any(m => m.UserId == user.Id))
        {
            return new JoinResult(JoinOutcome.AlreadyMember, group.Id);
        }
        var now = time.GetUtcNow();

        if (memberId is { } id)
        {
            // Assume o nome só se ninguém assumiu antes: duas pessoas escolhendo o mesmo nome ao
            // mesmo tempo não ficam as duas com ele. Se um admin tinha informado uma chave Pix e a
            // conta já tem a dela, a chave em que o nome recebe muda aqui
            int claimed;
            var hasPix = user.PixKey is not null;
            try
            {
                claimed = await db.Members
                    .Where(m => m.Id == id && m.GroupId == group.Id && m.UserId == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(m => m.UserId, user.Id).SetProperty(m => m.AddedAt, now)
                        .SetProperty(m => m.PixChangedAt, m => hasPix && m.PixKey != null ? now : m.PixChangedAt), cancellationToken);
            }
            catch (Exception error) when (IsUniqueViolation(error))
            {
                // A mesma conta assumiu outro nome deste racha ao mesmo tempo (a trava do banco
                // não deixa uma conta ser duas pessoas no mesmo racha)
                return new JoinResult(JoinOutcome.AlreadyMember, group.Id);
            }
            if (claimed == 0)
            {
                return new JoinResult(JoinOutcome.Taken, group.Id);
            }
            var name = group.Members.Single(m => m.Id == id).Name;
            Record(group.Id, id, GroupEventTypes.MemberClaimed, new { memberId = id, name, account = user.Name }, now);
            await db.SaveChangesAsync(cancellationToken);
            await MakeAdminIfNoneAsync(group, id, name, now, cancellationToken);
            return new JoinResult(JoinOutcome.Joined, group.Id);
        }

        if (group.Members.Count >= Group.MaxMembers)
        {
            return new JoinResult(JoinOutcome.Full, group.Id);
        }
        if (group.Members.Any(m => m.NameKey == MemberNames.Key(newName!)))
        {
            return new JoinResult(JoinOutcome.DuplicateName, group.Id);
        }
        var member = NewMember(group, newName!, now);
        member.UserId = user.Id;
        db.Members.Add(member);
        Record(group.Id, member.Id, GroupEventTypes.MemberJoined, new { memberId = member.Id, name = newName }, now);
        var (result, _) = await SaveOrDuplicateAsync(member, cancellationToken);
        if (result != MemberChange.Done)
        {
            return new JoinResult(JoinOutcome.DuplicateName, group.Id);
        }
        await MakeAdminIfNoneAsync(group, member.Id, member.Name, now, cancellationToken);
        return new JoinResult(JoinOutcome.Joined, group.Id);
    }

    /// <summary>Um admin torna admin outra pessoa com conta (dividir a função, ou passar, se depois deixar).</summary>
    public async Task<AdminChange> GrantAdminAsync(Member actor, Guid memberId, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return AdminChange.NotAdmin;
        }
        var member = await db.Members.SingleOrDefaultAsync(m => m.Id == memberId && m.GroupId == actor.GroupId, cancellationToken);
        if (member is null)
        {
            return AdminChange.NotFound;
        }
        if (member.UserId is null)
        {
            return AdminChange.NoAccount;
        }
        if (member.IsAdmin)
        {
            return AdminChange.Done;
        }
        member.IsAdmin = true;
        Record(actor.GroupId, actor.Id, GroupEventTypes.AdminGranted, new { memberId = member.Id, name = member.Name }, time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return AdminChange.Done;
    }

    /// <summary>
    /// Um admin deixa a função, desde que sobre outro admin. Ninguém tira a função de outra
    /// pessoa: cada admin deixa por conta própria (decisão de 20/11/2026).
    /// </summary>
    public async Task<AdminChange> LeaveAdminAsync(Member actor, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return AdminChange.Done;
        }
        if (!await db.Members.AnyAsync(m => m.GroupId == actor.GroupId && m.Id != actor.Id && m.IsAdmin && m.UserId != null, cancellationToken))
        {
            return AdminChange.LastAdmin;
        }
        actor.IsAdmin = false;
        Record(actor.GroupId, actor.Id, GroupEventTypes.AdminLeft, new { memberId = actor.Id }, time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return AdminChange.Done;
    }

    /// <summary>
    /// Um admin tira alguém do racha (decisão de 20/11/2026). Quem tem conta perde o acesso, e o
    /// nome (com o que deve ou tem a receber) fica no racha, sem conta: é também o jeito de
    /// desfazer quando alguém assume o nome errado pelo convite. Um nome sem conta sai da lista.
    /// </summary>
    public async Task<AdminChange> RemoveMemberAsync(Member actor, Guid memberId, bool replaceLinks, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return AdminChange.NotAdmin;
        }
        if (memberId == actor.Id)
        {
            return AdminChange.Yourself;
        }
        var member = await db.Members.Include(m => m.User).SingleOrDefaultAsync(m => m.Id == memberId && m.GroupId == actor.GroupId, cancellationToken);
        if (member is null)
        {
            return AdminChange.NotFound;
        }
        if (member.IsAdmin)
        {
            return AdminChange.OtherAdmin;
        }

        var now = time.GetUtcNow();
        if (member.UserId is not null)
        {
            Record(actor.GroupId, actor.Id, GroupEventTypes.MemberRemoved, new { memberId = member.Id, name = member.Name, account = member.User?.Name }, now);
            MarkPixGone(member, member.User, now);
            member.UserId = null;
            member.User = null;
        }
        else
        {
            // Um nome que está em alguma conta não pode sumir, ou a conta deixaria de fechar
            // (decisão de 20/11/2026)
            if (await db.Expenses.AnyAsync(e => e.DeletedAt == null && e.Shares.Any(s => s.MemberId == member.Id), cancellationToken))
            {
                return AdminChange.InExpenses;
            }
            // Um pagamento também (a conta pode ter sido apagada depois, e a dívida virou ao contrário)
            if (await db.Payments.AnyAsync(p => p.DeletedAt == null && (p.FromMemberId == member.Id || p.ToMemberId == member.Id), cancellationToken))
            {
                return AdminChange.InPayments;
            }
            // Um pedido da comanda também (ele vai virar item de uma conta)
            if (await db.TabOrders.AnyAsync(
                o => o.GroupId == actor.GroupId && o.DeletedAt == null && o.ClosedExpenseId == null && o.Consumers.Any(c => c.MemberId == member.Id),
                cancellationToken))
            {
                return AdminChange.InOrders;
            }
            // As contas e os pagamentos apagados em que o nome aparece, guardados só para desfazer,
            // vão embora de vez
            await db.Expenses
                .Where(e => e.GroupId == actor.GroupId && e.DeletedAt != null && e.Shares.Any(s => s.MemberId == member.Id))
                .ExecuteDeleteAsync(cancellationToken);
            await db.Payments
                .Where(p => p.GroupId == actor.GroupId && p.DeletedAt != null && (p.FromMemberId == member.Id || p.ToMemberId == member.Id))
                .ExecuteDeleteAsync(cancellationToken);
            await db.TabOrders
                .Where(o => o.GroupId == actor.GroupId && (o.DeletedAt != null || o.ClosedExpenseId != null) && o.Consumers.Any(c => c.MemberId == member.Id))
                .ExecuteDeleteAsync(cancellationToken);
            Record(actor.GroupId, actor.Id, GroupEventTypes.MemberDeleted, new { memberId = member.Id, name = member.Name }, now);
            db.Members.Remove(member);
        }
        if (replaceLinks)
        {
            invites.ReplaceInvite(actor.Group);
            Record(actor.GroupId, actor.Id, GroupEventTypes.InviteRenewed, new { }, now);
            invites.ReplaceView(actor.Group);
            Record(actor.GroupId, actor.Id, GroupEventTypes.LinkReplaced, new { }, now);
        }
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when ((error.InnerException as PostgresException)?.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            // Alguém lançou uma conta (ou marcou um pagamento) com o nome no mesmo instante: a
            // trava do banco segura o nome
            db.ChangeTracker.Clear();
            return AdminChange.InExpenses;
        }
        return AdminChange.Done;
    }

    /// <summary>
    /// Sair do racha: a pessoa deixa de ver o racha, e o nome (com o saldo) continua nele, sem
    /// conta. Se era o último admin, a função passa sozinha para quem tem conta e está no racha há
    /// mais tempo; se não sobrou ninguém com conta, fica com a próxima pessoa que entrar pelo convite.
    /// </summary>
    public async Task LeaveAsync(Member actor, CancellationToken cancellationToken)
    {
        // Duas linhas no histórico ("saiu" e, se for o caso, "virou admin"), nessa ordem: cada uma
        // é gravada na sua vez, porque numa gravação só o banco não garante a ordem. A transação
        // mantém tudo ou nada.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LeaveWithinTransactionAsync(actor, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// O mesmo que <see cref="LeaveAsync"/>, dentro de uma transação que quem chama abriu (excluir
    /// a conta tira a pessoa de todos os rachas numa transação só).
    /// </summary>
    internal async Task LeaveWithinTransactionAsync(Member actor, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var wasAdmin = actor.IsAdmin;
        MarkPixGone(actor, await db.Users.SingleOrDefaultAsync(u => u.Id == actor.UserId, cancellationToken), now);
        actor.UserId = null;
        actor.IsAdmin = false;
        Record(actor.GroupId, actor.Id, GroupEventTypes.MemberLeft, new { memberId = actor.Id, name = actor.Name }, now);
        await db.SaveChangesAsync(cancellationToken);

        if (wasAdmin)
        {
            var others = await db.Members
                .Where(m => m.GroupId == actor.GroupId && m.Id != actor.Id && m.UserId != null)
                .OrderBy(m => m.AddedAt).ThenBy(m => m.Id)
                .ToListAsync(cancellationToken);
            if (others.Count > 0 && !others.Any(m => m.IsAdmin))
            {
                var next = others[0];
                next.IsAdmin = true;
                Record(actor.GroupId, actor.Id, GroupEventTypes.AdminGranted, new { memberId = next.Id, name = next.Name, automatic = true }, now);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }

    // Quem recebia pela chave da conta deixa de receber por ela: se um admin informar outra para o
    // nome, quem deve é avisado da troca
    private static void MarkPixGone(Member member, User? user, DateTimeOffset now)
    {
        if (user?.PixKey is not null)
        {
            member.PixChangedAt = now;
        }
    }

    /// <summary>Apaga o racha inteiro, para todo mundo e sem volta (só admin).</summary>
    public async Task<AdminChange> DeleteAsync(Member actor, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return AdminChange.NotAdmin;
        }
        // Só quando ninguém deve nada (decisão de 20/11/2026): ninguém perde o registro do que tem
        // a receber
        if ((await settlements.LoadAsync(actor.Group, cancellationToken)).Settlement.Debts.Count > 0)
        {
            return AdminChange.HasDebts;
        }
        // As contas, os pagamentos e a comanda saem antes: o banco não deixa uma pessoa sumir enquanto ela
        // está em alguma conta ou pagamento, nem no meio de apagar o racha inteiro
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await DeleteWithinTransactionAsync(actor.GroupId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AdminChange.Done;
    }

    /// <summary>Apaga o racha e tudo o que é dele, dentro de uma transação que quem chama abriu.</summary>
    internal async Task DeleteWithinTransactionAsync(Guid groupId, CancellationToken cancellationToken)
    {
        await db.Payments.Where(p => p.GroupId == groupId).ExecuteDeleteAsync(cancellationToken);
        await db.TabOrders.Where(o => o.GroupId == groupId).ExecuteDeleteAsync(cancellationToken);
        await db.Expenses.Where(e => e.GroupId == groupId).ExecuteDeleteAsync(cancellationToken);
        await db.Groups.Where(g => g.Id == groupId).ExecuteDeleteAsync(cancellationToken);
    }

    // Um racha sem admin (o último saiu e ninguém mais tinha conta): quem entra pelo convite assume a função
    private async Task MakeAdminIfNoneAsync(Group group, Guid memberId, string name, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Members.AnyAsync(m => m.GroupId == group.Id && m.IsAdmin && m.UserId != null, cancellationToken))
        {
            return;
        }
        await db.Members.Where(m => m.Id == memberId).ExecuteUpdateAsync(set => set.SetProperty(m => m.IsAdmin, true), cancellationToken);
        Record(group.Id, memberId, GroupEventTypes.AdminGranted, new { memberId, name, automatic = true }, now);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<(MemberChange, Member?)> SaveOrDuplicateAsync(Member member, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return (MemberChange.Done, member);
        }
        catch (Exception error) when (IsUniqueViolation(error))
        {
            // Outra pessoa do racha usou o mesmo nome ao mesmo tempo
            db.ChangeTracker.Clear();
            return (MemberChange.DuplicateName, null);
        }
    }

    private static bool IsUniqueViolation(Exception error) =>
        (error as PostgresException ?? error.InnerException as PostgresException) is { SqlState: PostgresErrorCodes.UniqueViolation };

    private static Member NewMember(Group group, string name, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        GroupId = group.Id,
        Name = name,
        NameKey = MemberNames.Key(name),
        AddedAt = now,
    };

    private void Record(Guid groupId, Guid actorMemberId, string type, object data, DateTimeOffset now) =>
        db.GroupEvents.Add(GroupEvent.Of(groupId, actorMemberId, type, data, now));
}
