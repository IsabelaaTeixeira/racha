# 0003: Login sem senha

- Status: aceita
- Data: 2026-11-15 (o código de 6 dígitos entrou em 2026-11-20)

## Contexto

O app precisa saber quem é a pessoa sem atrapalhar quem acabou de receber um convite. E precisa proteger a conta, porque é nela que fica a chave Pix.

## Opções consideradas

- **E-mail e senha:** todo mundo conhece. A senha vaza, é repetida em vários sites e cai em página falsa. Ainda exige tela de cadastro e recuperação de senha, que também manda um e-mail.
- **Só Google:** é um toque. Deixa de fora quem não tem ou não quer usar uma conta Google.
- **Google ou link por e-mail:** atende os dois grupos sem guardar nenhuma senha. Depende de o e-mail chegar.
- **Passkeys\*:** são o jeito mais resistente a golpe, porque a chave nunca sai do aparelho. Ainda precisam de outro caminho para quem troca de celular. Podem entrar depois, ao lado das outras.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

Entrar com o Google ou com um link enviado por e-mail. Os dois provam que a pessoa é dona do e-mail, então levam à mesma conta. Não existe cadastro: a primeira entrada cria a conta.

O mesmo e-mail traz um código de 6 dígitos. No iPhone, o app instalado não divide o login com o Safari, onde o link sempre abre; o código resolve isso e serve também para entrar no computador lendo o e-mail no celular.

## Consequências

- Não há senha para vazar, para adivinhar nem para recuperar.
- Quem tem acesso ao e-mail da pessoa entra na conta dela. Isso também seria verdade com senha, por causa do "esqueci a senha".
- Sem o serviço de e-mail, só o Google funciona. No plano atual cabem 100 e-mails por dia, e a tela avisa quando eles acabam.
- O link vale 15 minutos e uma vez só, e pede um toque para entrar, porque programas antivírus abrem os links dos e-mails.
- O código é curto, então tem limite de tentativas: 5 por código e 10 erradas por dia para cada e-mail.
