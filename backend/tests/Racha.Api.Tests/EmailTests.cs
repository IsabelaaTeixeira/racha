using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Racha.Api.Accounts;
using Racha.Api.Email;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>
/// O envio de e-mail pelo Resend (decisão de 05/12/2026). Todos os testes falam com o Resend de
/// mentira (FakeResend), nunca com o de verdade.
/// </summary>
public sealed class EmailTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string DailyLimit = "Não deu para mandar o link agora. Tente de novo depois das 21h";
    private const string MonthlyLimit = "Não deu para mandar o link agora. Tente de novo mais tarde.";
    private const string TryAgainSoon = "Não deu para mandar o link agora. Tente de novo daqui a pouco.";

    [Fact]
    public async Task O_link_de_login_sai_pelo_Resend_em_texto_simples_e_nem_o_endereco_nem_o_codigo_nem_a_chave_vao_para_o_log()
    {
        await using var app = new RachaApp(database, environment: "Production", captureEmails: false);
        using var client = app.CreateApiClient(https: true);
        var cancellationToken = TestContext.Current.CancellationToken;

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = "resend@exemplo.com" }, cancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.IsType<ResendLoginEmailSender>(app.Services.GetRequiredService<ILoginEmailSender>());
        var sent = Assert.Single(app.Resend.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(ResendClient.Endpoint, sent.Uri);
        Assert.Equal($"Bearer {TestKeys.Resend}", sent.Authorization);
        Assert.StartsWith("Racha/", sent.UserAgent, StringComparison.Ordinal);

        using var body = JsonDocument.Parse(sent.Body);
        var email = body.RootElement;
        Assert.Equal("Racha <avisos@racha.teste>", email.GetProperty("from").GetString());
        Assert.Equal("resend@exemplo.com", Assert.Single(email.GetProperty("to").EnumerateArray().ToList()).GetString());
        Assert.Equal("contato@racha.teste", email.GetProperty("reply_to").GetString());
        var subject = email.GetProperty("subject").GetString()!;
        Assert.Matches(@"^\d{6} é o seu código do Racha$", subject);
        var text = email.GetProperty("text").GetString()!;
        Assert.Contains("https://racha.teste/entrar/link#t=", text, StringComparison.Ordinal);
        Assert.Contains($"digite o código {subject[..6]}", text, StringComparison.Ordinal);
        Assert.False(email.TryGetProperty("html", out _));

        Assert.DoesNotContain(app.Logs.Messages, m =>
            m.Contains("resend@exemplo.com", StringComparison.Ordinal)
            || m.Contains("#t=", StringComparison.Ordinal)
            || m.Contains(subject, StringComparison.Ordinal)
            || m.Contains(TestKeys.Resend, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Quando_acaba_a_cota_do_dia_o_pedido_diz_para_tentar_depois_das_21h_e_lembra_do_Google_se_ele_existe(bool google)
    {
        await using var app = new RachaApp(database, environment: "Production", captureEmails: false, google: google);
        app.Resend.RespondWithError(HttpStatusCode.TooManyRequests, "daily_quota_exceeded");
        using var client = app.CreateApiClient(https: true);
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = $"cota-{google}@exemplo.com".ToLowerInvariant();

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = address }, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken);
        Assert.Equal(google ? $"{DailyLimit} ou entre com o Google." : $"{DailyLimit}.", error!.Error);
        // O pedido que não saiu não fica valendo no banco
        await using var db = database.CreateContext();
        Assert.False(await db.LoginLinks.AnyAsync(l => l.Email == address, cancellationToken));
    }

    public enum Trouble
    {
        MonthlyLimit,
        KeyRefused,
        ResendDown,
        NoConnection,
        TooSlow,
    }

    [Theory]
    [InlineData(Trouble.MonthlyLimit, MonthlyLimit, "429 monthly_quota_exceeded")]
    [InlineData(Trouble.KeyRefused, TryAgainSoon, "401 validation_error")]
    [InlineData(Trouble.ResendDown, TryAgainSoon, "503 service_unavailable")]
    [InlineData(Trouble.NoConnection, TryAgainSoon, "sem conexão")]
    [InlineData(Trouble.TooSlow, TryAgainSoon, "demorou demais")]
    public async Task Quando_o_Resend_falha_o_pedido_explica_e_o_log_diz_o_motivo_sem_o_endereco(Trouble trouble, string expected, string logged)
    {
        await using var app = new RachaApp(database, environment: "Production", captureEmails: false);
        switch (trouble)
        {
            case Trouble.MonthlyLimit:
                app.Resend.RespondWithError(HttpStatusCode.TooManyRequests, "monthly_quota_exceeded");
                break;
            case Trouble.KeyRefused:
                app.Resend.RespondWithError(HttpStatusCode.Unauthorized, "validation_error");
                break;
            case Trouble.ResendDown:
                app.Resend.RespondWithError(HttpStatusCode.ServiceUnavailable, "service_unavailable");
                break;
            case Trouble.NoConnection:
                app.Resend.Failure = new HttpRequestException(HttpRequestError.NameResolutionError, "sem DNS");
                break;
            case Trouble.TooSlow:
                app.Resend.Failure = new TaskCanceledException("tempo esgotado", new TimeoutException());
                break;
        }
        using var client = app.CreateApiClient(https: true);
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = $"falha-{trouble}@exemplo.com".ToLowerInvariant();

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = address }, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken);
        Assert.Equal(expected, error!.Error);
        Assert.Contains(app.Logs.Messages, m => m.Contains("(Login)", StringComparison.Ordinal) && m.Contains(logged, StringComparison.Ordinal));
        // Nem o endereço do pedido, nem o que o Resend escreveu na resposta (que pode repeti-lo)
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains(address, StringComparison.Ordinal) || m.Contains("quem@exemplo.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Um_aviso_que_nao_sai_nao_derruba_quem_mandou_e_um_que_sai_vai_com_o_assunto_certo()
    {
        await using var app = new RachaApp(database, environment: "Production");
        var notices = ActivatorUtilities.CreateInstance<ResendNoticeEmailSender>(app.Services);
        var cancellationToken = TestContext.Current.CancellationToken;

        app.Resend.Failure = new HttpRequestException("sem rede");
        await notices.SendAsync(NoticeEmail.PixChanged("aviso@exemplo.com", "CPF · •••.456.789-••"), cancellationToken);
        app.Resend.Failure = null;
        await notices.SendAsync(NoticeEmail.PixChanged("aviso@exemplo.com", "CPF · •••.456.789-••"), cancellationToken);

        Assert.Equal(2, app.Resend.Requests.Count);
        using var body = JsonDocument.Parse(app.Resend.Requests.Last().Body);
        Assert.Equal("Sua chave Pix mudou", body.RootElement.GetProperty("subject").GetString());
        Assert.Contains(app.Logs.Messages, m => m.Contains("(Notice)", StringComparison.Ordinal));
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains("aviso@exemplo.com", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, "Email__ResendApiKey")]
    [InlineData("", "Email__ResendApiKey")]
    [InlineData("chave-sem-o-prefixo", "Email__ResendApiKey")]
    [InlineData("re_chave\ncom-quebra", "Email__ResendApiKey")]
    public void Fora_do_desenvolvimento_a_api_nao_sobe_sem_uma_chave_do_Resend(string? key, string expected)
    {
        using var app = new RachaApp(database, environment: "Production", settings: new Dictionary<string, string?> { ["Email:ResendApiKey"] = key });

        Assert.Contains(expected, app.StartupError(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Email:From", "")]
    [InlineData("Email:From", "não é e-mail")]
    [InlineData("Email:From", "Racha <avisos@racha.dev>\nBcc: alguem@exemplo.com")]
    [InlineData("Email:ReplyTo", "contato")]
    public void Com_o_remetente_ou_a_resposta_invalidos_a_api_nao_sobe(string setting, string value)
    {
        using var app = new RachaApp(database, environment: "Production", settings: new Dictionary<string, string?> { [setting] = value });

        Assert.Contains(setting.Replace(':', '_').Replace("_", "__", StringComparison.Ordinal), app.StartupError(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Com_o_envio_desligado_a_api_sobe_sem_chave_e_nada_vai_para_o_Resend()
    {
        await using var app = new RachaApp(
            database,
            environment: "Production",
            settings: new Dictionary<string, string?> { ["Email:Enabled"] = "false", ["Email:ResendApiKey"] = "" },
            captureEmails: false);
        using var client = app.CreateApiClient(https: true);
        var cancellationToken = TestContext.Current.CancellationToken;

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = "desligado@exemplo.com" }, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken);
        Assert.Equal("O envio de e-mail não está disponível.", error!.Error);
        Assert.IsType<UnavailableLoginEmailSender>(app.Services.GetRequiredService<ILoginEmailSender>());
        Assert.Empty(app.Resend.Requests);
    }

    [Theory]
    [InlineData("re_123abc_XYZ", true)]
    [InlineData("re_", false)]
    [InlineData("sk_123abc", false)]
    [InlineData("re_123 abc", false)]
    [InlineData("re_123\r\nX-Outro: 1", false)]
    public void So_vale_chave_com_cara_de_chave_do_Resend(string key, bool valid) =>
        Assert.Equal(valid, EmailOptions.IsValidKey(key));
}
