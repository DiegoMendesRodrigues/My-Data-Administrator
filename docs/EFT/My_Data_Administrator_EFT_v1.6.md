---
author: Projeto My Data Administrator
date: 25 de dezembro de 2026
subtitle: Plataforma desktop open source para administração,
  desenvolvimento, exploração e análise de bancos de dados
title: My Data Administrator --- Especificação Funcional e Técnica
version: 1.3
---

# MY DATA ADMINISTRATOR

## Especificação Funcional e Técnica

**Plataforma desktop open source para administração, desenvolvimento,
exploração e análise de bancos de dados**

-   Gratuito e de código aberto.
-   Windows 11 e distribuições Linux selecionadas.
-   Licença proposta: Apache License 2.0.
-   Versão do documento: 1.6.
-   Data: 28/12/2026.

> Documento oficial de referência para planejamento, arquitetura, implementação, validação e evolução do produto.

------------------------------------------------------------------------

# Controle do documento

  -----------------------------------------------------------------------
  Campo                               Descrição
  ----------------------------------- -----------------------------------
  Produto                             My Data Administrator

  Documento                           Especificação Funcional e Técnica
                                      (EFT)

  Versão                              1.6

  Data                                28 de dezembro de 2026

  Status                              Baseline oficial de requisitos e arquitetura do produto

  Distribuição                        Pública, acompanhando o projeto
                                      open source

  Licença proposta                    Apache License 2.0, sujeita à
                                      revisão de dependências

  Plataformas                         Windows 11; Debian, MX Linux,
                                      Ubuntu, Linux Mint, Pop!\_OS, Zorin
                                      OS e Fedora
  -----------------------------------------------------------------------

## Histórico de versões

  -----------------------------------------------------------------------
  Versão                  Data                    Descrição
  ----------------------- ----------------------- -----------------------
  1.6                     28/12/2026              Depurador de procedures PL/pgSQL (Fase 13):
                                                  RF-MDA-028 e CA-MDA-020, pelo ADR-MDA-091
                                                  aprovado pelo responsável pelo produto.

  1.5                     27/12/2026              Conta no GitHub (Fase 15): RF-MDA-066 a 069,
                                                  CA-MDA-018 e 019, aprovados pelo responsável pelo
                                                  produto.

  1.4                     27/12/2026              Projetos, favoritos e marcadores (Fase 12):
                                                  RF-MDA-008, 017 e 027, CA-MDA-016 e 017,
                                                  aprovados pelo responsável pelo produto.

  1.3                     25/12/2026              Ferramentas de dados (Fase 11): RF-MDA-016, 036,
                                                  037, 038 e 045, aprovados pelo responsável pelo
                                                  produto.

  1.2                     19/12/2026              Editor de código: troca da baseline "Monaco ou
                                                  CodeMirror 6" por AvaloniaEdit (seções 6.4, 9,
                                                  14, 21 e 27), por decisão do responsável pelo
                                                  produto (ADR-MDA-001).

  1.1                     19/12/2026              Formalização da baseline oficial, requisitos rastreáveis,
                                                  critérios de aceite, governança e operação.

  1.0                     19/12/2026              Consolidação do escopo,
                                                  catálogo de bancos,
                                                  módulos, arquitetura,
                                                  segurança e roadmap.

  -----------------------------------------------------------------------

## Como interpretar este documento

Este documento consolida as decisões e recomendações aprovadas para o My
Data Administrator. Requisitos e prioridades aqui descritos constituem a
referência de planejamento. Detalhes de implementação, versões mínimas
de cada SGBD, compatibilidade de drivers e critérios quantitativos de
desempenho deverão ser definidos e validados nas fases de arquitetura e
provas de conceito.

As prioridades P1, P2 e P3 indicam ordem estratégica de implementação,
não uma garantia de que todos os recursos de um produto estarão
disponíveis simultaneamente. O suporte efetivo dependerá das capacidades
de cada banco, serviço, driver, versão e permissão concedida.

# Sumário

1.  [Visão geral e objetivos](#1-visão-geral-e-objetivos)
2.  [Escopo e decisões aprovadas](#2-escopo-e-decisões-aprovadas)
3.  [Catálogo de bancos e serviços
    suportados](#3-catálogo-de-bancos-e-serviços-suportados)
4.  [Princípios de conectividade e matriz de
    capacidades](#4-princípios-de-conectividade-e-matriz-de-capacidades)
5.  [Requisitos funcionais e
    módulos](#5-requisitos-funcionais-e-módulos)
6.  [Editor SQL e linguagens de
    consulta](#6-editor-sql-e-linguagens-de-consulta)
7.  [Inteligência artificial](#7-inteligência-artificial)
8.  [Interface e experiência do
    usuário](#8-interface-e-experiência-do-usuário)
9.  [Arquitetura tecnológica](#9-arquitetura-tecnológica)
10. [Segurança, privacidade e
    auditoria](#10-segurança-privacidade-e-auditoria)
11. [Distribuição, instalação e
    atualização](#11-distribuição-instalação-e-atualização)
12. [Qualidade, testes e critérios de
    aceite](#12-qualidade-testes-e-critérios-de-aceite)
13. [Roadmap de implantação](#13-roadmap-de-implantação)
14. [Riscos, dependências e decisões técnicas
    pendentes](#14-riscos-dependências-e-decisões-técnicas-pendentes)
15. [Glossário](#15-glossário)
16. [Anexo A --- Resumo executivo das
    decisões](#anexo-a--resumo-executivo-das-decisões)


17. Governança da especificação e interpretação normativa
18. Requisitos funcionais rastreáveis
19. Requisitos não funcionais
20. Regras de negócio e segurança operacional
21. Arquitetura de referência e contratos internos
22. Modelo de dados local e persistência
23. Segurança, privacidade e proteção de dados — requisitos complementares
24. Estratégia de testes e critérios de aceite
25. Roadmap e condições de saída por fase
26. Matriz de riscos e respostas
27. Decisões técnicas pendentes e ADRs obrigatórios
28. Política de releases e compatibilidade
29. Documentação obrigatória do projeto
30. Aprovação e baseline
31. Anexos B e C

------------------------------------------------------------------------

# 1. Visão geral e objetivos

O **My Data Administrator** será uma aplicação desktop gratuita e de
código aberto destinada à administração, exploração, manipulação,
desenvolvimento, modelagem, monitoramento e análise de diferentes
tecnologias de bancos de dados em uma única interface.

O produto deverá atender desenvolvedores, administradores de bancos de
dados (DBAs), analistas de dados, arquitetos de soluções, profissionais
de infraestrutura e usuários técnicos que necessitem trabalhar com
bancos relacionais, NoSQL, serviços gerenciados em nuvem e bancos
embutidos.

## 1.1. Visão do produto

Construir uma plataforma desktop unificada que combine a abrangência de
administração multiplataforma do DBeaver, os recursos avançados de
desenvolvimento SQL do DataGrip e capacidades especializadas de
ferramentas de administração, modelagem, monitoramento e inteligência
artificial.

## 1.2. Objetivos principais

-   Administrar diferentes tecnologias de bancos de dados em uma única
    aplicação.
-   Oferecer um editor SQL profissional, com autocomplete contextual,
    análise, inspeção e refatoração.
-   Permitir explorar e manipular estruturas e dados de bancos
    relacionais e não relacionais.
-   Oferecer importação, exportação e transferência de grandes volumes
    de dados.
-   Disponibilizar modelagem, engenharia reversa, comparação,
    sincronização e migrações.
-   Integrar recursos de backup, restauração, monitoramento, diagnóstico
    e automação.
-   Oferecer integração com Git e controle de versão de scripts e
    artefatos.
-   Disponibilizar assistência por IA local e por provedores de nuvem,
    com controle de privacidade e autorização.
-   Manter o funcionamento essencial sem dependência obrigatória de
    serviços externos.
-   Distribuir instaladores para Windows 11 e as distribuições Linux
    definidas.

## 1.3. Princípios do produto

  -----------------------------------------------------------------------
  Princípio                           Diretriz
  ----------------------------------- -----------------------------------
  Interface unificada                 Experiência comum para navegação,
                                      conexões, resultados e
                                      administração.

  Capacidades explícitas              Cada conector declara o que
                                      suporta, parcialmente suporta ou
                                      não suporta.

  Aproveitamento de tecnologia        Priorizar drivers oficiais,
  existente                           bibliotecas maduras e projetos open
                                      source.

  Modularidade interna                Separar engines, conectores e
                                      serviços sem criar marketplace ou
                                      SDK público de plugins.

  Segurança por padrão                Credenciais protegidas, operações
                                      destrutivas controladas e logs sem
                                      segredos.

  Multiplataforma                     Comportamento consistente em
                                      Windows 11 e distribuições Linux
                                      selecionadas.

  Extensibilidade mantida pelo        Novos conectores serão
  projeto                             desenvolvidos e distribuídos
                                      oficialmente pelo projeto.
  -----------------------------------------------------------------------

# 2. Escopo e decisões aprovadas

## 2.1. Inclusões

-   Aplicação desktop para Windows 11 e Linux.
-   Gratuidade e publicação do código-fonte sob licença open source
    proposta Apache 2.0.
-   Conectividade com o catálogo de bancos e serviços definido na seção
    3.
-   Editor SQL avançado e ferramentas adequadas a tecnologias não SQL.
-   Administração, exploração, manipulação, modelagem, migração e
    monitoramento.
-   IA local e integração opcional com provedores de IA na nuvem.
-   Conectores oficiais mantidos pelo próprio projeto.

## 2.2. Exclusões explícitas

  -----------------------------------------------------------------------
  Tecnologia/abordagem                Decisão
  ----------------------------------- -----------------------------------
  Amazon Redshift                     Não implementar.

  Amazon Athena                       Não implementar.

  Google BigQuery                     Não implementar.

  Google Firestore                    Não implementar.

  Oracle NetSuite                     Não implementar.

  Snowflake                           Não implementar.

  Ecossistema público de plugins      Não implementar marketplace, SDK
                                      público ou instalação de plugins de
                                      terceiros.
  -----------------------------------------------------------------------

A exclusão de plugins de terceiros não impede uma arquitetura
internamente modular. O núcleo, os engines e os conectores deverão
permanecer desacoplados, testáveis e atualizáveis. A manutenção e
distribuição dos conectores serão responsabilidade do projeto My Data
Administrator.

## 2.3. Fora do escopo inicial

-   Servidor central obrigatório para que a aplicação funcione.
-   Serviço SaaS obrigatório ou armazenamento centralizado das
    credenciais dos usuários.
-   Execução autônoma irrestrita de comandos de banco por agentes de IA.
-   Suporte universal a recursos administrativos que não sejam expostos
    pelo SGBD, serviço, driver ou permissões do usuário.
-   Compatibilidade garantida com todas as versões históricas de todos
    os bancos.

# 3. Catálogo de bancos e serviços suportados

O catálogo será organizado por família tecnológica. A interface deverá
apresentar cada tecnologia na categoria adequada e indicar eventuais
particularidades do serviço gerenciado.

## 3.1. Bancos relacionais

  Banco de dados         Prioridade       Linguagem/tecnologia
  ---------------------- ---------------- ----------------------
  Microsoft SQL Server   P1               T-SQL
  PostgreSQL             P1               SQL / PL/pgSQL
  MySQL                  P1               SQL
  MariaDB                P1               SQL
  SQLite                 P1               SQL
  DuckDB                 P1 --- elevada   SQL analítico
  Oracle Database        P2               SQL / PL/SQL
  Firebird               P2               SQL / PSQL
  IBM Db2                P2               SQL / SQL PL
  Informix               P3               SQL / SPL

P1 representa prioridade para a primeira base funcional e competitiva.
DuckDB recebe prioridade elevada dentro de P1 devido à relevância para
análise local, consulta direta de arquivos e fluxos analíticos.

## 3.2. Serviços de dados em nuvem

  -------------------------------------------------------------------------
  Provedor                Serviço                 Prioridade/observação
  ----------------------- ----------------------- -------------------------
  AWS                     Aurora MySQL            P2; compatibilidade com
                                                  MySQL e recursos
                                                  específicos do serviço.

  AWS                     Aurora PostgreSQL       P2; compatibilidade com
                                                  PostgreSQL e recursos
                                                  específicos do serviço.

  AWS                     Aurora DSQL             P2; avaliar protocolo,
                                                  dialeto e
                                                  particularidades
                                                  próprias.

  AWS                     DynamoDB                P2; NoSQL
                                                  chave-valor/documentos,
                                                  API e SDK próprios.

  Google Cloud            Cloud SQL               P2; instâncias MySQL,
                                                  PostgreSQL e SQL Server
                                                  conforme oferta vigente.

  Google Cloud            AlloyDB                 P2; compatibilidade
                                                  PostgreSQL com
                                                  capacidades próprias.

  Microsoft Azure         Azure SQL Database      P2; T-SQL e recursos
                                                  gerenciados.

  Microsoft Azure         Azure SQL Managed       P2; T-SQL e administração
                          Instance                de instância gerenciada.

  Microsoft Azure         Azure Cosmos DB         P2; APIs/modelos
                                                  suportados devem ser
                                                  delimitados por conector.

  SingleStore             SingleStore             P2; SQL
                                                  distribuído/analítico.
  -------------------------------------------------------------------------

Aurora, Cloud SQL e AlloyDB deverão aproveitar drivers e protocolos
compatíveis sempre que tecnicamente adequado, complementados por
operações específicas do serviço. DynamoDB e Cosmos DB exigirão
interfaces e operações próprias, não uma simulação de banco relacional.

## 3.3. Bancos orientados a documentos

  Banco             Prioridade   Modelo
  ----------------- ------------ ---------------------------------------
  MongoDB           P1           Documentos BSON
  Couchbase         P2           Documentos JSON e SQL++
  Azure Cosmos DB   P2           Documentos e APIs selecionadas
  CouchDB           P3           Documentos JSON e HTTP API
  FerretDB          P3           Compatibilidade com protocolo MongoDB

## 3.4. Chave-valor e bancos distribuídos

  Banco              Prioridade   Modelo
  ------------------ ------------ -----------------------------------
  Redis              P1           Chave-valor e estruturas de dados
  Valkey             P2           Chave-valor e estruturas de dados
  Apache Cassandra   P2           Wide-column e CQL

DynamoDB permanece listado em serviços de nuvem, embora também seja
classificado tecnicamente como banco chave-valor e orientado a
documentos.

## 3.5. Bancos embutidos e arquivos

  -----------------------------------------------------------------------
  Banco                   Prioridade              Observação
  ----------------------- ----------------------- -----------------------
  SQLite                  P1                      Banco relacional
                                                  embutido e baseado em
                                                  arquivo.

  DuckDB                  P1 --- elevada          Banco analítico
                                                  embutido; CSV, Parquet,
                                                  JSON e fluxos
                                                  analíticos.

  H2                      P3                      Banco relacional Java.

  HSQLDB                  P3                      Banco relacional Java.

  Apache Derby            P3                      Banco relacional Java.
  -----------------------------------------------------------------------

### Diretrizes específicas para DuckDB

DuckDB deverá receber atenção especial por sua utilização em análise
local de dados e fluxos analíticos. O conector e as ferramentas
associadas deverão contemplar:

-   Consultas SQL diretamente sobre CSV.
-   Consultas sobre Parquet.
-   Leitura de JSON.
-   Processamento analítico local.
-   Operações OLAP.
-   Consultas sobre múltiplos arquivos.
-   Integração com Pandas e outras ferramentas de análise, quando
    viável.
-   Exportação de resultados.
-   Processamento de grandes volumes.
-   Integração com bancos relacionais.
-   Exploração de arquivos e diretórios como fontes de dados.
-   Inspeção dos tipos inferidos e opções de leitura.

## 3.6. Expansões candidatas, não comprometidas

  Tecnologia             Categoria                Status
  ---------------------- ------------------------ ------------------
  ClickHouse             Analítico / OLAP         Candidato futuro
  CockroachDB            SQL distribuído          Candidato futuro
  YugabyteDB             SQL distribuído          Candidato futuro
  TiDB                   SQL distribuído          Candidato futuro
  Google Cloud Spanner   Relacional distribuído   Candidato futuro
  Amazon DocumentDB      Documentos               Candidato futuro
  Elasticsearch          Pesquisa e documentos    Candidato futuro
  OpenSearch             Pesquisa e documentos    Candidato futuro

A inclusão nesta lista não representa compromisso de desenvolvimento.
Qualquer expansão deverá passar por avaliação de demanda, maturidade do
driver, licenciamento, esforço e manutenção.

# 4. Princípios de conectividade e matriz de capacidades

## 4.1. Diretriz central

> **O produto deve ter uma interface comum, mas cada conector deve
> informar quais funcionalidades realmente suporta.**

A aplicação não deverá assumir que todos os bancos oferecem as mesmas
operações. A interface deve habilitar, ocultar ou adaptar comandos
conforme as capacidades declaradas pelo conector, a versão do servidor,
o driver e as permissões efetivas da conexão.

## 4.2. Aproveitamento de drivers e bibliotecas

> **Não implementar todos os protocolos do zero.** Priorizar drivers
> oficiais, bibliotecas maduras e projetos open source, respeitando
> licenças, requisitos de distribuição, segurança e compatibilidade.

A seleção de cada dependência deverá considerar:

-   Maturidade.
-   Manutenção ativa.
-   Compatibilidade com Windows e Linux.
-   Desempenho.
-   Licenciamento.
-   Segurança.
-   Suporte a TLS.
-   Pooling.
-   Cancelamento.
-   Streaming.
-   Transações.
-   Recursos administrativos.
-   Compatibilidade com as versões dos bancos.

## 4.3. Tipos de conectividade

  -----------------------------------------------------------------------
  Tecnologia              Uso previsto            Observações
  ----------------------- ----------------------- -----------------------
  ADO.NET                 Drivers .NET e          Opção preferencial
                          conectores nativos      quando houver provider
                                                  maduro.

  JDBC                    Drivers Java            Pode exigir processo
                                                  auxiliar ou ponte
                                                  controlada; avaliar
                                                  custo operacional.

  ODBC                    Drivers compatíveis     Usar quando for a
                                                  alternativa adequada;
                                                  gerenciar instalação e
                                                  arquitetura.

  REST/HTTP               Serviços cloud e APIs   Autenticação,
                                                  paginação, limites de
                                                  API e retries.

  SDKs oficiais           AWS, Google Cloud,      Priorizar SDKs mantidos
                          Azure e outros          pelo fornecedor.

  Protocolos nativos      Tecnologias específicas Somente quando
                                                  necessário e com
                                                  biblioteca madura.

  Acesso a arquivos       SQLite, DuckDB e outros Permissões, bloqueios,
                                                  concorrência e
                                                  integridade do arquivo.
  -----------------------------------------------------------------------

## 4.4. Contratos internos dos conectores

Cada conector deverá implementar, conforme aplicabilidade, os seguintes
contratos:

-   **Connection Provider:** criação, teste, encerramento e recuperação
    de conexões.
-   **Authentication Provider:** autenticação, tokens, certificados e
    renovação.
-   **Metadata Provider:** descoberta de instâncias, bancos, schemas e
    objetos.
-   **Query Execution Provider:** execução, cancelamento, parâmetros e
    resultados.
-   **Transaction Provider:** transações e níveis de isolamento quando
    disponíveis.
-   **Schema Management Provider:** criação e alteração de estruturas.
-   **Data Manipulation Provider:** leitura, inserção, atualização e
    exclusão.
-   **User and Security Management Provider:** usuários, roles e
    privilégios.
-   **Backup and Restore Provider:** operações nativas de backup e
    restauração.
-   **Monitoring Provider:** métricas, sessões, locks e indicadores.
-   **Explain Plan Provider:** planos de execução e visualização.
-   **Import and Export Provider:** leitura, escrita e conversão de
    dados.
-   **Migration Provider:** comparação, geração e aplicação de
    migrações.
-   **Administration Provider:** tarefas administrativas específicas.

## 4.5. Manifesto de capacidades

Cada conector deverá fornecer um manifesto interno, versionado e
verificável. O manifesto deverá informar capacidades por operação e
contexto, evitando declarações genéricas de suporte.

  -----------------------------------------------------------------------
  Dimensão                            Exemplos de capacidades
  ----------------------------------- -----------------------------------
  Conexão                             Autenticação, TLS, SSH tunnel,
                                      pooling, múltiplas sessões.

  Metadados                           Instâncias, bancos, schemas,
                                      tabelas, coleções, índices e
                                      dependências.

  Consultas                           SQL, dialeto específico, linguagem
                                      de consulta NoSQL, parâmetros e
                                      cancelamento.

  Dados                               Visualização, edição, paginação,
                                      filtros e operações em lote.

  Administração                       Usuários, roles, permissões,
                                      sessões, configurações e
                                      manutenção.

  Transações                          BEGIN/COMMIT/ROLLBACK, isolamento,
                                      transações distribuídas se
                                      aplicável.

  Backup                              Backup total, incremental,
                                      seletivo, restauração e recuperação
                                      temporal.

  Monitoramento                       Métricas, sessões, locks, latência
                                      e estatísticas.

  Modelagem                           Engenharia reversa, diagramas e
                                      geração de DDL.

  Transferência                       Importação, exportação, streaming e
                                      conversão de tipos.
  -----------------------------------------------------------------------

## 4.6. Estados de suporte

  -----------------------------------------------------------------------
  Estado                  Significado             Comportamento da
                                                  interface
  ----------------------- ----------------------- -----------------------
  Completo                Funcionalidade          Exibir e habilitar
                          implementada e validada normalmente.
                          no escopo declarado.    

  Parcial                 Há limitações de        Exibir limitações e
                          versão, operação,       restringir ações.
                          objeto ou contexto.     

  Somente leitura         Consulta e exploração   Desabilitar operações
                          sem alteração.          de escrita.

  Não suportado           A tecnologia não        Não apresentar ação
                          oferece a operação ou o executável; explicar
                          conector não a          quando útil.
                          implementa.             

  Indisponível            A operação existe, mas  Informar requisito
                          falta permissão,        ausente e como
                          dependência ou          verificar.
                          condição.               
  -----------------------------------------------------------------------

# 5. Requisitos funcionais e módulos

Os módulos abaixo descrevem o escopo funcional do produto. A
implementação será incremental e orientada pelas prioridades do roadmap.

## 5.1. Módulo 01 --- Gerenciador de conexões

-   Permitir cadastrar, editar, duplicar, testar e excluir conexões.
-   Organizar conexões por grupos, projetos, favoritos e ambientes.
-   Suportar conexões locais, remotas e em nuvem.
-   Suportar autenticação por usuário/senha, certificados, autenticação
    integrada e tokens quando disponíveis.
-   Permitir TLS/SSL, SSH tunnel, proxy e configurações de rede
    compatíveis.
-   Oferecer perfis para desenvolvimento, homologação, teste e produção.
-   Permitir múltiplas conexões e sessões simultâneas.
-   Gerenciar timeout, pooling, keep-alive e limites de conexão conforme
    driver.
-   Permitir importação e exportação segura de configurações, sem expor
    segredos.
-   Exibir status, latência de conexão, versão do servidor e identidade
    do ambiente.
-   Permitir modo somente leitura e avisos visuais para ambientes
    críticos.
-   Oferecer variáveis de conexão e parâmetros reutilizáveis.

## 5.2. Módulo 02 --- Explorador de bancos de dados

-   Exibir instâncias, servidores, bancos e schemas conforme o conector.
-   Explorar tabelas, views, materialized views, colunas, tipos e
    constraints.
-   Exibir chaves primárias, estrangeiras, índices e relacionamentos.
-   Explorar sequences, triggers, procedures, functions, packages,
    synonyms e partições quando suportados.
-   Exibir tablespaces, usuários, roles, permissões e sessões quando
    disponíveis.
-   Explorar coleções, documentos, buckets, índices e estruturas NoSQL.
-   Oferecer pesquisa global, filtros, favoritos, histórico e navegação
    por dependências.
-   Exibir propriedades e DDL dos objetos, respeitando permissões.

## 5.3. Módulo 03 --- Administração de bancos de dados

-   Criar, alterar e excluir bancos, schemas e objetos quando suportado.
-   Gerenciar tabelas, views, índices, constraints, sequences e
    partições.
-   Gerenciar usuários, grupos, roles e privilégios.
-   Consultar e administrar sessões, locks e transações quando
    permitido.
-   Gerenciar procedures, functions, triggers e objetos específicos do
    SGBD.
-   Exibir propriedades de instâncias e configurações administráveis.
-   Gerar scripts de criação e alteração antes da execução.
-   Aplicar confirmação reforçada para operações destrutivas.

## 5.4. Módulo 04 --- Editor SQL e desenvolvimento

-   Oferecer editor com realce de sintaxe por dialeto e linguagem.
-   Disponibilizar autocomplete contextual de schemas, tabelas, colunas,
    aliases, funções e relacionamentos.
-   Identificar erros sintáticos e semânticos durante a edição.
-   Oferecer inspeções, formatação, snippets e modelos reutilizáveis.
-   Permitir refatoração, renomeação inteligente, extração de
    subconsultas e navegação para definições.
-   Suportar múltiplas abas, cursores, seleção de blocos e arquivos.
-   Executar seleção, instrução, script completo e lotes conforme o
    SGBD.
-   Executar consultas de forma assíncrona, com cancelamento e timeout.
-   Exibir resultados, parâmetros, mensagens, erros e planos de
    execução.
-   Manter histórico de consultas, recuperação de alterações e
    comparação de scripts.
-   Permitir exportar consultas e resultados.

## 5.5. Módulo 05 --- Visualização e manipulação de dados

-   Exibir dados em grade e formulário.
-   Permitir inserção, edição e exclusão de registros conforme
    permissões.
-   Oferecer filtros, ordenação, paginação e pesquisa por valores.
-   Permitir edição em lote com validação e pré-visualização.
-   Exibir e editar JSON e outros tipos estruturados quando aplicável.
-   Visualizar dados binários e imagens quando houver suporte.
-   Manter histórico de alterações locais e permitir comparação de
    registros.
-   Oferecer operações em massa com limites, transações e confirmação.

## 5.6. Módulo 06 --- Importação, exportação e transferência

-   Suportar CSV, TSV, JSON, JSONL, XML, XLSX, XLS, SQL, Parquet, Avro,
    ORC e TXT conforme o contexto.
-   Importar com mapeamento de colunas, detecção de tipos e conversão.
-   Validar registros, tratar duplicidades e registrar erros.
-   Exportar resultados de consultas, tabelas, schemas e conjuntos
    filtrados.
-   Transferir dados entre bancos heterogêneos.
-   Executar transferências em lotes e por streaming.
-   Permitir paralelismo configurável, limites de memória e progresso.
-   Oferecer retomada quando tecnicamente segura e possível.
-   Gerar relatório de registros processados, ignorados e com falha.
-   Preservar precisão, fuso horário, codificação e tipos específicos.

## 5.7. Módulo 07 --- Modelagem de dados

-   Oferecer modelagem conceitual, lógica e física.
-   Construir diagramas entidade-relacionamento com notações
    reconhecidas, incluindo Crow's Foot e Chen.
-   Definir entidades, atributos, tipos, chaves, constraints e
    relacionamentos.
-   Oferecer engenharia reversa e engenharia direta.
-   Gerar scripts SQL a partir dos modelos.
-   Comparar modelo com banco e identificar divergências.
-   Sincronizar modelo e estrutura mediante pré-visualização.
-   Exportar diagramas em PNG, SVG e PDF.
-   Documentar modelos e objetos.
-   Oferecer representação adaptada para documentos e estruturas NoSQL.

## 5.8. Módulo 08 --- Comparação, sincronização e migração

-   Comparar bancos, schemas, tabelas, índices, views, procedures e
    dados quando aplicável.
-   Identificar objetos ausentes, modificados e divergentes.
-   Gerar scripts de sincronização e migração.
-   Oferecer pré-visualização e validação antes da aplicação.
-   Manter histórico de migrações e versões de estrutura.
-   Suportar rollback quando o SGBD e a estratégia permitirem.
-   Integrar ferramentas maduras como Liquibase, Flyway, EF Core
    Migrations e DbUp quando adequado.
-   Evitar sincronização bidirecional automática sem resolução explícita
    de conflitos.

## 5.9. Módulo 09 --- Backup e restauração

-   Oferecer backup completo, incremental, diferencial ou seletivo
    quando suportado.
-   Permitir backup de bancos, schemas, tabelas, estruturas e dados.
-   Oferecer restauração completa e seletiva.
-   Integrar recuperação point-in-time quando disponível.
-   Verificar integridade, compressão e criptografia.
-   Agendar rotinas e configurar retenção.
-   Manter histórico, logs e relatórios.
-   Permitir validação e teste de restauração.
-   Utilizar ferramentas e APIs oficiais ou mecanismos maduros de cada
    SGBD.

## 5.10. Módulo 10 --- Monitoramento e desempenho

-   Monitorar CPU, memória, armazenamento e I/O quando métricas
    estiverem disponíveis.
-   Monitorar conexões, sessões, transações, locks e deadlocks.
-   Monitorar replicação, latência, throughput e cache.
-   Identificar crescimento de bancos e consumo de recursos.
-   Identificar consultas lentas, frequentes ou de alto consumo.
-   Exibir planos de execução e estatísticas.
-   Identificar índices ausentes ou pouco utilizados quando a evidência
    do SGBD permitir.
-   Analisar fragmentação e estatísticas quando aplicável.
-   Exibir dashboards, séries históricas, comparações e indicadores de
    saúde.
-   Configurar alertas e relatórios.
-   Distinguir métricas do banco, servidor hospedeiro e serviço cloud.

## 5.11. Módulo 11 --- Automação e agendamento

-   Agendar consultas, scripts, backups, exportações, importações e
    sincronizações.
-   Organizar tarefas em sequências e dependências.
-   Configurar execução manual, recorrente e sob condições.
-   Configurar timeout, tentativas, espera e tratamento de falhas.
-   Registrar logs, resultados, histórico e notificações.
-   Permitir automação local sem servidor central obrigatório.
-   Exigir permissões e contexto explícito para tarefas destrutivas.

## 5.12. Módulo 12 --- Segurança e auditoria

-   Integrar cofre de credenciais com os mecanismos seguros do sistema
    operacional.
-   Proteger tokens, certificados e segredos de provedores cloud.
-   Não armazenar senhas em texto puro.
-   Oferecer modo somente leitura e perfis de conexão.
-   Registrar operações, consultas e eventos de segurança sem incluir
    segredos.
-   Mascarar dados sensíveis em visualizações, exportações e logs quando
    configurado.
-   Permitir bloqueio por inatividade.
-   Exigir confirmação para operações destrutivas e ambientes de
    produção.
-   Exibir privilégios efetivos quando o banco permitir.
-   Identificar dados potencialmente sensíveis, como identificadores
    pessoais, contatos e informações financeiras.
-   Proteger armazenamento local e arquivos de configuração.

## 5.13. Módulo 13 --- Integração Git

-   Integrar com o executável Git instalado no sistema operacional.
-   Trabalhar com repositórios locais e serviços como GitHub, GitLab e
    Bitbucket via Git.
-   Versionar scripts SQL, modelos, documentação e migrações.
-   Exibir histórico, diff visual, branches e conflitos.
-   Permitir commit, pull, push e operações usuais conforme
    configuração.
-   Não incorporar um segundo ambiente Git desnecessário.
-   Não misturar sincronização de arquivos da aplicação com
    versionamento Git.

## 5.14. Módulo 14 --- Inteligência artificial

-   Oferecer IA local e IA na nuvem como modalidades independentes.
-   Integrar modelos locais por mecanismos como Ollama ou APIs locais
    compatíveis.
-   Permitir seleção de provedores e modelos de nuvem.
-   Separar fabricante, provedor de acesso, modelo e capacidades.
-   Gerar, explicar, corrigir, formatar e otimizar SQL.
-   Interpretar esquemas e relacionamentos com contexto da conexão.
-   Analisar planos de execução e sugerir melhorias.
-   Auxiliar na conversão de dialetos e migrações.
-   Gerar documentação, dicionários de dados e diagramas.
-   Identificar problemas de qualidade e riscos de segurança.
-   Exigir autorização explícita antes de executar comandos sugeridos.
-   Informar claramente quais metadados, consultas ou dados serão
    enviados a provedores externos.

## 5.15. Módulo 15 --- Documentação e dicionário de dados

-   Documentar bancos, schemas, tabelas, colunas e relacionamentos.
-   Manter glossário de negócio, tags e classificações.
-   Registrar responsáveis e observações sobre dados.
-   Gerar dicionário de dados e documentação automática.
-   Manter histórico de documentação.
-   Exportar em Markdown, HTML, PDF e DOCX.
-   Permitir assistência por IA sujeita às regras de privacidade.

## 5.16. Módulo 16 --- Ferramentas para desenvolvedores

-   Disponibilizar terminal integrado e console.
-   Visualizar logs e arquivos de configuração.
-   Integrar scripts Python, PowerShell e Bash.
-   Disponibilizar interface de linha de comando própria, se aprovada na
    arquitetura.
-   Oferecer APIs internas para automação e testes.
-   Manter módulos internos desacoplados, sem SDK público ou marketplace
    de plugins de terceiros.

# 6. Editor SQL e linguagens de consulta

## 6.1. Requisitos do editor

-   Realce de sintaxe por dialeto e linguagem.
-   Autocomplete contextual de objetos, colunas, aliases, funções e
    relacionamentos.
-   Reconhecimento de aliases e sugestão de JOIN.
-   Diagnóstico sintático e semântico durante a digitação.
-   Inspeções configuráveis e regras de boas práticas.
-   Refatoração e renomeação inteligente.
-   Formatação automática configurável.
-   Snippets, templates e documentação contextual.
-   Navegação entre definição, referências e dependências.
-   Múltiplas abas, cursores, seleção de blocos e arquivos.
-   Execução parcial, por instrução, script ou lote.
-   Execução assíncrona, timeout e cancelamento.
-   Histórico e recuperação de alterações.
-   Visualização de parâmetros, resultados, mensagens e plano de
    execução.
-   Comparação e versionamento de scripts.

## 6.2. SQL e linguagens relacionais

  Linguagem/dialeto   Aplicação
  ------------------- -----------------------------------------------
  SQL ANSI/ISO        Base comum e regras padronizadas.
  T-SQL               Microsoft SQL Server e serviços compatíveis.
  PL/SQL              Oracle Database.
  PL/pgSQL            PostgreSQL e serviços compatíveis.
  MySQL SQL           MySQL e serviços compatíveis.
  MariaDB SQL         MariaDB.
  SQL PL              IBM Db2.
  PSQL                Firebird.
  SPL                 Informix.
  SQL/PSM             SQL procedural quando implementado pelo SGBD.
  DuckDB SQL          DuckDB e consultas analíticas.

GoogleSQL, Redshift SQL e Snowflake SQL ficam fora do escopo em razão da
exclusão dos respectivos serviços.

## 6.3. Linguagens e comandos não relacionais

  -----------------------------------------------------------------------
  Linguagem                           Tecnologia
  ----------------------------------- -----------------------------------
  MongoDB Query Language              MongoDB e compatíveis, com
                                      diferenças documentadas.

  SQL++                               Couchbase.

  CQL                                 Apache Cassandra.

  Redis Commands                      Redis e Valkey.

  DynamoDB expressions/PartiQL        DynamoDB, conforme suporte da API e
                                      SDK.

  APIs HTTP/JSON                      CouchDB e serviços com APIs
                                      próprias.
  -----------------------------------------------------------------------

## 6.4. Arquitetura de linguagem

Recomenda-se um serviço de linguagem SQL extensível por dialeto, com
parser, AST, análise semântica, catálogo de metadados e integração com
Language Server Protocol (LSP) quando isso agregar interoperabilidade. O
parser não deve presumir que um único dialeto atende a todos os bancos.

O componente de edição é o AvaloniaEdit, controle nativo do Avalonia,
sem WebView nem JavaScript, escolhido pelo responsável pelo produto
(ADR-MDA-001). Ele evita a dependência de motor web nativo e do backend
X11 no Linux e mantém os testes de interface headless. Suas lacunas
conhecidas (acessibilidade para leitores de tela, entrada por IME,
múltiplos cursores e documentos muito grandes) são requisitos a cumprir
pelo próprio projeto, não motivo para trocar de componente; a
acessibilidade (RNF-MDA-009) é critério de aceite do editor. Monaco e
CodeMirror 6 em WebView ficam como alternativa de contingência, a ser
reavaliada por novo ADR caso o AvaloniaEdit não atinja os critérios.

# 7. Inteligência artificial

## 7.1. Modalidades

  -----------------------------------------------------------------------
  Modalidade                          Características
  ----------------------------------- -----------------------------------
  IA local                            Modelos executados localmente;
                                      operação offline; controle local
                                      dos dados; dependente de hardware e
                                      modelo.

  IA na nuvem                         Acesso opcional a provedores
                                      externos; seleção de modelos;
                                      dependente de conectividade, custos
                                      e políticas do provedor.
  -----------------------------------------------------------------------

## 7.2. Integrações

A arquitetura deverá permitir integração com Ollama e outros servidores
locais compatíveis, além de provedores cloud selecionáveis. O catálogo
de modelos deverá ser atualizado de forma controlada e distinguir
fabricante, provedor de acesso, modelo, endpoint, modalidades e
capacidades.

## 7.3. Assistentes especializados

  -----------------------------------------------------------------------
  Assistente                          Responsabilidade
  ----------------------------------- -----------------------------------
  SQL Assistant                       Gerar, explicar, corrigir e
                                      refatorar consultas.

  DBA Assistant                       Apoiar tarefas administrativas,
                                      análise de sessões e saúde do
                                      banco.

  Query Advisor                       Analisar consultas e sugerir
                                      otimizações.

  Schema Assistant                    Interpretar estruturas,
                                      dependências e relacionamentos.

  Migration Assistant                 Auxiliar conversão de dialetos e
                                      migrações.

  Documentation Assistant             Gerar documentação e dicionários.

  Security Advisor                    Apontar riscos de privilégios,
                                      exposição e comandos perigosos.

  Data Quality Assistant              Identificar inconsistências e
                                      padrões suspeitos.

  Modeling Assistant                  Sugerir entidades, relacionamentos
                                      e diagramas.
  -----------------------------------------------------------------------

## 7.4. Níveis de autorização

  -----------------------------------------------------------------------
  Nível                   Comportamento           Controle
  ----------------------- ----------------------- -----------------------
  Assistido               IA apenas apresenta     Usuário executa
                          sugestões e scripts.    manualmente.

  Autorizado              IA pode executar        Consentimento explícito
                          operações selecionadas. por ação ou escopo.

  Automação controlada    Fluxos predefinidos     Permissões limitadas,
                          podem ser executados.   auditoria, limites e
                                                  possibilidade de
                                                  interrupção.
  -----------------------------------------------------------------------

## 7.5. Privacidade e segurança da IA

-   IA deverá permanecer desativável.
-   Não enviar dados ao provedor sem informar o usuário.
-   Separar metadados de esquema, texto de consultas e conteúdo de
    registros.
-   Permitir limitar ou bloquear envio de dados reais.
-   Aplicar mascaramento e minimização de contexto.
-   Armazenar chaves em mecanismos seguros do sistema operacional.
-   Não permitir execução autônoma irrestrita.
-   Registrar autorização, modelo utilizado e ações executadas, sem
    gravar segredos.
-   Informar limitações e incertezas das recomendações geradas.

# 8. Interface e experiência do usuário

## 8.1. Áreas de trabalho

  -----------------------------------------------------------------------
  Área                                Conteúdo principal
  ----------------------------------- -----------------------------------
  Home                                Visão geral, conexões recentes,
                                      favoritos e alertas.

  Connections                         Gerenciador de conexões e
                                      ambientes.

  Database Explorer                   Navegação de bancos, schemas,
                                      objetos e dependências.

  SQL Editor                          Editor, execução, resultados e
                                      histórico.

  Data Editor                         Visualização, filtros e manipulação
                                      de registros.

  Data Modeling                       Diagramas e engenharia reversa.

  Data Transfer                       Importação, exportação e
                                      transferência.

  Schema Compare                      Comparação, sincronização e
                                      migrações.

  Monitoring                          Dashboards, métricas e diagnóstico.

  Backup & Restore                    Rotinas e histórico de backup.

  Automation                          Tarefas e agendamentos.

  Git                                 Histórico, diff, branches e
                                      operações Git.

  AI Assistant                        Assistentes e configuração de IA.

  Security                            Credenciais, auditoria e políticas.

  Documentation                       Dicionário de dados e documentação.
  -----------------------------------------------------------------------

## 8.2. Organização visual

-   Layout com explorador lateral, área central de trabalho e painéis
    inferiores/contextuais.
-   Abas independentes para conexões, consultas, diagramas e resultados.
-   Painéis redimensionáveis e layouts personalizáveis.
-   Temas claro e escuro.
-   Command Palette e busca global.
-   Atalhos de teclado configuráveis.
-   Barra de status com conexão, ambiente, transação e estado da IA.
-   Indicadores visuais para produção e conexões críticas.
-   Interface acessível e navegável por teclado.
-   Suporte inicial a Português do Brasil e Inglês, com arquitetura
    preparada para traduções.

# 9. Arquitetura tecnológica

## 9.1. Stack proposta

  ------------------------------------------------------------------------------------
  Camada/necessidade      Tecnologia proposta                  Observação
  ----------------------- ------------------------------------ -----------------------
  Linguagem               C#                                   Linguagem principal.

  Runtime                 .NET 10                              Verificar política de
                                                               suporte e atualização
                                                               do runtime antes do
                                                               lançamento.

  Interface desktop       Avalonia UI 12                       Windows e Linux.

  Tema                    Avalonia Fluent                      Identidade visual
                                                               consistente.

  Padrão de apresentação  MVVM                                 Separação de View e
                                                               lógica de apresentação.

  MVVM Toolkit            CommunityToolkit.Mvvm                Implementação de
                                                               comandos e
                                                               observabilidade.

  Injeção de dependência  Microsoft.Extensions.Hosting         Composição e ciclo de
                                                               vida dos serviços.

  Configuração            Microsoft.Extensions.Configuration   Configuração por
                                                               ambiente e arquivos.

  Logging                 Serilog                              Logs estruturados e
                                                               redaction de segredos.

  Persistência local      SQLite                               Preferências,
                                                               histórico, metadados
                                                               locais e tarefas.

  Acesso a dados local    Dapper ou EF Core                    Escolher por caso de
                                                               uso; evitar abstração
                                                               excessiva.

  Editor                  AvaloniaEdit                         Decisão do ADR-MDA-001;
                                                               contingência: Monaco ou
                                                               CodeMirror 6 em WebView.

  Git                     Executável Git do sistema            Evitar segundo ambiente
                                                               Git embutido.

  Testes                  xUnit                                Testes unitários e
                                                               integração.

  Testes arquiteturais    NetArchTest                          Regras de dependência
                                                               entre camadas.

  Empacotamento           EXE/MSIX, DEB, RPM e AppImage        Validar distribuição e
                                                               dependências.
  ------------------------------------------------------------------------------------

## 9.2. Camadas

  -----------------------------------------------------------------------
  Camada                              Responsabilidades
  ----------------------------------- -----------------------------------
  Presentation                        Views, ViewModels, componentes,
                                      navegação, design system.

  Application                         Casos de uso, comandos, consultas,
                                      orquestração e workflows.

  Core / Domain                       Entidades, contratos, regras de
                                      negócio e capacidades.

  Infrastructure                      Drivers, persistência, sistema
                                      operacional, segurança e
                                      integrações.

  Engines                             Serviços especializados de SQL,
                                      dados, modelagem, migração,
                                      monitoramento, backup, segurança,
                                      automação, Git e IA.

  Connectors                          Implementações específicas por
                                      SGBD, serviço ou família.
  -----------------------------------------------------------------------

## 9.3. Engines internos

  -----------------------------------------------------------------------
  Engine                              Responsabilidade
  ----------------------------------- -----------------------------------
  Connectivity Engine                 Conexões, sessões, autenticação e
                                      ciclo de vida dos conectores.

  Database Engine                     Metadados, objetos e operações de
                                      administração.

  SQL Engine                          Dialetos, parser, AST, análise,
                                      execução e planos.

  Data Engine                         Visualização, edição, importação,
                                      exportação e transferência.

  Modeling Engine                     Modelos, diagramas e engenharia
                                      reversa/direta.

  Migration Engine                    Diff, scripts, histórico e
                                      sincronização.

  Monitoring Engine                   Coleta, métricas, alertas e
                                      diagnóstico.

  Backup Engine                       Orquestração de backup e
                                      restauração.

  Security Engine                     Credenciais, políticas, auditoria e
                                      mascaramento.

  Automation Engine                   Tarefas, agendamentos e execução
                                      controlada.

  Git Engine                          Integração com Git do sistema.

  AI Engine                           Provedores, modelos, contexto e
                                      autorização.
  -----------------------------------------------------------------------

## 9.4. Estrutura sugerida de projetos

``` text
MyDataAdministrator/
├── src/
│   ├── MyDataAdmin.Domain/
│   ├── MyDataAdmin.Core/
│   ├── MyDataAdmin.Application/
│   ├── MyDataAdmin.Infrastructure/
│   ├── MyDataAdmin.Engines/
│   │   ├── Connectivity/
│   │   ├── Database/
│   │   ├── SQL/
│   │   ├── Data/
│   │   ├── Modeling/
│   │   ├── Migration/
│   │   ├── Monitoring/
│   │   ├── Backup/
│   │   ├── Security/
│   │   ├── Automation/
│   │   ├── Git/
│   │   └── AI/
│   ├── MyDataAdmin.Connectors/
│   │   ├── Relational/
│   │   ├── Cloud/
│   │   ├── Document/
│   │   ├── KeyValue/
│   │   └── Embedded/
│   ├── MyDataAdmin.Presentation/
│   └── MyDataAdmin.Desktop/
├── tests/
│   ├── Unit/
│   ├── Integration/
│   ├── Architecture/
│   ├── Connectors/
│   └── UI/
├── docs/
├── scripts/
├── packaging/
└── README.md
```

## 9.5. Isolamento e estabilidade

Conectores que utilizem runtimes, bibliotecas nativas ou componentes de
terceiros com risco elevado poderão ser executados em processos
auxiliares. A decisão deverá ser individual, ponderando estabilidade,
custo de comunicação, consumo de memória, distribuição e segurança. A
aplicação principal deverá tratar falhas de conector sem encerrar todo o
ambiente de trabalho.

# 10. Segurança, privacidade e auditoria

## 10.1. Cofre e armazenamento de segredos

  -----------------------------------------------------------------------
  Sistema                             Integração prevista
  ----------------------------------- -----------------------------------
  Windows 11                          Windows Credential Manager e
                                      mecanismos seguros compatíveis.

  Linux                               Secret Service/libsecret, conforme
                                      disponibilidade do ambiente
                                      desktop.

  Configurações locais                Separar dados não sensíveis de
                                      segredos; criptografar quando
                                      necessário.

  Cloud                               Proteger tokens, chaves,
                                      certificados e credenciais
                                      temporárias.
  -----------------------------------------------------------------------

## 10.2. Controles operacionais

-   Confirmação reforçada para DROP, TRUNCATE, DELETE sem filtro e
    alterações de alto impacto.
-   Identificação visual de conexões de produção.
-   Modo somente leitura por conexão ou sessão.
-   Timeout, limites de resultados e cancelamento de consultas.
-   Controle de transações e indicação de transação aberta.
-   Pré-visualização de DDL e scripts de sincronização.
-   Proteção contra vazamento de segredos em logs, histórico e
    relatórios.
-   Mascaramento de dados sensíveis.
-   Bloqueio por inatividade opcional.
-   Auditoria local de operações e eventos relevantes.

## 10.3. Privacidade

A aplicação deverá operar localmente por padrão. Conexões e dados
permanecerão entre o cliente e os servidores configurados, salvo quando
o usuário optar por serviços externos, como provedores de IA. O produto
deverá explicar a finalidade e o conteúdo de dados transmitidos a
serviços externos.

## 10.4. Licenciamento e cadeia de suprimentos

Apache License 2.0 é a licença proposta para o projeto. Antes de
distribuir cada versão, deverá ser mantido inventário de dependências,
licenças, avisos de copyright, obrigações de redistribuição, componentes
nativos e eventuais restrições de uso. A compatibilidade de cada driver
com a licença do projeto deverá ser verificada individualmente.

# 11. Distribuição, instalação e atualização

  -----------------------------------------------------------------------
  Plataforma              Distribuição planejada  Observações
  ----------------------- ----------------------- -----------------------
  Windows 11              Instalador EXE; MSIX    Assinatura de
                          como opção              executáveis e
                                                  verificação de
                                                  integridade.

  Debian                  DEB                     Validar versões
                                                  suportadas e
                                                  dependências.

  MX Linux                DEB                     Compatibilidade
                                                  conforme base Debian e
                                                  ambiente.

  Ubuntu                  DEB                     Testar versões LTS
                                                  selecionadas.

  Linux Mint              DEB                     Validar dependências e
                                                  integração desktop.

  Pop!\_OS                DEB                     Validar versões
                                                  suportadas.

  Zorin OS                DEB                     Validar versões
                                                  suportadas.

  Fedora                  RPM                     Testar versões
                                                  suportadas.

  Linux geral             AppImage e tarball      Formatos
                          portátil                complementares,
                                                  sujeitos a limitações
                                                  de integração.
  -----------------------------------------------------------------------

## 11.1. Requisitos de distribuição

-   Instalação e desinstalação documentadas.
-   Atualizações opcionais e verificadas.
-   Assinatura de executáveis e artefatos quando viável.
-   Checksums e publicação de notas de versão.
-   Compatibilidade com x86-64 como arquitetura inicial.
-   Testes em máquinas limpas e ambientes sem dependências de
    desenvolvimento.
-   Documentação de dependências nativas e permissões.

# 12. Qualidade, testes e critérios de aceite

## 12.1. Estratégia de testes

  -----------------------------------------------------------------------
  Tipo                                Objetivo
  ----------------------------------- -----------------------------------
  Unitários                           Validar regras de negócio, parsers,
                                      conversões e serviços isolados.

  Integração                          Validar conectores contra
                                      instâncias reais ou ambientes
                                      controlados.

  Arquiteturais                       Impedir dependências indevidas
                                      entre camadas.

  Compatibilidade                     Validar versões de SGBD, drivers e
                                      sistemas operacionais.

  Interface                           Validar fluxos críticos,
                                      acessibilidade e comportamento
                                      visual.

  Desempenho                          Medir consultas, streaming,
                                      importação, exportação e uso de
                                      memória.

  Segurança                           Validar armazenamento de segredos,
                                      logs, permissões e operações
                                      críticas.

  Resiliência                         Validar falhas de rede, timeout,
                                      cancelamento e reinicialização de
                                      conectores.
  -----------------------------------------------------------------------

## 12.2. Critérios mínimos de aceite

-   Cada conector P1 deve possuir testes automatizados de integração.
-   Cada conector deve documentar capacidades, limitações, versões
    testadas e dependências.
-   Operações não suportadas não podem ser apresentadas como
    executáveis.
-   Consultas longas não devem bloquear a interface.
-   Importação e exportação devem usar streaming ou processamento em
    lotes para grandes volumes.
-   Cancelamento deve ser oferecido quando o driver e o SGBD permitirem.
-   Credenciais não podem aparecer em texto puro nos arquivos, logs ou
    relatórios.
-   A IA deve poder ser completamente desativada.
-   Operações destrutivas devem possuir confirmação e contexto visível.
-   Instaladores devem ser validados nas distribuições definidas.
-   Falha de conector não deve derrubar a aplicação principal.
-   Documentação deve indicar claramente os limites de suporte.

## 12.3. Metas quantitativas a definir

As metas de tempo de inicialização, consumo de memória, latência de
interface, throughput de transferência, limites de resultados e
desempenho do autocomplete deverão ser definidas após provas de conceito
e medições em hardware de referência. Não se recomenda estabelecer
números sem benchmark representativo.

# 13. Roadmap de implantação

O roadmap organiza dependências e entregas incrementais. As fases podem
se sobrepor quando a arquitetura e a capacidade da equipe permitirem.
Não representa estimativa de duração.

  -----------------------------------------------------------------------
  Fase                                Escopo
  ----------------------------------- -----------------------------------
  **1 --- Fundação arquitetural**     Estrutura do projeto, interface
                                      desktop, persistência local,
                                      segurança, logging, contratos de
                                      conectividade, gestão de drivers e
                                      manifesto de capacidades.

  **2 --- Conectores prioritários**   SQL Server, PostgreSQL, MySQL,
                                      MariaDB, SQLite e DuckDB.
                                      Explorador de objetos e conexões.

  **3 --- Editor SQL profissional**   Editor, dialetos iniciais,
                                      autocomplete, parser, AST,
                                      inspeções, refatoração, execução,
                                      histórico e planos.

  **4 --- Administração e dados**     Gerenciamento de objetos e
                                      usuários, visualização/edição de
                                      registros, importação, exportação e
                                      transferência.

  **5 --- Modelagem e engenharia de   Diagramas ER, engenharia
  dados**                             reversa/direta, comparação,
                                      sincronização e migrações.

  **6 --- Conectores adicionais**     Oracle, Db2, Firebird, Informix,
                                      MongoDB, Redis, Cassandra,
                                      Couchbase, CouchDB, FerretDB e
                                      Valkey conforme prioridade.

  **7 --- Conectividade cloud**       AWS Aurora, DynamoDB, Google Cloud
                                      SQL, AlloyDB, Azure SQL, Cosmos DB
                                      e SingleStore.

  **8 --- Monitoramento e DBA**       Dashboards, diagnóstico, alertas,
                                      backup, restauração e automação.

  **9 --- Inteligência artificial**   IA local, IA na nuvem, assistentes
                                      SQL e DBA, autorização e controles
                                      de privacidade.

  **10 --- Consolidação e             Testes, hardening de segurança,
  lançamento**                        documentação, traduções,
                                      instaladores, publicação e processo
                                      de releases.
  -----------------------------------------------------------------------

# 14. Riscos, dependências e decisões técnicas pendentes

## 14.1. Riscos principais

  -----------------------------------------------------------------------
  Risco                   Impacto potencial       Mitigação
  ----------------------- ----------------------- -----------------------
  Heterogeneidade dos     Funcionalidades         Manifesto de
  SGBDs                   inconsistentes e alto   capacidades e contratos
                          custo de manutenção.    por conector.

  Drivers com licenças    Restrições de           Inventário de
  distintas               distribuição ou         dependências e revisão
                          obrigações legais.      de licenças.

  Conectores Java ou      Complexidade de         Provas de conceito e
  nativos                 instalação e execução   processos auxiliares
                          multiplataforma.        quando necessário.

  Editor SQL              Lacunas do AvaloniaEdit PoC e testes de leitor
  multiplataforma         (acessibilidade, IME,   de tela, IME e arquivos
                          múltiplos cursores,     grandes; contingência
                          arquivos grandes).      em WebView (ADR-MDA-001).

  Grandes volumes         Consumo excessivo de    Streaming, paginação,
                          memória e travamentos.  lotes e limites
                                                  configuráveis.

  Operações destrutivas   Perda ou alteração      Confirmação, modo
                          indevida de dados.      somente leitura,
                                                  transações e auditoria.

  Serviços cloud          Mudanças de API,        SDK oficial,
                          autenticação e          versionamento e
                          cobrança.               documentação de
                                                  compatibilidade.

  IA e privacidade        Exposição de consultas, Consentimento,
                          metadados ou dados      minimização,
                          sensíveis.              mascaramento e IA
                                                  local.
  -----------------------------------------------------------------------

## 14.2. Decisões técnicas pendentes

  -----------------------------------------------------------------------
  Decisão                             Critérios para resolução
  ----------------------------------- -----------------------------------
  Editor de código                    Resolvida na EFT 1.2: AvaloniaEdit
                                      (ADR-MDA-001). Acessibilidade, IME,
                                      desempenho e manutenção seguem como
                                      critérios de aceite.

  Modelo de execução JDBC             Processo auxiliar, comunicação IPC,
                                      distribuição do runtime e
                                      isolamento.

  Estratégia ODBC                     Dependências por sistema,
                                      arquitetura, instalação e
                                      diagnóstico.

  Biblioteca de diagramas             Interação, exportação, layout
                                      automático, licença e desempenho.

  Parser por dialeto                  Cobertura, licença, manutenção, AST
                                      e integração com inspeções.

  Framework de monitoramento          Coleta local, histórico, alertas,
                                      custo de armazenamento e métricas
                                      por SGBD.

  CLI própria                         Escopo, automação, autenticação e
                                      compatibilidade com a aplicação
                                      desktop.

  Política de versões suportadas      Versões mínimas de SO, SGBDs,
                                      drivers e runtimes.
  -----------------------------------------------------------------------

## 14.3. Estratégia de governança técnica

-   Manter registro de decisões arquiteturais (ADR).
-   Revisar dependências e licenças a cada release.
-   Definir política de versões suportadas por conector.
-   Publicar matriz de compatibilidade.
-   Documentar limitações e recursos ainda não implementados.
-   Evitar prometer paridade integral entre bancos heterogêneos.
-   Priorizar estabilidade, segurança e qualidade sobre quantidade de
    conectores.

# 15. Glossário

  -----------------------------------------------------------------------
  Termo                               Definição
  ----------------------------------- -----------------------------------
  SGBD                                Sistema Gerenciador de Banco de
                                      Dados.

  DBA                                 Database Administrator;
                                      administrador de banco de dados.

  Driver                              Componente de software que permite
                                      comunicação com uma tecnologia de
                                      dados.

  Conector                            Implementação do projeto que
                                      integra um banco ou serviço à
                                      plataforma.

  Manifesto de capacidades            Declaração estruturada das
                                      operações suportadas por um
                                      conector.

  DDL                                 Data Definition Language; comandos
                                      de definição de estruturas.

  DML                                 Data Manipulation Language;
                                      comandos de manipulação de dados.

  AST                                 Abstract Syntax Tree; representação
                                      estrutural do código analisado.

  LSP                                 Language Server Protocol; protocolo
                                      de comunicação entre editor e
                                      serviço de linguagem.

  OLAP                                Online Analytical Processing;
                                      processamento analítico.

  NoSQL                               Família de modelos de dados não
                                      relacionais.

  ER                                  Entity-Relationship; modelo
                                      entidade-relacionamento.

  PITR                                Point-in-Time Recovery; recuperação
                                      para um instante específico.

  Streaming                           Processamento incremental de dados
                                      sem carregar todo o conjunto na
                                      memória.

  SSH Tunnel                          Túnel criptografado para
                                      encaminhamento de conexões.

  TLS                                 Transport Layer Security; protocolo
                                      de segurança para comunicação.
  -----------------------------------------------------------------------

# Anexo A --- Resumo executivo das decisões

  -----------------------------------------------------------------------
  Tema                                Decisão consolidada
  ----------------------------------- -----------------------------------
  Produto                             My Data Administrator ---
                                      plataforma desktop de administração
                                      e desenvolvimento de dados.

  Distribuição                        Gratuito e open source.

  Licença                             Apache 2.0 proposta, sujeita à
                                      revisão de dependências.

  Sistemas operacionais               Windows 11; Debian, MX Linux,
                                      Ubuntu, Linux Mint, Pop!\_OS, Zorin
                                      OS e Fedora.

  Tecnologias prioritárias            SQL Server, PostgreSQL, MySQL,
                                      MariaDB, SQLite e DuckDB.

  DuckDB                              Prioridade elevada para análise de
                                      dados e arquivos CSV, Parquet e
                                      JSON.

  Conectividade                       Drivers oficiais, bibliotecas
                                      maduras, SDKs e projetos open
                                      source.

  Capacidades                         Interface comum; cada conector
                                      declara suporte completo, parcial,
                                      somente leitura ou não suportado.

  Plugins de terceiros                Não haverá ecossistema público,
                                      marketplace ou SDK de plugins.

  IA                                  Local e nuvem, opcionais e com
                                      autorização de execução.

  Git                                 Utilizar Git instalado no sistema
                                      operacional.

  Arquitetura                         C#, .NET 10, Avalonia UI 12, MVVM e
                                      engines internos desacoplados.

  Lançamento                          Implementação incremental em dez
                                      fases.
  -----------------------------------------------------------------------

------------------------------------------------------------------------

**Fim do documento.**

# 17. Governança da especificação e interpretação normativa

## 17.1. Natureza e autoridade do documento

Esta EFT constitui a baseline oficial de requisitos do My Data Administrator. Ela orienta decisões de produto, arquitetura, implementação, testes, documentação e distribuição. A aprovação de alterações deverá seguir o processo de controle de mudanças descrito nesta seção.

A EFT não substitui decisões técnicas detalhadas, ADRs (Architecture Decision Records), especificações de APIs internas, planos de teste, documentação de instalação ou manuais operacionais. Esses artefatos deverão complementar esta baseline e manter rastreabilidade com os requisitos aqui definidos.

## 17.2. Linguagem normativa

Os termos **DEVE**, **NÃO DEVE**, **DEVERÁ**, **RECOMENDA-SE** e **PODE** devem ser interpretados da seguinte forma:

- **DEVE / DEVERÁ:** requisito obrigatório para o escopo ou fase em que estiver classificado.
- **NÃO DEVE:** proibição ou restrição obrigatória.
- **RECOMENDA-SE:** diretriz preferencial, cuja adoção pode ser justificada por ADR.
- **PODE:** capacidade opcional ou dependente de contexto.

Um requisito condicionado a suporte do SGBD, driver, versão, API, permissão ou sistema operacional somente será considerado aplicável quando essas condições forem atendidas e documentadas.

## 17.3. Identificação e rastreabilidade

Os requisitos funcionais recebem identificadores `RF-MDA-NNN`; os não funcionais, `RNF-MDA-NNN`; as regras de negócio, `RN-MDA-NNN`; e os critérios de aceite, `CA-MDA-NNN`.

Cada item implementado deverá estar associado a:
- requisito de origem;
- módulo ou engine responsável;
- conector(es) e versões aplicáveis;
- testes automatizados e/ou evidências de validação;
- documentação relacionada;
- versão do produto em que foi entregue.

## 17.4. Controle de mudanças

Toda alteração de escopo deverá registrar: motivação, requisito afetado, impacto funcional, impacto arquitetural, segurança, compatibilidade, licenciamento, esforço, risco, estratégia de migração e testes necessários.

Mudanças que afetem decisões aprovadas — especialmente tecnologias excluídas, política de plugins, stack principal, segurança de credenciais e prioridades do catálogo — exigem decisão explícita do responsável pelo produto e registro em histórico de versões.

# 18. Requisitos funcionais rastreáveis

Os requisitos desta seção formalizam o comportamento mínimo esperado. A lista não substitui os detalhes funcionais dos 16 módulos descritos nas seções anteriores; ela fornece identificadores estáveis para implementação e testes.

## 18.1. Conexões e sessões

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-001 | O sistema DEVE permitir cadastrar, editar, duplicar, testar, agrupar e excluir conexões. | P1 |
| RF-MDA-002 | O sistema DEVE suportar perfis de ambiente e identificação visual de produção, homologação e desenvolvimento. | P1 |
| RF-MDA-003 | O sistema DEVE permitir configurar autenticação, TLS e parâmetros específicos do conector. | P1 |
| RF-MDA-004 | O sistema DEVE oferecer modo somente leitura por conexão e sessão, quando tecnicamente aplicável. | P1 |
| RF-MDA-005 | O sistema DEVE informar estado, latência, identidade e versão do endpoint quando disponíveis. | P1 |
| RF-MDA-006 | O sistema DEVE permitir múltiplas conexões e sessões independentes, respeitando limites do driver e do servidor. | P1 |
| RF-MDA-007 | A exportação de conexões NÃO DEVE incluir segredos em texto puro. | P1 |
| RF-MDA-008 | O sistema DEVE organizar scripts, modelos e referências a conexões em projetos guardados em pastas do usuário. | P2 |

## 18.2. Exploração e administração

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-010 | O sistema DEVE explorar metadados de bancos, schemas, objetos e estruturas suportadas pelo conector. | P1 |
| RF-MDA-011 | O sistema DEVE apresentar propriedades, dependências e DDL quando disponíveis. | P1 |
| RF-MDA-012 | O sistema DEVE adaptar ações administrativas às capacidades e permissões efetivas. | P1 |
| RF-MDA-013 | O sistema DEVE gerar pré-visualização de scripts para operações estruturais relevantes. | P1 |
| RF-MDA-014 | Operações destrutivas DEVEM exigir confirmação contextual e apresentar o alvo afetado. | P1 |
| RF-MDA-015 | O sistema DEVE distinguir claramente operação não suportada de operação indisponível por permissão ou dependência. | P1 |
| RF-MDA-016 | O sistema DEVE permitir buscar objetos e textos no banco inteiro, com limites e indicação do que não foi pesquisado. | P2 |
| RF-MDA-017 | O sistema DEVE permitir marcar objetos do banco como favoritos e abri-los pela lista. | P2 |

## 18.3. Editor e execução

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-020 | O editor DEVE oferecer realce de sintaxe por dialeto e linguagem suportados. | P1 |
| RF-MDA-021 | O editor DEVE oferecer autocomplete contextual baseado em metadados e contexto de edição. | P1 |
| RF-MDA-022 | O editor DEVE permitir executar seleção, instrução ou script conforme as regras do conector. | P1 |
| RF-MDA-023 | A execução DEVE ocorrer de forma assíncrona, com cancelamento e timeout quando suportados. | P1 |
| RF-MDA-024 | O sistema DEVE apresentar resultados, mensagens, erros e duração de execução. | P1 |
| RF-MDA-025 | O sistema DEVE manter histórico de consultas e permitir recuperar sessões de edição conforme configuração. | P1 |
| RF-MDA-026 | O sistema DEVE oferecer inspeções, formatação e navegação semântica de acordo com a maturidade do dialeto. | P1/P2 |
| RF-MDA-027 | O editor DEVE permitir marcar linhas de um script do projeto e navegar entre elas. | P2 |
| RF-MDA-028 | O sistema DEVE permitir depurar funções e procedures PL/pgSQL do PostgreSQL, com pontos de parada, execução passo a passo e inspeção de variáveis, desfazendo as alterações ao terminar, salvo confirmação explícita do usuário. | P2 |

## 18.4. Dados e transferência

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-030 | O sistema DEVE exibir dados em grade com paginação, ordenação e filtros. | P1 |
| RF-MDA-031 | A edição de dados DEVE respeitar permissões, transações e limitações de identificação de registros. | P1 |
| RF-MDA-032 | O sistema DEVE importar e exportar formatos tabulares e estruturados definidos para cada conector. | P1 |
| RF-MDA-033 | Transferências DEVEM suportar processamento em lotes ou streaming quando tecnicamente possível. | P1 |
| RF-MDA-034 | O sistema DEVE produzir relatório de sucesso, falhas, registros ignorados e avisos de conversão. | P1 |
| RF-MDA-035 | O sistema DEVE permitir configurar limites de memória, paralelismo e tamanho de lote. | P1/P2 |
| RF-MDA-036 | O sistema DEVE gerar dados fictícios para tabelas, com prévia e confirmação antes de gravar. | P2 |
| RF-MDA-037 | O sistema DEVE permitir agrupar, calcular e exibir gráficos sobre resultados, indicando o alcance dos valores. | P2 |
| RF-MDA-038 | O sistema DEVE exibir dados espaciais em mapa; na primeira versão o mapa funciona sem rede. | P3 |

## 18.5. Modelagem, comparação e migração

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-040 | O sistema DEVE permitir engenharia reversa de estruturas suportadas. | P1/P2 |
| RF-MDA-041 | O sistema DEVE gerar modelos e scripts DDL a partir de modelos físicos. | P1/P2 |
| RF-MDA-042 | O sistema DEVE comparar estruturas e apresentar diferenças antes de sincronizar. | P2 |
| RF-MDA-043 | O sistema DEVE manter histórico de migrações executadas pela própria aplicação ou por integração suportada. | P2 |
| RF-MDA-044 | O sistema NÃO DEVE aplicar sincronização destrutiva sem pré-visualização e confirmação explícita. | P1 |
| RF-MDA-045 | O sistema DEVE comparar dados entre tabelas e sincronizar o destino apenas com pré-visualização e confirmação; exclusões são opcionais e vêm desmarcadas. | P2 |

## 18.6. Operação, monitoramento e automação

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-050 | O sistema DEVE oferecer recursos de backup e restauração por integração apropriada ao SGBD. | P2 |
| RF-MDA-051 | O sistema DEVE apresentar métricas e diagnósticos disponibilizados pelo banco ou serviço. | P2 |
| RF-MDA-052 | O sistema DEVE identificar a origem e a granularidade das métricas exibidas. | P2 |
| RF-MDA-053 | O sistema DEVE permitir agendamento local de tarefas autorizadas. | P2 |
| RF-MDA-054 | Tarefas agendadas DEVEM registrar execução, duração, resultado e falhas sem expor segredos. | P2 |

## 18.7. Git, IA e documentação

| ID | Requisito | Prioridade |
|---|---|---|
| RF-MDA-060 | O sistema DEVE integrar-se ao Git instalado no sistema operacional, sem embutir uma distribuição Git paralela. | P2 |
| RF-MDA-061 | O sistema DEVE permitir versionar scripts, modelos e artefatos do projeto. | P2 |
| RF-MDA-066 | O sistema DEVE permitir conectar uma conta do GitHub sem indicar repositório, com a credencial no cofre do sistema. | P2 |
| RF-MDA-067 | O sistema DEVE listar os repositórios da conta e permitir escolher um para clonar ou ligar a um projeto. | P2 |
| RF-MDA-068 | O sistema DEVE permitir criar um repositório na conta. | P2 |
| RF-MDA-069 | O sistema DEVE permitir gerenciar um repositório (nome, descrição, branch padrão, visibilidade, arquivamento e exclusão), sempre com confirmação. | P2 |
| RF-MDA-062 | Recursos de IA DEVEM ser opcionais e exigir configuração e autorização do usuário. | P2 |
| RF-MDA-063 | Antes de enviar contexto a um provedor remoto, o sistema DEVE informar a natureza dos dados compartilhados. | P1 |
| RF-MDA-064 | A IA NÃO DEVE executar comandos no banco sem revisão e autorização explícitas do usuário. | P1 |
| RF-MDA-065 | O sistema DEVE permitir gerar documentação de objetos e dicionários de dados quando os metadados forem acessíveis. | P2 |

# 19. Requisitos não funcionais

Os requisitos não funcionais estabelecem atributos de qualidade. Metas quantitativas finais deverão ser confirmadas por provas de conceito e registradas em plano de desempenho por versão.

| ID | Atributo | Requisito |
|---|---|---|
| RNF-MDA-001 | Portabilidade | A aplicação DEVE manter uma base de código comum para Windows 11 e as distribuições Linux definidas. |
| RNF-MDA-002 | Modularidade | Núcleo, engines, conectores e interface DEVEM possuir limites de responsabilidade explícitos. |
| RNF-MDA-003 | Segurança | Segredos NÃO DEVEM ser armazenados em texto puro em arquivos de configuração, logs ou banco local. |
| RNF-MDA-004 | Privacidade | A aplicação NÃO DEVE transmitir consultas, metadados ou dados do usuário sem ação/configuração autorizada, exceto tráfego indispensável à conexão solicitada. |
| RNF-MDA-005 | Resiliência | Falhas de um conector ou sessão NÃO DEVEM encerrar indevidamente o processo principal. |
| RNF-MDA-006 | Desempenho | Operações de I/O, consulta, importação e exportação DEVEM ser assíncronas e evitar bloqueio da interface. |
| RNF-MDA-007 | Escalabilidade local | Grandes conjuntos de dados DEVEM ser processados com paginação, streaming ou lotes, evitando carregamento integral desnecessário em memória. |
| RNF-MDA-008 | Observabilidade | A aplicação DEVE produzir logs estruturados, níveis configuráveis e correlação por operação. |
| RNF-MDA-009 | Acessibilidade | A interface DEVE oferecer navegação por teclado, foco visível, contraste adequado e semântica acessível. |
| RNF-MDA-010 | Usabilidade | Ações de alto risco DEVEM apresentar contexto, alvo, impacto e confirmação antes da execução. |
| RNF-MDA-011 | Manutenibilidade | Código e contratos DEVEM possuir documentação técnica, testes e análise estática adequados. |
| RNF-MDA-012 | Compatibilidade | Dependências e drivers DEVEM ter matriz de versões, arquitetura e sistemas operacionais suportados. |
| RNF-MDA-013 | Atualização | Atualizações DEVEM preservar configurações e dados locais, com migração versionada e estratégia de recuperação. |
| RNF-MDA-014 | Licenciamento | Dependências distribuídas DEVEM passar por revisão de licença, atribuições e obrigações de redistribuição. |
| RNF-MDA-015 | Internacionalização | A interface DEVE ser preparada para localização, adotando Português do Brasil como idioma inicial. |

## 19.1. Metas de desempenho a validar

As metas abaixo são objetivos de engenharia, não garantias universais para qualquer máquina, driver ou servidor:

- Inicialização a frio: objetivo de até 5 segundos em ambiente de referência, sem contar carregamento de dependências externas.
- Resposta da interface: ações locais comuns devem manter feedback visual imediato; trabalho de rede não deve bloquear a thread de UI.
- Autocomplete: objetivo de resposta local inferior a 300 ms em esquemas de referência previamente definidos.
- Paginação: a grade deve buscar apenas a página necessária, sem exigir leitura integral da tabela.
- Cancelamento: operações canceláveis devem interromper a execução no menor tempo permitido pelo driver e pelo servidor.
- Memória: importações e exportações de grande volume devem utilizar streaming ou lotes configuráveis, com limites documentados.

Os testes deverão registrar hardware, sistema operacional, versão do driver, volume de dados, configuração do servidor e método de medição.

# 20. Regras de negócio e segurança operacional

| ID | Regra |
|---|---|
| RN-MDA-001 | Toda conexão deve possuir identidade de ambiente e indicação visual de risco configurável. |
| RN-MDA-002 | Conexões marcadas como produção devem adotar confirmação reforçada para operações destrutivas. |
| RN-MDA-003 | O modo somente leitura deve bloquear operações de escrita na camada da aplicação; quando possível, recomenda-se também credencial de banco com privilégio somente leitura. |
| RN-MDA-004 | A aplicação deve distinguir erro de sintaxe, erro de autorização, indisponibilidade de rede e falha do servidor. |
| RN-MDA-005 | O manifesto de capacidades do conector é a fonte de verdade para habilitar operações na interface. |
| RN-MDA-006 | Uma capacidade declarada como parcial deve informar limitações e condições. |
| RN-MDA-007 | A IA pode propor consultas e scripts, mas o usuário é responsável por revisar e autorizar sua execução. |
| RN-MDA-008 | Dados e metadados enviados a serviços externos devem obedecer à política de privacidade e à configuração explícita. |
| RN-MDA-009 | Operações em lote devem oferecer estimativa, prévia ou resumo de impacto quando viável. |
| RN-MDA-010 | Nenhuma operação deve presumir rollback se o SGBD não oferecer transação ou mecanismo equivalente para aquela operação. |
| RN-MDA-011 | A exportação de configurações deve excluir segredos por padrão. |
| RN-MDA-012 | A aplicação não deve prometer compatibilidade funcional uniforme entre tecnologias distintas. |

## 20.1. Modelo de confirmação de operações

Operações deverão ser classificadas por risco:

- **Baixo:** leitura de metadados e consultas sem efeito colateral conhecido.
- **Moderado:** alterações reversíveis ou limitadas, como edição de registros com transação disponível.
- **Alto:** exclusão, alteração estrutural, permissões, truncamento, restauração, migração ou execução em ambiente produtivo.
- **Crítico:** ações com potencial de indisponibilidade ampla, perda de dados ou alteração de segurança em escala.

A classificação deverá considerar o comando, o alvo, o ambiente, o volume estimado e as capacidades do SGBD. Para risco alto ou crítico, a aplicação deverá exibir confirmação explícita e resumo do impacto. A confirmação da interface não substitui as permissões e controles do servidor.

# 21. Arquitetura de referência e contratos internos

## 21.1. Stack tecnológica aprovada como baseline

| Componente | Tecnologia de referência | Diretriz |
|---|---|---|
| Linguagem | C# | Linguagem principal do produto. |
| Runtime | .NET 10 | Base de execução da aplicação. |
| UI desktop | Avalonia UI 12 | Interface multiplataforma com Fluent Theme. |
| Padrão de apresentação | MVVM | Separação entre estado, apresentação e lógica de aplicação. |
| MVVM Toolkit | CommunityToolkit.Mvvm | Implementação de comandos, propriedades e notificações. |
| Host e DI | Microsoft.Extensions.Hosting | Composição, ciclo de vida e injeção de dependências. |
| Persistência local | SQLite | Configurações, histórico e metadados locais não secretos. |
| Logging | Serilog | Logs estruturados e sinks controlados. |
| Testes | xUnit | Testes unitários e de integração. |
| Testes arquiteturais | NetArchTest | Verificação de dependências e limites entre camadas. |
| Editor de código | AvaloniaEdit | Decisão do responsável pelo produto (ADR-MDA-001); lacunas de acessibilidade, IME e múltiplos cursores a cargo do projeto. |
| Controle de versão | Git do sistema operacional | Não distribuir ambiente Git paralelo. |

A versão exata de cada pacote, política de atualização e compatibilidade deverá ser registrada em inventário de dependências e arquivo de lock. A menção a uma tecnologia nesta EFT não autoriza ignorar requisitos de licença, segurança ou compatibilidade.

## 21.2. Camadas lógicas

- **Domain:** entidades, objetos de valor, regras centrais e contratos sem dependência de infraestrutura.
- **Application:** casos de uso, orquestração, validação, autorização e coordenação de operações.
- **Core:** abstrações transversais, resultados, erros, eventos, capacidades e contratos comuns.
- **Infrastructure:** persistência local, logging, sistema operacional, rede, criptografia e integração com bibliotecas.
- **Connectors:** implementações específicas para bancos, serviços e formatos.
- **Engines:** funcionalidades especializadas, independentes da tecnologia de UI.
- **Presentation:** ViewModels, navegação, estado de interface e componentes visuais.
- **Desktop:** composição do host, inicialização, integração com sistema operacional e empacotamento.
- **Tests:** testes unitários, integração, contrato, arquitetura, compatibilidade e desempenho.

## 21.3. Engines internos

1. Connectivity Engine
2. Database Engine
3. SQL Engine
4. Data Engine
5. Import/Export Engine
6. Modeling Engine
7. Migration Engine
8. Monitoring Engine
9. Backup Engine
10. Security Engine
11. Automation Engine
12. Git Engine
13. AI Engine
14. Documentation Engine

Cada engine deverá expor contratos de aplicação estáveis e não depender diretamente de componentes visuais. A comunicação entre engines deverá ocorrer por interfaces, mensagens ou casos de uso definidos, evitando referências circulares.

## 21.4. Contrato mínimo de conector

Todo conector deverá fornecer:

- Identificador único e nome de exibição.
- Família e modelo de dados.
- Versões de servidor e drivers compatíveis.
- Plataformas suportadas.
- Métodos de autenticação.
- Provedor de conexão e ciclo de vida.
- Descoberta de metadados.
- Execução de consultas/comandos, se aplicável.
- Mapeamento de tipos e conversões.
- Tratamento de erros para categorias comuns.
- Recursos de cancelamento e timeout, quando disponíveis.
- Manifesto de capacidades.
- Requisitos de permissões.
- Dependências nativas e instruções de instalação.
- Licenças e avisos de redistribuição.
- Testes de contrato e matriz de compatibilidade.

## 21.5. Manifesto de capacidades

O manifesto deverá descrever capacidades por operação, e não apenas por produto. Exemplo conceitual:

| Domínio | Capacidade | Estado | Condição |
|---|---|---|---|
| Metadados | Listar schemas | Completo | Permissão de catálogo |
| Dados | Editar registros | Parcial | Exige chave identificadora |
| Administração | Gerenciar usuários | Indisponível | Conta sem privilégio administrativo |
| Backup | Backup nativo | Não suportado | Usar ferramenta externa oficial |
| Consulta | Cancelamento | Parcial | Depende do driver |

Estados permitidos: **Completo**, **Parcial**, **Somente leitura**, **Não suportado** e **Indisponível**. O manifesto deverá poder variar por versão, modalidade do serviço, driver e contexto de autenticação.

## 21.6. Isolamento e falhas

Falhas de driver, operação de rede ou serviço externo devem ser convertidas em resultados e exceções tipadas na fronteira do conector. Conectores que exijam bibliotecas nativas instáveis ou incompatíveis poderão ser isolados em processo auxiliar, mediante justificativa técnica e avaliação de segurança.

# 22. Modelo de dados local e persistência

A persistência local deverá manter somente informações necessárias à experiência desktop e à operação offline.

Entidades locais previstas:
- ConnectionProfile: dados não secretos de conexão.
- SecretReference: referência ao segredo armazenado no cofre do sistema operacional.
- EnvironmentProfile: classificação e alertas de ambiente.
- QueryDocument: scripts e metadados de edição.
- QueryHistory: histórico configurável.
- Workspace: abas, painéis e preferências de trabalho.
- FavoriteObject: objetos favoritos.
- TaskDefinition e TaskExecution: tarefas locais e histórico de execução.
- MigrationRecord: histórico de migrações gerenciadas pela aplicação.
- ProviderConfiguration: configurações não secretas de provedores de IA.
- LocalAuditEvent: eventos locais de auditoria, com retenção configurável.
- SchemaSnapshot: snapshots de metadados, quando habilitados.

O SQLite local não deverá ser tratado como cofre de senhas. Segredos devem ser armazenados em Credential Manager no Windows e em Secret Service/libsecret ou mecanismo equivalente no Linux. Caso o mecanismo seguro não esteja disponível, a aplicação deverá informar a limitação e não degradar silenciosamente para texto puro.

# 23. Segurança, privacidade e proteção de dados — requisitos complementares

## 23.1. Segredos e credenciais

- Senhas, tokens, chaves de API e segredos de conexão DEVEM permanecer fora de logs e arquivos de configuração em texto puro.
- A aplicação DEVE usar mecanismos seguros nativos do sistema operacional.
- Segredos em memória devem ter escopo e tempo de vida reduzidos sempre que possível.
- A interface deve permitir remover ou substituir credenciais armazenadas.
- Exportações e backups locais de configuração devem excluir segredos por padrão.

## 23.2. Conexões e transporte

- TLS deve ser habilitado quando suportado pelo serviço e configurável conforme política.
- A validação de certificados deve permanecer ativa por padrão.
- Desabilitar validação de certificado deve exigir ação explícita e aviso de risco.
- Túneis SSH e proxies devem ser implementados com bibliotecas maduras.
- A aplicação deve evitar registrar strings de conexão completas quando contiverem segredos.

## 23.3. IA e dados enviados

- O usuário deve escolher provedor, modelo e modalidade de uso.
- A aplicação deve exibir quais elementos podem ser enviados: prompt, SQL, metadados, esquema, amostras ou resultados.
- O envio de linhas reais de dados deve ser desabilitado por padrão.
- Deve existir opção para mascarar ou excluir valores sensíveis.
- A IA não terá acesso implícito às conexões abertas; o contexto será concedido por ação delimitada.
- A execução de SQL sugerido por IA dependerá de revisão e confirmação do usuário.

## 23.4. Auditoria

Eventos de auditoria deverão registrar, quando aplicável: data/hora, usuário local, conexão lógica, ambiente, operação, alvo, resultado, duração e identificador de correlação. Senhas, tokens, parâmetros sensíveis e conteúdo integral de dados não devem ser registrados por padrão.

# 24. Estratégia de testes e critérios de aceite

## 24.1. Níveis de teste

- **Unitários:** regras de domínio, validações, conversões, classificação de riscos e casos de uso.
- **Contrato:** comportamento mínimo comum de cada conector.
- **Integração:** conexão real com versões de referência dos bancos e serviços.
- **Interface:** navegação, comandos, acessibilidade e estados de erro.
- **Arquitetura:** dependências permitidas, ausência de ciclos e isolamento de camadas.
- **Segurança:** armazenamento de segredos, logs, validação TLS, permissões e operações de risco.
- **Desempenho:** inicialização, autocomplete, paginação, importação, exportação e consultas.
- **Compatibilidade:** Windows 11 e distribuições Linux oficialmente declaradas.
- **Empacotamento:** instalação, atualização, remoção e preservação de dados locais.

## 24.2. Critérios gerais de aceite

| ID | Critério |
|---|---|
| CA-MDA-001 | Uma conexão válida pode ser criada, testada, salva e reaberta sem expor credenciais. |
| CA-MDA-002 | Uma conexão inválida apresenta erro acionável sem encerrar a aplicação. |
| CA-MDA-003 | O explorador apresenta somente objetos acessíveis à identidade conectada. |
| CA-MDA-004 | O editor executa consultas assíncronas e apresenta resultado, erro e duração. |
| CA-MDA-005 | O cancelamento é disponibilizado quando o driver/servidor permitir e seu estado é informado. |
| CA-MDA-006 | O modo somente leitura bloqueia ações de escrita na interface e na camada de aplicação. |
| CA-MDA-007 | Operações destrutivas apresentam alvo e confirmação antes da execução. |
| CA-MDA-008 | A importação/exportação informa mapeamentos, conversões e registros com falha. |
| CA-MDA-009 | O manifesto de capacidades controla a disponibilidade das ações por conector. |
| CA-MDA-010 | Logs e diagnósticos não contêm segredos em texto puro. |
| CA-MDA-011 | A aplicação pode ser instalada e removida nos sistemas oficialmente suportados. |
| CA-MDA-012 | Testes arquiteturais validam os limites de dependência definidos. |
| CA-MDA-013 | A funcionalidade DuckDB permite consultar arquivos CSV, Parquet e JSON no escopo aprovado. |
| CA-MDA-014 | Recursos de IA não executam comandos sem autorização explícita. |
| CA-MDA-015 | Uma falha de conector não encerra indevidamente outras sessões ou a aplicação principal. |
| CA-MDA-016 | Abrir, clonar ou consultar um repositório não executa programa indicado pelo conteúdo dele. |
| CA-MDA-017 | Nenhum arquivo que o aplicativo cria no projeto contém servidor, usuário, senha ou token. |
| CA-MDA-018 | O token de uma conta de serviço Git não aparece em log, erro, argumento de processo nem no banco local. |
| CA-MDA-019 | Tornar público e excluir um repositório exigem confirmação explícita, e nenhuma alteração no serviço é repetida automaticamente. |
| CA-MDA-020 | Depurar uma função PL/pgSQL, parar numa linha, avançar, ler uma variável e encerrar sem deixar alterações no banco. |

## 24.3. Critério de conclusão de um conector

Um conector somente poderá ser declarado **estável** quando:
1. possuir matriz documentada de versões e plataformas;
2. passar nos testes de contrato aplicáveis;
3. passar nos testes de integração das operações declaradas;
4. documentar capacidades parciais e ausentes;
5. possuir tratamento de erros e cancelamento conforme suporte;
6. passar por revisão de segurança e licenciamento;
7. possuir instruções de instalação e configuração;
8. ter evidência de validação em Windows e Linux, quando declarado multiplataforma.

# 25. Roadmap e condições de saída por fase

O roadmap de dez fases já aprovado permanece válido. Os critérios abaixo complementam a descrição de cada fase e determinam evidências mínimas para considerar uma fase concluída.

| Fase | Escopo | Condição de saída |
|---|---|---|
| 1 | Fundação arquitetural | Solução compilável, camadas definidas, DI, logging, persistência local, testes e pipeline de build. |
| 2 | Conectores prioritários | SQL Server, PostgreSQL, MySQL, MariaDB, SQLite e DuckDB com conexão, metadados e operações declaradas testadas. |
| 3 | Editor SQL profissional | Editor, dialetos prioritários, execução assíncrona, resultados, histórico e autocomplete inicial. |
| 4 | Administração e dados | Explorador, grade de dados, operações CRUD e administração básica com proteções. |
| 5 | Modelagem e engenharia de dados | Engenharia reversa, diagramas, DDL, comparação inicial e transferência. |
| 6 | Conectores adicionais | Conectores P2/P3 priorizados por avaliação e com testes de contrato. |
| 7 | Conectividade cloud | Autenticação e operações de serviços gerenciados, com capacidades e limites documentados. |
| 8 | Monitoramento e DBA | Métricas, sessões, locks, diagnósticos e backup/restauração conforme suporte. |
| 9 | Inteligência artificial | Provedores configuráveis, contexto consentido, proteção de dados e revisão humana. |
| 10 | Consolidação e lançamento | Compatibilidade, segurança, acessibilidade, documentação, instaladores e processo de releases. |

Nenhuma fase será considerada concluída apenas por existência de interface visual. A conclusão exige implementação funcional, testes, documentação e evidência de aceite.

# 26. Matriz de riscos e respostas

| Risco | Impacto | Resposta prevista |
|---|---|---|
| Heterogeneidade entre SGBDs | Alto | Contratos comuns, manifesto de capacidades e interfaces específicas por família. |
| Mudanças em drivers e APIs | Alto | Matriz de compatibilidade, testes automatizados e atualização controlada. |
| Crescimento excessivo do escopo | Alto | Roadmap por fases, prioridades e controle formal de mudanças. |
| Operações destrutivas acidentais | Crítico | Modo somente leitura, identificação de ambiente, prévia e confirmação reforçada. |
| Vazamento de credenciais | Crítico | Cofre nativo do SO, exclusão de segredos dos logs e revisão de segurança. |
| Desempenho em grandes volumes | Alto | Streaming, paginação, lotes, limites de memória e testes de carga. |
| Complexidade de UI multiplataforma | Médio/alto | PoCs de componentes críticos e validação contínua em Windows/Linux. |
| Dependências com licenças incompatíveis | Alto | Inventário de SBOM, revisão de licenças e política de redistribuição. |
| IA enviar dados indevidos | Alto | Consentimento granular, minimização, mascaramento e revisão humana. |
| Diferenças de serviços cloud | Alto | Conectores específicos e documentação das limitações por serviço. |
| Falhas em bibliotecas nativas | Alto | Isolamento de processo quando justificado e testes de estabilidade. |

# 27. Decisões técnicas pendentes e ADRs obrigatórios

As decisões abaixo não alteram a baseline funcional, mas precisam ser resolvidas antes ou durante as fases correspondentes:

1. Editor de código: AvaloniaEdit adotado (EFT 1.2). Pendentes de validação no ADR-MDA-001: AutomationPeer e leitores de tela, IME, múltiplos cursores e desempenho com arquivos grandes.
2. Estratégia de integração com componentes web dentro da aplicação Avalonia: só necessária se o ADR-MDA-001 for revisto para a contingência em WebView.
3. Modelo de distribuição dos drivers: dependência empacotada, download sob demanda ou instalação assistida, considerando licença e tamanho.
4. Processo de atualização automática e assinatura dos instaladores.
5. Política de retenção e limpeza de histórico, auditoria e snapshots.
6. Framework e formato dos diagramas de modelagem.
7. Integração com ferramentas externas de backup, migração e profiling.
8. Modelo de isolamento de conectores que utilizem bibliotecas nativas ou SDKs incompatíveis.
9. Política de telemetria: desabilitada por padrão, com coleta mínima e consentimento explícito, caso venha a ser implementada.
10. Matriz exata de versões mínimas dos SGBDs e drivers suportados.

Cada decisão deverá ser documentada em ADR com contexto, alternativas, decisão, consequências, riscos e data.

# 28. Política de releases e compatibilidade

- O versionamento do produto deverá seguir SemVer: `MAJOR.MINOR.PATCH`, com política explícita para pré-lançamentos.
- Mudanças incompatíveis em contratos internos exigem atualização de versão e plano de migração.
- Conectores deverão declarar versão própria e faixa de compatibilidade.
- A aplicação deverá validar compatibilidade entre versão do conector, driver e runtime.
- Releases deverão incluir notas de versão, correções de segurança, dependências relevantes e limitações conhecidas.
- Builds distribuídos deverão permitir verificar integridade e autenticidade por assinatura ou checksum publicado.
- A atualização não deverá sobrescrever arquivos do usuário nem remover configurações sem consentimento.

# 29. Documentação obrigatória do projeto

O repositório deverá manter, no mínimo:

- README com visão geral, requisitos e instalação.
- Guia de contribuição.
- Código de conduta.
- Licença e avisos de terceiros.
- Política de segurança e canal de reporte de vulnerabilidades.
- Arquitetura e diagramas de contexto, contêineres e componentes.
- ADRs.
- Catálogo de conectores e matriz de capacidades.
- Guia de instalação por sistema operacional.
- Manual de usuário.
- Guia de desenvolvimento e testes.
- Notas de versão.
- SBOM e inventário de dependências para releases.

# 30. Aprovação e baseline

Esta versão 1.2 mantém a baseline da 1.1, com a troca do editor de código registrada no histórico de versões. A versão 1.1 formalizou a especificação consolidada como baseline oficial do produto para orientar a implementação. A aprovação desta EFT estabelece o escopo e as diretrizes aqui descritos como referência; não significa que funcionalidades ainda não implementadas estejam disponíveis no produto.

Alterações futuras deverão ser registradas no histórico de versões, preservando a rastreabilidade entre requisito, implementação, teste e release.

---

## Anexo B — Convenção de identificadores

| Prefixo | Significado | Exemplo |
|---|---|---|
| RF-MDA | Requisito funcional | RF-MDA-020 |
| RNF-MDA | Requisito não funcional | RNF-MDA-003 |
| RN-MDA | Regra de negócio | RN-MDA-005 |
| CA-MDA | Critério de aceite | CA-MDA-010 |
| ADR-MDA | Decisão de arquitetura | ADR-MDA-001 |

## Anexo C — Declaração de escopo

O My Data Administrator será uma aplicação desktop gratuita e open source, com conectores oficiais mantidos pelo projeto, destinada à administração e ao desenvolvimento de dados em múltiplas tecnologias. O produto adotará uma experiência unificada sem presumir equivalência funcional entre bancos distintos. Segurança, transparência de capacidades, integridade dos dados, controle do usuário e modularidade serão princípios obrigatórios de implementação.

**Fim da Especificação Funcional e Técnica — versão 1.3.**
