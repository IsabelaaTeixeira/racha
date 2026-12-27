# 0004: Backend em .NET, um só

- Status: aceita
- Data: 2026-11-18

## Contexto

A primeira versão da API, ainda um esqueleto, foi feita em Python com FastAPI. Antes de começar as contas e o login, valia decidir a plataforma de vez: com pouco código, trocar custava pouco; depois, custaria muito.

O app guarda dados pessoais e faz contas com dinheiro. Isso pede tipos rígidos, segurança pronta de fábrica e uma versão com suporte longo.

## Opções consideradas

- **Continuar em Python com FastAPI:** já funcionava e é rápido de escrever. Login, limite de pedidos e proteção de dados viriam de bibliotecas de terceiros.
- **.NET com ASP.NET Core:** traz autenticação, limite de pedidos e criptografia na própria plataforma, e está entre os mais usados no Brasil. Obriga a refazer o esqueleto.
- **.NET e Node.js juntos:** dois servidores com o mesmo papel, o dobro de trabalho e o dobro de portas para proteger.

## Decisão

Um backend só, em C# com .NET 10, que é uma versão de suporte longo. As rotas usam Minimal APIs, e o banco (PostgreSQL) é acessado pelo Entity Framework Core. O Node.js fica apenas como ferramenta para construir o site.

## Consequências

- Poucas dependências: em produção, a API usa três pacotes além da plataforma (o login com o Google, o PostgreSQL e a documentação da API).
- Avisos do compilador e vulnerabilidades conhecidas nos pacotes derrubam o build.
- A imagem final não tem terminal nem gerenciador de pacotes, o que deixa menos ferramentas para um invasor.
- O site e a API têm linguagens diferentes. Os formatos dos dados são escritos dos dois lados, e uma mudança precisa ser feita em ambos.
- A versão principal do .NET só muda por decisão, com o projeto todo junto. A próxima prevista é o .NET 12, que também terá suporte longo.
