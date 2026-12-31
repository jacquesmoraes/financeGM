# ADR 0014 — Aportes externos e correções de auditoria

## Status

Aceito

## Contexto

O indicador de aportes somava saídas de investimento e descontava entradas, misturando aplicação, resgate interno e dinheiro novo. A natureza e a conciliação não reconstruíam as faturas. Parcelamentos ignoravam competência e data. Pagamento maior que o saldo quitava a fatura pelo valor integral. Conciliação parcial reclassificava o lançamento inteiro. Desfazer conciliação restaurava a natureza e não a pendência de revisão.

## Decisão

- Aportes brutos são dinheiro novo destinado às contas ou posições de investimento. Resgates externos são retiradas desse patrimônio para uso fora da carteira. Aportes líquidos são a diferença entre os dois.
- Transferência conciliada entre conta operacional e conta de investimento conta uma vez. As duas pontas não entram de novo.
- Aplicação, resgate de ativo para o saldo da corretora, reaplicação, rendimento e transferência entre contas de investimento não são novos aportes externos.
- Sem informação suficiente, o indicador fica parcial e o lançamento permanece pendente para revisão.
- A meta futura de aportes usa, por padrão, os aportes líquidos externos, com visualização também dos brutos e dos resgates.
- Natureza e conciliação reconstruem faturas e parcelas. Parcelamento exige sequência de competência e datas coerentes.
- Pagamento respeita o saldo em aberto. O excedente segue para a próxima fatura inequívoca ou fica sem fatura.
- Conciliação parcial não reclassifica o lançamento inteiro. Desfazer restaura natureza e situação de revisão anteriores.
- Patrimônio pessoal e empresarial continuam isolados pelo workspace.

## Consequências

- Gestão completa de ativos, rentabilidade, posição patrimonial e alocação permanece para a fase de investimentos.
- Comparação mensal por cobertura de fechamento continua na etapa de fechamento.

## Atualização da Etapa B

- O indicador oficial de aportes mensais e anuais, do orçamento e das metas passa a ser o aporte líquido externo: bruto externo menos resgates externos. Bruto, resgates e líquido continuam disponíveis.
- A data oficial do aporte é a entrada efetiva na conta de investimentos. A data oficial do resgate externo é a saída efetiva dessa conta. As datas originais dos dois lançamentos conciliados são preservadas.
- Transferência que atravessa competências conta uma vez. A soma mensal precisa coincidir com o total anual.
- Sem a data da conta de investimentos, o indicador fica parcial, salvo confirmação manual auditada da natureza, que aceita a data da conta operacional.
- Aplicação, reaplicação, rendimento e resgate interno para o caixa da carteira não são novos aportes externos.
