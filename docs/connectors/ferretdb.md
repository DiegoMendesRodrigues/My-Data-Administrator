# FerretDB (`ferretdb`)

Somente leitura. Decisão: [ADR-MDA-029](../ADR/ADR-MDA-029-valkey-e-ferretdb.md).

FerretDB fala o protocolo do MongoDB; o conector reaproveita o do MongoDB com ID, manifesto, dialeto e porta próprios. Tudo o que vale para o MongoDB vale aqui: [mongodb.md](mongodb.md).

## O que muda em relação ao mongodb

- ID de conector `ferretdb` (perfis, matriz de capacidades e dialeto do editor próprios).
- Não edita documentos (não testado) e não tem backup por `mongodump`.
- Porta padrão 27017.
- Sem driver novo e sem pacote novo.

## Limitações

- As do mongodb; além disso, o servidor pode não implementar tudo o que o mongodb implementa (a leitura do que faltar volta como erro do servidor, não como falha do conector).
