using Microsoft.EntityFrameworkCore;

namespace Racha.Api.Data;

/// <summary>
/// O acesso ao banco pelo Entity Framework Core. As tabelas entram aqui a partir do M1
/// (contas e sessões), cada uma com a sua migration.
/// </summary>
public sealed class RachaDbContext(DbContextOptions<RachaDbContext> options) : DbContext(options);
