namespace Racha.Api.Visits;

/// <summary>
/// As visitas de um dia (em UTC) a um grupo de páginas, somadas dos registros de acesso do Caddy
/// já sem o final do IP (decisão de 23/12/2026). Nenhuma linha diz quem visitou: só os totais
/// ficam, depois que os registros saem em 30 dias.
/// </summary>
public sealed class DailyVisit
{
    public const int PageMaxLength = 16;

    public DateOnly Day { get; set; }

    /// <summary>O grupo de páginas (veja <see cref="VisitPages"/>).</summary>
    public required string Page { get; set; }

    /// <summary>Quantas vezes as páginas do grupo foram pedidas ao servidor.</summary>
    public int Views { get; set; }

    /// <summary>Quantos visitantes diferentes, por aproximação: o IP sem o final mais o navegador.</summary>
    public int Visitors { get; set; }
}

/// <summary>Os grupos de páginas que a contagem separa. "total" soma todos e marca o dia como contado.</summary>
public static class VisitPages
{
    public const string Total = "total";
    public const string Home = "inicio";
    public const string Privacy = "privacidade";
    public const string Terms = "termos";
    public const string SignIn = "entrar";
    public const string Invite = "convite";
    public const string View = "consulta";
    public const string App = "app";
}
