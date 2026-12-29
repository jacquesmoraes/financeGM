# ADR 0005 — Prévia antes da persistência

## Status

Aceito

## Contexto

Extração automática pode gerar inconsistências, duplicidades e classificações de baixa confiança. Persistência silenciosa comprometeria a confiabilidade financeira.

## Decisão

A importação ocorre em lote com prévia:

1. Extrair e normalizar
2. Validar
3. Sinalizar duplicidades e inconsistências
4. Apresentar resumo
5. Confirmar de forma transacional

Nada vira transação definitiva antes da confirmação. Itens com inconsistência relevante não são persistidos silenciosamente. Importações confirmadas podem ser revertidas com auditoria.

## Consequências

- O usuário revisa o resultado antes de afetar indicadores.
- O histórico do lote permanece disponível.
- A implementação da Fase 2 deve persistir prévias em `ImportBatch` e `ImportRecord`.
