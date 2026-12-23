# Redis (`redis`)

Primeiro conector da família chave-valor, **somente leitura**. Decisão: [ADR-MDA-024](../ADR/ADR-MDA-024-conectores-chave-valor-redis.md).

| Item | Comportamento |
|---|---|
| Driver | StackExchange.Redis 3.6 (MIT) |
| Endereço | `host[:porta][,host2...]` (porta padrão 6379), **sem** `redis://` e sem senha: o usuário (ACL) vai no campo próprio e a senha só no cofre do sistema (`redis.endpoint_invalid`) |
| Autenticação | `None` ou `UsernamePassword` |
| TLS | Segue a opção do perfil (validado) |
| Banco | O campo "banco" do perfil (0 a 255) limita o explorador a ele; vazio lista os bancos com chaves (`INFO keyspace`). Um nome (o "nome do serviço" do provedor) é ignorado, com aviso, e vale o banco 0 |
| Explorador | Bancos (`db0`...) → tabela `keys` → colunas `key`, `type`, `ttl_seconds` |
| Dados | "Abrir dados" lista as chaves em ordem, paginadas; filtro por chave (igual, contém, começa com; os caracteres de glob digitados são escapados) e por tipo; sem ordenação por coluna |

## Consultas

O editor aceita **um comando JSON de leitura** (não é SQL), com exatamente um verbo:

```json
{"scan":"user:*","type":"hash","database":0,"skip":0,"limit":100}
{"read":"user:1","limit":100}
{"info":"memory"}
```

- `scan` usa `SCAN` (nunca `KEYS`), junta no máximo as primeiras 100.000 chaves que casam, ordena e pagina: as páginas são estáveis, mas chaves além desse limite não aparecem.
- `read` mostra o valor por tipo: string (até 1 MiB, texto ou `0x` hexadecimal se não for UTF-8), hash, list, set, zset e stream, até `limit` itens.
- `info` aceita as seções `server`, `clients`, `memory`, `stats`, `keyspace`, `replication` e `cpu`.
- Qualquer outro texto (`SET`, `DEL`, `FLUSHALL`, `EVAL`...) é recusado: o Security Engine só reconhece o envelope válido como leitura.

## Limitações

- Sem escrita, exportação, importação, administração nem transações (capacidades `Não suportado`).
- Sem ordenação por coluna na grade; `ttl_seconds` e `type` só aparecem, o filtro de TTL não existe.
- Cancelamento: a chamada deixa de esperar na hora, mas o servidor termina o comando (`Parcial`).
- Um só servidor por sessão (o primeiro endereço); cluster e sentinela não são tratados.
