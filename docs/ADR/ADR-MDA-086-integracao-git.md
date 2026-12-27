# ADR-MDA-086 — Integração com o Git do sistema

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026) |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-060, RF-MDA-061; EFT §5.13; EAS §16 (POC-08); DADS §17 |
| Substitui | Amplia a interface `IGitClient` do DADS §17 |

## Contexto

A EFT exige o Git instalado no sistema, sem distribuição paralela. Faltam decidir o alcance da primeira versão, a forma de chamar o programa, a autenticação e a divisão entre camadas. O `ExternalToolRunner` (ADR-MDA-059) já resolve boa parte da execução de processos.

## Opções consideradas

1. **Executável do sistema, sem shell.** Usa a configuração, as credenciais e as correções de segurança do usuário. Exige ler saídas de texto e lidar com versões diferentes.
2. **LibGit2Sharp.** API pronta, mas é outra implementação do Git, com biblioteca nativa a atualizar, suporte incompleto a SSH e helpers (não verificado) e em conflito com o RF-MDA-060.
3. **Abrir uma ferramenta externa.** Não atende à EFT §5.13.

## Decisão

Opção 1.

- **Porta** `IGitClient` em `Application.Abstractions/Git`; implementação em `Infrastructure/Git`; política e confirmação em `Application/Git`. A tela envia o id do projeto, nunca um caminho.
- **Execução** por `BoundedProcess` (`Infrastructure/Processes`), extraído do `ExternalToolRunner`, que passa a usá-lo: caminho completo, `ArgumentList`, saída limitada, cancelamento que encerra a árvore de processos. O programa vem da pasta indicada nas Preferências ou das pastas absolutas do `PATH`; no Windows só `.exe`.
- **Leitura** só por formatos estáveis (`--porcelain=v2 -z`, `--format`), com `LC_ALL=C`. A classificação de erros usa o código de saída e poucos trechos conhecidos; o que não for reconhecido aparece como o Git escreveu, sem segredos.
- **Alcance da v1:** iniciar, clonar, situação, diff unificado, stage por arquivo, commit, histórico, restaurar versão, criar, trocar, mesclar e excluir branch local, buscar, receber, enviar e resolver conflitos por arquivo ou no texto.
- **Receber** é `fetch` seguido de avanço direto; se não for possível, a mesclagem é oferecida com confirmação. O aplicativo nunca faz rebase.
- **Fora:** reescrita de histórico, envio forçado, submódulos, operações automáticas e APIs dos serviços de hospedagem.
- **Autenticação** é do Git: Credential Manager, helper ou agente SSH. O aplicativo não pede nem guarda credencial.
- **Uma operação por repositório de cada vez.** O que altera a árvore é recusado enquanto houver aba do projeto não salva; as demais abas são recarregadas depois.
- **Sem Git instalado**, projetos, favoritos e marcadores funcionam.

## Consequências

- Nenhum pacote novo. O comportamento depende da versão instalada: a PoC-08 fixa a mínima.
- Chave SSH com senha exige o agente, e servidor SSH novo exige uma primeira conexão pelo terminal.
- Operações iniciadas fora (rebase, cherry-pick) são mostradas, sem ações.
- O `ExternalToolRunner` muda por dentro: os testes de backup precisam continuar passando.

## Validação

PoC-08 (Sprint 91): situação, diff, commit e processo seguro no Windows e no Linux, com a versão mais antiga suportada e a atual. Testes de integração com o Git real e remoto local. HTTPS e SSH com serviços reais no aceite manual.
