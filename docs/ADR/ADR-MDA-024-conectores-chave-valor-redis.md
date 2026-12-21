# ADR-MDA-024 — Família chave-valor: conector Redis

| Campo | Valor |
|---|---|
| Status | Aprovado (implementado na Sprint 26) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-003 a 006, EFT §3 (Redis) |

## Proposta

1. **Driver:** `StackExchange.Redis` (MIT, mantido pela comunidade e usado pela Microsoft), em `Connectors/KeyValue/Redis`, conector `redis`. Pacote novo, adicionado junto da implementação.
2. **Somente leitura primeiro.** Navegar por `SCAN` com `MATCH` e `COUNT` (nunca `KEYS`), mostrar tipo, TTL e valor (string, hash, list, set, zset, stream limitados a N itens, com truncamento avisado) e `INFO` resumido. Sem comandos livres.
3. **Contrato (revisado na implementação).** Como no ADR-MDA-023, o conector implementa `IDatabaseConnector` e o comando é um envelope JSON de leitura (`KeyValueCommand`, em `Application.Abstractions`) com um só verbo: `scan`, `read` ou `info` (seções permitidas). O dialeto `redis` do SQL Engine só classifica o envelope válido como leitura. O resultado é uma grade (chaves com tipo e TTL; itens do valor por tipo). Não houve capacidade nova: as de escrita ficam `Unsupported`.
4. **Segurança.** Segredos no cofre; TLS validado; valores nunca vão para logs nem auditoria; escrita (`SET`, `DEL`, `EXPIRE`) fica para um ADR posterior com confirmação pelo Security Engine.
5. **PoC antes do código:** custo de `SCAN` em bancos grandes, cancelamento e cluster.

## Decisões da implementação

- StackExchange.Redis 3.6.0 (sem avisos de vulnerabilidade no restore). O endereço nunca leva senha; ela vem só do `SecretLease`.
- `SCAN` coleta até 100.000 chaves que casam, ordena e pagina em memória: páginas estáveis com custo limitado. A grade não ordena por coluna.
- Valores que não são UTF-8 aparecem como `0x` e hexadecimal; strings acima de 1 MiB são cortadas.
- Testes de integração contra um servidor sem autenticação (`MDA_TEST_REDIS=host:porta`, container `redis:7-alpine` no CI Ubuntu, banco 9); sem a variável, são pulados.

## Pendências

Cluster e sentinela, escrita com confirmação pelo Security Engine e medição de bancos com milhões de chaves.
