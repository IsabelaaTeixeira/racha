using Racha.Api.Accounts;
using Racha.Api.Data;

namespace Racha.Api.Tests;

public sealed class UnitTests
{
    [Fact]
    public void Cada_token_e_diferente_e_tem_256_bits()
    {
        var tokens = Enumerable.Range(0, 1000).Select(_ => Tokens.Generate()).ToHashSet();

        Assert.Equal(1000, tokens.Count);
        Assert.All(tokens, token => Assert.Equal(43, token.Length));
        Assert.All(tokens, token => Assert.Equal(32, Tokens.Hash(token)!.Length));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("curto")]
    [InlineData("isto-nao-e-base64-$$$-isto-nao-e-base64-$$$")]
    public void Texto_que_nao_e_token_nao_tem_hash(string? token) => Assert.Null(Tokens.Hash(token));

    [Theory]
    [InlineData("  Lia@Exemplo.COM ", "lia@exemplo.com")]
    [InlineData("aline.silva+racha@gmail.com", "aline.silva+racha@gmail.com")]
    [InlineData("lia", null)]
    [InlineData("lia@exemplo", null)]
    [InlineData("lia @exemplo.com", null)]
    [InlineData("lia@@exemplo.com", null)]
    [InlineData("o'brien_99@mail.exemplo.com.br", "o'brien_99@mail.exemplo.com.br")]
    [InlineData("lia@xn--exmplo-dva.com", "lia@xn--exmplo-dva.com")]
    // Formatos que um servidor de e-mail poderia ler como outro endereço (ou mais de um)
    [InlineData("a1<lia@exemplo.com>", null)]
    [InlineData("\"x\"<lia@exemplo.com>", null)]
    [InlineData("lia@exemplo.com,aline@exemplo.com", null)]
    [InlineData("lia@exemplo.com,x", null)]
    [InlineData("lia@exemplo.com;x", null)]
    [InlineData("lia(1)@exemplo.com", null)]
    [InlineData("lia\u200B@exemplo.com", null)]
    [InlineData(".lia@exemplo.com", null)]
    [InlineData("lia..silva@exemplo.com", null)]
    [InlineData("lia@exemplo..com", null)]
    [InlineData("lia@-exemplo.com", null)]
    [InlineData("lia@[127.0.0.1]", null)]
    [InlineData("lia@127.0.0.1", null)]
    public void O_e_mail_e_normalizado_ou_recusado(string email, string? expected) =>
        Assert.Equal(expected, LoginLinkService.NormalizeEmail(email));

    [Theory]
    [InlineData("  Lia ", "Lia")]
    [InlineData("José da Silva", "José da Silva")]
    [InlineData("", null)]
    [InlineData("Lia\n", "Lia")]
    [InlineData("L\u0000ia", null)]
    [InlineData("Li\u200Ba", "Lia")]
    [InlineData("\u200B\u2060", null)]
    public void O_nome_e_normalizado_ou_recusado(string name, string? expected) =>
        Assert.Equal(expected, AccountsEndpoints.NormalizeName(name));

    [Theory]
    [InlineData("Users", "users")]
    [InlineData("TokenHash", "token_hash")]
    [InlineData("PK_LoginLinks", "pk_login_links")]
    [InlineData("IX_Sessions_UserId", "ix_sessions_user_id")]
    public void Nomes_do_banco_ficam_em_snake_case(string name, string expected) =>
        Assert.Equal(expected, RachaDbContext.ToSnakeCase(name));

    [Fact]
    public void Cada_codigo_tem_6_digitos_e_pode_comecar_com_zero()
    {
        var codes = Enumerable.Range(0, 2000).Select(_ => LoginCodes.Generate()).ToList();
        Assert.All(codes, code => Assert.Matches("^[0-9]{6}$", code));
        Assert.Contains(codes, code => code.StartsWith('0'));
    }

    [Theory]
    [InlineData("123456", "123456")]
    [InlineData(" 123 456 ", "123456")]
    [InlineData("123-456", "123456")]
    [InlineData("012345", "012345")]
    [InlineData("12345", null)]
    [InlineData("1234567", null)]
    [InlineData("12a456", null)]
    [InlineData("١٢٣٤٥٦", null)]
    [InlineData(null, null)]
    public void O_codigo_digitado_perde_espacos_e_hifens_e_precisa_de_6_digitos(string? typed, string? expected)
    {
        Assert.Equal(expected, LoginCodes.Normalize(typed));
    }

    [Fact]
    public void O_hash_do_codigo_depende_do_pedido_e_da_chave()
    {
        var codes = new LoginCodes();
        var link = Guid.NewGuid();
        var hash = codes.Hash(link, "123456");

        Assert.True(codes.Matches(link, "123456", hash));
        Assert.False(codes.Matches(link, "123457", hash));
        Assert.False(codes.Matches(Guid.NewGuid(), "123456", hash));
        // Outra instância da API (outra chave) não reconhece o código
        Assert.False(new LoginCodes().Matches(link, "123456", hash));
    }
}
