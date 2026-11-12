# Política de segurança

## Como relatar uma vulnerabilidade

**Não abra uma issue pública.** Use o relato privado do GitHub: na aba **Security** deste repositório, clique em **Report a vulnerability**. Só quem mantém o projeto vê o relato.

Ajuda muito incluir:

- o que a falha permite fazer e qual parte do sistema ela afeta;
- os passos para reproduzir;
- se possível, uma sugestão de correção.

O Racha é um projeto pessoal. A primeira resposta vem em até 7 dias, e a correção é priorizada pela gravidade.

## Escopo

Estão no escopo a aplicação web, a API e a configuração de infraestrutura deste repositório (Dockerfiles, Compose, Caddy e CI).

Ficam de fora:

- ataques de negação de serviço por volume de tráfego;
- engenharia social e ataques físicos;
- resultados de scanners automáticos sem uma demonstração de impacto.

## Testes de boa-fé

Pesquisas feitas de boa-fé são bem-vindas. Use só contas criadas por você, não acesse nem altere dados de outras pessoas, e não degrade o serviço para os demais usuários.

## Versões com suporte

Apenas a versão em produção, que é sempre a da branch `main`.
