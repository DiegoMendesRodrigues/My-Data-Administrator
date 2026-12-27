# Fase 15 — Aceite manual (conta do GitHub)

**Estado:** pendente. Nada aqui foi executado contra uma conta real do GitHub: os testes usam respostas simuladas.

Use uma conta ou um repositório descartável.

## Token

No GitHub: **Settings → Developer settings → Personal access tokens**.

- **Fine-grained:** acesso aos repositórios desejados (ou todos, para criar), permissão **Administration: Read and write**.
- **Classic:** escopo `repo`; para excluir, também `delete_repo`.

Anote aqui os escopos mínimos que de fato funcionaram (é a validação pedida pelo ADR-MDA-105).

## Roteiro

| # | Passo | Esperado | Resultado |
|---|---|---|---|
| 1 | Projeto → GitHub; colar o token e conectar | Mostra o login; o campo é limpo | |
| 2 | Lista de repositórios, com filtro | Os seus e os das organizações | |
| 3 | Criar repositório privado | Pede confirmação; aparece na lista | |
| 4 | Clonar o repositório escolhido | Abre o formulário de clone da página Git | |
| 5 | Ligar ao projeto aberto e enviar pela página Git | Envia com as suas credenciais do Git | |
| 6 | Renomear, descrição, branch padrão | Cada um pede confirmação e aparece no site | |
| 7 | Tornar público e voltar a privado | O aviso fala do histórico visível | |
| 8 | Arquivar e desarquivar | Feito no site | |
| 9 | Excluir, digitando o nome errado e depois o certo | Errado não exclui | |
| 10 | Token sem permissão; token revogado; sem rede | Mensagens claras, sem o token | |
| 11 | Auditoria e pasta de logs | `githost.*` sem nome de repositório; nenhum token | |
| 12 | Remover a conta | Some do cofre do sistema | |
| 13 | Linux (Secret Service) | Igual ao Windows | |
