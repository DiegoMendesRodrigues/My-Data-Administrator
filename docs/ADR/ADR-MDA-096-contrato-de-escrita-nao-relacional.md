# ADR-MDA-096 — Contrato de escrita dos conectores não relacionais

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-031, CA-MDA-006, 007 e 009; estende os ADRs 080, 081 e 084 |
| Substitui | — |

## Contexto

Só MongoDB e Redis escrevem, e em parte. CouchDB, Couchbase, Cassandra, DynamoDB e Cosmos são somente leitura, com guardas léxicas no editor.

## Opções consideradas

1. **Escrita só por portas tipadas**; editor e guardas continuam somente leitura.
2. Aceitar comandos de escrita no editor (CQL, SQL++, PartiQL): exige classificador e análise de risco por dialeto.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1. Nenhuma escrita passa pelo `QueryExecutor`.
- Itens: generalizar `IDocumentEditProvider`, com `Version` opaca (`_rev`, CAS, ETag) e chave de partição. Onde não há versão, a condição usa os valores originais (`$set` filtrado, `ConditionExpression`, LWT `IF`).
- Estrutura: porta nova `IContainerAdminProvider` (bancos, coleções, tabelas e índices), com prévia legível; o criar e excluir coleção do ADR-084 passa para ela. Capacidades `data.container_admin` e `data.index_admin`.
- `ReadOnly` sobe para `ReadOnlyDatabaseSession`, conferido por toda classe de escrita.
- **Gravação nunca é repetida** (`MaxErrorRetry = 0` no DynamoDB, `IsIdempotent = false` no Cassandra); tempo esgotado vira `edit.result_unknown`.
- Teste de arquitetura: só `*Editor` e `*ContainerAdmin` chamam APIs de escrita.
- Confirmação sempre; excluir e esvaziar são destrutivos; auditoria sem id, chave nem valor.
- Um item por vez, como nos ADRs 080 e 081.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Base comum para os ADRs 097 a 103. Usuários estão no ADR-104. Importação e exportação em massa ficam para um ADR próprio.

## Validação

Testes unitários do caso de uso, regra de arquitetura e integração por conector.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Sem comandos de escrita no editor: recomendação **sim**.
2. Recurso pago (DynamoDB, Cosmos, bucket): **permitir**, com padrão de menor custo, aviso e confirmação forte.
3. Esvaziar contêiner: **incluir** como destrutivo.
4. Importação e exportação em massa: **fora**, em ADR próprio.
