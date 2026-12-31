# ADR-MDA-054 — Faixa de compatibilidade de SGBDs e drivers

| Campo | Valor |
|---|---|
| Status | **Proposto** (31/12/2026, Sprint 69); aguarda o responsável pelo produto |
| Data | 2026-12-31 |
| Requisitos | EFT §28 (faixa de compatibilidade), §29 |
| Substitui | — |

## Contexto

A EFT pede a faixa de versões suportada. O projeto só pode afirmar o que testa: cada banco é exercitado no CI contra uma versão, alguns por inteiro e outros só pela suíte de contrato ou por nada.

## Decisão proposta

A matriz publicada ([compatibilidade](../connectors/compatibilidade.md)) separa três níveis:

- **Testada:** a versão que o CI executa. É a única que o projeto garante.
- **Esperada:** versões que o driver declara aceitar. Não há teste; falhas são tratadas como defeito, sem garantia.
- **Não executada:** serviços e bancos que nunca rodaram contra um servidor real.

Trocar uma imagem do CI ou a versão de um driver atualiza a matriz no mesmo PR. O aplicativo não bloqueia versões.

## Consequências

A faixa garantida é estreita. Ampliá-la é acrescentar versões à matriz do CI (como já faz o depurador, do PostgreSQL 13 ao 17).
