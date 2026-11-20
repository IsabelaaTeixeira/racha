using Microsoft.EntityFrameworkCore;
using Npgsql;
using Racha.Api.Data;

namespace Racha.Api.Tests.Support;

/// <summary>
/// Um banco só para uma classe de testes: criado no Postgres de desenvolvimento (ou no do
/// CI) com todas as migrations, e apagado no fim. Os testes não mexem no banco de quem
/// desenvolve, e uma classe não enxerga os dados da outra.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    private const string LocalServer = "Host=localhost;Port=5433;Database=racha;Username=racha;Password=racha";

    private readonly string _name = $"racha_test_{Guid.NewGuid():N}";
    private readonly NpgsqlConnectionStringBuilder _server = new(
        Environment.GetEnvironmentVariable("ConnectionStrings__Racha") ?? LocalServer);

    public string ConnectionString => new NpgsqlConnectionStringBuilder(_server.ConnectionString) { Database = _name }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await ExecuteOnServerAsync($"CREATE DATABASE \"{_name}\"");
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS \"{_name}\" WITH (FORCE)");
    }

    /// <summary>Acesso direto ao banco, para preparar e conferir dados nos testes.</summary>
    public RachaDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<RachaDbContext>().UseNpgsql(ConnectionString).Options);

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_server.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
