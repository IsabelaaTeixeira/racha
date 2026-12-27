using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Racha.Api.Accounts;
using Racha.Api.Backup;
using Racha.Api.Data;
using Racha.Api.Email;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Health;
using Racha.Api.Pix;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Sharing;
using Racha.Api.Tabs;
using Racha.Api.Visits;

var builder = WebApplication.CreateBuilder(args);

// Só dois ambientes existem. Qualquer outro nome (ex.: "prod") impede a API de subir, para que
// um erro de digitação não ligue, sem ninguém perceber, o que é só de desenvolvimento.
// A comparação diferencia maiúsculas porque, no Linux, "development" não carregaria o
// appsettings.Development.json. Sem ASPNETCORE_ENVIRONMENT, o .NET assume Production, o mais seguro.
string[] environments = [Environments.Development, Environments.Production];
if (!environments.Contains(builder.Environment.EnvironmentName, StringComparer.Ordinal))
{
    throw new InvalidOperationException(
        $"Ambiente desconhecido: '{builder.Environment.EnvironmentName}'. Use Development ou Production.");
}

builder.WebHost.ConfigureKestrel(kestrel =>
{
    // A API não se identifica nas respostas: o cabeçalho Server diria qual servidor ela usa.
    kestrel.AddServerHeader = false;
    // O padrão aceita 30 MB por pedido, e o servidor é pequeno. Os pedidos do site têm poucos KB;
    // só as contas e a comanda, com muitos itens, passam disso (ver MaxRequestBytes).
    kestrel.Limits.MaxRequestBodySize = 100_000;
});

// A conexão com o banco é obrigatória e conferida na inicialização: sem ela a API não sobe,
// em vez de subir e falhar na primeira requisição.
builder.Services.AddOptions<DatabaseOptions>()
    .Bind(builder.Configuration.GetSection(DatabaseOptions.Section))
    .Validate(
        database => !string.IsNullOrWhiteSpace(database.Racha),
        "Falta a conexão com o banco: defina ConnectionStrings__Racha.")
    .ValidateOnStart();

builder.Services.AddDbContext<RachaDbContext>((services, options) =>
{
    var database = services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
    var connection = new NpgsqlConnectionStringBuilder(database.Racha)
    {
        // Com o padrão de 15 s, um banco inacessível prenderia cada requisição por muito tempo.
        Timeout = 5,
        // O login no banco é por senha. Sem isto, o driver tenta antes o Kerberos (GSSAPI),
        // cuja biblioteca nem existe na imagem final.
        GssEncryptionMode = GssEncryptionMode.Disable,
    };
    options.UseNpgsql(connection.ConnectionString);
});

builder.Services.AddAccounts(builder.Configuration, builder.Environment);
builder.Services.AddGroups(builder.Environment);
builder.Services.AddPix(builder.Environment);
builder.Services.AddEmail(builder.Environment);
builder.Services.AddBackup(builder.Environment);
builder.Services.AddVisits(builder.Configuration);

builder.Services.AddOpenApi(openApi => openApi.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "Racha API";
    document.Info.Version = "0.1.0";
    return Task.CompletedTask;
}));

// A API só é alcançada pelo Caddy, pela rede interna do Docker: a porta dela não é publicada.
// Por isso é seguro aceitar os cabeçalhos X-Forwarded-* de qualquer origem. Sem eles, a API
// veria o IP do Caddy no lugar do IP de quem acessou, e "http" no lugar de "https".
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

// "dotnet Racha.Api.dll --migrate" só atualiza o banco (as migrations e as exclusões refeitas
// depois de restaurar uma cópia de segurança) e sai. É o passo de banco do deploy (e do docker compose), separado da API, que não muda tabelas sozinha.
if (args.Contains("--migrate", StringComparer.Ordinal))
{
    await DatabaseUpdate.RunAsync(app.Services);
    return;
}

// No desenvolvimento, a API aplica as migrations ao subir, para o banco local acompanhar o
// código sem um passo a mais.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await DatabaseUpdate.RunAsync(app.Services);
}

app.UseForwardedHeaders();
// Nenhuma resposta da API fica guardada no navegador ou num servidor no caminho: elas têm nomes,
// valores e chaves Pix.
app.Use((context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return next(context);
});
app.UseCsrfProtection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// A documentação da API só existe em desenvolvimento. Em produção ninguém precisa dela, e ela
// mostraria a qualquer pessoa o mapa completo da API.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/api/openapi/{documentName}.json");
}

// Tudo fica sob /api, o mesmo prefixo que o Caddy usa para encaminhar para cá.
var api = app.MapGroup("/api");
api.MapHealth();
api.MapAccounts();
api.MapGroups();
api.MapExpenses();
api.MapSettlement();
api.MapTab();
api.MapPix();
api.MapLinks();

app.Run();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
