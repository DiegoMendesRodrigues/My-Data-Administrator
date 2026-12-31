# ADR-MDA-065: DuckDB em servidor pelo protocolo do PostgreSQL

- Status: Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: somente leitura depende só do aplicativo; não verificado contra um servidor real.
- Data: 23/12/2026
- Substitui em parte: ADR-MDA-013 (só arquivo local)

## Contexto

Provedores hospedam DuckDB atrás de um servidor que fala o protocolo do PostgreSQL (host, porta 5432, usuário, senha e banco). O conector PostgreSQL não serve: consulta catálogos do PostgreSQL que o servidor recusa (`postgresql.42000` no teste do usuário).

## Decisão

O conector `duckdb` passa a ter a autenticação "Usuário e senha". Com usuário, a conexão é feita pelo Npgsql (pacote já usado) com `NoTypeLoading`; o SQL, os metadados e o dialeto continuam os do DuckDB, e os parâmetros `$nome` são reescritos para `@nome`.

## Consequências

- TLS como no PostgreSQL (preferido; exigido quando o perfil pede).
- Somente leitura só pelo Security Engine e pelo classificador do aplicativo.
- A matriz de capacidades descreve o modo arquivo; o modo servidor depende do que o provedor implementa e não foi verificado contra um servidor real.

## Complemento (30/12/2026, revisão geral)

- Fora de `localhost`, o endereço de loopback ou um socket Unix, a conexão exige TLS (`SslMode.Require`) mesmo sem "Exigir TLS", que continua a conferir também o certificado. Um servidor remoto sem TLS deixa de ser aceito.
