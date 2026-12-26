# ADR-MDA-081 — Edição de chaves no Redis

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado em 26/12/2026 (Sprints 85 e 86); testes de servidor só rodam no CI. |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-031, RF-MDA-014, RN-MDA-009, RN-MDA-010, EFT §3 (Redis, P1) |
| Substitui | — (estende o [ADR-MDA-024](ADR-MDA-024-conectores-chave-valor-redis.md): é o ADR posterior de escrita que ele previa; os envelopes de leitura não mudam) |

## Contexto

O conector só lê (`scan`, `read`, `info`). Alterar uma chave parece simples, mas `SET` apaga a expiração, listas não têm identidade por item, um valor binário vira hexadecimal na tela e outra aplicação pode gravar entre a leitura e a escrita. Não há "desfazer".

O responsável autorizou a gravação em 25/12/2026 e pediu a edição de itens de lista, inclusive a remoção, desde a primeira versão. **Incluir no meio da lista ficou para depois**, por decisão dele na mesma data.

## Opções consideradas

1. **Porta própria, por tipo de chave, com transação condicional** — confere o valor lido antes de gravar; exige uma tela por tipo.
2. **Console com comandos livres** — completo, mas `FLUSHALL` e `CONFIG` ficariam a uma linha de distância e o classificador teria de conhecer todos os comandos.
3. **Scripts Lua no servidor** — atômicos, porém podem estar bloqueados e são mais difíceis de auditar.

## Decisão

Opção 1.

- **Porta** `IDatabaseConnector.KeyValueEditor` (`IKeyValueEditProvider`), com padrão `null`, e capacidade nova `data.key_edit`, declarada em todos os manifestos. `KeyValueCommand` continua só de leitura.
- **Operações, uma chave por vez:**

| Tipo | Operações | Condição conferida |
|---|---|---|
| Texto | alterar | valor atual igual ao lido |
| Hash | incluir, alterar e remover campo | valor do campo, ou campo ausente |
| Lista | incluir no início ou no fim, alterar e **remover item por posição** | tamanho da lista, item e vizinhos iguais aos lidos (abaixo) |
| Conjunto | incluir e remover membro | presença ou ausência do membro |
| Conjunto ordenado | incluir, alterar pontuação e remover | pontuação igual à lida |
| Stream e outros | somente leitura | — |
| Qualquer chave | criar, excluir, definir e remover expiração | tipo da chave; na criação, chave ausente |

- **Transação condicional** do StackExchange.Redis (`ITransaction` com `Condition`, que usa `WATCH`, `MULTI` e `EXEC`). Condição falsa é conflito: nada é gravado, e a tela oferece reler.
- **Expiração preservada.** Texto é gravado mantendo o tempo restante (`KEEPTTL`, Redis 6 ou posterior). Em versão anterior, a alteração de texto com expiração é recusada com explicação. Hash com expiração por campo (Redis 7.4) fica somente leitura no campo afetado.
- **Itens de lista.** O Redis altera por posição (`LSET`), mas só remove por valor (`LREM`), o que atingiria o item errado quando há repetidos. A remoção por posição usa, numa só transação:
  1. Condições: chave do tipo lista, tamanho igual ao lido (`ListLengthEqual`), item na posição igual ao lido e vizinhos iguais (`ListIndexEqual`; `ListIndexNotExists` na ponta).
  2. `LSET` troca o item da posição por um marcador aleatório de 128 bits.
  3. `LREM` remove uma ocorrência do marcador, e não do valor. Outros itens iguais não são tocados.

  Os passos rodam juntos no `EXEC`, então nenhum outro cliente lê o marcador na lista. O `LREM` deve devolver 1; outro valor é erro, com orientação de reler. Alterar usa as mesmas condições e só o `LSET`. Incluir usa `LPUSH` ou `RPUSH` com a condição de a chave existir, para não recriar, sem expiração, uma lista que acabou de expirar.
- **Expiração da lista.** `LSET`, `LREM`, `LPUSH` e `RPUSH` não mexem no tempo restante. Remover o último item apaga a chave e, com ela, a expiração; a prévia avisa.
- **Uma alteração por vez.** Cada remoção muda as posições seguintes; a tela relê a lista depois de gravar.
- **Valores.** Só UTF-8 até 1 MiB; binário ou maior fica somente leitura. A distinção usa os bytes lidos, não o texto: um valor de texto que começa com `0x` continua editável.
- **Casos de uso** `PreviewKeyChangeUseCase` e `ApplyKeyChangeUseCase`: a prévia mostra chave, banco, operação, valor anterior e novo, e expiração.
- **Valkey** declara a capacidade como não suportada até ter testes próprios, embora herde o conector.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** "Editar chave...", "Definir expiração..." e "Excluir chave" no menu da célula e no da chave; "Nova chave..." no do banco lógico. Ícones existentes: `Key`, `Calendar`, `Delete`, `Add`. Nada no menu principal.
- **Tela.** O componente comum C7 (ADR-080), com um conteúdo por tipo de chave. Na lista: posição, valor e os botões incluir no início, incluir no fim, alterar e remover.
- **Progresso.** Reler e gravar: indeterminada. Carregar lista, conjunto ou hash grande: itens lidos de N. Cancelar vale até o envio, como no ADR-080.
- **Resultado.** Gravado, conflito, versão sem suporte e resultado desconhecido têm texto e ícone próprios. O aviso de expiração e o de "a chave deixará de existir" aparecem antes da confirmação.
- **Reaproveitar.** Do ADR-080: janela, confirmação e o modo somente leitura guardado na sessão. O envelope `read` atual serve para reler, desde que devolva os bytes.

## Segurança

- Confirmação sempre, em qualquer ambiente, com o aviso de que não há desfazer. Excluir chave, campo, membro ou item de lista é `Destructive`; definir expiração também, pois apaga a chave no futuro.
- Token de uso único ligado ao SHA-256 do banco, da chave, da operação e dos valores.
- Somente leitura bloqueia no caso de uso **e** no conector; a sessão passa a guardar esse modo.
- A conexão hoje usa `AllowAdmin = true`, por causa do `INFO`. O conector não expõe execução livre, e um teste de arquitetura confere que só o editor de chaves chama métodos de escrita.
- Sem repetição. Tempo esgotado ou queda depois do envio é "resultado desconhecido"; gravações não podem ficar na fila do driver para sair após uma reconexão.
- Auditoria `data.key_edit` com banco, tipo, operação e hash. O nome da chave também fica de fora, pois costuma ter identificadores de pessoas. O caso de uso entra em `ConfirmationRuleTests`, e a porta, nas proibições de `AiRuleTests`.

## Limites da garantia nas listas

- As condições provam que o item removido tem o valor, a posição e os vizinhos que o usuário viu. Não provam que o resto da lista é o mesmo: outra aplicação pode ter trocado itens distantes sem mudar o tamanho.
- O Redis não desfaz uma transação. Comando inválido, falta de permissão ou de memória são recusados antes do `EXEC`, e as condições evitam o erro de posição e de tipo. Se ainda assim o `LREM` falhar depois do `LSET`, o marcador fica na lista e a tela diz qual é e em que posição.
- `MONITOR`, o arquivo AOF e as réplicas registram o marcador, e as notificações de chave mostram dois eventos.
- `LSET`, `LREM` e a leitura por posição percorrem a lista: em listas muito longas, com item no meio, bloqueiam o servidor por mais tempo. Acima de 100.000 itens, só início e fim podem ser editados.

## Consequências

- Uma chave muito disputada pode dar conflito repetido; o usuário relê e tenta de novo.
- Apagar o último campo ou membro apaga a chave; a prévia avisa.
- O conector deixa de ser somente leitura: manifesto e documentação mudam.
- Alterações não avisam a aplicação que usa a chave como cache ou trava.

## Fora do escopo

Comandos livres, `FLUSHDB`, `FLUSHALL`, exclusão por padrão, renomear chave, streams, módulos (JSON, busca), Lua, incluir item no meio da lista (adiado pelo responsável em 25/12/2026), reordenar, e cluster ou sentinela, ainda pendentes no ADR-024.

## Validação

- **PoC:** condições por tipo sob gravação concorrente; remoção por posição com itens repetidos no início, no meio e no fim; `KEEPTTL` por versão; expiração por campo; comportamento da fila do driver numa queda.
- **Listas:** testes com todos os itens iguais, lista de um item, inclusão e remoção concorrentes nas duas pontas, chave que expira entre a leitura e a gravação e usuário sem permissão para `LREM`.
- **Pronto quando** remover a posição N retira só o item N, mesmo com repetidos; a edição concorrente é recusada em cada tipo, a expiração é preservada, perfil somente leitura é bloqueado nos dois níveis e uma queda nunca repete nem atrasa a gravação.
