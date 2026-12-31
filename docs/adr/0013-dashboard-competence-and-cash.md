# ADR 0013 — Competência, caixa e saldos no dashboard

## Status

Aceito

## Contexto

O dashboard filtrava cartões pela competência da fatura e agrupava o gráfico mensal pela data da compra. Um intervalo de datas expandia o mês inteiro da fatura. O saldo disponível usava o último extrato confirmado, mesmo quando o período escolhido era anterior. A comparação com o período anterior tratava ausência de documentos como despesa zero.

## Decisão

- A data original da compra ou do lançamento permanece em `TransactionDate`. A data de caixa usa essa mesma data, ou `PostedDate` quando o documento a informa no futuro. A competência da despesa e da fatura permanece em `CompetenceMonth`.
- A visão padrão do mês é por competência. A visão de caixa e qualquer intervalo de datas usam `TransactionDate` e não incluem o mês inteiro da fatura.
- KPIs, gráfico mensal, tela de despesas e drill-down da mesma visão usam o mesmo critério de data.
- Parcelas preservam a data original da compra mesmo quando a competência é posterior.
- Resultado por competência e movimentação de caixa das contas são indicadores distintos. Pagamento de fatura entra no caixa e não vira nova despesa.
- Totais definitivos usam lançamentos confirmados. Natureza desconhecida permanece pendência e não entra como receita ou despesa.
- Filtros de titular, instituição, conta, cartão e categoria recortam os indicadores aos quais se aplicam. Comprometimento futuro é a posição atual dos cartões filtrados. Total de fatura segue a competência e não o filtro de conta nem um intervalo parcial de datas.
- Saldo final declarado e saldo disponível informado pelo banco só aparecem com data de referência até o fim do período. Um saldo posterior não substitui o período escolhido. Sem data confiável, o saldo fica indisponível.
- Comparações exigem cobertura nos dois períodos. A cobertura segue a mesma regra do fechamento mensal: intervalo declarado, documentos complementares ou confirmação manual. Um lançamento isolado não comprova o mês. Documento faltante, revisão pendente ou natureza desconhecida tornam o indicador parcial.

## Consequências

- Relatórios mensais e anuais reutilizam competência ou data do lançamento de forma explícita.
- Saldo calculado só entra quando houver saldo inicial confiável e movimentações completas. Nesta etapa, a ausência continua visível.
- O layout de posição da XP em XLSX foi observado. A composição completa da fatura Amex permanece pendente de amostra.
