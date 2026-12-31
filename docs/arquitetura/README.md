# Diagramas de arquitetura

Resumo visual da [EAS](../EAS/My_Data_Administrator_EAS_v1.0.md). Em caso de diferença, valem a EFT, a EAS, o DADS e os ADRs.

## Contexto

```mermaid
flowchart LR
  U[Pessoa usuária] --> A[My Data Administrator]
  A --> B[(Bancos de dados)]
  A --> C[Cofre de senhas do sistema]
  A -.opcional.-> I[Provedor de IA]
  A -.opcional.-> G[Git e GitHub]
  A -.opcional.-> R[Página de versões]
```

## Processos

```mermaid
flowchart LR
  subgraph Aplicativo
    D[MyDataAdministrator] --> L[(Banco local cifrado)]
    D -->|pipe nomeado com token| H[ConnectorHost: Db2 e ODBC]
  end
  D --> S[(Servidores)]
  H --> S
```

## Camadas

```mermaid
flowchart TB
  Desktop --> Presentation --> Application
  Application --> Domain --> BuildingBlocks
  Infrastructure --> Application
  Engines --> Application
  Connectors --> Application
  Desktop --> Infrastructure
  Desktop --> Engines
  Desktop --> Connectors
```

O `Desktop` é o único ponto de composição. As regras de dependência são conferidas por testes em `tests/Architecture`.
