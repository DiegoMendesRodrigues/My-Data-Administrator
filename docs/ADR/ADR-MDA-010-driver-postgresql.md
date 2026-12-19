# ADR-MDA-010 — Driver do conector PostgreSQL

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-003, RF-MDA-004, RF-MDA-005, RF-MDA-006, RF-MDA-010, RF-MDA-023, CA-MDA-009 |
| Substitui | — |

## Contexto

O PostgreSQL é conector P1 da Fase 2 (EFT §3.5 e §25). O conector precisa de conexão autenticada com TLS validado, execução assíncrona e cancelável, transações, metadados e modo somente leitura, rodando no processo do app em Windows e Linux.

## Opções consideradas

1. **Npgsql** (PostgreSQL License, projeto oficial da comunidade .NET do PostgreSQL) — ADO.NET totalmente gerenciado e assíncrono, cancelamento por `CancellationToken` (envia o cancel request do protocolo), TLS com validação, mapeamento rico de tipos. É o provider do EF Core para PostgreSQL.
2. **ODBC (psqlODBC)** — exigiria driver nativo instalado no sistema e perderia tipos e cancelamento assíncrono.
3. **Devart dotConnect** — comercial, incompatível com a distribuição aberta.

## Decisão

Opção 1, versão 10.x (linha alinhada ao .NET 10). Regras do conector:
- `Endpoint` é `host[:porta]` (porta 5432 por padrão); banco obrigatório no perfil ou `postgres`;
- autenticação `UsernamePassword` (senha do cofre, só em memória durante a abertura) e `Integrated` (GSS/SSPI, sem senha);
- `Exigir TLS` usa `SslMode=VerifyFull`; sem ele, `SslMode=Prefer`;
- sem pool (`Pooling=false`), para que fechar a sessão encerre a conexão e a senha não fique em cache de pool;
- perfil somente leitura abre a sessão com `default_transaction_read_only=on` (o servidor rejeita escrita com SQLSTATE 25006);
- cancelamento pelo token das APIs assíncronas; a sessão continua utilizável depois;
- `Application Name=My Data Administrator`, para o DBA identificar as sessões.

## Consequências

- Um pacote novo (`Npgsql`), sem dependência nativa.
- O `default_transaction_read_only` é uma proteção contra acidentes: quem tem permissão pode desligá-lo com `SET`, que o classificador da aplicação bloqueia em perfis somente leitura. A proteção definitiva é um login sem permissão de escrita.
- O PostgreSQL não gera DDL de tabela no servidor: o script de criação de tabelas é montado pelo conector a partir do catálogo (colunas, chave primária); views, funções e índices usam `pg_get_viewdef`, `pg_get_functiondef` e `pg_get_indexdef`.

## Validação

`ConnectorContractTests` e `Integration.PostgreSql` rodam no CI (Ubuntu) contra um container `postgres:17` descartável; sem a variável `MDA_TEST_POSTGRES` os testes são pulados.

**Aprovação:** o merge do PR que introduz este ADR o aprova; ao mergear, mude o status para Aprovado.
