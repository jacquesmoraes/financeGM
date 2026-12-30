# ADR 0012 — Cartões, faturas e parcelamentos

## Status

Aceito

## Contexto

A fatura atual caía na última fatura histórica quando a competência corrente ainda não tinha lançamentos. O pagamento da fatura era somado na competência do documento, mesmo quando quitava o mês anterior. A alteração do dia de fechamento reescrevia a competência já importada. Os planos de parcelamento eram apagados e reagrupados só por cartão, estabelecimento, quantidade e valor. O limite disponível ignorava faturas anteriores em aberto e não se apresentava como estimativa.

## Decisão

- A fatura é identificada por cartão e competência. Total declarado, total calculado, fechamento, vencimento, pagamentos, saldo em aberto e documento de origem ficam preservados.
- A fatura atual só aparece quando existe lançamento na competência corrente. Sem esses dados, a tela informa a ausência.
- Pagamento no documento de uma fatura posterior quita primeiro a fatura anterior ainda em aberto, só até o saldo em aberto. O excedente segue para a próxima fatura inequívoca ou permanece sem fatura. Associação ambígua permanece sem fatura.
- Status distingue aberta, fechada, parcialmente paga, paga e vencida. Créditos da mesma competência não bastam para marcar a fatura como paga.
- Competência e datas já gravadas não mudam quando o dia de fechamento ou vencimento do cartão é alterado.
- Parcelamentos usam cartão, estabelecimento, sequência, valor com tolerância de centavos, data original e competência. Compras independentes com o mesmo valor não são fundidas. Empate fica para revisão.
- Parcelas futuras continuam projetadas e não entram como despesa realizada. Planos existentes são atualizados no lugar, com identificadores estáveis.
- O limite disponível é uma estimativa: limite contratado menos faturas em aberto e parcelas futuras. Fatura já paga não é descontada de novo. O valor do FinanceGM não substitui o limite declarado pela instituição.

## Consequências

- Layouts de saldo anterior, IOF e compras internacionais da fatura Amex continuam pendentes de amostra.
- Pagamento bancário sem conciliação com o cartão não é associado por adivinhação.
- A consistência entre competência, caixa e data da compra no dashboard foi tratada na etapa seguinte.
