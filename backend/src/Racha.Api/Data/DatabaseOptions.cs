namespace Racha.Api.Data;

/// <summary>
/// A conexão com o Postgres, lida de ConnectionStrings:Racha. No ambiente, a variável é
/// ConnectionStrings__Racha (dois sublinhados no lugar dos dois-pontos).
/// </summary>
public sealed class DatabaseOptions
{
    public const string Section = "ConnectionStrings";

    public string Racha { get; set; } = "";
}
