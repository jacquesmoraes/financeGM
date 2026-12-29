# ADR 0006 — Não inventar layouts bancários

## Status

Aceito

## Contexto

Extratos e faturas de BB, Bradesco e XP não possuem layout público estável o suficiente para implementação especulativa.

## Decisão

- Não inventar estruturas de PDFs, CSVs ou OFX bancários.
- Solicitar amostras anonimizadas antes de implementar cada parser institucional.
- Testes usam apenas documentos sintéticos ou anonimizados.
- Arquivos reais nunca entram no Git.
- Até existirem amostras, a Fase 2 pode avançar na infraestrutura genérica de upload, hash, detecção e parsers OFX/CSV genéricos.

## Consequências

- A confiabilidade da extração depende de amostras.
- O cronograma da Fase 2 fica bloqueado por documento até o recebimento das amostras correspondentes.
