# Registro de decisões

Cada arquivo desta pasta explica uma decisão importante do Racha: o problema, as opções, a escolha e o preço dela. Serve para quem chega ao código perguntar "por que é assim?" e achar a resposta.

| Nº | Decisão | Data | Status |
| --- | --- | --- | --- |
| [0001](0001-site-e-api-no-mesmo-endereco.md) | Site e API no mesmo endereço | 2026-11-12 | aceita |
| [0002](0002-pessoas-sem-conta-no-racha.md) | Pessoas sem conta no racha | 2026-11-14 | aceita |
| [0003](0003-login-sem-senha.md) | Login sem senha | 2026-11-15 | aceita |
| [0004](0004-backend-em-dotnet.md) | Backend em .NET, um só | 2026-11-18 | aceita |
| [0005](0005-sessao-guardada-no-banco.md) | Sessão guardada no banco | 2026-11-19 | aceita |
| [0006](0006-componentes-proprios-no-site.md) | Componentes próprios no site | 2026-11-19 | aceita |
| [0007](0007-site-instalavel.md) | Site instalável no lugar do app de loja | 2026-11-20 | aceita |
| [0008](0008-dinheiro-em-centavos-e-calculo-na-api.md) | Dinheiro em centavos e cálculo na API | 2026-11-20 | aceita |
| [0009](0009-pix-sem-movimentar-dinheiro.md) | Pix sem movimentar dinheiro | 2026-12-03 | aceita |
| [0010](0010-um-servidor-com-docker-compose.md) | Um servidor com Docker Compose | 2026-12-05 | aceita |
| [0011](0011-copias-que-o-servidor-nao-abre.md) | Cópias de segurança que o servidor não abre | 2026-12-23 | aceita |

Os registros de 0001 a 0011 foram escritos em 26/12/2026, a partir das anotações feitas na época. A data de cada um é a da decisão. As opções marcadas com \* não foram comparadas naquele momento: entraram na escrita, para explicar a escolha a quem chega agora.

## Quando escrever um

Quando pelo menos uma destas for verdade:

- voltar atrás sairia caro;
- havia mais de um bom caminho, e cada um cobrava um preço diferente;
- quem ler o código vai estranhar e perguntar o motivo.

Escolhas fáceis de desfazer, como o nome de uma pasta, ficam no próprio código ou na mensagem do commit.

## Como escrever

1. Copie o [modelo](0000-modelo.md) com o próximo número. O título diz a decisão, em poucas palavras.
2. Fique em uma página, com frases inteiras, como se explicasse a quem vai cuidar do código depois.
3. Escreva também o que ficou pior. Uma decisão sem custo quase sempre está mal contada.
4. Uma decisão que mudou não é apagada: o registro antigo recebe "substituída por NNNN", e o novo explica o que mudou.
