# ADR-MDA-023 — Família de documentos: conector MongoDB

| Campo | Valor |
|---|---|
| Status | Proposto (implementação não iniciada) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-003 a 006, RF-MDA-010 e 011 (adaptados a documentos), EFT §3 (MongoDB, P1) |

## Contexto

Todo o núcleo atual é relacional: `IQueryExecutor` recebe SQL, `IStatementClassifier` e o Security Engine classificam SQL, a grade mostra colunas tipadas. Documentos BSON não têm esquema fixo nem SQL; encaixá-los no contrato relacional esconderia riscos (um `deleteMany({})` não é visto por nenhum classificador SQL).

## Proposta

1. **Driver:** `MongoDB.Driver` (oficial, Apache 2.0), em `Connectors/Document/MongoDb`, conector `mongodb`. Pacote novo: entra em `Directory.Packages.props`, `THIRD-PARTY-NOTICES.md` e `packages.lock.json` junto da implementação.
2. **Somente leitura primeiro.** Metadados (bancos, coleções, índices, amostra de esquema inferido de N documentos) e consulta por filtro JSON (`find` com filtro, projeção, ordenação e limite). Nada de escrita, agregação com `$out`/`$merge` ou comandos administrativos na primeira entrega.
3. **Contrato próprio.** Em vez de reaproveitar `IQueryExecutor`, uma porta `IDocumentQueryExecutor` devolve páginas de documentos (JSON relaxado) e a visualização é uma árvore/JSON, não a grade relacional. Capacidades novas em `CapabilityKeys` (por exemplo `documents.find`, `documents.schema_sample`), com todos os conectores relacionais declarando "não suportado" e o `CapabilityMatrixTests` ajustado.
4. **Segurança.** Segredos no cofre do SO; TLS validado; perfil somente leitura obrigatório até existir classificador de operações Mongo; sem texto de filtro nos logs.
5. **PoC antes do código:** cancelamento, limite de memória por página, conexão com Atlas (TLS) e comportamento do driver em desconexão.

## Fora de escopo

Escrita, agregações com efeito colateral, GridFS, transações, change streams.

## Pendências

Aprovação do desenho do contrato pelo responsável pelo produto, antes de qualquer pacote ser adicionado.
