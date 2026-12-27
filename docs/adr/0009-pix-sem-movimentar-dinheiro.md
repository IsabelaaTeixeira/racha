# 0009: Pix sem movimentar dinheiro

- Status: aceita
- Data: 2026-12-03

## Contexto

Saber quanto se deve é metade do problema; a outra metade é pagar. O Pix resolve isso no Brasil, mas a chave de alguém pode ser o CPF, o telefone ou o e-mail. O app precisa ajudar a pagar sem virar banco e sem expor esse dado.

## Opções consideradas

- **Só mostrar os valores\*:** não guarda nenhum dado sensível. Cada pessoa ainda teria de pedir a chave e digitar o valor.
- **Cobrar por uma empresa de pagamentos\*:** o app saberia sozinho quem pagou. Traz taxa, contrato, cadastro de quem recebe e a responsabilidade de lidar com dinheiro dos outros.
- **Gerar o QR code do Pix com a chave de quem recebe:** o pagamento acontece no app do banco, direto entre as pessoas. O Racha não fica sabendo se ele foi feito.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

O Racha gera o QR code e o copia e cola no padrão do Banco Central, com o valor preenchido, e nunca toca no dinheiro. Quem recebe marca a dívida como paga.

A chave Pix é criptografada no banco com AES-GCM, e a chave que a abre fica fora do banco. A conta ou a pessoa dona entra na criptografia: um registro copiado para outra pessoa não abre.

## Consequências

- Não há taxa nem intermediário, e o app não guarda dado de banco nem de cartão.
- O app depende da palavra de quem recebe. É a única pessoa que sabe se o dinheiro chegou.
- Uma cópia do banco, sozinha, não mostra nenhuma chave Pix. Quem invadir o servidor inteiro consegue abri-las, porque a chave também está lá.
- O copia e cola contém a chave inteira, como manda o padrão. No app, ele só vai para quem deve ou recebe aquela dívida. No link de consulta, vai para quem tiver o link.
- Perder a chave de criptografia torna ilegíveis todas as chaves Pix guardadas. As pessoas teriam de cadastrar de novo.
- Trocar a própria chave pede login recente e manda um aviso por e-mail.
- Por 7 dias depois de uma troca, quem vai pagar vê que a chave mudou e é orientado a conferir o nome no app do banco. O Racha não sabe em nome de quem a chave está; o banco sabe.
