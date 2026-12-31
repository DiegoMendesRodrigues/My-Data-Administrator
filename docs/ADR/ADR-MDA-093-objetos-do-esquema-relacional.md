# ADR-MDA-093 — Criar, alterar e excluir os demais objetos dos bancos relacionais

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-012 a 015, CA-MDA-006, 007 e 009; estende o ADR-020 |
| Substitui | — |

## Contexto

Tabelas, colunas e índices já têm ação própria. Esquemas, views, rotinas, triggers, sequências, pacotes, sinônimos e tipos não têm criar ou excluir com prévia; view e trigger só abrem um modelo no editor.

## Opções consideradas

1. **Estender `IAdminActionProvider`** e criar código como texto no editor.
2. Construtor visual para views e rotinas: caro e sem parser (ADR-008 pendente).

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1. Ações novas: criar e excluir esquema; excluir view, view materializada (e atualizar), rotina (com assinatura do catálogo), trigger, pacote, sinônimo e tipo; criar, alterar e excluir sequência por formulário.
- `BuildObjectDefinitionForEdit` abre o DDL atual no editor, sem executar.
- Mesmo fluxo do ADR-020 (prévia, token, risco, auditoria), sem `CASCADE` nem `IF EXISTS`.
- Capacidades novas `admin.schema.create`, `admin.schema.drop`, `admin.object.drop` e `admin.sequence.write`.
- A criação de bancos está no ADR-092.
- Tela de tabela também para Firebird e Db2 (Db2 Parcial).

## Detalhamento

Matriz das ações novas (● suportado, ○ o banco não tem):

| Objeto | PostgreSQL | SQL Server | MySQL/MariaDB | SQLite | DuckDB | Oracle | Firebird | Db2 |
|---|---|---|---|---|---|---|---|---|
| Esquema | ● | ● | ○ (é o banco) | ○ | ● | ○ (é o usuário) | ○ | ● |
| View | ● | ● | ● | ● | ● | ● | ● | ● |
| View materializada | ● | ○ | ○ | ○ | ○ | ● | ○ | ● (MQT) |
| Rotina | ● | ● | ● | ○ | ● (macro) | ● | ● | ● |
| Trigger | ● | ● | ● | ● | ○ | ● | ● | ● |
| Sequência | ● | ● | MariaDB | ○ | ● | ● | ● | ● |
| Pacote | ○ | ○ | ○ | ○ | ○ | ● | ● | ● (módulo) |
| Sinônimo | ○ | ● | ○ | ○ | ○ | ● | ○ | ● (alias) |
| Tipo | ● | ● | ○ | ○ | ● | ● | ● (domínio) | ● |

A matriz é a proposta inicial; cada célula é confirmada por teste, e o que falhar vira Parcial ou `Unsupported` com o motivo.

**Db2:** passa a ter CI próprio (ver o plano da Fase 14), em vez de ficar sem sprint.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Cobre o que o banco oferece pela própria conexão; o que ele não tem é declarado `Unsupported` com o motivo.

## Validação

Contrato e integração por conector (SQLite e DuckDB sem servidor; PostgreSQL, SQL Server, MySQL, MariaDB e Firebird no CI; Oracle no `oracle.yml`). Db2 nunca rodou contra servidor real.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Código (view, rotina, trigger) como texto no editor, sem construtor visual: recomendação **sim**.
2. Aceitar o Db2 Community no CI (termos da IBM): recomendação **sim**, após revisão dos termos.
