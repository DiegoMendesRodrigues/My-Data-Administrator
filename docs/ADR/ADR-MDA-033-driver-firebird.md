# ADR-MDA-033 — Driver do conector Firebird (FirebirdClient)

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.2 (Firebird P2), RF-MDA-001 a 015, RF-MDA-021, RF-MDA-030 a 032, RF-MDA-040 a 044, RNF-MDA-014 |

## Contexto

O Firebird tem dialeto próprio (PSQL, `SET TERM`, `EXECUTE BLOCK`), catálogo próprio (`RDB$*`) e não tem esquemas, `TRUNCATE`, renomear tabela nem `VALUES` de várias linhas. Precisa do mesmo nível dos outros relacionais dentro desses limites.

## Decisão

1. **Driver: `FirebirdSql.Data.FirebirdClient` 10.3.4**, o provedor ADO.NET oficial do projeto Firebird, gerenciado e sem cliente nativo. **Só modo de rede**: o modo embutido (que carrega a biblioteca nativa do servidor) fica fora, o que mantém o aplicativo sem dependências nativas.
2. **Licença: Initial Developer's Public License v1.0 (IDPL, derivada da MPL 1.1).** É aprovada pela OSI e compatível com a distribuição como dependência de binário; entra em `THIRD-PARTY-NOTICES.md`.
3. **Endereço e banco.** O endereço é `host[:porta]` (padrão 3050) e o campo banco/catálogo é o **apelido ou o caminho** do banco no servidor (obrigatório). Conjunto de caracteres `UTF8`, dialeto 3, sem pool. Quando o perfil exige TLS, a criptografia de canal do Firebird (`WireCrypt=Required`) é exigida; o Firebird não usa TLS, então o certificado não é validado e o ADR registra isso como limite do protocolo.
4. **Somente leitura.** Cada comando de uma sessão somente leitura (fora de transação do usuário) roda numa transação `READ ONLY` que é sempre desfeita; o servidor recusa qualquer escrita, inclusive DDL. O perfil de somente leitura previne acidentes; a autorização final é dos privilégios do usuário.
5. **SQL Engine.** Dialeto `firebird`: `SET TERM nova antiga` troca o terminador (e não é enviado ao servidor), e o corpo de `EXECUTE BLOCK` e de `CREATE|RECREATE|ALTER|CREATE OR ALTER` `TRIGGER|PROCEDURE|FUNCTION|PACKAGE` é uma instrução só até o `END` que fecha o primeiro `BEGIN` (aninhamento e `CASE ... END` contados; as declarações antes do `BEGIN` têm `;`). `RECREATE` conta como esquema; `EXECUTE BLOCK` nunca é leitura.
6. **Sem esquemas.** O explorador lista direto tabelas, views, sequências, procedimentos e funções, e o ID de objeto tem uma só parte (nome). O modelo do esquema (`SchemaSnapshot`) tem `Schema` nulo.
7. **Metadados e esquema** pelas tabelas `RDB$RELATIONS`, `RDB$RELATION_FIELDS`, `RDB$FIELDS`, `RDB$RELATION_CONSTRAINTS`, `RDB$INDICES`, `RDB$INDEX_SEGMENTS`, `RDB$REF_CONSTRAINTS`, `RDB$CHECK_CONSTRAINTS`, `RDB$TRIGGERS`, `RDB$GENERATORS`, `RDB$PROCEDURES` e `RDB$FUNCTIONS`, sempre com `TRIM` nos nomes (campos `CHAR`). O script de criação é remontado do catálogo (tabela, view, sequência, índice) ou é o corpo guardado (gatilho, procedimento, função), por isso a capacidade é Parcial. Índices sobre expressão viram aviso na leitura de esquema.
8. **Tipos.** `NUMERIC/DECIMAL` vêm do subtipo e da escala; `BLOB SUB_TYPE TEXT` é texto e `BLOB SUB_TYPE BINARY` é binário; GUID é `CHAR(16) CHARACTER SET OCTETS`; data e hora com fuso vão como o mesmo instante em UTC.
9. **Limitações conhecidas.** Sem `TRUNCATE` (esvaziar usa `DELETE`, com a nota ao usuário), sem renomear tabela (capacidade não suportada), sem criar tabela pelo explorador (não há nó de esquema; usa-se comparar/sincronizar ou script), uma linha por `INSERT` em transferência e importação, `DROP` de coluna sem a palavra `COLUMN`.
10. **Testes.** Unitários para o dialeto, os tipos e os construtores; a suíte de contrato roda contra o Firebird 5 (`firebirdsql/firebird:5.0.4`) no job Ubuntu pelo `MDA_TEST_FIREBIRD` (connection string do SYSDBA), com um banco `.fdb` descartável por teste.

## Consequências

- A matriz de capacidades ganha o conector `firebird`.
- O `Common` ganhou `BrowseDialect.Firebird`, `AdminFlavor.Firebird`, a nota `truncate_is_delete` e o ajuste de `DROP <coluna>`.
