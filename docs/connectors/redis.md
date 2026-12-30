# Redis (`redis`)

Primeiro conector da família chave-valor. O editor e a grade são **somente leitura**; uma chave por vez pode ser alterada pela janela própria ([ADR-MDA-081](../ADR/ADR-MDA-081-edicao-redis.md)). Decisão: [ADR-MDA-024](../ADR/ADR-MDA-024-conectores-chave-valor-redis.md).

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

## Edição de uma chave (`data.key_edit`, parcial)

- Menu da célula: editar, definir expiração e excluir; menu do banco lógico: nova chave. Só em perfil que não é somente leitura, sempre com confirmação.
- Cada alteração é uma transação condicional (WATCH/MULTI/EXEC) sobre o que foi lido; a expiração é preservada (texto com expiração exige Redis 6). Item de lista é removido por posição (marcador `LSET` + `LREM`). Incluir no meio da lista não existe.
- Streams: adicionar e excluir entradas, cortar e criar ou excluir grupos (entradas não mudam; são lidas até 1.000).
- Valores que não são UTF-8 são editados em hexadecimal; renomear a chave nunca sobrescreve outra.
- **Esvaziar** no menu do banco lógico envia `FLUSHDB`, em servidor único, sempre confirmado ([ADR-MDA-098](../ADR/ADR-MDA-098-edicao-redis-e-valkey-v2.md)).
- Somente leitura: valores acima de 1 MiB, campos de hash com expiração própria; até 10.000 itens lidos; listas acima de 100.000 só mudam nas pontas.
- Sem resposta do servidor, o resultado é desconhecido e nada é reenviado.
- O Valkey oferece a mesma edição (testada no CI).

## Limitações

- Sem exportação, importação, administração nem transações (capacidades `Não suportado`).
- Sem ordenação por coluna na grade; `ttl_seconds` e `type` só aparecem, o filtro de TTL não existe.
- Cancelamento: a chamada deixa de esperar na hora, mas o servidor termina o comando (`Parcial`).
- Um só servidor por sessão (o primeiro endereço); cluster e sentinela não são tratados.

## Ferramentas de dados (Fase 11)

Sem busca no banco e sem transferência. Agrupamento e gráficos valem só sobre as linhas carregadas. Backup (ADR-MDA-059): `redis-cli --rdb`, também no Valkey.

## Usuários e permissões (ADR-MDA-104)

- Usuários ACL: criar, ligar e desligar, senha, excluir, categorias de comandos e padrões de chave e de canal. Padrões de chave e canal não são removidos um a um. As mudanças ficam na memória até `ACL SAVE` ou `CONFIG REWRITE` (há um aviso). Em cluster só o nó da conexão é alterado. ElastiCache, Azure Cache e Memorystore geridos pelo provedor recusam.
