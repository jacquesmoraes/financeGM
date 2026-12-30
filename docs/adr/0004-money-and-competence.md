# ADR 0004 — Dinheiro, competência e caixa

## Status

Aceito

## Contexto

O sistema precisa distinguir fluxo de caixa de despesas por competência, especialmente em cartões de crédito.

## Decisão

- Valores monetários usam `decimal`, nunca ponto flutuante.
- Moeda inicial: BRL.
- `TransactionDate` alimenta a visão de caixa.
- `CompetenceMonth` alimenta a visão de despesas.
- No cartão, a competência segue o mês da fatura.
- Parcelas projetadas não são despesas realizadas.
- Pagamento de fatura é liquidação de obrigação, não nova despesa.
- Aportes e resgates são movimentos patrimoniais.

## Consequências

- Dashboard e relatórios devem escolher a visão explicitamente.
- Cálculos de orçamento usam competência.
- Indicadores de saldo usam o saldo declarado com data de referência até o período escolhido.
- A data original da compra permanece disponível mesmo quando a competência da parcela é posterior.
