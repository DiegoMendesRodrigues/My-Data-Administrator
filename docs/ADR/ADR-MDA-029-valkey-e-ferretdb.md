# ADR-MDA-029 — Valkey e FerretDB

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.3 e §3.4 (FerretDB P3, Valkey P2), RNF-MDA-014 |

## Contexto

Valkey fala o protocolo do Redis e FerretDB fala o do MongoDB. Os conectores do Redis (ADR-MDA-024) e do MongoDB (ADR-MDA-023) já cobrem o necessário.

## Decisão

1. **Mesmo driver, outro ID.** `ValkeyConnector` herda `RedisConnector` e `FerretDbConnector` herda `MongoDbConnector`, cada um com ID próprio (`valkey`, `ferretdb`), nome, manifesto e dialeto do SQL Engine (`redis` e `mongodb`) próprios. Nenhum pacote novo (StackExchange.Redis e MongoDB.Driver já estão no projeto).
2. **Somente leitura**, como os originais, com o mesmo envelope JSON de comandos.
3. **Testes.** Valkey em container no CI (`MDA_TEST_VALKEY`); FerretDB em container de melhor esforço (`MDA_TEST_FERRETDB`, teste pulado quando ausente), porque a imagem de avaliação traz o próprio PostgreSQL e demora a subir.

## Consequências

- As limitações dos conectores originais valem para os novos; o que o servidor não implementar volta como erro dele.
- A matriz de capacidades passa a ter 10 conectores.
