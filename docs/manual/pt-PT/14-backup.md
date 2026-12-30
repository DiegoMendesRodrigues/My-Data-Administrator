# Cópia de segurança e restauro {#backup}

A página **Cópia de segurança** faz cópias de segurança e restauros.

## Fazer uma cópia de segurança {#fazer-backup}
<!-- covers: pageBackup -->

**Ferramentas** › **Cópia de segurança**.

![A página de cópia de segurança](shot:backup)

1. Escolha a ligação. O ecrã mostra o tipo de base de dados.
2. Clique em **Fazer cópia de segurança...** e escolha o ficheiro ou a pasta.
3. Verifique a confirmação; **Ver o comando que será executado** mostra o que vai ser executado.
4. Clique em **Confirmar**.

O **Histórico** lista o que foi feito. No SQL Server o caminho é o da máquina do servidor, e é escrito à mão.

## Restaurar {#restaurar}

**Restaurar a partir de um ficheiro...** substitui os dados atuais, pode desligar outras sessões e não pode ser anulado. O ecrã pede confirmação e avisa quando a ligação é de produção. As ligações só de leitura bloqueiam a cópia de segurança e o restauro.

## O que cada base de dados oferece {#backup-bancos}

- SQL Server: comandos `BACKUP` e `RESTORE` do próprio servidor.
- SQLite: cópia consistente através de `VACUUM INTO` (o destino não pode existir).
- DuckDB: `EXPORT` e `IMPORT DATABASE`, numa pasta.
- PostgreSQL: `pg_dump` e `pg_restore`.
- MySQL e MariaDB: `mysqldump` e `mariadb-dump`.
- Firebird (`gbak`), MongoDB (`mongodump`), Redis e Valkey (`redis-cli`): apenas cópia de segurança.
- Oracle, Db2, clusters, serviços administrados pelo fornecedor e os restantes: sem cópia de segurança pela aplicação; o ecrã explica o motivo.

## Programas da base de dados {#programas-backup}

Quando a cópia de segurança utiliza um programa, a aplicação procura-o no computador. Se não o encontrar, utilize **Indicar a pasta dos programas** ou, no Windows, **Descarregar as ferramentas**: o ecrã mostra o nome, o tamanho e a licença e pede confirmação; o ficheiro é verificado e fica na pasta de dados, sem instalar nada no Windows. Os programas não utilizam túnel nem proxy em todos os casos, e o ecrã recusa quando não podem garantir a encriptação exigida. A cópia de segurança através de programas ainda não foi verificada no Windows nem com TLS; teste o restauro antes de confiar nela.
