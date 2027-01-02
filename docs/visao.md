# Visão do produto

## O problema

Toda vez que um grupo sai junto, aparece a mesma pergunta: quem paga o quê? Cada um paga o que consumiu, ou junta tudo e divide por igual? Qualquer que seja a escolha, alguém precisa fazer a conta, ou lembrar o que cada pessoa consumiu, ou somar tudo e dividir. Às vezes parte do grupo paga o que consumiu e outra parte divide por igual. São muitas combinações, e o processo cansa.

Automatizar essa conta poupa esse desgaste.

## Para quem

Pessoas dividindo coisas. Por exemplo:

- amigos de faculdade numa mesa de bar;
- uma família dividindo as compras do mês;
- um grupo de amigos numa viagem;
- moradores de uma república;
- um grupo alugando um barco para um passeio.

## Como as pessoas resolvem hoje

Na calculadora do celular, no bloco de notas ou conversando com quem vai dividir. Funciona, mas exige atenção, e pesa para quem é desorganizado ou não gosta de fazer contas.

## A proposta

O Racha organiza as despesas de um grupo e mostra quanto cada pessoa deve pagar, com o acerto direto por Pix. É simples de usar, gratuito e poupa tempo.

## Dois jeitos de usar

1. **A conta na hora.** Mesa de bar, passeio de barco: uma conta, resolvida no momento. Dá para registrar o que cada pessoa consumiu e combinar modos de divisão, como parte do grupo pagando o que consumiu e o resto dividindo por igual.
2. **O grupo ao longo do tempo.** Viagem, república, família: várias despesas em dias diferentes, cada uma paga por alguém. O saldo de cada pessoa vai se acumulando, e o acerto acontece no fim.

Os dois usam a mesma base: um grupo com despesas. A conta na hora é um grupo rápido com uma despesa detalhada.

Na hora de escolher como dividir, o Racha mostra a diferença para cada pessoa (por exemplo, "dividindo por igual, Aline paga R$ 14 a mais do que consumiu") e deixa o grupo decidir.

## Princípios

Quando duas ideias brigam, estes princípios decidem:

1. **A conta sempre fecha.** Nenhum centavo some, e o app mostra de onde veio cada valor.
2. **Uma pergunta por tela.** Cada tela pede uma coisa só e tem um botão principal.
3. **O erro aparece onde nasce.** O aviso fica ao lado do campo, na hora, com o motivo.
4. **O nome diz o que acontece.** Uma opção faz exatamente o que o nome promete.
5. **Ninguém é obrigado a criar conta para saber quanto deve.**
6. **O dinheiro não passa pelo Racha.** Quem recebe é quem diz que recebeu.
7. **Guardar só o necessário.** Sem anúncios, sem venda de dados e sem rastreadores de outras empresas.
8. **Leve, sem treta.** O texto é de conversa, serve para qualquer pessoa e nunca constrange quem deve.

## O que entra na primeira versão

### Acesso

- Um site pensado primeiro para o celular, que se abre direto no navegador e já está pronto para usar, sem instalar nada.
- O site pode ser instalado na tela inicial do celular, como um app (PWA). A publicação gratuita na Google Play, com o mesmo código, é uma etapa opcional no fim do projeto.
- Entrar com a conta do Google ou com um link ou código enviado por e-mail, sem senha. Na primeira vez, entrar já cria a conta.
- Criar conta é só para quem tem 18 anos ou mais. Quem tem menos participa pelo nome, sem conta.
- Quem não quer criar conta continua no racha pelo nome e vê quanto deve pelo link de consulta.
- O app abre sempre no modo claro, que é a cara do Racha. No perfil, dá para escolher o escuro ou seguir o celular, e a escolha vale para aquele aparelho.
- No perfil, cada pessoa baixa os próprios dados ou exclui a conta quando quiser.
- Valores em reais.

### Como o Racha funciona

O Racha nunca movimenta dinheiro. Ele calcula quanto cada pessoa deve e para quem, e registra os pagamentos, que acontecem fora do app: por Pix, dinheiro, cartão ou transferência.

### Pessoas e grupos

- Dois tipos de grupo:
  - **Racha rápido:** a conta na hora. Pode ter várias despesas, como o bar, depois a pizza e o Uber de volta. Encerra sozinho quando todo mundo paga, e um admin pode encerrar mesmo com pendências, que ficam registradas.
  - **Comanda aberta (Racha rápido):** dá para anotar cada pedido quando ele chega, com o valor e quem pediu, e fechar a conta só no fim. Qualquer membro com conta anota pelo próprio celular. Ao fechar, o app confere com a conta do bar, pergunta a taxa e quem pagou, e já sugere dividir por itens. Quem preferir continua lançando tudo no fim.
  - **Racha fixo:** o grupo ao longo do tempo, como uma viagem, uma república ou uma família.
- Só quem cria o grupo precisa ter conta. As outras pessoas entram só com o nome.
- Quem quiser acompanhar entra pelo link de convite e assume o próprio nome, ficando com o histórico.
- Qualquer membro pode compartilhar o link de convite. Um admin pode gerar um link novo, o que invalida o anterior.
- Quem cria o grupo é admin e pode passar a função ou dividi-la com outras pessoas.
- Qualquer pessoa pode sair do grupo a qualquer momento. O saldo dela continua no grupo, no nome dela.

### Despesas

- Cada despesa tem descrição, valor, data e quem pagou. O pagamento pode ter sido feito por uma ou mais pessoas, cada uma com o valor que pagou.
- Seis formas de dividir:
  - por igual, entre todos ou só entre algumas pessoas;
  - por itens consumidos;
  - misto;
  - por valores exatos;
  - por porcentagem;
  - por partes (por exemplo, um casal conta como 2).
- A forma marcada por padrão é o modo misto no Racha rápido e "por igual" no Racha fixo. No modo misto, se ninguém for marcado, todo mundo divide por igual.
- **Por itens:** a conta inteira é anotada item por item, e cada item vai para quem consumiu. A conta só fecha quando a soma dos itens bate com o total.
- Um item compartilhado, como uma porção para três, é dividido por igual entre quem consumiu.
- **Modo misto:** cada pessoa escolhe entre "pago o que consumi" e "entro na divisão". O resto da conta é dividido por igual entre quem entrou na divisão. Só quem paga o que consumiu precisa ter os itens anotados.
- A taxa de serviço tem campo próprio, informado junto com o valor da despesa, para que o total já seja conhecido nos passos seguintes. Ela vem com 10% no Racha rápido, pode ser alterada ou desligada e é dividida na proporção do que cada pessoa consumiu.
- Quando mais de uma pessoa pagou, a soma do que cada uma pagou precisa bater com o total. Se faltar ou passar, o app mostra a diferença na mesma tela e só deixa seguir quando bater.
- Os centavos que sobram numa divisão são distribuídos um a um, de forma visível. A soma das partes é sempre igual ao total, e o total de cada pessoa, já com a taxa, fica a menos de 1 centavo do valor exato.
- O botão "comparar" mostra quanto cada pessoa pagaria se a conta fosse dividida por igual.
- Qualquer membro com conta lança despesas. Só quem lançou ou um admin pode editar e apagar uma despesa.
- Toda mudança fica num histórico visível para o grupo.

### Acerto

- No Racha rápido, o atalho "cada um pagou a sua parte" serve para quando cada pessoa pagou a sua parte direto no caixa.
- A simplificação das dívidas reduz o número de transferências. É uma configuração do grupo, que vem ligada, e o app explica por que alguém paga a uma pessoa que não pagou nada por ela.
- Uma dívida tem dois estados: devendo ou paga. Só quem recebe marca uma dívida como paga. Se quem recebe não tem conta, um admin marca.
- Pagamentos parciais valem. O app não pergunta como a pessoa pagou.
- **Pix:**
  - O QR code já vem com o valor preenchido.
  - Quem tem conta cadastra a própria chave Pix, que fica no perfil.
  - Um admin pode informar a chave de um participante que não tem conta. Para isso, precisa confirmar que a pessoa autorizou. A chave aparece como informada por quem a digitou e é apagada quando deixa de ser necessária.
- **Link de consulta:**
  - Quem não tem conta vê quanto deve por um link que só permite leitura e pode ser desligado a qualquer momento.
  - Com a comanda aberta, o link mostra os pedidos anotados até ali, com quem pediu e o valor. Quanto cada um deve aparece quando a conta fecha.
  - No Racha rápido, o link vale até 7 dias depois do encerramento.
  - No Racha fixo, o link vale 30 dias e um admin pode renová-lo.
- **Lembretes:**
  - No Racha fixo, quem tem conta e está devendo recebe um lembrete por e-mail. Um admin escolhe a frequência, que vem como semanal, e cada pessoa pode desligar os próprios lembretes.
  - Nos dois tipos, o botão "cobrar" monta uma mensagem pronta para o WhatsApp.

## O que fica de fora da primeira versão

- Transformar um Racha rápido em Racha fixo.
- Categorias de despesa e foto do recibo.
- Proporções diferentes num item compartilhado, como "Aline comeu metade".
- No modo misto, dividir o resto por partes ou por porcentagem. Por enquanto, só por igual.
- Gorjeta além da taxa de serviço, como o troco deixado na mesa.
- Pagamento dentro do app.
- Outras moedas além do real. O banco de dados já guarda a moeda de cada grupo, para que isso possa entrar depois.
- App na App Store (iPhone). No iPhone, o site pode ser instalado pelo navegador.
- Notificações no celular. Os lembretes da primeira versão são por e-mail.

## Como saber se deu certo

- Ouvir alguém contando que usou o Racha e que ele facilitou a vida.

O objetivo é ter uso real.
