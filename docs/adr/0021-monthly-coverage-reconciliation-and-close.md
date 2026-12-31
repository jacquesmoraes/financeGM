# ADR 0021 — Conciliação, cobertura e fechamento mensal

## Status

Aceito. Etapa C da correção de auditoria.

## Contexto

O fechamento tratava qualquer lançamento ou data de saldo no mês como documento conferido. A comparação do dashboard aceitava um único movimento como cobertura. Desfazer uma conciliação parcial não devolvia o residual à revisão. Confirmar ou desfazer o vínculo gravava a conciliação e só depois reconstruía fatura e indicadores. A fatura mostrava o valor integral do pagamento nas listas de associados e sem fatura.

## Decisão

- A cobertura do extrato usa o intervalo declarado pelo documento, documentos complementares sem lacuna ou confirmação manual auditada. A primeira e a última movimentação não definem o período. Um único lançamento não cobre o mês.
- OFX declara o período com `DTSTART` e `DTEND`. CSV declara o período só quando há data de saldo anterior e data de saldo final. Coluna de saldo corrente não vira cobertura.
- A fatura cobre a competência quando o total foi conferido, ou quando há exceção justificada. Total apenas declarado impede o fechamento sem essa confirmação.
- A posição de investimentos cobre o mês com snapshot ou documento confirmado da competência, ou com confirmação manual.
- Conta ou cartão desativado continua na lista histórica do mês em que ainda valia. O fechamento grava as fontes esperadas da competência.
- Confirmação de cobertura exige motivo, fica auditada e não altera mês fechado.
- Dashboard, comparação, metas, orçamento e relatórios usam a mesma regra de cobertura.
- Desfazer parte da conciliação preserva os vínculos restantes e devolve o residual à revisão.
- Mês fechado bloqueia confirmar, desfazer e conciliar manualmente até reabertura explícita.
- Confirmar, desfazer e conciliar manualmente reconstroem fatura e aportes na mesma transação.
- O detalhe da fatura mostra o valor original do pagamento, o valor aplicado naquela fatura e o residual sem alocação.

## Consequências

- Extrato sem período declarado precisa de complemento ou confirmação antes do fechamento.
- Metas automáticas de despesa e aporte só acompanham competência com cobertura completa. A conclusão definitiva e os estados de acompanhamento foram tratados na Etapa D.
- Caixa e reservas continuam fora desta etapa.
