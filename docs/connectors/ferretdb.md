# FerretDB (`ferretdb`)

O editor de comandos é somente leitura. Pelas janelas próprias é possível alterar um documento por vez e criar, renomear e excluir bancos, coleções e índices; views e validadores não existem. Cada ação é confirmada e bloqueada em perfil somente leitura. Decisões: [ADR-MDA-029](../ADR/ADR-MDA-029-valkey-e-ferretdb.md) e [ADR-MDA-097](../ADR/ADR-MDA-097-edicao-mongodb-e-ferretdb-v2.md).

FerretDB fala o protocolo do MongoDB; o conector reaproveita o do MongoDB com ID, manifesto, dialeto e porta próprios. Tudo o que vale para o MongoDB vale aqui: [mongodb.md](mongodb.md).

## O que muda em relação ao mongodb

- ID de conector `ferretdb` (perfis, matriz de capacidades e dialeto do editor próprios).
- Não tem views, validadores nem backup por `mongodump`; a edição de documentos é a do mongodb, ainda não testada contra um FerretDB real.
- Porta padrão 27017.
- Sem driver novo e sem pacote novo.

## Limitações

- As do mongodb; além disso, o servidor pode não implementar tudo o que o mongodb implementa (a leitura do que faltar volta como erro do servidor, não como falha do conector).

## Usuários e permissões (ADR-MDA-104)

- Só usuários (criar, senha, excluir), sem papéis. O suporte depende do que o FerretDB implementa: **parcial**.
