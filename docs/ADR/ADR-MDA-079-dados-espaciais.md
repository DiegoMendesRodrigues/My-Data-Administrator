# ADR-MDA-079 — Dados espaciais em mapa

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. **Implementado** nas Sprints 83 e 84 (26/12/2026); PostGIS, MySQL e MariaDB ainda sem execução fora do CI. |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-038, RF-MDA-030, RNF-MDA-014 |
| Substitui | — |

## Contexto

Colunas espaciais chegam à grade como bytes ou como o texto `<geography>`. O usuário quer ver pontos, linhas e áreas num mapa. Cada banco usa um formato binário, e a ordem dos eixos muda. Pedir imagens de mapa a um servidor revelaria a região dos dados.

O responsável decidiu em 25/12/2026 que a primeira versão é somente offline, aceitou o NetTopologySuite e o plugin `Npgsql.NetTopologySuite`, se a PoC mostrar que são necessários, e definiu que o **PostgreSQL é obrigatório na primeira versão**, por ser referência em geoprocessamento. O defeito que tratava `POINT` como inteiro já foi corrigido (`BrowseTableDataUseCase.IsSpatial`).

## Opções consideradas

**Desenho**

1. **`MapView` próprio**, com pan e zoom no modelo do `ErDiagramControl` — sem pacote e sem rede; só o básico.
2. **Mapsui** — completo, mas na avaliação do plano mirava o Avalonia 11, e o projeto usa o 12.
3. **Mapa em WebView** — fácil de enriquecer, porém pesado e voltado à rede.

**Leitura**

1. **Leitor WKB próprio** — formato pequeno e estável; cobre quase todos os bancos.
2. **NetTopologySuite 2.6.0** — BSD-3-Clause, completo, uma biblioteca inteira de geometria para só ler formas.

## Decisão

Opção 1 nos dois casos. Só para o SQL Server, se a PoC mostrar que um leitor próprio não compensa, entra o `NetTopologySuite.IO.SqlServerBytes` 2.1.0 (BSD-3-Clause, depende do NetTopologySuite), restrito a esse conector.

- **`SpatialValue`** (SRID e WKB), em `Application.Abstractions`, produzido pelo conector. A grade mostra WKT curto; a exportação grava WKT com o SRID e avisa.
- **Visão "Mapa"** no resultado com coluna espacial, ou com duas colunas numéricas indicadas como latitude e longitude. Clicar na forma seleciona a linha, e vice-versa.
- **Fundo:** contorno de países do Natural Earth (domínio público), embutido. SRID 4326 e 3857 são desenhados sobre ele. No PostGIS, os demais são reprojetados pelo servidor. Nos outros bancos, os demais e o SRID 0 ficam em plano sem fundo, com aviso.
- **Limites:** 10.000 formas, com aviso do corte, e um teto de vértices por forma a definir na PoC.
- **Edição, transferência e comparação** de coluna espacial: somente leitura, recusada e "não comparável", com mensagem.

| Banco | Caminho | Estado |
|---|---|---|
| **PostgreSQL + PostGIS** | `geometry` e `geography` em EWKB (abaixo) | **v1, obrigatório** |
| **PostgreSQL, tipos nativos** | `point`, `lseg`, `path`, `polygon`, `box`, `circle` convertidos pelo conector | **v1, obrigatório** |
| SQLite (GeoPackage) | cabeçalho próprio + WKB | v1 |
| MongoDB | GeoJSON | v1 |
| MySQL, MariaDB | SRID + WKB; conferir a ordem dos eixos | PoC |
| SQL Server | bytes do tipo, sem `Microsoft.SqlServer.Types` | PoC |
| DuckDB | depende do driver; extensões não são baixadas (ADR-013) | PoC |
| Oracle, Db2, Firebird | sem suporte | declarado |

Banco marcado "PoC" que não passar continua como está hoje e aparece como não suportado na documentação. Isso **não vale para o PostgreSQL**: nele a PoC escolhe o caminho de leitura, não se haverá suporte, e a visão "Mapa" não é entregue sem ele.

### PostgreSQL

**Leitura.** O projeto usa o Npgsql 10.0.4, que não lê os tipos do PostGIS sem plugin: hoje a célula vira `<geometry>`. Há caminhos sem pacote novo, com recursos documentados:

1. **Tabela aberta:** o conector gera `ST_AsEWKB(coluna::geometry)`, que devolve `bytea` com o SRID. Vale para `geography` pela conversão para `geometry`.
2. **Consulta livre, sem mudar o SQL:** o conector descobre os tipos das colunas antes de executar e pede só as espaciais em texto (`NpgsqlCommand.UnknownResultTypeList`). A forma textual do PostGIS é o EWKB em hexadecimal, também com SRID.
3. **Leitura binária direta** da coluna, a confirmar na PoC. Se funcionar, substitui os dois.
4. **Plugin `Npgsql.NetTopologySuite` 10.0.4** (licença PostgreSQL), que traz `NetTopologySuite` 2.6.0 e `NetTopologySuite.IO.PostGIS` 2.1.0 (BSD-3-Clause). Exige trocar a abertura da conexão para `NpgsqlDataSource`. É a reserva, **já aceita em 25/12/2026** para o caso de a PoC mostrar que os caminhos sem pacote não bastam. A PoC registra aqui o motivo; por preferência, não entra.

As funções são chamadas com o esquema onde a extensão está instalada, lido de `pg_extension`. Sem PostGIS, só os tipos nativos aparecem.

**SRID diferente de 4326 e 3857.** É comum em bases PostGIS (SIRGAS 2000, 4674, e zonas UTM, por exemplo). O próprio servidor reprojeta as formas carregadas para 4326, com `ST_Transform`:

- As formas já lidas voltam ao servidor como parâmetros, em lotes por SRID, num `SELECT` gerado pelo conector. Funciona também para consulta livre, sem reexecutá-la.
- Só o desenho usa o valor reprojetado. Grade, exportação e detalhes mostram o original, e a tela informa "reprojetado de SRID X".
- Se o SRID não está em `spatial_ref_sys`, falta a grade de conversão ou o servidor recusa a forma, ela vai para o plano sem fundo, com o motivo.
- `geometry` sem SRID (0) fica no plano sem fundo, com a opção "tratar como longitude e latitude".

**Tipos nativos.** Não têm SRID e seguem a regra do SRID 0. `circle` vira polígono aproximado, com aviso; `line`, que é infinita, só aparece na grade. Curvas, superfícies e `raster` do PostGIS são contados e omitidos do mapa.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** Nenhum item no menu principal. "Mapa" é mais uma visão ao lado de Grade, Texto e Registro, com o ícone novo `Map`, e um item no menu da célula espacial. Entrada `gridMap` no `ShortcutRegistry`.
- **Tela.** Dentro do `ResultGridView`; a barra do mapa segue a do diagrama ER (aproximar, afastar, ajustar, PNG).
- **Progresso.** Leitura das formas: formas lidas de N. Reprojeção: lotes concluídos de N. As duas podem ser canceladas, e o cancelamento mantém o que já foi desenhado, com aviso.
- **Resultado.** Um resumo com ícone informa formas desenhadas, omitidas, cortadas e reprojetadas. Falha do `ST_Transform` não fecha o mapa: as formas vão para o plano sem fundo.
- **Reaproveitar.** C6 (pan e zoom, do ADR-078), `IDiagramImageRenderer` como modelo do PNG, seleção de linha da grade. O leitor WKB é um só para todos os bancos; cada conector entrega apenas os bytes.

## Segurança

- **Sem rede:** nenhum endereço externo é chamado; a reprojeção usa a conexão já aberta com o banco do usuário, só com leitura classificada como tal, inclusive em perfil somente leitura. Um teste impede o código do mapa de usar `System.Net`. As formas não saem para nenhum outro lugar, e nada é gravado no servidor.
- WKB e GeoJSON não são confiáveis: tamanho declarado conferido contra os bytes, aninhamento e vértices limitados, leitura fora da interface. Forma inválida é contada e omitida com aviso.
- Coordenadas são dados pessoais em muitos casos: não vão para log, auditoria nem IA.

## Consequências

- O fundo só tem contornos de países: serve para localizar a região, não a rua.
- Mudar o valor devolvido pelos conectores afeta grade, exportação e cópia; os testes de contrato precisam cobrir os quatro. No PostgreSQL, os tipos nativos hoje chegam como tipos do Npgsql e passam a `SpatialValue`.
- O CI do PostgreSQL passa a precisar de uma imagem com PostGIS (hoje é `postgres:17-alpine`).
- A reprojeção depende do PROJ do servidor e devolve ao banco até 10.000 formas; o tempo limite e o cancelamento valem para ela.
- As famílias do PostgreSQL (serviços gerenciados) herdam o suporte só onde houver PostGIS; não serão verificadas nesta sprint.
- Fronteiras do Natural Earth podem divergir da posição oficial de um país; a origem é citada na tela.
- O mapa não é acessível a leitor de tela; a grade é a alternativa equivalente.

## Fora do escopo

Blocos de mapa pela rede, reprojeção fora do PostGIS, edição, medição, raster, curvas e 3D (Z e M são ignorados com aviso).

## Validação

- **PoC, antes da tela:** primeiro o PostgreSQL, para escolher entre os caminhos de leitura; depois os bancos marcados na tabela. Usa um ponto conhecido fora da diagonal, para revelar eixos trocados.
- **PostgreSQL:** `geometry` e `geography`; SRID 4326, 3857, 4674, uma zona UTM, 0 e um inexistente; tabela aberta e consulta livre; tipos nativos; extensão fora do `search_path`.
- **Pronto quando** todos os casos do PostgreSQL acima passam no CI, o mesmo ponto cai no mesmo lugar em todos os bancos suportados, WKB malformado não derruba o aplicativo e o teste sem rede passa.

## Resultado das PoCs e da implementação (26/12/2026)

- **PostgreSQL: caminho 3, leitura binária direta.** Com o Npgsql 10.0.4, um tipo sem conversor recusa `GetValue`, `GetStream` e `GetFieldValue<byte[]>`, mas `GetBytes` entrega os bytes crus. No PostGIS eles são o EWKB com SRID, tanto em `geometry` quanto em `geography`, em tabela aberta ou consulta livre, sem mudar o SQL e sem pacote. A PoC foi feita contra um servidor simulado (não há PostgreSQL na máquina de desenvolvimento); a confirmação com PostGIS real é o teste `PostgreSqlSpatialTests` do CI, que passou a usar `postgis/postgis:17-3.5-alpine`.
- **SQL Server: suportado** com leitor próprio de [MS-SSCLRT] (`SqlServerSpatial`), conferido no LocalDB; o NetTopologySuite não entrou. Curvas continuam como `<geometry>`/`<geography>`.
- **MySQL e MariaDB:** SRID de 4 bytes + WKB, X = longitude; só o CI confere.
- **DuckDB: não suportado.** O driver 2.0.1 não reconhece `GEOMETRY`; a consulta agora volta como capacidade não suportada em vez de exceção. Colunas de latitude e longitude funcionam.
- **Teto de vértices:** 20.000 por forma (acima disso a forma é simplificada, com aviso) e 500.000 por valor na leitura.
- O círculo nativo do PostgreSQL é desenhado como polígono de 64 lados; grade e exportação mantêm o texto do servidor.
- Natural Earth 1:110m, versão 5.1.2, reduzido a anéis com 2 casas (128 KB).
