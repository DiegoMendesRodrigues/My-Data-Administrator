# ADR-MDA-080 — Edição de documentos no MongoDB

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado em 26/12/2026 (Sprints 85 e 86); testes de servidor só rodam no CI. |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-031, RF-MDA-014, RN-MDA-009, RN-MDA-010, EFT §3 (MongoDB, P1) |
| Substitui | — (estende o [ADR-MDA-023](ADR-MDA-023-conectores-de-documentos-mongodb.md): a escrita deixa de estar fora do escopo; os envelopes de leitura não mudam) |

## Contexto

O conector é somente leitura. Editar a partir da grade corromperia tipos: `MongoDbValues` converte `int32` em `long` e documento em JSON relaxado, e um `_id` de texto com 24 dígitos hexadecimais é lido como `ObjectId` no filtro. O MongoDB também não tem um "desfazer" simples fora de transações, que exigem conjunto de réplicas.

O responsável autorizou a gravação em 25/12/2026.

## Opções consideradas

1. **Porta própria, um documento por vez, em Extended JSON canônico** — preserva os tipos BSON e permite conferir concorrência; o texto é mais verboso.
2. **Usar o `IDataEditProvider` relacional** — reaproveita a grade, mas perde tipos e não representa campos aninhados.
3. **Aceitar comandos de escrita no editor** — flexível, porém `deleteMany({})` passaria a ser digitável, e o envelope de leitura deixaria de ser garantia.

## Decisão

Opção 1.

- **Porta** `IDatabaseConnector.DocumentEditor` (`IDocumentEditProvider`), com padrão `null`, e capacidade nova `data.document_edit`, declarada em todos os manifestos.
- **O editor de comandos continua somente leitura:** `DocumentCommand`, dialeto e executor não mudam.
- **Abrir.** O documento é relido pelo `_id` e mostrado em Extended JSON canônico. O `_id` viaja com seu tipo BSON, não como texto da grade.
- **Alterar.** Compara o original com o texto novo e envia `$set` e `$unset` só dos **campos de topo** que mudaram; valor aninhado alterado substitui o campo inteiro. `_id` não muda. Campo cujo nome tenha ponto ou comece com `$` não pode ser alterado na v1.
- **Concorrência.** O filtro leva o `_id` e o valor original dos campos alterados, com o tipo conferido. Zero documentos encontrados é conflito: nada é gravado e a tela oferece reler.
- **Novo e duplicar:** inserção de um documento, com `_id` novo na cópia. **Excluir:** um documento, pelo `_id` e pelos valores lidos.
- **Limites.** Edição até 1 MiB de texto; maior que isso, somente leitura. Views e coleções de série temporal ficam somente leitura.
- **Casos de uso** `PreviewDocumentChangeUseCase` e `ApplyDocumentChangeUseCase`: a prévia lista os campos que mudam, com valor anterior e novo.
- **FerretDB** declara a capacidade como não suportada até ter testes próprios, embora herde o conector.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** "Editar documento...", "Novo documento...", "Duplicar" e "Excluir documento" no menu da célula, e "Novo documento..." no menu da coleção. Ícones existentes: `Script`, `Add`, `Copy`, `Delete`. Nada no menu principal.
- **Tela.** Janela de edição de item, componente comum C7, criada aqui: conteúdo, prévia das mudanças, confirmação e situação. Segue a `CatalogWindow` no fluxo e a `AdminActionWindow` nos ícones, na `StatusLine` e na confirmação.
- **Progresso.** Reler, gravar e excluir: indeterminada, pois é um documento só. Cancelar vale até o envio; depois dele o botão some e a tela diz "aguardando o servidor".
- **Resultado.** Gravado, conflito (com "Reler"), recusado pelo servidor e resultado desconhecido têm texto e ícone próprios. Após gravar, a grade é relida.
- **Reaproveitar.** Editor e formatação JSON (ADR-078), `ConfirmationPromptViewModel`, `IConfirmationTokens`, `TextHash`. Nenhum segundo mecanismo de confirmação.

## Segurança

- Confirmação sempre, em qualquer ambiente, com o aviso de que não há desfazer. Excluir é `Destructive`.
- Token de uso único ligado ao SHA-256 da coleção, do `_id`, da operação e dos valores.
- Somente leitura bloqueia no caso de uso **e** no conector. A sessão atual não guarda esse modo e passa a guardar.
- Sem repetição: `RetryWrites` desligado nas gravações. Conexão perdida ou tempo esgotado depois do envio é "resultado desconhecido", com a orientação de reler.
- Gravação sem confirmação do servidor (`w=0` no endereço) é recusada.
- Auditoria `data.document_edit` com coleção, operação e hash; nunca o `_id`, nomes de campos ou valores. O caso de uso entra em `ConfirmationRuleTests`, e a porta, nas proibições de `AiRuleTests`.

## Consequências

- O texto canônico mostra `{"$numberInt": "5"}` no lugar de `5`; é o preço de não mudar tipos. O editor formatado vem do ADR-MDA-078.
- Trocar um valor aninhado reescreve o campo inteiro, e a concorrência também é conferida pelo campo inteiro.
- O conector deixa de ser somente leitura: manifesto, documentação e a nota do `ReadOnlyNote` mudam.
- Validação de esquema da coleção pode recusar a gravação; o erro do servidor é mostrado.

## Fora do escopo

`updateMany`, `deleteMany`, comandos livres, transações, criar ou apagar coleção, índices, GridFS, importação e os demais bancos de documentos.

## Validação

- **PoC:** ida e volta de todos os tipos BSON; igualdade com colação da coleção, nulo contra campo ausente, `NaN` e vetores no filtro de concorrência; coleção fragmentada.
- **Pronto quando** alterar um campo não muda o tipo dos outros, edição concorrente é recusada, perfil somente leitura é bloqueado nos dois níveis e uma queda de conexão nunca repete a gravação.
