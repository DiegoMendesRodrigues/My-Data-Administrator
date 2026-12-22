# ADR-MDA-055 — Pasta de dados escolhida pelo usuário

| Campo | Valor |
|---|---|
| Status | **Proposto** (22/12/2026). A funcionalidade foi pedida pelo responsável pelo produto e está implementada no mesmo conjunto de mudanças; as escolhas abaixo aguardam a aprovação. |
| Data | 2026-12-22 |
| Requisitos | DADS §14; ADR-MDA-003 e 053 |
| Substitui | — |

## Contexto

As Preferências passam a ter o campo "Pasta de dados". O banco local, onde ficam as próprias preferências, mora nessa pasta, e não pode ser recriado nem apagado.

## Opções consideradas

1. **Arquivo ponteiro na pasta padrão** e cópia na próxima abertura, com o banco fechado.
2. **Copiar na hora do Salvar:** o banco está em uso e o que é gravado ao fechar (rascunhos, histórico) ficaria só no antigo.
3. **Só mostrar a variável `MDA_DATA_DIR`:** não atende o pedido.

## Decisão

Opção 1.

- `data-location.json`, na pasta padrão, guarda a pasta escolhida e, até a cópia terminar, a de origem. Prioridade: `MDA_DATA_DIR` (o campo fica desabilitado), ponteiro, pasta padrão.
- A cópia usa a API de backup do SQLite para `mda.db.copying`, renomeado ao terminar. A origem nunca é alterada. Logs e `.bak` antigos ficam onde estão.
- Uma pasta que já tem `mda.db` usa esse banco, e o Salvar avisa.
- Se a pasta escolhida não existe na abertura, nada é criado: a tela de erro oferece voltar à pasta padrão, que só remove o ponteiro.
- No Linux, pasta criada pelo aplicativo é 0700 e o banco copiado é 0600. A permissão de uma pasta que já existia não é alterada.

## Consequências

- Os segredos ficam no cofre por chave do perfil: o banco antigo e o copiado apontam para os mesmos segredos, e excluir uma conexão ou trocar a senha num deles afeta o outro. Um banco vindo de outra máquina abre sem as senhas.
- Uma pasta em unidade de rede ou removível depende dela estar presente.
- O banco cifrado (ADR-MDA-053), quando implementado, precisa cobrir também a cópia (`LocalDatabaseCopy`).

## Validação

`DataLocationTests` (cópia, origem preservada, sobra de cópia interrompida, banco já existente, pasta recusada). Falta a conferência manual no Linux (permissões e disco removível) e da tela de erro.
