using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Racha.Api.Data;
using Racha.Api.Health;

var builder = WebApplication.CreateBuilder(args);

// Só dois ambientes existem. Qualquer outro nome (ex.: "prod") impede a API de subir, para que
// um erro de digitação não ligue, sem ninguém perceber, o que é só de desenvolvimento.
// A comparação diferencia maiúsculas porque, no Linux, "development" não carregaria o
// appsettings.Development.json. Sem ASPNETCORE_ENVIRONMENT, o .NET assume Production, o mais seguro.
string[] ambientes = [Environments.Development, Environments.Production];
if (!ambientes.Contains(builder.Environment.EnvironmentName, StringComparer.Ordinal))
{
    throw new InvalidOperationException(
        $"Ambiente desconhecido: '{builder.Environment.EnvironmentName}'. Use Development ou Production.");
}

// A API não se identifica nas respostas: o cabeçalho Server diria qual servidor ela usa.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

// A conexão com o banco é obrigatória e conferida na inicialização: sem ela a API não sobe,
// em vez de subir e falhar na primeira requisição.
builder.Services.AddOptions<DatabaseOptions>()
    .Bind(builder.Configuration.GetSection(DatabaseOptions.Section))
    .Validate(
        banco => !string.IsNullOrWhiteSpace(banco.Racha),
        "Falta a conexão com o banco: defina ConnectionStrings__Racha.")
    .ValidateOnStart();

builder.Services.AddDbContext<RachaDbContext>((servicos, opcoes) =>
{
    var banco = servicos.GetRequiredService<IOptions<DatabaseOptions>>().Value;
    var conexao = new NpgsqlConnectionStringBuilder(banco.Racha)
    {
        // Com o padrão de 15 s, um banco inacessível prenderia cada requisição por muito tempo.
        Timeout = 5,
        // O login no banco é por senha. Sem isto, o driver tenta antes o Kerberos (GSSAPI),
        // cuja biblioteca nem existe na imagem final.
        GssEncryptionMode = GssEncryptionMode.Disable,
    };
    opcoes.UseNpgsql(conexao.ConnectionString);
});

builder.Services.AddOpenApi(openApi => openApi.AddDocumentTransformer((documento, _, _) =>
{
    documento.Info.Title = "Racha API";
    documento.Info.Version = "0.1.0";
    return Task.CompletedTask;
}));

// A API só é alcançada pelo Caddy, pela rede interna do Docker: a porta dela não é publicada.
// Por isso é seguro aceitar os cabeçalhos X-Forwarded-* de qualquer origem. Sem eles, a API
// veria o IP do Caddy no lugar do IP de quem acessou, e "http" no lugar de "https".
builder.Services.Configure<ForwardedHeadersOptions>(opcoes =>
{
    opcoes.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    opcoes.KnownIPNetworks.Clear();
    opcoes.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();

// A documentação da API só existe em desenvolvimento. Em produção ninguém precisa dela, e ela
// mostraria a qualquer pessoa o mapa completo da API.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/api/openapi/{documentName}.json");
}

// Tudo fica sob /api, o mesmo prefixo que o Caddy usa para encaminhar para cá.
app.MapGroup("/api").MapHealth();

app.Run();
