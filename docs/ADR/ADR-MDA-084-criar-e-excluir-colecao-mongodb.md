# ADR-MDA-084 — Criar e excluir coleção no MongoDB

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026), depois do teste do responsável pelo produto. Implementado. |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-014, RF-MDA-031 |
| Substitui | Em parte, o ADR-MDA-080: criar e apagar coleção deixa de estar fora do escopo. |

## Contexto

Para testar a edição de documentos era preciso criar a coleção fora do aplicativo.

## Opções consideradas

1. **Dois tipos de mudança na porta `IDocumentEditProvider`**: reaproveita prévia, confirmação, bloqueio, auditoria e a janela de edição.
2. **Ações do catálogo (ADR-MDA-071)**: exigiria comandos de escrita no executor, que é somente leitura.
3. **Aceitar os comandos no editor**: mesmo problema, e um `drop` passaria a ser digitável.

## Decisão

Opção 1. O editor de comandos não muda.

- Criar: coleção comum e vazia; nome de 1 a 120 caracteres, sem `$`, sem começar com `system.`. Nome existente é recusado.
- Excluir: confirmação sempre, marcada como destrutiva; views são recusadas; coleção que já não existe vira conflito.
- Recusado em `admin`, `local` e `config` e em perfil somente leitura (caso de uso e conector). Nunca é repetido.
- Capacidade `data.document_edit`; auditoria `data.collection_create` e `data.collection_drop`.

## Consequências

- Excluir uma coleção apaga documentos e índices, sem desfazer.
- FerretDB continua sem escrita.

## Validação

Teste do caso de uso (confirmação, destrutivo, auditoria) e teste de integração com servidor, que só roda no CI (`MDA_TEST_MONGODB`).
