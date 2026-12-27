# 0005: Sessão guardada no banco

- Status: aceita
- Data: 2026-11-19

## Contexto

Depois do login, o app precisa lembrar quem é a pessoa nas próximas visitas. Se o celular for roubado, ela precisa conseguir cortar esse acesso na hora.

## Opções consideradas

- **Token que se valida sozinho (JWT)\*:** a API não consulta o banco a cada pedido. Um token roubado vale até vencer, a não ser que exista uma lista de bloqueio, que traz a consulta de volta.
- **Cookie padrão do ASP.NET:** vem pronto. Os dados ficam dentro do próprio cookie, então também não dá para derrubar uma sessão pelo servidor sem trabalho extra.
- **Token aleatório com a sessão no banco:** cada pedido faz uma consulta a mais. Apagar a linha encerra a sessão na hora.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

O cookie leva só um token aleatório de 256 bits. O banco guarda o hash dele, e cada pedido procura a sessão por esse hash. A sessão dura 30 dias contados do login e não aumenta com o uso.

Trocar a chave Pix e excluir a conta pedem um login feito nos últimos 10 minutos.

## Consequências

- "Sair" e "Sair de todos os aparelhos" valem na hora.
- Quem ler o banco não consegue entrar em nenhuma conta, porque o hash não serve como token.
- Um cookie roubado não basta para a ação mais lucrativa de um golpe, que é trocar a chave Pix.
- Uma vez por mês, a pessoa entra de novo.
- O cookie é `SameSite=Lax`, e não `Strict`: com `Strict`, quem tocasse num link do Racha no WhatsApp chegaria desconectado. Por isso existe também uma proteção própria contra pedidos vindos de outros sites.
- A consulta extra por pedido não pesa no tamanho atual. Se pesar, um cache curto resolve, ao custo de alguns segundos para uma sessão cair.
