# 0011: Cópias de segurança que o servidor não abre

- Status: aceita
- Data: 2026-12-23

## Contexto

O banco fica numa máquina só, então perder a máquina seria perder tudo. A cópia de segurança resolve isso, mas cria outro problema: um arquivo com os dados de todo mundo, guardado em outra empresa. Além disso, quem excluiu a conta não pode reaparecer quando uma cópia antiga for restaurada.

## Opções consideradas

Onde guardar e quem consegue abrir:

- **Foto do disco, no mesmo provedor:** é a mais fácil. Um problema na conta do provedor leva o servidor e a cópia juntos.
- **Outra empresa, com a chave guardada no servidor:** sobrevive ao provedor. Quem invadir o servidor lê e apaga as cópias antigas.
- **Outra empresa, com o servidor só podendo gravar:** quem invadir o servidor não lê, não lista e não apaga as cópias. Restaurar exige uma chave que não está lá.

Com que frequência:

- **A cada 6 horas:** perde no máximo 6 horas de lançamentos. Trabalha mais numa máquina pequena.
- **Uma vez por dia:** pode perder até 24 horas de lançamentos. É mais simples de acompanhar.

## Decisão

Uma cópia por dia, às 3h, no Backblaze B2. O servidor criptografa com o `age` usando só a chave **pública**; a chave que abre fica fora dele, no gerenciador de senhas. A credencial do servidor só grava. As cópias somem sozinhas em até 30 dias.

Antes de enviar, o servidor restaura a cópia num banco temporário e compara os totais. Quando alguém exclui a conta, o identificador aleatório dela vai na hora para o mesmo lugar, sem nome nem e-mail, e a exclusão é refeita depois de uma restauração.

## Consequências

- Invadir o servidor não dá acesso às cópias antigas.
- Perder a chave privada torna todas as cópias inúteis. Por isso há um ensaio de restauração a cada 3 meses, com a chave guardada de verdade.
- Aceitamos perder até um dia de lançamentos num desastre.
- O prazo de 30 dias está também na página de privacidade. Os dois precisam mudar juntos.
- Se uma cópia falhar, nada é enviado, e um serviço externo avisa por e-mail.
