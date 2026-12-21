# ADR-MDA-024 — Família chave-valor: conector Redis

| Campo | Valor |
|---|---|
| Status | Proposto (implementação não iniciada) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-003 a 006, EFT §3 (Redis) |

## Proposta

1. **Driver:** `StackExchange.Redis` (MIT, mantido pela comunidade e usado pela Microsoft), em `Connectors/KeyValue/Redis`, conector `redis`. Pacote novo, adicionado junto da implementação.
2. **Somente leitura primeiro.** Navegar por `SCAN` com `MATCH` e `COUNT` (nunca `KEYS`), mostrar tipo, TTL e valor (string, hash, list, set, zset, stream limitados a N itens, com truncamento avisado) e `INFO` resumido. Sem comandos livres.
3. **Contrato próprio** (`IKeyValueBrowser`), com capacidades `keyvalue.scan` e `keyvalue.read`; os conectores relacionais declaram "não suportado".
4. **Segurança.** Segredos no cofre; TLS validado; valores nunca vão para logs nem auditoria; escrita (`SET`, `DEL`, `EXPIRE`) fica para um ADR posterior com confirmação pelo Security Engine.
5. **PoC antes do código:** custo de `SCAN` em bancos grandes, cancelamento e cluster.

## Pendências

Aprovação do contrato pelo responsável pelo produto.
