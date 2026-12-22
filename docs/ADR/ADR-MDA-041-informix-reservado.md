# ADR-MDA-041 — Informix: adiado até haver como validar

| Campo | Valor |
|---|---|
| Status | Aprovado (decisão da execução da Sprint 42, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3 (Informix, P3), ADR-MDA-002, ADR-MDA-004, ADR-MDA-039, ADR-MDA-040 |

## Contexto

O host auxiliar (ADR-MDA-004 e 039) e o carregamento do provedor da IBM a partir da pasta do usuário (ADR-MDA-040) servem ao Informix: a IBM documenta o provedor `IBM.Data.Db2` como o caminho .NET atual para o Informix (o provedor próprio `IBM.Data.Informix` está obsoleto). O que **não** é reaproveitável é o conteúdo do conector: catálogo (`systables`, `syscolumns`, `sysindexes`...), paginação (`SKIP`/`FIRST` e, conforme a versão, `LIMIT`), tipos, SPL, `TRUNCATE` e o tratamento de transação por tipo de banco (com ou sem log). Nada disso pode ser verificado sem um servidor Informix e o cliente (CSDK/SDK) instalado.

## Decisão

1. **O conector Informix não entra nesta sprint.** Fica **Reservado**: a infraestrutura está pronta (`informix` só precisa de uma linha no `DriverCatalog` do host, apontando para o mesmo `IBM.Data.Db2`) e o desenho está decidido, mas o conteúdo (catálogo, paginação, dialeto SPL, administração) seria escrito sem nenhuma verificação, o que o projeto não aceita para código que roda comandos de administração.
2. **Critério para tirar da reserva:** (a) um servidor Informix utilizável em teste (a imagem de desenvolvimento da HCL/IBM serve, em workflow próprio) ou um ambiente do responsável; (b) o SDK do cliente instalado nesse ambiente; (c) a sprint reaproveita `Connector.Isolation`, `Db2ConnectionFactory` (generalizada) e `Relational.Common`, com dialeto `informix` (SPL: `CREATE PROCEDURE ... END PROCEDURE`).
3. **Nenhum pacote nem arquivo da IBM/HCL é adicionado** (ADR-MDA-002).

## Consequências

- Db2 (P2) é entregue; Informix (P3) é a única pendência da Fase 6, registrada em `docs/plano/Sprint-42-db2-informix.md` e no aceite da fase.
- Nada no host ou no protocolo precisa mudar para o Informix.
