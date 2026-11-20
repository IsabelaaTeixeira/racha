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
    [InlineData("ana.silva+racha@gmail.com", "ana.silva+racha@gmail.com")]
    [InlineData("lia", null)]
    [InlineData("lia@exemplo", null)]
    [InlineData("lia @exemplo.com", null)]
    [InlineData("lia@@exemplo.com", null)]
    public void O_e_mail_e_normalizado_ou_recusado(string email, string? expected) =>
        Assert.Equal(expected, LoginLinkService.NormalizeEmail(email));

    [Theory]
    [InlineData("  Lia ", "Lia")]
    [InlineData("José da Silva", "José da Silva")]
    [InlineData("", null)]
    [InlineData("Lia\n", "Lia")]
    [InlineData("L\u0000ia", null)]
    public void O_nome_e_normalizado_ou_recusado(string name, string? expected) =>
        Assert.Equal(expected, AccountsEndpoints.NormalizeName(name));

    [Theory]
    [InlineData("Users", "users")]
    [InlineData("TokenHash", "token_hash")]
    [InlineData("PK_LoginLinks", "pk_login_links")]
    [InlineData("IX_Sessions_UserId", "ix_sessions_user_id")]
    public void Nomes_do_banco_ficam_em_snake_case(string name, string expected) =>
        Assert.Equal(expected, RachaDbContext.ToSnakeCase(name));
}
