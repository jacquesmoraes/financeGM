# ADR 0016 — Orçamento familiar

## Status

Aceito

## Contexto

O orçamento familiar precisa comparar o planejado com o realizado da competência, sem inventar limites. Os totais de despesa e de aporte já existem no dashboard.

## Decisão

- O limite mensal de despesas, as metas de aporte e os tetos por categoria ou subcategoria só existem depois de gravados. O sistema não sugere valores iniciais.
- Despesas realizadas usam lançamentos confirmados da competência. Pagamento de fatura, transferência e investimento ficam de fora.
- Aportes realizados usam o aporte bruto externo já calculado pelo dashboard.
- O realizado da categoria pai inclui as subcategorias.
- A projeção de fechamento só aparece no mês corrente, depois de pelo menos 7 dias e com despesa realizada. Em mês encerrado, a projeção coincide com o realizado.
- A consulta GET do orçamento é somente leitura. A gravação acontece no PUT.
- O relatório mensal e anual reutiliza esses mesmos totais.

## Consequências

- Sem limite gravado, percentual consumido e valor restante de despesa ficam indisponíveis.
- Categorias acima do teto só aparecem quando o limite daquela categoria foi salvo.

## Atualização da Etapa B

- Aportes realizados do mês e do ano passam a usar o aporte líquido externo, o mesmo indicador oficial do dashboard, das metas e dos relatórios.
- A decisão original desta ADR usava o bruto. Bruto, resgates e líquido continuam disponíveis no painel.

## Atualização da Etapa D

- A gravação só aceita a competência já carregada na tela. Ver ADR 0022.
