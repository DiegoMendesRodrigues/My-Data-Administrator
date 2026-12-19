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

# PostgreSQL (ADR-MDA-010). The TCP check skips the init-only server, which listens on the socket.
docker run -d --name mda-postgres -e POSTGRES_PASSWORD="${password}" -p 5432:5432 postgres:17-alpine >/dev/null
wait_until mda-postgres docker exec mda-postgres pg_isready -h 127.0.0.1 -U postgres
echo "MDA_TEST_POSTGRES=Host=localhost;Port=5432;Username=postgres;Password=${password}" >> "${GITHUB_ENV}"

# SQL Server 2022, Developer edition (ADR-MDA-011): free for development and testing only.
docker run -d --name mda-sqlserver -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD="${password}" \
  -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest >/dev/null
wait_until mda-sqlserver docker exec mda-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${password}" -C -Q "SELECT 1"
echo "MDA_TEST_SQLSERVER=Server=localhost,1433;User ID=sa;Password=${password};Encrypt=True;TrustServerCertificate=True" >> "${GITHUB_ENV}"
