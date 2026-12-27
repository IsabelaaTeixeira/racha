# 0006: Componentes próprios no site

- Status: aceita
- Data: 2026-11-19

## Contexto

O Racha tem uma cara própria: papel, azulejo, mostarda e botões com sombra de carimbo. O visual foi desenhado inteiro num protótipo antes do código. Faltava decidir como levar isso para o React.

## Opções consideradas

- **Biblioteca com visual pronto, como Material UI\*:** é rápida e traz acessibilidade. Quase todo o visual teria de ser desfeito para virar o do Racha.
- **Biblioteca só de comportamento, sem visual\*:** resolve teclado e leitor de tela em peças difíceis, como janelas e menus. O app quase não tem essas peças.
- **Componentes próprios com Tailwind:** saem exatamente como no protótipo. A acessibilidade vira responsabilidade do projeto.

\* Não foi comparada na época. Entrou na escrita deste registro, para explicar a escolha.

## Decisão

Componentes próprios, escritos com Tailwind, com as cores do protótipo guardadas como variáveis. A mesma ideia vale para o que é pequeno e estável: os ícones, o roteador e o service worker também são do projeto. Uma dependência entra quando errar sozinho sairia caro, como no QR code.

## Consequências

- Em produção, o site usa React, duas fontes e uma biblioteca de QR code. Há pouca coisa de terceiros para vigiar.
- As cores padrão do Tailwind foram removidas, então nenhuma tela consegue sair da paleta.
- A acessibilidade é testada: o axe roda sobre as telas, e um teste confere o contraste das cores nos dois temas. Testes automáticos não pegam tudo: a conferência com um leitor de tela de verdade fica para a etapa de acabamento.
- Uma peça mais complexa, como um calendário ou uma lista com busca, dá mais trabalho aqui. Se aparecerem várias, vale rever a opção de biblioteca só de comportamento.
