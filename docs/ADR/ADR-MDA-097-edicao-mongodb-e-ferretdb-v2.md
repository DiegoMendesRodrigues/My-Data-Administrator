# ADR-MDA-097 — Edição completa no MongoDB e FerretDB

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-012 a 015 e 031, CA-MDA-009; segue o ADR-MDA-096 |
| Substitui | — |

## Contexto

Hoje edita um documento por vez nos campos de topo e cria ou exclui coleção. Faltam campos aninhados, índices, criar e excluir banco, renomear coleção, views e validadores. O FerretDB declara tudo como não suportado por falta de teste.

## Opções consideradas

1. **Portas tipadas do ADR-096** com as APIs do driver ou HTTP já usados.
2. Comandos de escrita no editor (recusado no ADR-096).

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Editar o documento inteiro em JSON, inclusive aninhados, até 1 MiB.
- Índices e bancos (criar e excluir), renomear coleção; view e validador como texto JSON com aviso.
- FerretDB recebe o que passar no teste contra o container que já existe no CI.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Sem pacote novo. O que não passar em teste fica declarado Parcial ou não suportado.

## Validação

`MDA_TEST_MONGODB` e `MDA_TEST_FERRETDB`.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Views e validadores como texto: recomendação **incluir**.
