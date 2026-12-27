# 0001: Site e API no mesmo endereço

- Status: aceita
- Data: 2026-11-12

## Contexto

O Racha tem duas partes: o site, feito em React, e a API, que guarda os dados. O navegador trata cada endereço como um mundo separado. Se o site e a API ficam em endereços diferentes, a API precisa autorizar o site (CORS), e o cookie de login precisa de regras mais frouxas para viajar entre os dois.

## Opções consideradas

- **API num subdomínio, como `api.racha.dev`:** permite hospedar e escalar cada parte sozinha. Exige configurar CORS, e um erro nessa configuração pode abrir a API para outros sites.
- **Tudo no mesmo endereço, com a API em `/api`:** não há CORS nenhum, e o cookie pode ter as regras mais rígidas. As duas partes passam pela mesma porta de entrada.

## Decisão

O site e a API ficam no mesmo endereço. O Caddy recebe todas as visitas, entrega os arquivos do site e repassa para a API o que começa com `/api`. Em desenvolvimento, o Vite faz o mesmo papel, para os dois ambientes se comportarem igual.

## Consequências

- A API não autoriza nenhum outro site. O cookie da sessão só vale para o endereço exato, com o prefixo `__Host-`.
- A API não publica porta: só o Caddy fala com ela, pela rede interna do Docker.
- O código das duas partes fica no mesmo repositório, então um pull request muda a API e a tela juntas.
- O Caddy vira ponto único: se ele cai, cai tudo.
- Se um dia existir um app nativo ou uma API pública para terceiros, esta decisão precisa ser revista.
