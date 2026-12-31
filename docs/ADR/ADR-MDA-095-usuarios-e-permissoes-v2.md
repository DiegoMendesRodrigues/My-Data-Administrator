# ADR-MDA-095 — Usuários e permissões nos demais relacionais

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-004, CA-MDA-009; estende o ADR-069 |
| Substitui | — |

## Contexto

A gestão de usuários existe só em PostgreSQL, SQL Server e MySQL/MariaDB.

## Opções consideradas

1. **Estender `IAccessControlProvider`** aos que administram usuários pela conexão.
2. Deixar só pelo editor SQL.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1 para Oracle, Firebird, Azure SQL Database (usuário contido) e SingleStore (Parcial). Db2 e Aurora DSQL ficam fora (usuários no sistema ou no IAM).

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Mesmas regras de senha, confirmação e auditoria do ADR-069.

## Validação

Integração em Firebird e Oracle; Azure SQL e SingleStore sem servidor de teste.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Incluir usuários nesta fase: recomendação **sim** para os relacionais; os não relacionais estão no ADR-104.
