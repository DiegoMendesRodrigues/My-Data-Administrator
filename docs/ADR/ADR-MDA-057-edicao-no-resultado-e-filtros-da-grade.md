# ADR-MDA-057 — Edição no resultado da consulta, rodapé de ações e filtros da grade

- **Status:** Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: falta o aceite manual de acessibilidade.
- **Data:** 22/12/2026
- **Substitui:** o item 4 do [ADR-MDA-021](ADR-MDA-021-edicao-de-dados-v2.md) (ação "Editar a tabela de origem")
- **Requisitos:** RF-MDA-030, RF-MDA-031

## Contexto

O responsável pelo produto pediu que o conteúdo seja editado com duplo clique no próprio resultado, sem o botão
"Editar a tabela de origem", e um rodapé e um cabeçalho de ações sobre as linhas.

## Decisão

1. O resultado de um `SELECT` simples de uma tabela (o mesmo `ISimpleSelectAnalyzer` do ADR-MDA-021) é editado onde está.
   As colunas e a chave vêm da tabela; as colunas do resultado são casadas pelo nome, sem diferenciar maiúsculas.
   É preciso um só conjunto de resultados, todas as colunas da chave no resultado, perfil gravável e `data.edit`.
   Coluna sem par na tabela fica somente leitura. Gravar usa o `ApplyDataChangesUseCase` sem mudança
   (Security Engine, token, transação, uma linha por comando, auditoria).
2. A célula é editada no painel "Valor" (duplo clique ou F2; Enter aplica, Esc desfaz). Nada vai ao banco antes de "Salvar".
3. "Atualizar" num resultado de consulta executa de novo o mesmo texto, só quando é uma única instrução classificada
   como leitura (`QueryExecutionRequest.RequireRead`). Com alterações pendentes, executar e atualizar ficam bloqueados.
4. Tamanho do conjunto de resultados: 200 por padrão. Na tabela aberta, de 1 a 1.000 linhas por página; na consulta,
   `QueryExecutionRequest.MaxRows`, limitado ao máximo por página. O SQL não é reescrito.
5. Filtros e ordenação: na tabela aberta vão ao banco (filtro estruturado do ADR-MDA-017); no resultado de consulta
   valem só para as linhas já carregadas e a janela diz isso. Não há filtro em SQL livre.
6. Visibilidade e fixação de colunas são só da sessão. Fixar move a coluna para a esquerda.

## Consequências

- Uma consulta que passa pelo analisador mas não tem chave identificável continua somente leitura.
- "Importar" e a paginação por deslocamento continuam só na tabela aberta.
- Falta o aceite manual de acessibilidade do novo layout (abas verticais, painel Valor e janela de filtros).
