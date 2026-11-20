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

/// <summary>
/// As regras dos rachas e das pessoas deles. Toda mudança entra no histórico do racha, na
/// mesma gravação que a mudança.
/// </summary>
public sealed class GroupService(RachaDbContext db, TimeProvider time)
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

    private async Task<(MemberChange, Member?)> SaveOrDuplicateAsync(Member member, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return (MemberChange.Done, member);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Outra pessoa do racha usou o mesmo nome ao mesmo tempo
            db.ChangeTracker.Clear();
            return (MemberChange.DuplicateName, null);
        }
    }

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
