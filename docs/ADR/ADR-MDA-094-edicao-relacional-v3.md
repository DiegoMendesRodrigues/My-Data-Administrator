# ADR-MDA-094 — Edição de dados relacional, terceira versão

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-031, CA-MDA-006 e 007; estende os ADRs 018, 021 e 057 |
| Substitui | — |

## Contexto

A edição já insere, altera e exclui. Faltam: a alteração concorrente pode ser sobrescrita sem aviso (o `WHERE` usa só a chave), coluna de chave não é editável, binário vai só até 8 KiB, e o Aurora DSQL declara `data.edit` Completa apesar do limite de 3.000 linhas por transação.

## Opções consideradas

1. **Concorrência otimista** pela chave e pelos valores originais das colunas alteradas.
2. Coluna de versão obrigatória: não existe em bancos já prontos.
3. Editar tabela sem chave comparando todas as colunas, como o DBeaver.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1, sempre ligada. Ficam fora da comparação float, LOB, XML/JSON e espacial, com aviso. Zero linhas vira `edit.conflict`.
- Editar coluna de chave, com confirmação.
- LOB de texto e binário lido e gravado sob demanda, até 16 MiB.
- Tabela sem chave nem índice único `NOT NULL` continua somente leitura.
- Aurora DSQL passa a Parcial em `data.edit`.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Conflitos que hoje passam despercebidos passam a aparecer. View e coluna espacial continuam somente leitura.

## Validação

Unitários do SQL gerado por dialeto e contrato com alteração concorrente por conector.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Concorrência otimista sempre ligada: recomendação **sim**.
2. Recusar tabela sem chave: recomendação **manter**.
3. Limite de LOB: **16 MiB**.

## Como foi implementado (30/12/2026)

- **Chave:** o `SET` aceita a coluna de chave e o `WHERE` usa a chave lida. A confirmação é pedida em qualquer ambiente, a chave nunca fica `NULL` e o servidor pode recusar a mudança (identidade, chave estrangeira).
- **LOB, leitura:** só o Oracle corta textos longos na página; os demais já entregam o valor inteiro. "Carregar o valor completo" relê a linha pela chave, em fluxo, e recusa acima de 16 MiB. A recusa acontece depois de o driver entregar o valor: não há consulta prévia do tamanho.
- **LOB, gravação:** texto e binário até 16 MiB, sempre por parâmetro. Um binário pode ser substituído pelo conteúdo de um arquivo, cujo tamanho é conferido antes da leitura.
