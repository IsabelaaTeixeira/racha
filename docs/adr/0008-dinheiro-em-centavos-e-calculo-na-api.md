# 0008: Dinheiro em centavos e cálculo na API

- Status: aceita
- Data: 2026-11-20

## Contexto

O valor do Racha está em a conta fechar. R$ 100,00 divididos por três não dão um número exato, e alguém precisa pagar um centavo a mais. Se o app perder ou inventar um centavo, a pessoa deixa de confiar no resto.

## Opções consideradas

- **Número com casas decimais comum (`double`):** é o mais fácil. Ele não representa 0,10 com exatidão, e os erros se acumulam.
- **Número decimal exato (`decimal`)\*:** representa 0,10 certo. Ainda aceita frações de centavo, que não existem no Pix.
- **Centavos inteiros:** R$ 10,50 é 1050. Não existe meio centavo, e toda sobra precisa de uma regra clara.

E, sobre onde calcular:

- **No site e na API:** a resposta aparece na hora. Duas versões da mesma regra acabam discordando.
- **Só na API:** há uma regra só. O site precisa pedir a prévia.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

Todo valor é um número inteiro de centavos, do banco à tela. O cálculo da divisão fica num lugar só, na API ([`Splitting/Splitter.cs`](../../backend/src/Racha.Api/Splitting/Splitter.cs)), e o site pede a ele a prévia antes de salvar. O site só faz somas simples, como o "falta R$ 3,00".

Os centavos que sobram vão um a um, numa ordem fixa, só para quem tinha fração a arredondar. O app mostra quem pagou o centavo a mais.

A parte de cada pessoa é arredondada uma vez só, no total dela, já com a taxa. Até janeiro de 2027, o app arredondava o consumo e a taxa em separado (e, na divisão por itens, cada item). Os centavos se acumulavam em quem vinha primeiro na ordem: R$ 99,98 mais 10% entre quatro pessoas dava R$ 27,51 para duas e R$ 27,48 para as outras, quando o certo é R$ 27,50 e R$ 27,49.

## Consequências

- A soma das partes é sempre igual ao total, e ninguém fica a 1 centavo ou mais do valor exato.
- Um teste sorteia 18 mil contas, sempre as mesmas, e confere essas regras em cada uma. Foi ele que achou um erro na primeira regra dos centavos. O acúmulo dos centavos passou por ele, porque o teste conferia o consumo e a taxa, mas não o total de cada pessoa. Hoje confere o total também.
- Contas lançadas antes da mudança guardam os valores que já tinham. Elas só são recalculadas se alguém as editar.
- A mesma conta dá sempre o mesmo resultado, em qualquer aparelho.
- A prévia precisa de internet, o que combina com a [decisão 0007](0007-site-instalavel.md).
- Cada racha já guarda a sua moeda, hoje sempre o real. Uma moeda sem centavos ou com três casas exigiria rever o formato.
