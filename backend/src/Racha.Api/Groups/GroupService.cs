using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Racha.Api.Accounts;
using Racha.Api.Data;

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

/// <summary>
/// As regras dos rachas e das pessoas deles. Toda mudança entra no histórico do racha, na
/// mesma gravação que a mudança.
/// </summary>
public sealed class GroupService(RachaDbContext db, TimeProvider time, InviteLinks invites)
{
    private static readonly JsonSerializerOptions EventJson = new(JsonSerializerDefaults.Web);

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
        group.InviteVersion++;
        group.InviteTokenHash = invites.Hash(group.Id, group.InviteVersion);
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
            // mesmo tempo não ficam as duas com ele
            int claimed;
            try
            {
                claimed = await db.Members
                    .Where(m => m.Id == id && m.GroupId == group.Id && m.UserId == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(m => m.UserId, user.Id).SetProperty(m => m.AddedAt, now), cancellationToken);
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
        return new JoinResult(result == MemberChange.Done ? JoinOutcome.Joined : JoinOutcome.DuplicateName, group.Id);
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
        db.GroupEvents.Add(new GroupEvent
        {
            Id = Guid.CreateVersion7(now),
            GroupId = groupId,
            At = now,
            ActorMemberId = actorMemberId,
            Type = type,
            Data = JsonSerializer.Serialize(data, EventJson),
        });
}
