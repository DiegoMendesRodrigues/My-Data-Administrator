# ADR-MDA-092 — Criação de bancos de dados, inclusive arquivos

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-012 a 014, CA-MDA-009 |
| Substitui | complementa os ADRs 009, 013, 033 e 071 |

## Contexto

O aplicativo cria bancos em PostgreSQL, SQL Server e MySQL/MariaDB. SQLite, DuckDB e Firebird só abrem o que existe; Oracle e Db2 não têm a ação. O responsável pediu criação em todos.

## Opções consideradas

1. Permitir que "abrir" crie o que não existe: um caminho errado criaria um banco vazio em silêncio.
2. **Criar como ação explícita e separada**; abrir continua sem criar.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

| Banco | Como |
|---|---|
| SQLite, DuckDB | porta `IDatabaseConnector.FileCreator` e `ICreateLocalDatabaseUseCase`, antes de haver sessão |
| Firebird | `CreateDatabase` do driver em modo de rede; caminho do **servidor**; pelo `ICatalogProvider` |
| Oracle | `CREATE PLUGGABLE DATABASE` no `CDB$ROOT`; Autonomous e RDS `Unsupported` |
| Db2 | não é SQL (é comando da instância): `Unsupported` pela conexão, com o comando `db2 create database` pronto para copiar |
| Não relacionais | pelo `IContainerAdminProvider` (ADR-096) |

- Arquivo: nunca sobrescreve; o nome é reservado com `FileMode.CreateNew`, o banco é criado num temporário na mesma pasta e trocado no fim. Só este caso de uso usa o modo de criação.
- Servidor: prévia, confirmação sempre, somente leitura bloqueia, auditoria sem caminho nem senha.
- No fim, o aplicativo oferece criar o perfil de conexão.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

**Complemento (30/12/2026):** no Oracle só a criação de PDB roda pelo aplicativo. Abrir, fechar e excluir exigem conexão `AS SYSDBA`, que o conector não oferece (ADR-032): o aplicativo mostra o comando para copiar.

## Consequências

Ninguém cria um banco por engano ao abrir. Senha do administrador da PDB vem do cofre e é mascarada na prévia.

## Validação

SQLite e DuckDB sem servidor (inclusive arquivo existente e falha no meio); Firebird no CI; Oracle no `oracle.yml`.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Db2 sem criação pela conexão: recomendação **aceitar**; a alternativa seria chamar o `db2` instalado na máquina, o que só serve para instância local.
