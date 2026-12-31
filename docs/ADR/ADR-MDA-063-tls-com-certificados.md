# ADR-MDA-063: Modo SSL e certificados por conexão

- Status: Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: nada foi executado contra um servidor com TLS e certificados.
- Data: 23/12/2026
- Detalha: ADR-MDA-028 (opções no perfil) e ADR-MDA-031 (identidade exige TLS)
- Requisitos: RF-MDA-003; EFT, segurança (validação de certificado por padrão e aviso ao desligá-la)

## Contexto

O responsável pelo produto pediu conexões com SSL, certificado CA, certificado de cliente e chave privada, em todos os bancos
que aceitam. O perfil só tinha "Exigir TLS".

## Decisão

1. O modo e os caminhos ficam nas opções do perfil (`ssl_mode`, `ssl_ca`, `ssl_cert`, `ssl_key`), sem coluna nova. Nenhum
   segredo é guardado: só caminhos.
2. Cada conector declara o que aceita (`ConnectorDescriptor.Tls`), e a janela de conexão mostra a aba **SSL** só para ele.
3. "Exigir TLS" equivale a `verify-full` (ou `strict`). Modo e marca que discordam são recusados. **Sem modo escolhido, vale o
   que o conector já fazia**: nenhum perfil existente muda.
4. Modos que não validam o servidor por completo mostram um aviso de risco.
5. Com um certificado CA escolhido, só essa autoridade é aceita, e o nome do servidor continua sendo conferido. Um certificado
   emitido só para cliente não identifica um servidor (vale para os conectores que usam `TlsMaterial.ValidationCallback`).

| Conector | Modos | Certificado CA | Certificado de cliente |
|---|---|---|---|
| PostgreSQL e compatíveis | disable, allow, prefer, require, verify-ca, verify-full | sim | sim |
| MySQL, MariaDB e compatíveis | disable, prefer, require, verify-ca, verify-full | sim | sim |
| SQL Server e Azure SQL | require, verify-full, strict | é o certificado **do servidor** (fixado), não o da autoridade | o TLS do SQL Server não tem |
| MongoDB, FerretDB, Redis, Valkey, Cassandra, CouchDB, Couchbase | disable, verify-full | sim | sim |
| Db2 | disable, verify-full | sim | fora (o cliente IBM usa keystore GSKit) |

Ficam sem a aba: SQLite e DuckDB (sem rede), Oracle (usa carteira, outro modelo), Firebird (`WireCrypt` não é TLS),
DynamoDB e Cosmos DB (HTTPS público). SSH e proxy não fazem parte deste ADR.

## Limites

- Arquivos PEM. **Chave privada com senha não é aceita** (`tls.key_encrypted`): exigiria um segundo segredo no cofre,
  releitura na reconexão e as ferramentas de backup não o receberiam sem passá-lo em argumento.
- Backup por programa: os caminhos vão como variáveis (PostgreSQL) ou argumentos (MySQL, MariaDB, MongoDB, Redis). As
  ferramentas do MongoDB querem certificado e chave num só arquivo, então certificado de cliente não tem backup por programa.
- **Nada foi executado contra um servidor com TLS e certificados.** Os testes cobrem as regras, a leitura dos arquivos e a
  validação da cadeia.

## Complemento (30/12/2026, revisão geral)

- Com uma CA própria, nos conectores que conferem o certificado no aplicativo (MongoDB, Redis e Valkey, Cassandra, CouchDB, Couchbase e MySQL/MariaDB por túnel), um certificado que a autoridade declara **revogado** é recusado. Lista ausente ou fora do alcance não recusa e espera no máximo 3 segundos por lista. PostgreSQL, SQL Server, Db2 e MySQL/MariaDB sem túnel seguem o driver, que não consulta a lista.
