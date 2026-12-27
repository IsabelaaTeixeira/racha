# 0002: Pessoas sem conta no racha

- Status: aceita
- Data: 2026-11-14

## Contexto

O Racha nasceu para dois momentos: a conta na hora, na mesa do bar, e o grupo ao longo do tempo, como uma viagem ou uma república. Na mesa do bar, ninguém para a conversa para criar conta num app. Se todo mundo precisasse de conta, o caso mais comum não funcionaria.

## Opções consideradas

- **Conta obrigatória para todos:** o modelo de dados fica simples, e toda ação tem dono. Mata o uso no bar.
- **Ninguém tem conta, tudo por link\*:** é o começo mais rápido possível. Qualquer pessoa com o link mexeria nos valores, sem deixar rastro de quem foi.
- **Só quem cria precisa de conta:** as outras pessoas entram pelo nome. Exige tratar os dois tipos de participante em todas as regras.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

Só quem cria o racha precisa ter conta. As outras pessoas são um nome na lista. Quem quiser participar entra pelo link de convite e assume o próprio nome, com o histórico junto. Quem só quer ver quanto deve usa o link de consulta, que não pede login e não permite mudar nada.

## Consequências

- Uma pessoa do racha (`Member`) e uma conta (`User`) são coisas diferentes no banco. A pessoa pode ganhar uma conta depois, e, se a conta for excluída, o nome continua no racha para as somas fecharem.
- Só quem tem conta lança e edita. Assim, o histórico sempre diz quem fez.
- Várias regras têm duas versões. Por exemplo, quem recebe marca a dívida como paga; se essa pessoa não tem conta, um admin marca.
- O link de consulta mostra nomes e valores a quem o tiver. Por isso, ele tem prazo e pode ser desligado. O risco está em [segurança](../seguranca.md).
