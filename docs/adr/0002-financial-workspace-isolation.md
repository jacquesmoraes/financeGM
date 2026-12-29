# ADR 0002 — Isolamento por FinancialWorkspace

## Status

Aceito

## Contexto

O requisito inicial falava em núcleo familiar. A seção de extensibilidade exige ambientes financeiros independentes: pessoal e, no futuro, empresarial.

## Decisão

O limite de isolamento é `FinancialWorkspace`, não `Household`.

- `Type = Personal | Business`
- Membros em `WorkspaceMember`
- Todo dado financeiro carrega `WorkspaceId`
- A primeira entrega implementa apenas o workspace pessoal
- Transferências entre workspaces poderão ser ligadas depois por `CrossWorkspaceLink`, sem misturar resultados

## Consequências

- O modelo familiar cabe em um workspace pessoal com múltiplos membros.
- O ambiente empresarial poderá ser adicionado sem duplicar entidades.
- Filtros globais e autorização passam a ser obrigatórios em todas as consultas.
