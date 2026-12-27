# 0010: Um servidor com Docker Compose

- Status: aceita
- Data: 2026-12-05

## Contexto

O app precisa ficar no ar o tempo todo, com banco de dados, HTTPS e deploy automático, gastando perto de zero. O uso esperado no começo é pequeno, e uma pessoa cuida de tudo.

## Opções consideradas

- **Plataforma pronta com plano grátis:** não há servidor para cuidar. Nos planos grátis avaliados, o app dorme depois de alguns minutos sem visita, e o banco grátis é apagado depois de algumas semanas.
- **Servidor grátis da Oracle:** é uma máquina maior. Pede cartão, tem relatos de falta de vaga e desliga máquinas com pouco uso, que seria o caso do Racha.
- **Servidor pago (Hostinger ou Hetzner):** é simples e estável, por algumas dezenas de reais por mês.
- **Servidor no Azure com crédito de estudante:** não pede cartão. A máquina tem só 1 GB de memória, o benefício tem prazo, e cada conta de estudante só pode criar máquinas em algumas regiões. Na do projeto são cinco: Chile, Espanha, Bélgica e duas nos Estados Unidos. São Paulo não está entre elas.

## Decisão

Uma máquina virtual no Azure, no Chile, a região permitida mais perto do Brasil, com o site, a API, o banco e as cópias de segurança rodando com Docker Compose. Um script do repositório prepara o servidor, e cada merge na `main` com o CI verde publica a versão nova.

## Consequências

- Os dados ficam fora do Brasil, e a página de privacidade diz onde. Cada pedido também viaja mais longe do que iria até São Paulo.
- O mesmo arquivo do Compose roda em qualquer servidor com Docker. Mudar de provedor é preparar outra máquina, restaurar a cópia e apontar o domínio.
- A chave que o GitHub usa só consegue pedir "publique este commit". Ela não abre um terminal.
- Tudo está numa máquina só. Se ela falhar, o app sai do ar até ser restaurado, e pode perder os lançamentos feitos desde a última cópia (até um dia).
- Cada deploy pode deixar o site fora do ar por alguns segundos, enquanto os containers trocam.
- 1 GB de memória é justo. O servidor usa 2 GB de disco como memória extra, e o consumo será medido antes da abertura.
- Atualizar o sistema passa a ser responsabilidade do projeto. As atualizações de segurança são automáticas.
- Rever quando o uso crescer ou quando o benefício do Azure acabar, em dezembro de 2027.
