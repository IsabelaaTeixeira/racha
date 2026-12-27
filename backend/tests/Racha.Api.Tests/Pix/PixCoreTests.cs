using System.Security.Cryptography;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Racha.Api.Pix;

namespace Racha.Api.Tests.Pix;

/// <summary>O núcleo do Pix, sem banco: as chaves, o copia e cola e a criptografia.</summary>
public sealed class PixCoreTests
{
    [Theory]
    [InlineData("cpf", "529.982.247-25", "52998224725")]
    [InlineData("phone", "(11) 98765-4321", "+5511987654321")]
    [InlineData("phone", "+55 11 98765-4321", "+5511987654321")]
    [InlineData("phone", "61 3333-4444", "+556133334444")]
    [InlineData("email", " Lia@Exemplo.com ", "lia@exemplo.com")]
    [InlineData("random", "123E4567-E12B-12D1-A456-426655440000", "123e4567-e12b-12d1-a456-426655440000")]
    public void A_chave_valida_fica_no_formato_do_pix(string type, string typed, string key)
    {
        Assert.Equal(key, PixKeys.Normalize(type, typed));
    }

    [Theory]
    [InlineData("cpf", "529.982.247-24")] // dígito verificador errado
    [InlineData("cpf", "111.111.111-11")] // todos iguais
    [InlineData("phone", "(20) 98765-4321")] // DDD que não existe
    [InlineData("phone", "(11) 88765-4321")] // celular de 9 dígitos sem o 9
    [InlineData("email", "lia@exemplo")]
    [InlineData("random", "123e4567e12b12d1a456426655440000")]
    [InlineData("cnpj", "11.222.333/0001-81")] // tipo que o Racha não aceita
    public void Uma_chave_invalida_e_recusada(string type, string typed)
    {
        Assert.Null(PixKeys.Normalize(type, typed));
    }

    [Theory]
    [InlineData("cpf", "52998224725", "CPF · •••.982.247-••")]
    [InlineData("phone", "+5511987654321", "Celular · (11) •••••-4321")]
    [InlineData("email", "lia@exemplo.com", "E-mail · l•••@exemplo.com")]
    [InlineData("random", "123e4567-e12b-12d1-a456-426655440000", "Chave aleatória · 123e•••0000")]
    public void A_tela_mostra_a_chave_mascarada(string type, string key, string masked)
    {
        Assert.Equal(masked, PixKeys.Mask(type, key));
    }

    [Fact]
    public void O_digito_de_conferencia_bate_com_o_exemplo_oficial_do_banco_central()
    {
        // O exemplo do Manual de Padrões para Iniciação do Pix, que termina em 1D3D
        const string body = "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***6304";
        Assert.Equal("1D3D", BrCode.Crc16(body));
    }

    [Fact]
    public void O_copia_e_cola_leva_a_chave_o_valor_e_o_nome_sem_acento()
    {
        var payload = BrCode.Payload("+5511987654321", 6600, "Lia Gonçalves");

        Assert.StartsWith("000201", payload);
        Assert.Contains("0014BR.GOV.BCB.PIX0114+5511987654321", payload);
        Assert.Contains("540566.00", payload);
        Assert.Contains("5913LIA GONCALVES6006BRASIL", payload);
        Assert.Equal(BrCode.Crc16(payload[..^4]), payload[^4..]);
    }

    [Fact]
    public void Um_nome_comprido_ou_sem_letras_vira_um_nome_aceito()
    {
        Assert.Contains("5925BEATRIZ FIGUEIREDO E ALBU", BrCode.Payload("lia@exemplo.com", 100, "Beatriz Figueiredo e Albuquerque"));
        Assert.Contains("5905RACHA", BrCode.Payload("lia@exemplo.com", 100, "😀"));
    }

    [Fact]
    public void A_chave_criptografada_so_abre_com_a_mesma_chave_e_para_o_mesmo_dono()
    {
        var crypto = Crypto(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var owner = Guid.NewGuid();

        var encrypted = crypto.Encrypt("52998224725", owner);
        var again = crypto.Encrypt("52998224725", owner);

        Assert.DoesNotContain("52998224725", encrypted);
        // Cada vez sai diferente: o mesmo CPF em duas linhas não se entrega
        Assert.NotEqual(encrypted, again);
        Assert.Equal("52998224725", crypto.Decrypt(encrypted, owner));
        Assert.ThrowsAny<CryptographicException>(() => crypto.Decrypt(encrypted, Guid.NewGuid()));
        var other = Crypto(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        Assert.ThrowsAny<CryptographicException>(() => other.Decrypt(encrypted, owner));
        var tampered = Convert.FromBase64String(encrypted);
        tampered[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => crypto.Decrypt(Convert.ToBase64String(tampered), owner));
    }

    [Fact]
    public void Fora_do_desenvolvimento_a_chave_de_criptografia_e_obrigatoria()
    {
        Assert.False(PixOptions.IsValidKey(null));
        Assert.False(PixOptions.IsValidKey(Convert.ToBase64String(new byte[16])));
        Assert.True(PixOptions.IsValidKey(Convert.ToBase64String(new byte[32])));
        Assert.Throws<InvalidOperationException>(() => Crypto(null).Encrypt("x", Guid.NewGuid()));
    }

    private static PixCrypto Crypto(string? key) => new(Options.Create(new PixOptions { EncryptionKey = key }), new Production());

    private sealed class Production : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "Racha.Api";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
