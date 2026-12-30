# ADR 0006 — Não inventar layouts bancários

## Status

Aceito

## Contexto

Extratos e faturas de BB, Bradesco e XP não possuem layout público estável o suficiente para implementação especulativa.

## Decisão

- Não inventar estruturas de PDFs, CSVs, XLSX ou OFX bancários.
- Implementar parser institucional somente depois de observar o layout em amostra local.
- Testes usam apenas documentos sintéticos.
- Arquivos reais nunca entram no Git.
- Sem amostra, a Fase 2 segue com upload, hash, detecção e parsers OFX/CSV/XLSX genéricos.

## Consequências

- A confiabilidade da extração depende de amostras.
- O cronograma da Fase 2 fica bloqueado por documento até o recebimento das amostras correspondentes.
