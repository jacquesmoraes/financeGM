# ADR 0024 — Histórico, portabilidade e medição

## Status

Aceito. Etapa F da correção de auditoria.

## Contexto

A reserva manual e as metas sem recorrência mensal usavam o acompanhamento mais recente, mesmo quando a data era posterior ao relatório. O patrimônio filtrava bens, passivos e contas pelo estado ativo de hoje. CSV e JSON exportavam o valor absoluto sem direção nem moeda. O desempenho do orçamento e do patrimônio com 24 meses ainda não tinha sido medido.

## Decisão

- O acompanhamento manual e a reserva sem bem vinculado usam o último registro até a data de referência do relatório.
- Um relatório histórico não trata como concluída uma meta marcada só depois daquela data.
- Contador, status, progresso e PDF usam só o que já valia na data de referência. Meta automática não aceita conclusão manual no lugar de cobertura e fechamento.
- Bem, passivo ou conta com valor declarado até a data de referência continua no patrimônio daquela data, mesmo que hoje esteja inativo.
- Item criado depois da data de referência só entra se já houver avaliação ou saldo até essa data.
- CSV e JSON exportam valor absoluto, direção (`Inflow`/`Outflow`) e moeda. A ida e a volta de uma transferência ficam distinguíveis.
- N4 mediu o orçamento e o patrimônio com 24 meses sintéticos: cerca de 2,0 s para o orçamento de dezembro de 2026 e 2,1 s para o patrimônio em 31/12/2026, nesta instalação de teste. Esta etapa não otimiza nem refatora desempenho.
- N5 permanece: parsers só cobrem layouts observados.

## Consequências

- Atualizar março não reescreve o relatório de janeiro.
- A exportação deixa de ser ambígua em transferência de ida e volta.
- Qualquer otimização de desempenho fica para depois, com a medição desta etapa como linha de base.
- Caixas e reservas continuam fora da estabilização.
