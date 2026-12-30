#!/usr/bin/env bash
# Starts disposable database servers for the connector contract and integration tests
# (docs/plano/Fase-2-conectores-prioritarios.md) and exports their admin connection strings
# through GITHUB_ENV. The password is random per run and masked in the logs.
set -euo pipefail

password="Mda-$(openssl rand -hex 12)"
echo "::add-mask::${password}"

wait_until() {
  local name="$1"; shift
  for _ in $(seq 1 90); do
    if "$@" >/dev/null 2>&1; then
      echo "${name} is ready."
      return 0
    fi
    sleep 2
  done
  echo "::error::${name} did not become ready."
  docker logs "${name}" || true
  return 1
}

# PostgreSQL (ADR-MDA-010) with PostGIS for the spatial tests (ADR-MDA-079). The TCP check skips the init-only server, which listens on the socket.
docker run -d --name mda-postgres -e POSTGRES_PASSWORD="${password}" -p 5432:5432 postgis/postgis:17-3.5-alpine >/dev/null
wait_until mda-postgres docker exec mda-postgres pg_isready -h 127.0.0.1 -U postgres
echo "MDA_TEST_POSTGRES=Host=localhost;Port=5432;Username=postgres;Password=${password}" >> "${GITHUB_ENV}"

# ODBC (ADR-MDA-090): the unixODBC manager and the PostgreSQL driver, against the server above.
sudo apt-get update >/dev/null
sudo apt-get install -y --no-install-recommends unixodbc odbc-postgresql >/dev/null
odbcinst -q -d | grep -q "PostgreSQL Unicode" || { echo "::error::psqlODBC was not registered"; exit 1; }
echo "MDA_TEST_ODBC=DRIVER={PostgreSQL Unicode};Server=localhost;Port=5432;Database=postgres;Uid=postgres;Pwd=${password}" >> "${GITHUB_ENV}"

# SQL Server 2022, Developer edition (ADR-MDA-011): free for development and testing only.
docker run -d --name mda-sqlserver -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD="${password}" \
  -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest >/dev/null
wait_until mda-sqlserver docker exec mda-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${password}" -C -Q "SELECT 1"
echo "MDA_TEST_SQLSERVER=Server=localhost,1433;User ID=sa;Password=${password};Encrypt=True;TrustServerCertificate=True" >> "${GITHUB_ENV}"

# MySQL 8.4 and MariaDB 11.4 (ADR-MDA-012). Both create TLS certificates on first start.
docker run -d --name mda-mysql -e MYSQL_ROOT_PASSWORD="${password}" -p 3306:3306 mysql:8.4 >/dev/null
docker run -d --name mda-mariadb -e MARIADB_ROOT_PASSWORD="${password}" -p 3307:3306 mariadb:11.4 >/dev/null
wait_until mda-mysql docker exec mda-mysql mysqladmin ping -h 127.0.0.1 -uroot -p"${password}" --silent
wait_until mda-mariadb docker exec mda-mariadb mariadb-admin ping -h 127.0.0.1 -uroot -p"${password}" --silent
echo "MDA_TEST_MYSQL=Server=localhost;Port=3306;User ID=root;Password=${password};SslMode=Required" >> "${GITHUB_ENV}"
echo "MDA_TEST_MARIADB=Server=localhost;Port=3307;User ID=root;Password=${password};SslMode=Required" >> "${GITHUB_ENV}"

# Firebird 5 (ADR-MDA-033): the connector tests create and drop their own database files next to the admin one.
docker run -d --name mda-firebird -e FIREBIRD_ROOT_PASSWORD="${password}" -e FIREBIRD_DATABASE=mda_admin.fdb -p 3050:3050 firebirdsql/firebird:5.0.4 >/dev/null
wait_until mda-firebird docker exec mda-firebird sh -c 'echo "select 1 from rdb\$database;" | /opt/firebird/bin/isql -user SYSDBA -password "$FIREBIRD_ROOT_PASSWORD" localhost:/var/lib/firebird/data/mda_admin.fdb'
echo "MDA_TEST_FIREBIRD=DataSource=localhost;Port=3050;User=SYSDBA;Password=${password};Database=/var/lib/firebird/data/mda_admin.fdb" >> "${GITHUB_ENV}"

# CouchDB 3 with an administrator (ADR-MDA-034): the connector tests create and drop their own database.
docker run -d --name mda-couchdb -e COUCHDB_USER=admin -e COUCHDB_PASSWORD="${password}" -p 5984:5984 couchdb:3.4 >/dev/null
wait_until mda-couchdb curl -fsS -u "admin:${password}" http://localhost:5984/_up
# A single node starts without the system databases; users live in _users (ADR-MDA-104).
curl -fsS -u "admin:${password}" -X PUT http://localhost:5984/_users >/dev/null
echo "MDA_TEST_COUCHDB=localhost:5984;admin;${password}" >> "${GITHUB_ENV}"

# Couchbase Server Community (ADR-MDA-036): one node with data, index and query, and a bucket the connector tests fill with their own scope.
docker run -d --name mda-couchbase -p 8091-8096:8091-8096 -p 11210:11210 couchbase:community-7.6.2 >/dev/null
wait_until mda-couchbase curl -fsS http://localhost:8091/pools
docker exec mda-couchbase couchbase-cli cluster-init -c localhost --cluster-username Administrator --cluster-password "${password}" \
  --services data,index,query --cluster-ramsize 512 --cluster-index-ramsize 256 --index-storage-setting default >/dev/null
docker exec mda-couchbase couchbase-cli bucket-create -c localhost -u Administrator -p "${password}" --bucket mda --bucket-type couchbase --bucket-ramsize 128 >/dev/null
wait_until mda-couchbase curl -fsS -u "Administrator:${password}" http://localhost:8093/admin/ping
echo "MDA_TEST_COUCHBASE=localhost;Administrator;${password}" >> "${GITHUB_ENV}"

# DynamoDB Local (ADR-MDA-037): in memory, no credentials; the connector tests create and delete their own table.
docker run -d --name mda-dynamodb -p 8000:8000 amazon/dynamodb-local:latest -jar DynamoDBLocal.jar -inMemory -sharedDb >/dev/null
wait_until mda-dynamodb curl -sS -o /dev/null http://localhost:8000/
echo "MDA_TEST_DYNAMODB=localhost:8000" >> "${GITHUB_ENV}"

# Cassandra 5 (ADR-MDA-035) with authentication and authorization on, for the role tests (ADR-MDA-104), and a small heap:
# the connector tests create and drop their own keyspace. The default superuser of the image is used; the container is disposable.
docker run -d --name mda-cassandra -e MAX_HEAP_SIZE=512M -e HEAP_NEWSIZE=128M -p 9042:9042 --entrypoint bash cassandra:5.0 -c \
  "sed -i '/^[[:space:]]*#/!{s/AllowAllAuthenticator/PasswordAuthenticator/;s/AllowAllAuthorizer/CassandraAuthorizer/}' /etc/cassandra/cassandra.yaml && exec docker-entrypoint.sh cassandra -f" >/dev/null
wait_until mda-cassandra docker exec mda-cassandra cqlsh -u cassandra -p cassandra -e "describe keyspaces"
echo "MDA_TEST_CASSANDRA=localhost:9042;cassandra;cassandra" >> "${GITHUB_ENV}"

# MongoDB 8 without authentication (ADR-MDA-023): the connector tests create and drop their own database.
docker run -d --name mda-mongodb -p 27017:27017 mongo:8 >/dev/null
wait_until mda-mongodb docker exec mda-mongodb mongosh --quiet --eval "db.runCommand({ping:1}).ok"
echo "MDA_TEST_MONGODB=localhost:27017" >> "${GITHUB_ENV}"

# Redis 7 without authentication (ADR-MDA-024): the connector tests use their own database number and clean up their keys.
docker run -d --name mda-redis -p 6379:6379 redis:7-alpine >/dev/null
wait_until mda-redis docker exec mda-redis redis-cli ping
echo "MDA_TEST_REDIS=localhost:6379" >> "${GITHUB_ENV}"

# Valkey 8 without authentication (ADR-MDA-029): same protocol as Redis.
docker run -d --name mda-valkey -p 6380:6379 valkey/valkey:8-alpine >/dev/null
wait_until mda-valkey docker exec mda-valkey valkey-cli ping
echo "MDA_TEST_VALKEY=localhost:6380" >> "${GITHUB_ENV}"

# FerretDB (ADR-MDA-029), best effort: the image needs its bundled PostgreSQL, and the test is skipped when the variable is absent.
if docker run -d --name mda-ferretdb -e FERRETDB_AUTH=false -p 27018:27017 ghcr.io/ferretdb/ferretdb-eval:2 >/dev/null 2>&1; then
  for _ in $(seq 1 45); do
    if docker exec mda-mongodb mongosh --quiet --host host.docker.internal --port 27018 --eval "db.runCommand({ping:1}).ok" >/dev/null 2>&1 \
       || docker run --rm --network host mongo:8 mongosh --quiet --port 27018 --eval "db.runCommand({ping:1}).ok" >/dev/null 2>&1; then
      echo "MDA_TEST_FERRETDB=localhost:27018" >> "${GITHUB_ENV}"
      echo "FerretDB answers the MongoDB ping."
      break
    fi
    sleep 3
  done
fi

# Azure Cosmos DB emulator vNext (ADR-MDA-103), a preview image pinned by digest. The SDK needs https and the connector
# validates TLS, so the run makes its own certificate for localhost and trusts it. The emulator does not check the key.
certpw="Mda-$(openssl rand -hex 12)"
echo "::add-mask::${certpw}"
cosmos_dir="${RUNNER_TEMP}/mda-cosmos"
mkdir -p "${cosmos_dir}"
openssl req -x509 -newkey rsa:2048 -nodes -days 2 -subj "/CN=localhost" -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" \
  -keyout "${cosmos_dir}/key.pem" -out "${cosmos_dir}/cosmos.crt" 2>/dev/null
openssl pkcs12 -export -inkey "${cosmos_dir}/key.pem" -in "${cosmos_dir}/cosmos.crt" -out "${cosmos_dir}/cosmos.pfx" -passout "pass:${certpw}"
chmod 644 "${cosmos_dir}/cosmos.pfx"
sudo cp "${cosmos_dir}/cosmos.crt" /usr/local/share/ca-certificates/mda-cosmos.crt
sudo update-ca-certificates >/dev/null
docker run -d --name mda-cosmos -p 8081:8081 -p 8080:8080 -v "${cosmos_dir}/cosmos.pfx:/cert.pfx:ro" \
  -e CERT_PATH=/cert.pfx -e CERT_SECRET="${certpw}" \
  mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-latest@sha256:84c17aaea89478e4bad9a6136ef3980952c4e19d482d82306c8d756127082c37 \
  --protocol https --enable-explorer false --enable-telemetry false >/dev/null
wait_until mda-cosmos curl -fsS http://localhost:8080/ready
echo "MDA_TEST_COSMOSDB=localhost:8081;$(openssl rand -base64 64 | tr -d '\n')" >> "${GITHUB_ENV}"

# OpenSSH server for the tunnel tests (ADR-MDA-088). It shares the network of the runner, and the names db-postgres and
# db-mysql exist only inside it: a connection that works with them went through the tunnel.
ssh_passphrase="Mda-$(openssl rand -hex 12)"
echo "::add-mask::${ssh_passphrase}"
docker run -d --name mda-sshd --network host --add-host db-postgres:127.0.0.1 --add-host db-mysql:127.0.0.1 \
  -e MDA_PASSWORD="${password}" alpine:3.21 sh -c '
    apk add --no-cache openssh-server >/dev/null &&
    adduser -D mda && echo "mda:${MDA_PASSWORD}" | chpasswd &&
    ssh-keygen -q -t ed25519 -N "" -f /etc/ssh/ssh_host_ed25519_key &&
    exec /usr/sbin/sshd -D -e -p 2222 -o HostKey=/etc/ssh/ssh_host_ed25519_key \
      -o AllowTcpForwarding=yes -o PasswordAuthentication=yes -o PubkeyAuthentication=yes' >/dev/null
wait_until mda-sshd sh -c 'ssh-keyscan -p 2222 localhost 2>/dev/null | grep -q ed25519'
ssh-keygen -q -t ed25519 -N "${ssh_passphrase}" -f "${RUNNER_TEMP}/mda-ssh-key"
docker exec -i mda-sshd sh -c 'mkdir -p /home/mda/.ssh && cat > /home/mda/.ssh/authorized_keys && chown -R mda /home/mda/.ssh && chmod 700 /home/mda/.ssh && chmod 600 /home/mda/.ssh/authorized_keys' \
  < "${RUNNER_TEMP}/mda-ssh-key.pub"
fingerprint="$(docker exec mda-sshd ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub | awk '{print $2}')"
{
  echo "MDA_TEST_SSH=localhost:2222;mda;${password}"
  echo "MDA_TEST_SSH_FINGERPRINT=${fingerprint#SHA256:}"
  echo "MDA_TEST_SSH_KEY=${RUNNER_TEMP}/mda-ssh-key"
  echo "MDA_TEST_SSH_PASSPHRASE=${ssh_passphrase}"
  echo "MDA_TEST_SSH_CONTAINER=mda-sshd"
} >> "${GITHUB_ENV}"

# Client programs of the backup tests (ADR-MDA-059): each wrapper runs the program of the same image as its server, so the
# versions always match and nothing else is installed. Only /tmp is shared, where the tests write.
tools="${RUNNER_TEMP}/mda-backup-tools"
mkdir -p "${tools}"
wrapper() {
  local name="$1" image="$2" program="$3"
  cat > "${tools}/${name}" <<WRAPPER
#!/bin/sh
exec docker run --rm -i --network host --user "\$(id -u):\$(id -g)" -v /tmp:/tmp \
  -e HOME=/tmp -e PGHOST -e PGHOSTADDR -e PGPORT -e PGDATABASE -e PGUSER -e PGPASSWORD -e PGSSLMODE -e PGSSLROOTCERT \
  -e ISC_USER -e ISC_PASSWORD -e REDISCLI_AUTH --entrypoint ${program} ${image} "\$@"
WRAPPER
  chmod +x "${tools}/${name}"
}
wrapper pg_dump postgres:17-alpine pg_dump
wrapper pg_restore postgres:17-alpine pg_restore
wrapper mysqldump mysql:8.4 mysqldump
wrapper mysql mysql:8.4 mysql
wrapper mariadb-dump mariadb:11.4 mariadb-dump
wrapper mariadb mariadb:11.4 mariadb
wrapper gbak firebirdsql/firebird:5.0.4 /opt/firebird/bin/gbak
wrapper mongodump mongo:8 mongodump
wrapper redis-cli redis:7-alpine redis-cli
wrapper valkey-cli valkey/valkey:8-alpine valkey-cli
echo "MDA_TEST_BACKUP_TOOLS=${tools}" >> "${GITHUB_ENV}"
