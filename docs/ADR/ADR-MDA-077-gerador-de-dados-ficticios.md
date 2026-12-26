# ADR-MDA-077 — Gerador de dados fictícios

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado nas Sprints 80 e 81; o que não foi verificado está em [Fase-11-aceite.md](../plano/Fase-11-aceite.md). |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-036, RF-MDA-033, RF-MDA-034, RN-MDA-009, RNF-MDA-007, RNF-MDA-014 |
| Substitui | — |

## Contexto

Testar uma aplicação ou medir uma consulta pede tabelas cheias, e copiar dados reais expõe pessoas. O gerador preenche tabelas existentes com valores plausíveis, respeitando tipos, tamanhos, chaves e relações.

O responsável decidiu em 25/12/2026 que, em Produção, o gerador pede confirmação e não é bloqueado, e aceitou o pacote Bogus. Depois pediu que uma tabela referenciada vazia não trave mais a geração, na mesma linha do [ADR-MDA-073](ADR-MDA-073-transferencia-em-lote-com-criacao.md): o aplicativo resolve ou traz a solução pronta.

## Opções consideradas

1. **Bogus 35.6.5** — MIT com partes BSD-3, sem dependências no alvo `net6.0`, com localidade `pt_BR`. Funciona em Windows e Linux. A sequência gerada pode mudar entre versões do pacote.
2. **Listas próprias** — controle total e sem dependência, mas menos variedade e mais manutenção.
3. **Funções de cada banco** (`generate_series`, `random()`) — rápidas, mas diferentes em cada dialeto e sem nomes ou endereços.

## Decisão

Opção 1, atrás de contratos próprios; a opção 2 fica como saída se a PoC falhar.

- **Projeto** `Engines/DataGeneration`, com `IValueGeneratorCatalog` e `IRowGenerator`. O Bogus só é referenciado ali (teste de arquitetura) e tem versão fixa.
- **Uso.** Menu da tabela, "Gerar dados fictícios": quantidade (padrão 1.000, máximo 1.000.000), semente, gerador sugerido por coluna pelo nome e pelo tipo, percentual de nulos e prévia de 20 linhas sem gravar.
- **Determinismo.** Mesma semente, mesmas opções, mesma versão do aplicativo e mesmas chaves existentes geram as mesmas linhas. Uma identidade criada pelo servidor pode variar; por isso a FK sorteia a posição na lista ordenada de chaves, e as ligações se repetem mesmo que os números mudem. As datas partem de uma referência fixa mostrada na tela, não do relógio.
- **Colunas.** Identidade fica fora do `INSERT`. Chave primária e única usam sequência ou nova tentativa limitada. FK sorteia entre até 10.000 chaves lidas do banco; tabela referenciada vazia segue a seção abaixo.
- **O que não se sabe.** `CHECK` não é interpretado e `SchemaColumn` não informa coluna calculada: a prévia avisa, e cada coluna tem a opção "não preencher".
- **Várias tabelas** (Sprint 81) na ordem das dependências, com a mesma ordenação do `ISchemaPlanner` (`SchemaOrder`), que passa a preferir uma FK anulável para abrir um ciclo.
- **Gravação.** `PreviewGeneratedDataUseCase` e `GenerateDataUseCase`, com `IDataEditProvider.BuildInsertBatch` e memória de um lote. Cada grupo de tabelas ligadas por FK usa uma transação; sem transações, para na primeira falha e relata o que ficou.
- **Conectores.** Relacionais com `schema.read`, `data.edit` e `data.import` utilizáveis; não há chave de capacidade nova. Oracle e Firebird gravam uma linha por `INSERT`.

## Tabela referenciada vazia

A análise monta o plano completo, e a tela já abre com ele preenchido, para uma só confirmação. Três regras não mudam: **toda chave usada numa FK existe no banco ou é da própria linha gerada**; nenhuma restrição é desligada; nenhuma linha existente é alterada.

| Situação | Solução pronta |
|---|---|
| FK obrigatória para tabela vazia | A tabela referenciada entra no lote, e as vazias de que ela depende também, em cadeia. Aparece como "incluída porque Pedidos a referencia" |
| FK anulável para tabela vazia | A coluna fica nula. "Gerar também a tabela" está a um clique |
| Tabela referenciada já com linhas | Usa as chaves existentes; nada é incluído nela |
| FK única (um para um) ou tabela de ligação, com poucas chaves ou combinações | A quantidade é reduzida ao que cabe, com aviso. Se a referenciada está no lote, a quantidade dela é que aumenta |
| Autorreferência anulável | Em rodadas: as primeiras linhas ficam nulas, as seguintes apontam para as já gravadas |
| Autorreferência obrigatória, tabela vazia | A primeira linha aponta para si mesma, se a chave for gerada pelo aplicativo |
| Ciclo com ao menos uma FK anulável | Também em rodadas: A com a FK nula, B apontando para A, e o restante de A apontando para B. Não precisa de `UPDATE` |

- **Quantidade proposta** para a tabela incluída: uma linha para cada 10 das que a usam, no mínimo 10 e no máximo 10.000; em FK única, o mesmo número. É editável. O lote inteiro respeita o máximo de 1.000.000 de linhas.
- **Identidade gerada pelo servidor.** A tabela referenciada é gravada primeiro e suas chaves são lidas de volta por `SELECT`, na mesma transação. Vale para qualquer banco, sem `RETURNING` nem identidade forçada, e serve também para chave preenchida por gatilho.
- **O usuário manda no plano.** Se ele retira uma tabela incluída, a FK anulável fica nula; com FK obrigatória, a tabela que depende dela é desmarcada, com o motivo. As independentes seguem.
- **Falha no meio.** A unidade é o grupo de tabelas ligadas por FK dentro do lote: termina inteira ou é desfeita. Grupos concluídos são mantidos, os independentes continuam e queda de conexão para tudo, como no ADR-073. Não há compensação, pois nenhuma tabela é criada. A falha recebe uma solução pronta (outro gerador, "não preencher", coluna nula) e, no fim, "Aplicar soluções e continuar" abre nova análise e confirmação. Nada é refeito sozinho.

**O que não tem solução automática.** A tabela vem desmarcada, com o motivo, e as demais seguem:

- **Ciclo em que todas as FKs são obrigatórias,** com as tabelas vazias. Só seria possível adiar a conferência, o que depende de como a restrição foi criada.
- **Autorreferência obrigatória com identidade do servidor** e tabela vazia: a chave da primeira linha não é conhecida antes de gravar.
- **Tabela referenciada sem permissão de leitura ou inclusão,** ou que não é tabela gravável, com FK obrigatória. A falta de permissão em geral só aparece na gravação: o grupo é desfeito e o motivo é mostrado. Se a FK é anulável, a solução é deixá-la nula.
- **Tabela referenciada com coluna obrigatória sem gerador,** como as espaciais, ou com `CHECK` que os valores não atendem. O usuário escolhe outro gerador ou preenche a tabela antes.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** Novo "Gerar dados fictícios..." no menu da tabela e em Ferramentas, com o ícone novo `DataGenerator`. Entrada `generateData` no `ShortcutRegistry`, sem tecla padrão. Desabilitado, com o motivo, em perfil somente leitura.
- **Tela.** Janela em passos, no modelo da `ImportWindow`: tabelas e quantidade, geradores, prévia, confirmação e relatório. O primeiro passo separa "escolhidas por você" de "incluídas pelo aplicativo", com quantidade e motivo; a prévia mostra 20 linhas por tabela, com "chave de Clientes" no lugar das chaves que ainda não existem.
- **Progresso.** Prévia: indeterminada. Análise: tabelas analisadas de N. Gravação: linhas gravadas de N no lote, com a tabela atual (C1). Cancelar desfaz o grupo atual quando há transação, e o relatório lista os grupos já concluídos; sem transação, a tela diz antes que as linhas gravadas ficam.
- **Resultado.** Linhas por tabela, com ícone. Falha por `CHECK` ou valor único mostra a tabela, a regra e a sugestão ("não preencher" ou outro gerador).
- **Reaproveitar.** Gravação em lote extraída da transferência (ADR-073), ordenação do `ISchemaPlanner`, C1 a C4 do plano, os estados e o painel do plano de soluções do ADR-073, classificador de erro de restrição do ADR-073 e a grade atual para a prévia. Nenhum `INSERT` novo.

## Segurança

- Só insere: nunca altera nem apaga, nem as linhas que acabou de gerar.
- Confirmação sempre, em qualquer ambiente, com todas as tabelas e quantidades, destacando as que o aplicativo incluiu (a inclusão vale também em Produção, aprovada em 25/12/2026). Em **Produção** o aviso diz que dados fictícios vão se misturar aos reais, e não há bloqueio. Perfil somente leitura continua bloqueado. O Security Engine não muda: `Write` em Produção já é `Confirm`.
- O token é ligado ao SHA-256 das tabelas (inclusive as incluídas), quantidades, FKs deixadas nulas, semente e geradores.
- E-mails só em `example.com`; CPF e CNPJ com dígito verificador inválido por padrão; telefones sem garantia de não existirem, com aviso.
- Chaves de FK lidas ficam na memória. Auditoria `data.generate` com contagens e hash, sem valores.

## Consequências

- Não há "desfazer" depois do `Commit`: as linhas geradas não são marcadas. O relatório informa a faixa de chaves quando ela é sequencial.
- O lote pode gravar em tabelas que o usuário não escolheu, sempre listadas antes da confirmação.
- Uma falha não devolve os números de identidade já consumidos no servidor.
- Uma tabela que estava vazia na análise e recebeu linhas depois não é problema: as chaves são relidas ao gravar. Se uma chave sumir, o banco recusa e o grupo é desfeito.
- Atualizar o Bogus pode mudar as linhas de uma semente; isso entra nas notas de versão.
- Uma transação de 1 milhão de linhas pode encher o log do servidor; a tela avisa acima de 100 mil.
- Pacote novo em `Directory.Packages.props`, `THIRD-PARTY-NOTICES.md` e `licenses/`, com as duas licenças.

## Fora do escopo

Expressões entre colunas, mascaramento de dados existentes, NoSQL, geração para arquivo e imitação da distribuição de dados reais.

## Validação

- **PoC:** leitura das chaves dentro da transação em cada banco; linha que aponta para si mesma; determinismo entre Windows e Linux, qualidade de `pt_BR`, velocidade e memória do Bogus com 1 milhão de linhas, texto das licenças.
- **Pronto quando** a mesma semente repete as linhas, tipos, tamanhos e FKs são respeitados nos 6 relacionais prioritários, cancelar desfaz o grupo e 100 mil linhas mantêm a memória estável.
- **Dependências:** testes com três níveis de tabelas vazias, identidade do servidor, um para um, tabela de ligação, autorreferência e ciclo com FK anulável, e ciclo obrigatório. Em todos, nenhuma FK fica órfã, nenhuma linha anterior muda e uma falha injetada desfaz só o grupo.
