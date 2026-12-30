# Backup e restauração {#backup}

A página **Backup** faz cópia de segurança e restauração.

## Fazer um backup {#fazer-backup}
<!-- covers: pageBackup -->

**Ferramentas** › **Backup**.

![A página de backup](shot:backup)

1. Escolha a conexão. A tela mostra o tipo do banco.
2. Clique em **Fazer backup...** e escolha o arquivo ou a pasta.
3. Confira a confirmação; **Ver o comando que será executado** mostra o que vai rodar.
4. Clique em **Confirmar**.

O **Histórico** lista o que foi feito. No SQL Server o caminho é o da máquina do servidor, e é digitado.

## Restaurar {#restaurar}

**Restaurar de um arquivo...** substitui os dados atuais, pode desconectar outras sessões e não pode ser desfeito. A tela pede confirmação e avisa quando a conexão é de produção. Conexões somente leitura bloqueiam backup e restauração.

## O que cada banco oferece {#backup-bancos}

- SQL Server: comandos `BACKUP` e `RESTORE` do próprio servidor.
- SQLite: cópia consistente por `VACUUM INTO` (o destino não pode existir).
- DuckDB: `EXPORT` e `IMPORT DATABASE`, numa pasta.
- PostgreSQL: `pg_dump` e `pg_restore`.
- MySQL e MariaDB: `mysqldump` e `mariadb-dump`.
- Firebird (`gbak`), MongoDB (`mongodump`), Redis e Valkey (`redis-cli`): só backup.
- Oracle, Db2, clusters, serviços que o provedor administra e os demais: sem backup pelo aplicativo; a tela explica o motivo.

## Programas do banco {#programas-backup}

Quando o backup usa um programa, o aplicativo o procura no computador. Se não achar, use **Indicar a pasta dos programas** ou, no Windows, **Baixar as ferramentas**: a tela mostra o nome, o tamanho e a licença e pede confirmação; o arquivo é conferido e fica na pasta de dados, sem instalar nada no Windows. Os programas não usam túnel nem proxy em todos os casos, e a tela recusa quando não podem garantir a criptografia exigida. O backup por programas ainda não foi conferido no Windows nem com TLS; teste a restauração antes de confiar nele.
