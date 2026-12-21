# ADR-MDA-023 — Família de documentos: conector MongoDB

| Campo | Valor |
|---|---|
| Status | Aprovado (implementado na Sprint 25) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-003 a 006, RF-MDA-010 e 011 (adaptados a documentos), EFT §3 (MongoDB, P1) |

## Contexto

Todo o núcleo atual é relacional: `IQueryExecutor` recebe SQL, `IStatementClassifier` e o Security Engine classificam SQL, a grade mostra colunas tipadas. Documentos BSON não têm esquema fixo nem SQL; encaixá-los no contrato relacional esconderia riscos (um `deleteMany({})` não é visto por nenhum classificador SQL).

## Proposta

1. **Driver:** `MongoDB.Driver` (oficial, Apache 2.0), em `Connectors/Document/MongoDb`, conector `mongodb`. Pacote novo: entra em `Directory.Packages.props`, `THIRD-PARTY-NOTICES.md` e `packages.lock.json` junto da implementação.
2. **Somente leitura primeiro.** Metadados (bancos, coleções, índices, amostra de esquema inferido de N documentos) e consulta por filtro JSON (`find` com filtro, projeção, ordenação e limite). Nada de escrita, agregação com `$out`/`$merge` ou comandos administrativos na primeira entrega.
3. **Contrato (revisado na implementação).** Em vez de uma porta nova, o conector implementa `IDatabaseConnector` e o comando é um **envelope JSON de leitura** (`DocumentCommand`, em `Application.Abstractions`): `{"find":..., "filter":..., "projection":..., "sort":..., "skip":..., "limit":...}` ou `{"countDocuments":...}`. O resultado é uma grade (campos de topo como colunas, aninhados como JSON). O dialeto `mongodb` do SQL Engine só classifica como leitura o envelope válido (qualquer outro texto é `Unknown`, logo bloqueado em perfil somente leitura), e o executor valida de novo. As capacidades de escrita ficam `Unsupported` nas chaves já existentes; não houve chave nova. Uma árvore/visualização própria de documentos e `aggregate` ficam para depois.
4. **Segurança.** Segredos no cofre do SO; TLS validado; perfil somente leitura obrigatório até existir classificador de operações Mongo; sem texto de filtro nos logs.
5. **PoC antes do código:** cancelamento, limite de memória por página, conexão com Atlas (TLS) e comportamento do driver em desconexão.

## Fora de escopo

Escrita, agregações com efeito colateral, GridFS, transações, change streams.

## Decisões da implementação

- Pacotes: MongoDB.Driver 3.5.0; as dependências transitivas SharpCompress e Snappier são fixadas em versões sem as vulnerabilidades conhecidas (0.48.0 e 1.3.1), pois o build trata avisos de vulnerabilidade como erro.
- O endereço nunca carrega credenciais; a senha vem só do `SecretLease`.
- Sem escrita: o único comando possível é `find`/`countDocuments`, então um perfil somente leitura não muda o comportamento.
- Testes de integração contra um servidor sem autenticação (`MDA_TEST_MONGODB=host:porta`, container `mongo:8` no CI Ubuntu); sem a variável, são pulados. Os testes de unidade cobrem o envelope, o classificador, o construtor de página, a tabulação e a validação do endereço.

## Pendências

Prova de conceito com Atlas (TLS, `mongodb+srv`) e medição de documentos grandes em máquina real.
