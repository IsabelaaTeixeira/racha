# 0007: Site instalável no lugar do app de loja

- Status: aceita
- Data: 2026-11-20

## Contexto

O Racha é usado no celular, muitas vezes por quem acabou de receber um link no WhatsApp. Essa pessoa quer ver a conta, não instalar alguma coisa. Já quem usa sempre gosta de ter o ícone na tela inicial.

## Opções consideradas

- **App nativo para Android e iPhone\*:** tem o melhor acesso ao aparelho. São mais códigos para manter, a loja aprova cada versão, e quem recebe um link precisa instalar antes de ver.
- **Só o site:** abre em qualquer aparelho. Não fica na tela inicial nem abre sem internet.
- **Site instalável (PWA):** é o mesmo site, com a opção de instalar pelo navegador. No iPhone, a instalação é menos direta e há mais limites.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

Um site feito primeiro para o celular, que também pode ser instalado. Publicar na Google Play com o mesmo código fica como etapa opcional.

Sem internet, o app abre, avisa e tenta de novo sozinho. **Nenhum dado de racha fica guardado no aparelho** para uso sem conexão.

## Consequências

- Um código só atende celular e computador, e uma versão nova chega a todos sem passar por loja.
- Não há cópia das contas nem das dívidas esquecida no celular de ninguém. Em troca, não dá para anotar um pedido sem sinal.
- Com internet, o app abre sempre na versão mais nova. Se uma versão sai com o app aberto, ele troca sozinho numa tela sem nada digitado, nunca no meio de um lançamento. (Até 27/12/2026, a versão nova só aparecia na segunda abertura.)
- No iPhone, o app instalado tem login separado do Safari. Foi isso que trouxe o código de 6 dígitos da [decisão 0003](0003-login-sem-senha.md).
- Não há notificações no celular. Os lembretes previstos são por e-mail.
