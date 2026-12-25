# ADR-MDA-071 — Catálogos do servidor, administração e tarefas salvas

| Campo | Valor |
|---|---|
| Status | Proposto (25/12/2026); implementado. O responsável pelo produto autorizou a execução do plano em 25/12/2026 |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-010, RF-MDA-012 a 015, RF-MDA-050, CA-MDA-007 |
| Substitui | — |

## Contexto

O DBeaver mostra, além dos esquemas, objetos do banco e do servidor (bancos, triggers de evento, publicações, extensões, tablespaces), "Informações do sistema" e "Administrar". O pedido foi ter essas pastas, com suas ações, para todos os bancos do aplicativo. Os objetos variam muito entre bancos, e várias ações são destrutivas ou levam senhas. Ver o [plano](../plano/Catalogos-e-administracao.md).

## Opções consideradas

1. **Uma porta por tipo de objeto** — tipos precisos, mas dezenas de portas, casos de uso e telas quase iguais.
2. **Uma porta genérica de catálogo, com conjunto fechado de pastas e ações declaradas pelo conector** — uma tela e um caso de uso; o SQL fica no conector.
3. **Só atalhos que escrevem SQL no editor** — simples, mas sem listagem, sem confirmação própria e sem auditoria por ação.

## Decisão

Opção 2.

- `IDatabaseConnector.Catalog` (`ICatalogProvider`, `null` quando o banco não tem) declara as pastas (`CatalogFolderKind`, conjunto fechado) e, por pasta, as ações e seus campos **tipados**. Texto livre nunca entra cru no comando: nomes são citados e textos viram literais do dialeto.
- Cada pasta é lida só quando aberta, até 6.000 objetos; falha mostra o erro do servidor, nunca pasta vazia.
- Toda escrita passa por `ICatalogUseCases`: prévia com senhas mascaradas, confirmação sempre (token ligado ao SHA-256 do comando real), bloqueio em perfil somente leitura, um só comando, sem transação nem `CASCADE`, auditoria `catalog.<pasta>.<ação>` sem texto. A mensagem de erro do servidor tem as senhas do formulário removidas.
- Segredos já guardados no servidor (conexão de uma assinatura, `requirepass` do Redis) não são lidos ou saem mascarados.
- Conectores não relacionais só listam (`ReadOnlyCatalogProvider`).
- Jobs do servidor: listar, habilitar e desabilitar (no `pg_cron`, também remover). Criar, editar e executar agora ficam no editor SQL.
- **Tarefas salvas** (tabela `saved_tasks`, apagada com a conexão): script SQL ou caminho de backup, abertos sob demanda. Abrir só preenche o editor ou a página de backup; nada é executado nem agendado (o agendamento do ADR-MDA-047 segue removido). Script que possa ter credencial é recusado, pois o banco local não é criptografado.
- Sem chave de capacidade por pasta: o que existe é o que o conector declara, como nas portas de monitoramento e backup; a tabela por conector está em `docs/connectors/README.md`.

## Consequências

- Uma pasta nova em um banco é uma consulta e, se houver ação, um gerador de comando no conector.
- Não há telas ricas por objeto como no DBeaver; opções avançadas continuam no editor SQL.
- Serviços gerenciados podem recusar consultas por permissão; Aurora DSQL e SingleStore não oferecem as pastas; o Azure SQL Database não oferece jobs, servidores vinculados, publicações e assinaturas.
- Migration `AddSavedTasks` no banco local.

## Validação

`CatalogStatementTests` (um só comando com nomes hostis, senha fora da prévia, textos nos dois idiomas, sem servidor), `CatalogUseCasesTests` (confirmação, somente leitura, auditoria, tarefas), `Catalog_EveryFolderAnswers_*` no contrato dos conectores e o smoke test `CatalogFolders_*`. Db2, DynamoDB, Cosmos DB, Couchbase e os serviços gerenciados não foram executados contra um servidor real.
