using System.Text;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Settling;
using Racha.Api.Tabs;
using Racha.Api.Visits;

namespace Racha.Api.Data;

/// <summary>
/// O acesso ao banco pelo Entity Framework Core. Cada mudança de tabela entra por uma
/// migration (pasta Data/Migrations), gerada com "dotnet ef migrations add".
/// </summary>
public sealed class RachaDbContext(DbContextOptions<RachaDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<LoginLink> LoginLinks => Set<LoginLink>();
    public DbSet<LoginCodeFailure> LoginCodeFailures => Set<LoginCodeFailure>();
    public DbSet<DeletedAccount> DeletedAccounts => Set<DeletedAccount>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<GroupEvent> GroupEvents => Set<GroupEvent>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<ExpenseShare> ExpenseShares => Set<ExpenseShare>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<TabOrder> TabOrders => Set<TabOrder>();
    public DbSet<TabOrderConsumer> TabOrderConsumers => Set<TabOrderConsumer>();
    public DbSet<DailyVisit> DailyVisits => Set<DailyVisit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.Property(u => u.Email).HasMaxLength(User.EmailMaxLength);
            user.Property(u => u.Name).HasMaxLength(User.NameMaxLength);
            user.HasIndex(u => u.Email).IsUnique();
            user.Property(u => u.GoogleSubject).HasMaxLength(255);
            user.HasIndex(u => u.GoogleSubject).IsUnique();
        });

        modelBuilder.Entity<Session>(session =>
        {
            session.HasIndex(s => s.TokenHash).IsUnique();
            session.HasIndex(s => s.ExpiresAt);
            session.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LoginLink>(link =>
        {
            link.Property(l => l.Email).HasMaxLength(User.EmailMaxLength);
            link.HasIndex(l => l.TokenHash).IsUnique();
            // Para contar quantos links um e-mail pediu nos últimos minutos
            link.HasIndex(l => new { l.Email, l.CreatedAt });
            link.HasIndex(l => l.ExpiresAt);
        });

        modelBuilder.Entity<LoginCodeFailure>(failure =>
        {
            failure.Property(f => f.Email).HasMaxLength(User.EmailMaxLength);
            // Para contar as tentativas erradas de um e-mail nas últimas 24 horas
            failure.HasIndex(f => new { f.Email, f.FailedAt });
            failure.HasIndex(f => f.FailedAt);
        });

        modelBuilder.Entity<DeletedAccount>(deleted =>
        {
            // O identificador é o da conta que existia: nenhuma linha de users aponta para cá
            deleted.HasKey(d => d.UserId);
            deleted.Property(d => d.UserId).ValueGeneratedNever();
            deleted.HasIndex(d => d.DeletedAt);
        });

        modelBuilder.Entity<DailyVisit>(visits =>
        {
            // Um total por dia e grupo de páginas; nada liga essas linhas a uma pessoa
            visits.HasKey(v => new { v.Day, v.Page });
            visits.Property(v => v.Page).HasMaxLength(DailyVisit.PageMaxLength);
        });

        modelBuilder.Entity<Group>(group =>
        {
            group.Property(g => g.Name).HasMaxLength(Group.NameMaxLength);
            group.Property(g => g.Kind).HasConversion<string>().HasMaxLength(16);
            group.Property(g => g.Currency).HasMaxLength(3);
            // Para achar o racha de um link de convite
            group.HasIndex(g => g.InviteTokenHash).IsUnique();
            group.HasMany(g => g.Members).WithOne(m => m.Group).HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Member>(member =>
        {
            member.Property(m => m.Name).HasMaxLength(User.NameMaxLength);
            member.Property(m => m.NameKey).HasMaxLength(User.NameMaxLength);
            // Não há duas "Aline" no mesmo racha, nem a mesma conta duas vezes
            member.HasIndex(m => new { m.GroupId, m.NameKey }).IsUnique();
            member.HasIndex(m => new { m.GroupId, m.UserId }).IsUnique().HasFilter("user_id IS NOT NULL");
            // Para listar os rachas de uma conta
            member.HasIndex(m => m.UserId);
            // Se um dia a conta for apagada, a pessoa continua no racha pelo nome
            member.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<GroupEvent>(entry =>
        {
            entry.Property(e => e.Type).HasMaxLength(40);
            entry.Property(e => e.Data).HasColumnType("jsonb");
            entry.Property(e => e.Sequence).UseIdentityAlwaysColumn();
            entry.HasIndex(e => new { e.GroupId, e.Sequence });
            entry.HasOne<Group>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Expense>(expense =>
        {
            expense.Property(e => e.Description).HasMaxLength(Expense.DescriptionMaxLength);
            expense.Property(e => e.Split).HasColumnType("jsonb");
            expense.Property(e => e.Payment).HasColumnType("jsonb");
            expense.Property(e => e.UndoKind).HasMaxLength(16);
            expense.Property(e => e.UndoSnapshot).HasColumnType("jsonb");
            // Duas edições ao mesmo tempo: a gravação confere a versão, e só a primeira passa
            expense.Property(e => e.Version).IsConcurrencyToken();
            // Para listar as contas de um racha, da mais recente para a mais antiga
            expense.HasIndex(e => new { e.GroupId, e.Date });
            // Para a limpeza achar as contas apagadas
            expense.HasIndex(e => e.DeletedAt).HasFilter("deleted_at IS NOT NULL");
            expense.HasOne<Group>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
            // Se o nome de quem lançou sair do racha, a conta fica, e só os admins editam
            expense.HasOne<Member>().WithMany().HasForeignKey(e => e.CreatedByMemberId).OnDelete(DeleteBehavior.SetNull);
            expense.HasMany(e => e.Shares).WithOne().HasForeignKey(s => s.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExpenseShare>(share =>
        {
            share.HasKey(s => new { s.ExpenseId, s.MemberId });
            // Um nome que está numa conta não sai do racha: o banco também segura (a conferência
            // fica para o fim do comando, para apagar o racha inteiro de uma vez)
            share.HasIndex(s => s.MemberId);
            share.HasOne<Member>().WithMany().HasForeignKey(s => s.MemberId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<Payment>(payment =>
        {
            payment.Property(p => p.UndoKind).HasMaxLength(16);
            // Apagar e desfazer ao mesmo tempo: a gravação confere a versão, e só a primeira passa
            payment.Property(p => p.Version).IsConcurrencyToken();
            payment.HasIndex(p => p.GroupId);
            // Para a limpeza achar os pagamentos apagados
            payment.HasIndex(p => p.DeletedAt).HasFilter("deleted_at IS NOT NULL");
            payment.HasOne<Group>().WithMany().HasForeignKey(p => p.GroupId).OnDelete(DeleteBehavior.Cascade);
            // Como nas contas, um nome que está num pagamento não sai do racha
            payment.HasIndex(p => p.FromMemberId);
            payment.HasIndex(p => p.ToMemberId);
            payment.HasOne<Member>().WithMany().HasForeignKey(p => p.FromMemberId).OnDelete(DeleteBehavior.NoAction);
            payment.HasOne<Member>().WithMany().HasForeignKey(p => p.ToMemberId).OnDelete(DeleteBehavior.NoAction);
            payment.HasOne<Member>().WithMany().HasForeignKey(p => p.RecordedByMemberId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Group>(group =>
        {
            // Para achar o racha de um link de consulta
            group.HasIndex(g => g.LinkTokenHash).IsUnique();
        });

        modelBuilder.Entity<User>(user =>
        {
            user.Property(u => u.PixType).HasMaxLength(16);
        });

        modelBuilder.Entity<Member>(member =>
        {
            member.Property(m => m.PixType).HasMaxLength(16);
            // Se quem informou sair do racha, a chave fica, sem o "informada por"
            member.HasOne<Member>().WithMany().HasForeignKey(m => m.PixInformedByMemberId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TabOrder>(order =>
        {
            order.Property(o => o.Description).HasMaxLength(TabOrder.DescriptionMaxLength);
            order.Property(o => o.UndoKind).HasMaxLength(16);
            order.Property(o => o.UndoSnapshot).HasColumnType("jsonb");
            // Duas mudanças ao mesmo tempo no mesmo pedido: a gravação confere a versão
            order.Property(o => o.Version).IsConcurrencyToken();
            order.Ignore(o => o.IsOpen);
            order.HasIndex(o => o.GroupId);
            // Para a limpeza achar os pedidos tirados e os que viraram conta
            order.HasIndex(o => o.DeletedAt).HasFilter("deleted_at IS NOT NULL");
            order.HasIndex(o => o.ClosedAt).HasFilter("closed_at IS NOT NULL");
            order.HasOne<Group>().WithMany().HasForeignKey(o => o.GroupId).OnDelete(DeleteBehavior.Cascade);
            order.HasOne<Member>().WithMany().HasForeignKey(o => o.CreatedByMemberId).OnDelete(DeleteBehavior.SetNull);
            order.HasIndex(o => o.ClosedExpenseId);
            order.HasOne<Expense>().WithMany().HasForeignKey(o => o.ClosedExpenseId).OnDelete(DeleteBehavior.Cascade);
            order.HasMany(o => o.Consumers).WithOne().HasForeignKey(c => c.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TabOrderConsumer>(consumer =>
        {
            consumer.HasKey(c => new { c.OrderId, c.MemberId });
            // Como nas contas e nos pagamentos, um nome que está num pedido não sai do racha
            consumer.HasIndex(c => c.MemberId);
            consumer.HasOne<Member>().WithMany().HasForeignKey(c => c.MemberId).OnDelete(DeleteBehavior.NoAction);
        });

        UseSnakeCaseNames(modelBuilder);
    }

    // Tabelas, colunas, chaves e índices em snake_case (users, created_at), o padrão do
    // Postgres. Sem isso, o EF usaria os nomes do C# entre aspas ("CreatedAt").
    private static void UseSnakeCaseNames(ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            entity.SetTableName(ToSnakeCase(entity.GetTableName()!));
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }
            foreach (var key in entity.GetKeys())
            {
                key.SetName(ToSnakeCase(key.GetName()!));
            }
            foreach (var foreignKey in entity.GetForeignKeys())
            {
                foreignKey.SetConstraintName(ToSnakeCase(foreignKey.GetConstraintName()!));
            }
            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(ToSnakeCase(index.GetDatabaseName()!));
            }
        }
    }

    internal static string ToSnakeCase(string name)
    {
        var result = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && name[i - 1] != '_' && !char.IsUpper(name[i - 1]))
                {
                    result.Append('_');
                }
                result.Append(char.ToLowerInvariant(c));
            }
            else
            {
                result.Append(c);
            }
        }
        return result.ToString();
    }
}
