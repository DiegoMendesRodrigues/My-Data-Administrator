# ADR-MDA-004 — Isolamento de conectores nativos

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 2026-12-21; a PoC da seção Validação foi executada e a aprovação ficou **definitiva** (sem condição) em 2026-12-21 |
| Data | 2026-12-21 |
| Requisitos | EFT §9.5 e §21.6, RNF de estabilidade e segurança; EAS §27 |
| Substitui | — |

## Contexto

A EFT §9.5 permite executar conectores com runtimes, bibliotecas nativas ou componentes de terceiros de risco elevado em **processos auxiliares**, por decisão individual que pese estabilidade, custo de comunicação, memória, distribuição e segurança; a §21.6 exige "justificativa técnica e avaliação de segurança". A aplicação principal não pode encerrar todo o ambiente de trabalho por falha de um conector. A EAS §27 deixa em aberto a "necessidade de processo auxiliar para conectores específicos". Este ADR, junto com o ADR-MDA-002 (aprovado), libera ou não a Sprint 42 (Db2 e Informix).

Situação atual:

- Todo conector roda **no processo do aplicativo**. Só o DuckDB carrega uma biblioteca nativa, aceita no processo pelo ADR-MDA-013 (motor embutido, código aberto, sem acesso à rede).
- Pelo ADR-MDA-002, componentes nativos proprietários (Db2 `clidriver`, SDK do Informix) **não são redistribuídos**: o usuário os instala e o perfil guarda só o caminho.
- Uma falha grave de uma biblioteca nativa (violação de acesso, corrupção de memória, deadlock) **não é capturável** em .NET e derruba o processo inteiro, com abas, rascunhos não salvos e outras sessões.
- Regras que valem para qualquer solução (CLAUDE.md): segredo só no cofre (`SecretLease`) e nunca em texto claro, log ou linha de comando; log sem texto SQL; Security Engine, confirmação e auditoria antes de qualquer comando destrutivo; a IA nunca recebe objetos de conexão.

## Opções consideradas

1. **Tudo no processo (situação atual).** Prós: simples, sem IPC, streaming direto. Contras: um defeito do driver nativo derruba o aplicativo; um componente carregado de um caminho informado pelo usuário roda com todos os privilégios e acesso à memória do aplicativo, inclusive aos segredos.
2. **Processo auxiliar .NET do próprio produto, só para conectores nativos proprietários.** Um executável pequeno (`MyDataAdministrator.ConnectorHost`) hospeda o conector isolado; o aplicativo fala com ele por IPC local. Prós: a queda vira erro tipado e a sessão se encerra sem derrubar o aplicativo; o código de terceiros fica fora da memória que guarda os segredos de outras conexões; reaproveita o mesmo contrato de conector. Contras: segundo executável no instalador e na assinatura, latência e memória extras, streaming e cancelamento entre processos.
3. **Processo auxiliar em outra tecnologia (JDBC ou ODBC).** A EFT §21 lista o modelo JDBC como decisão aberta. Prós: abre mais bancos. Contras: runtime Java para distribuir, outro modelo de falhas e de segurança; fora do escopo atual.
4. **Isolar todos os conectores.** Prós: uniformidade. Contras: custo de IPC e de memória em conectores sem risco (Npgsql, MongoDB, etc.), contra a decisão "individual" da EFT.

## Decisão

**Opção 2** (aprovada), aplicada conector a conector:

1. **Critério de gatilho.** Isola-se um conector que carrega **biblioteca nativa de terceiros que o projeto não controla** (hoje: Db2 e Informix). Ficam no processo: drivers gerenciados e SDKs de nuvem (falha vira exceção tratável) e o DuckDB (exceção já aprovada no ADR-MDA-013). Reavalia-se o DuckDB se houver crash reproduzido em produção.
2. **Modelo.** Um host auxiliar por **sessão** aberta de conector isolado, iniciado ao abrir a sessão e encerrado ao fechá-la (ou se o aplicativo morrer). Executável publicado junto do aplicativo, sem shell, com caminho fixo ao lado do executável principal.
3. **IPC.** Pipe nomeado no Windows e socket de domínio Unix no Linux, em caminho privado do usuário (permissões só para ele), com nome aleatório por sessão e contratos versionados. O host só aceita **uma** conexão, do processo pai. Mensagens de comando, cancelamento e fluxo de linhas em lotes (o `IRowSink` do pai recebe o que o host transmite, sem materializar tudo); tamanho máximo de mensagem e de linha.
4. **Segredos.** A senha segue do `SecretLease` do pai ao host **só pelo canal IPC, em memória**, após a conexão do pai autenticada por um segredo de sessão efêmero. Nunca em argumento, variável de ambiente, arquivo ou log; o host descarta o segredo ao fechar a sessão e não grava nada em disco.
5. **Falhas.** Queda, travamento (heartbeat e tempo limite) ou resposta inválida do host viram `Error` tipado (`Dependency`/`Connection`), a sessão é encerrada, o host é morto e o aplicativo segue. Cancelamento do usuário é propagado ao host; se ele não responde no prazo, o host é encerrado à força.
6. **Segurança.** Security Engine, classificador, confirmação por token e auditoria continuam **no processo pai**; o host recebe apenas comandos já autorizados e não conhece perfis, cofre, histórico nem IA. Seus logs não levam texto SQL, parâmetros nem segredos (mesmo `SensitiveDataRedactor`). O caminho do componente nativo vem de opção do perfil, é validado e carregado só pelo host.
7. **Distribuição.** O host entra no instalador por plataforma e é assinado (ADR-MDA-007); o componente nativo proprietário continua instalado pelo usuário (ADR-MDA-002). Sem o componente, a abertura da sessão falha com erro `Dependency` e instruções, sem iniciar o host.
8. **Interface do conector.** O conector isolado implementa o mesmo `IDatabaseConnector` por um proxy no pai; o host reutiliza o código do conector do outro lado. Capacidades, matriz e testes de contrato não mudam.

## Consequências

- Positivas: o aplicativo sobrevive à falha de um driver nativo; o código nativo de terceiros não compartilha memória com os segredos das demais conexões; Db2 e Informix ficam viáveis sem redistribuir binário da IBM.
- Negativas: um segundo executável a empacotar, assinar e atualizar; latência por mensagem e uso de memória extra por sessão; mais código (proxy, protocolo, ciclo de vida); testes de falha entre processos em Windows e Linux.
- Segurança: o canal local sem rede e sem credencial em linha de comando reduz a superfície; o risco novo é um outro processo do mesmo usuário falar com o host, tratado pelo caminho privado, pelo nome aleatório, pela conexão única e pelo segredo de sessão.
- Efeito no plano: a Sprint 42 passa a ter, antes do conector, uma etapa do host auxiliar e do protocolo; o escopo cresce e deve ser reestimado.

## Validação

PoC obrigatória antes da aprovação definitiva (a EAS marca este ADR como Condicional). **Executada em 21/12/2026 (POC-02, `poc/POC-02-host-auxiliar/`)**: os seis pontos passaram em Windows 11 e em Ubuntu, com o DuckDB no papel do `clidriver`. Detalhes e números no README da PoC; o que ela **não** cobre é o driver real da IBM, que a Sprint 42 confere com a instalação do usuário. Os seis pontos:

1. Host mínimo que carrega o `clidriver` do Db2 (ou outra biblioteca nativa de teste), abre uma sessão, executa uma consulta e devolve linhas por streaming ao pai, em Windows e Linux.
2. Matar o host durante a consulta: o pai recebe erro tipado, encerra a sessão e continua de pé.
3. Cancelar uma consulta longa e conferir que o host responde ou é encerrado no prazo.
4. Medir latência e memória por sessão e a vazão em 1 milhão de linhas, comparando com o conector no processo.
5. Conferir que nenhum segredo aparece em linha de comando, ambiente, arquivo ou log (inclusive nos do host).
6. Teste de arquitetura: o projeto do host não referencia Application, Domain nem Presentation além dos contratos de conector.

Revisar este ADR se um conector gerenciado passar a depender de biblioteca nativa instável ou se o DuckDB tiver falha reproduzida.

## Decisões do responsável (2026-12-21)

- Aprovado o modelo de processo auxiliar .NET por sessão (opção 2) e o critério de gatilho (biblioteca nativa de terceiros fora do controle do projeto).
- Aceito o custo de um segundo executável no instalador e na assinatura.
- Confirmado que o DuckDB permanece no processo e que a PoC vem antes da aprovação definitiva: o desenho está aprovado, mas Db2 e Informix só entram depois de a PoC passar nos seis pontos da Validação.

## Resultado da PoC (21/12/2026)

- Os seis pontos da validação passaram em Windows e Linux (partida do host de 79 a 102 ms; latência p99 do canal abaixo de 100 µs; 1 milhão de linhas em 1,6 a 1,7 vezes o tempo do conector no processo; queda e travamento do host viram erro tipado sem derrubar o pai; cancelamento cooperativo em 4 ms; host não fica órfão; nenhum segredo fora do canal).
- **Regras de implementação que a PoC impôs ao desenho:** nunca chamar `Flush` no pipe; buffers explícitos no servidor do pipe; prazo por corrida contra o relógio e morte do host quando vence (a leitura e a escrita não são canceláveis pelo token); o host libera a consulta antes do quadro final.
- **Pendente da Sprint 42:** repetir os critérios de queda, cancelamento e vazamento com o driver real do Db2 e com valores grandes (LOBs), e medir a concorrência de várias sessões.

## Aprovação definitiva (2026-12-21)

O responsável aprovou tudo o que faltava do ADR: a PoC (POC-02) passou em Windows e Linux e as regras de implementação acima passam a valer. A conferência com o driver real do Db2 e do Informix, com LOBs e com várias sessões é critério de aceite da Sprint 42 (entregas 42.3 e 42.4), não condição deste ADR.
