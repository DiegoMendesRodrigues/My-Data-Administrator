# Aceite da Fase 11: ferramentas de dados

**Estado: aceite manual PENDENTE.** Nada deste roteiro foi executado por uma pessoa. A fase está encerrada no código (Sprints 71 a 87); o que foi conferido por testes automatizados não substitui os itens abaixo.

## Preparação

Rodar o aplicativo com uma pasta de dados própria (`MDA_DATA_DIR`) e bancos descartáveis. Nunca usar bancos de produção.

## Roteiro

Marcar cada item com o resultado, o sistema e a versão do servidor.

| # | Item | Resultado esperado | Situação |
|---|---|---|---|
| 1 | Transferir várias tabelas com FKs, ciclo e identidade entre PostgreSQL, SQL Server e MySQL | Prévia com o plano, uma confirmação, linhas iguais às da origem, relatório salvo | Pendente |
| 2 | Transferência: derrubar a conexão no meio, em MySQL ou MariaDB | A unidade é desfeita ou fica registrada e é avisada; nada preexistente muda | Pendente |
| 3 | Transferência: cancelar | Unidades concluídas ficam; "Continuar" refaz as demais | Pendente |
| 4 | Buscar objetos e dados, com `%`, `_` e `[` no termo | Termos literais; duplo clique abre o objeto ou a tabela filtrada | Pendente |
| 5 | Busca: tabela sem permissão; cancelar durante uma busca longa | Aparece como não pesquisada; cancela em segundos | Pendente |
| 6 | Agrupar, calcular e desenhar os quatro gráficos; salvar PNG | Números batem com uma consulta feita à mão; a tabela do gráfico diz o mesmo | Pendente |
| 7 | Comparar dados e sincronizar com inserir, alterar e excluir; escolher outra chave | A nova comparação dá zero diferenças | Pendente |
| 8 | Comparação: alterar uma linha no destino entre comparar e sincronizar | A sincronização recusa e nada muda | Pendente |
| 9 | Gerar dados com tabela referenciada vazia, autorreferência e ciclo | Nenhuma FK órfã; a confirmação lista as tabelas incluídas | Pendente |
| 10 | Painel Valor com imagem, JSON, XML, PDF e arquivo corrompido; "Salvar como" | Não trava; o arquivo salvo é igual byte a byte | Pendente |
| 11 | Mapa em PostGIS, SQL Server, MySQL, MariaDB, SQLite (GeoPackage), MongoDB e tipos nativos do PostgreSQL | O mesmo ponto cai no mesmo lugar; clicar na forma seleciona a linha; sem tráfego de rede | Pendente |
| 12 | Editar, criar, duplicar e excluir documento no MongoDB; editar o mesmo documento em duas janelas | Tipos preservados; a segunda gravação é recusada como conflito | Pendente |
| 13 | Editar chaves Redis de cada tipo; remover item repetido de lista; chave com expiração | Só o item escolhido sai; a expiração é preservada | Pendente |
| 14 | Cada gravação em perfil somente leitura e em perfil de Produção | Bloqueada no primeiro; confirmada no segundo | Pendente |
| 15 | Auditoria depois dos itens acima | Uma entrada por gravação, sem valores, nomes de chave ou texto SQL | Pendente |
| 16 | Teclado, leitor de tela (NVDA e Orca), tema escuro, inglês, janela pequena, escalas | Tudo alcançável e legível | Pendente |
| 17 | Linux (X11 e Wayland) | Mesmo comportamento | Pendente |

## Limitações e itens não verificados

Transferência (ADR-MDA-073):

- A compensação em MySQL e MariaDB (apagar o que a unidade criou) foi testada só com conectores falsos; Oracle e Firebird nunca foram executados contra servidor.
- Não há teste com 20 tabelas. Os testes automatizados da transferência em lote usam SQLite e SQL Server LocalDB; não há teste entre PostgreSQL, SQL Server e MySQL no CI, ao contrário do que o "Pronto quando" do ADR pede.
- As sequências do Oracle e do Firebird não avançam depois de copiar valores de identidade.

Busca (ADR-MDA-074):

- A busca em Oracle, Firebird e MongoDB nunca rodou contra um servidor.
- Em tabela grande a busca lê a tabela inteira; a carga em servidor real não foi medida.

Agrupamento, gráficos e comparação (ADR-MDA-075 e 076):

- PostgreSQL, MySQL e MariaDB só são conferidos no CI.
- A escolha de chave oferece só a chave de linha e as restrições primárias e únicas `NOT NULL` declaradas; índice único sem restrição não aparece (não há como distinguir um índice parcial).
- Comparação sem medição com tabelas largas ou servidor em rede.
- Sem fotografia fora de PostgreSQL, MySQL e MariaDB.

Gerador (ADR-MDA-077):

- Oracle e Firebird gravam uma linha por `INSERT` e não foram executados contra servidor.
- O determinismo entre Windows e Linux e a memória com 1 milhão de linhas não foram conferidos aqui.

Imagens, documentos e mapa (ADR-MDA-078 e 079):

- Não há leitura de BLOB sob demanda: uma página com 200 BLOBs de 1 MiB retém cerca de 200 MiB.
- PostGIS, MySQL e MariaDB espaciais só são conferidos no CI. DuckDB não desenha `GEOMETRY`; Oracle, Db2 e Firebird não têm suporte.

Edição em MongoDB e Redis (ADR-MDA-080 e 081):

- Os testes com servidor só rodam no CI.
- FerretDB e Valkey não oferecem edição (não testados).
- No Redis, os valores de um hash ou de uma lista são lidos antes de se saber se passam de 1 MiB: uma coleção de até 10.000 itens muito grandes pode usar muita memória.

Geral:

- Tema escuro, inglês, acessibilidade e Linux não foram conferidos.
- Alguns itens de menu anteriores à fase continuam sem ícone (modelos de SQL do explorador, ações de texto do editor, ordenação da grade e os menus da barra principal).
- A revisão de segurança da Sprint 87 foi feita por leitura de código; não houve teste de intrusão.
