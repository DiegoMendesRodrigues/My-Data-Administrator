# Architecture Decision Records

Decisões de arquitetura relevantes do My Data Administrator. Um ADR aprovado detalha ou substitui uma decisão marcada como pendente na EAS ou no DADS.

## Fluxo

1. Copie [`template.md`](template.md) para `ADR-MDA-NNN-titulo-curto.md`, com o próximo número livre.
2. Abra um Pull Request com o status **Proposto**; registre PoCs e medições no próprio ADR.
3. Ao aprovar, mude o status para **Aprovado** e atualize o índice abaixo.
4. Um ADR aprovado não é editado: para mudar a decisão, crie outro que o substitua.

## ADRs obrigatórios (DADS §21)

| ADR | Tema | Bloqueia | Status |
|---|---|---|---|
| ADR-MDA-001 | Monaco vs CodeMirror 6 e integração Avalonia | Editor SQL completo | Pendente |
| ADR-MDA-002 | Distribuição e atualização de drivers | Empacotamento dos conectores | Pendente |
| ADR-MDA-003 | Secret Service e Windows Credential Manager | Armazenamento de credenciais | Pendente |
| ADR-MDA-004 | Isolamento de conectores nativos | Conectores que exigem isolamento | Pendente |
| ADR-MDA-005 | Biblioteca de diagramas | Modelagem visual | Pendente |
| ADR-MDA-006 | Retenção do histórico SQL | Política final de histórico | Pendente |
| ADR-MDA-007 | Assinatura e atualização | Release pública | Pendente |
| ADR-MDA-008 | Parsing e LSP por dialeto | Diagnósticos avançados | Pendente |
