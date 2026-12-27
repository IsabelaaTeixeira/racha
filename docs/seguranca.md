# Segurança do Racha

Este documento diz o que o Racha protege, de quem, como, e o que ainda pode dar errado. Ele segue as quatro perguntas da modelagem de ameaças: no que estamos trabalhando, o que pode dar errado, o que fazemos a respeito e se fizemos o bastante.

- **Achou uma falha?** Veja como avisar em [SECURITY.md](../SECURITY.md).
- **Quer saber o que o app guarda sobre você?** Veja a página de privacidade, em `/privacidade`.

Última revisão: 27/12/2026, com o site no ar e usado por poucas pessoas. Não foi conferida por dentro a máquina do servidor, só o que ela mostra para fora.

## Em resumo

- **O maior risco é a troca da chave Pix.** Quem conseguir pôr a própria chave no lugar da chave de outra pessoa recebe o dinheiro dos amigos dela.
- **Não há senha nem dinheiro no Racha.** O login é pelo Google ou por e-mail, e o pagamento acontece no app do banco.
- **Uma cópia do banco não abre nenhuma conta nem mostra nenhuma chave Pix.** Mostra nomes, e-mails e valores.
- **O servidor é o ponto que concentra tudo.** Quem o controlar por inteiro tem acesso aos dados atuais.

## O que protegemos

| O quê | Por que importa | Como fica guardado |
| --- | --- | --- |
| Chave Pix | Desvia dinheiro, e pode ser um CPF, telefone ou e-mail | Criptografada, com a chave fora do banco |
| Acesso à conta | Permite agir como a pessoa | Só o hash da sessão e do link de login |
| Contas, dívidas e pagamentos | Mostram com quem, onde e quanto a pessoa gasta | No banco, sem criptografia própria |
| E-mail e nome | Identificam a pessoa | No banco, sem criptografia própria |
| Valores corretos | Um valor trocado vira prejuízo e briga | Só quem lançou ou um admin muda, com histórico |
| Cópias de segurança | São todos os dados num arquivo só | Criptografadas; o servidor não consegue abri-las |
| Chaves do servidor | Abrem as chaves Pix e recriam os links dos rachas | Num arquivo que só o administrador do servidor lê |

## Por onde os dados passam

```
 Navegador ──HTTPS──> Caddy ──> API ──> PostgreSQL
     │                           │          │
     └── Google (login)          │          └── cópia diária, criptografada ──> Backblaze
                                 ├── Resend (e-mails)
                                 └── Backblaze (identificador das contas excluídas)

 GitHub ──SSH, só "publique este commit"──> servidor
```

Cada seta que entra no servidor é um ponto de desconfiança. A API confere tudo de novo, mesmo o que o site já conferiu, porque um pedido pode vir de fora do site.

## Em que confiamos

Se algo desta lista falhar, a proteção falha junto:

- o aparelho e o navegador da pessoa não estão invadidos;
- só a pessoa lê o próprio e-mail, que é a porta de entrada da conta;
- o Google, o Resend, o Azure, o Backblaze, a Cloudflare (DNS) e o GitHub cumprem o papel deles;
- as pessoas de um racha se conhecem.

## O que pode dar errado e o que fazemos

### Entrar na conta de outra pessoa

| Ameaça | O que fazemos |
| --- | --- |
| Adivinhar o link ou a sessão | São 256 bits aleatórios. O banco guarda só o hash |
| Adivinhar o código de 6 dígitos | 5 tentativas por código, 10 erradas por dia para cada e-mail, e limite por IP |
| Reusar um link antigo | Vale 15 minutos e uma vez só. Usar um cancela os outros |
| Encher a caixa de e-mail de alguém | 3 pedidos por e-mail e 10 por IP a cada 15 minutos. Só passa um endereço puro, para um formato estranho não driblar o limite |
| Gastar os e-mails do dia para ninguém mais entrar | 30 pedidos por IP em 24 horas. Entrar pelo Google não depende de e-mail |
| Descobrir quem tem conta | A resposta é a mesma com ou sem conta |
| Roubar a sessão por um script | O cookie é invisível para scripts, e a página só executa scripts do próprio site (CSP) |
| Outro site agir em nome da pessoa (CSRF) | O pedido precisa vir do Racha e trazer um cabeçalho próprio |

### Desviar um Pix

| Ameaça | O que fazemos |
| --- | --- |
| Trocar a chave com uma sessão roubada | Exige login feito nos últimos 10 minutos e avisa por e-mail |
| Trocar a chave com o celular desbloqueado da pessoa | Não dá para impedir (veja os riscos que aceitamos). Por 7 dias, quem vai pagar vê que a chave mudou e é orientado a conferir o nome no app do banco. A pessoa recebe um e-mail |
| Um admin informar a própria chave como se fosse de outra pessoa | O app mostra quem informou a chave, e o histórico registra. Só vale para quem não tem conta. Se já havia outra chave, quem vai pagar vê o mesmo aviso |
| Alterar a chave direto no banco | A criptografia detecta a mudança. Uma chave copiada para outra pessoa não abre |
| Ver a chave de alguém sem dever nada a ela | No app, só quem deve ou recebe aquela dívida vê o copia e cola |

### Ver ou mexer num racha alheio

| Ameaça | O que fazemos |
| --- | --- |
| Trocar o número do racha no endereço | Toda rota confere se a pessoa está no racha. Racha alheio e racha inexistente dão a mesma resposta |
| Adivinhar um convite ou link de consulta | São 128 bits, com limite de tentativas por IP |
| Um convite cair em mãos erradas | Um admin gera outro, e o antigo para de valer. A entrada fica no histórico, e um admin pode tirar a pessoa |
| O link de consulta cair em mãos erradas | Ele não muda nada e tem prazo. Um admin pode desligar na hora ou gerar outro, e o antigo para de valer. Buscadores são avisados para não listar |
| Alguém tirado do racha continuar com os links | Ao tirar uma pessoa, o app pergunta ao admin se troca o convite e o link de consulta |
| Entrar com um nome que parece o de outra pessoa | Um racha não tem dois nomes iguais, e as letras invisíveis são tiradas. Letras parecidas de outro alfabeto ainda passam |
| Os códigos aparecerem em registros | O Caddy os apaga antes de gravar, também quando um pedido falha, e o CI confere |
| Outra pessoa que usa o mesmo navegador achar os dados | A API pede para o navegador não guardar nenhuma resposta |

### Mexer nos valores

| Ameaça | O que fazemos |
| --- | --- |
| Editar a conta lançada por outra pessoa | Só quem lançou ou um admin edita. O histórico mostra o valor antigo e o novo |
| Marcar como paga uma dívida que não foi | Só quem recebe marca, ou um admin, se essa pessoa não tem conta |
| Duas pessoas salvarem ao mesmo tempo | A segunda é avisada, e nada é sobrescrito em silêncio |
| Mandar valores absurdos direto para a API | A API refaz o cálculo e tem limites de valor, itens e pessoas |

### Atacar o servidor ou o código

| Ameaça | O que fazemos |
| --- | --- |
| Entrar no servidor | SSH só com chave e sem root, firewall e atualizações de segurança automáticas |
| Roubar a chave de deploy | Ela só publica um commit que já está no registro de imagens, o que inclui uma versão antiga. Não abre terminal |
| Uma biblioteca ou ferramenta maliciosa | Versões travadas com hash, pacotes com assinatura conferida, imagens e ferramentas do CI fixadas por hash |
| Falha conhecida numa dependência | O CI recusa falhas altas e críticas que já têm correção |
| Um segredo parar no repositório | Busca automática antes do commit e em todo o histórico, no CI |
| Sobrecarregar a API com pedidos enormes | Ela recusa pedidos de mais de 100 KB, ou 1 MB nas contas e na comanda |
| Subir o app mal configurado | Sem uma chave obrigatória, a API não liga |
| Perder o banco | Cópia diária em outra empresa, restaurada e conferida antes do envio |

## Se algo for invadido

O que alguém consegue em cada caso, para saber o tamanho do problema:

**A sessão de uma pessoa (cookie roubado).** Vê os rachas dela, baixa os dados, lança contas e marca pagamentos como ela, por até 30 dias. Não troca a chave Pix dela nem exclui a conta, mas consegue apagar a chave. Se ela for admin de um racha, consegue informar a chave Pix de quem não tem conta, e isso fica no histórico. "Sair de todos os aparelhos" encerra o acesso.

**O e-mail de uma pessoa.** Entra na conta e faz tudo o que ela faria, inclusive trocar a chave Pix. O aviso da troca chega no mesmo e-mail invadido.

**Um link de consulta.** Vê os nomes, os valores e a comanda daquele racha. Escolhendo o nome de quem deve, vê também o copia e cola, que contém a chave Pix de quem recebe. Não muda nada.

**Uma cópia do banco.** Vê nomes, e-mails, contas e dívidas de todo mundo. Não vê chaves Pix e não entra em nenhuma conta.

**Uma cópia de segurança.** Nada, sem a chave privada, que não fica no servidor.

**O servidor inteiro.** Tudo o que existe naquele momento, inclusive as chaves Pix, porque a chave que as abre está ali. Não lê, não lista e não apaga as cópias antigas. Elas vencem em até 30 dias, então a invasão precisa ser notada antes disso.

**A conta do GitHub do projeto.** Publica código no servidor. Na prática, equivale a invadir o servidor.

**O serviço de e-mail.** Lê os links e os códigos de login enviados, que valem 15 minutos.

## Riscos que aceitamos

| Risco | Por que aceitamos |
| --- | --- |
| O link de consulta mostra a chave Pix de quem recebe | Sem isso, quem não tem conta não conseguiria pagar. O link tem prazo e pode ser desligado ou trocado |
| O código de login aparece no assunto do e-mail, visível na tela bloqueada | Facilita entrar. O código vale 15 minutos |
| Quem estiver com o celular desbloqueado de outra pessoa consegue trocar a chave Pix dela | O Google não aceita pedidos para a pessoa se identificar de novo, e o código por e-mail chega no mesmo aparelho. O aviso para quem vai pagar reduz o estrago. Digital ou rosto (passkey) resolveria e pode vir depois |
| Quem controla o servidor abre as chaves Pix | A API precisa abri-las para montar o QR code. Separar isso pediria um serviço a mais |
| Contas e dívidas não têm criptografia própria no banco | O banco não é acessível de fora. A criptografia impediria buscas e somas |
| Uma pessoa do racha age de má-fé | O histórico mostra quem fez o quê. O app não resolve brigas |
| A porta do SSH fica aberta para a internet | O deploy vem do GitHub, que não tem endereço fixo. Só entra quem tem a chave |
| Perder até um dia de lançamentos num desastre | Uma cópia por dia é mais simples, e o uso inicial é pequeno |

## Fora do escopo

- Ataques por volume, que tentam derrubar o site com excesso de visitas.
- Celular, computador ou conta Google da pessoa já invadidos.
- Golpes por conversa, como alguém pedir a chave Pix pelo WhatsApp fingindo ser um amigo.
- Se o pagamento foi mesmo feito: isso acontece no banco, fora do Racha.

## O que falta

Feito antes de divulgar o site (27/12/2026):

- [x] Restaurar uma cópia real com a chave guardada. O próximo ensaio é em março de 2027.
- [x] Pedir duas etapas para entrar na conta do GitHub.
- [x] Avisar por e-mail quando o site sai do ar.

Feito ao abrir o repositório (27/12/2026):

- [x] Proteger a `main`: exigir pull request e CI verde.
- [x] Ligar o bloqueio de segredos no push, a análise de código (CodeQL) e o relato privado de falhas.
- [x] Só rodar o CI em pull requests de fora depois de uma aprovação.

Depois:

- [ ] Revisar o app pela lista OWASP ASVS, nível 1.
- [ ] Limitar pedidos por conta nas rotas de quem já entrou. Hoje, o limite existe só no login, nos convites e no link de consulta.
- [ ] Dar à API um usuário do banco sem poderes de administrador. Hoje ela usa o mesmo que cria as tabelas, então uma falha grave nela alcançaria o banco inteiro.
- [ ] Tirar dos containers as permissões do Linux que eles não usam e limitar a memória de cada um.
- [ ] Publicar no DNS quais autoridades podem emitir certificado para o domínio (CAA).
- [ ] Avisar quando houver sinais de abuso, como muitas tentativas de login. Hoje, só o site fora do ar e a cópia que falhou geram aviso.

## Quando revisar

- Uma vez por ano.
- Quando o app passar a guardar um dado novo ou usar um serviço novo.
- Quando mudar o login, o Pix, os links ou o servidor.
- Depois de qualquer incidente.

Este documento reduz o risco, mas não garante que não existam falhas. Se você encontrar uma, [avise](../SECURITY.md).

As decisões por trás destas proteções estão em [adr/](adr/README.md): [login](adr/0003-login-sem-senha.md), [sessão](adr/0005-sessao-guardada-no-banco.md), [Pix](adr/0009-pix-sem-movimentar-dinheiro.md), [servidor](adr/0010-um-servidor-com-docker-compose.md) e [cópias](adr/0011-copias-que-o-servidor-nao-abre.md).
