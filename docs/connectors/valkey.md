# Valkey (`valkey`)

O editor de comandos é somente leitura; as chaves são editadas pelas mesmas janelas do Redis ([ADR-MDA-098](../ADR/ADR-MDA-098-edicao-redis-e-valkey-v2.md)). Decisão do conector: [ADR-MDA-029](../ADR/ADR-MDA-029-valkey-e-ferretdb.md).

Valkey fala o protocolo do Redis; o conector reaproveita o do Redis com ID, manifesto, dialeto e porta próprios. Tudo o que vale para o Redis vale aqui: [redis.md](redis.md).

## O que muda em relação ao redis

- ID de conector `valkey` (perfis, matriz de capacidades e dialeto do editor próprios).
- Não edita chaves (não testado, ADR-MDA-081).
- Porta padrão 6379.
- Sem driver novo e sem pacote novo.

## Limitações

- As do redis; além disso, o servidor pode não implementar tudo o que o redis implementa (a leitura do que faltar volta como erro do servidor, não como falha do conector).

## Usuários e permissões (ADR-MDA-104)

- Como no Redis (usuários ACL), com o aviso de `ACL SAVE` ou `CONFIG REWRITE`.
