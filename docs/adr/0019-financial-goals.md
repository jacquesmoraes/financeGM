# ADR 0019 — Metas financeiras

## Status

Aceito

## Contexto

A especificação pede metas financeiras, qualitativas e recorrentes, com acompanhamento automático quando houver dados suficientes e manual nos demais casos. A reserva de emergência não pode receber valor sem confirmação do usuário. O sistema não deve inventar metas nem montantes.

## Decisão

- A meta só existe depois de cadastrada. O sistema não grava a lista inicial de 2027 nem sugere valores.
- Metas financeiras podem acompanhar despesas do mês, aportes do mês, aportes do ano, patrimônio líquido, quitação de passivo ou reserva de emergência.
- Despesas, aportes e patrimônio usam os mesmos totais da visão geral, da carteira e do patrimônio líquido.
- Metas qualitativas e recorrentes usam acompanhamento manual datado.
- A reserva de emergência só grava valor depois da confirmação explícita.
- A consulta GET é somente leitura. Cadastro e acompanhamento são operações de escrita.
- Relatório e visão geral reutilizam o mesmo cálculo.

## Consequências

- Sem meta cadastrada, a tela, o dashboard e o relatório mostram estado vazio.
- Sem dados suficientes, o progresso automático fica indisponível em vez de assumir zero.
- Backup e restauração foram tratados na etapa de segurança seguinte.

## Atualização da Etapa B

- Metas de aportes do mês e do ano usam aportes líquidos externos, alinhadas ao dashboard, ao orçamento e aos relatórios.
- Sem dado suficiente, o progresso continua indisponível em vez de assumir zero.

## Atualização da Etapa D

- A conclusão definitiva de despesa e aporte exige cobertura e fechamento. Ver ADR 0022.
- O percentual do teto passa a ser a parcela do limite usada.

## Atualização da Etapa F

- Acompanhamento manual e reserva sem bem vinculado respeitam a data de referência do relatório. Ver ADR 0024.
