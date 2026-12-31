# ADR 0017 — Carteira de investimentos

## Status

Aceito

## Contexto

A posição da XP em XLSX já era importada e não gerava lançamento de caixa. Faltava transformar essa posição em acompanhamento de ativos, aportes e rentabilidade. O layout observado informa saldo, valor aplicado, saldo líquido, quantidade e classe de alocação. Campos ausentes no arquivo não podem ser inventados.

## Decisão

- A confirmação da posição grava ativos e posições. Continua sem criar transação de caixa.
- Quantidade, valor aplicado, saldo líquido e classe só entram quando o arquivo os informa.
- Aportes e resgates externos seguem o mesmo cálculo do dashboard. Aplicação, resgate interno, rendimento, dividendo e vencimento não entram como dinheiro novo.
- A rentabilidade só aparece com duas posições confirmadas e desconta os fluxos externos do intervalo. A variação patrimonial sozinha não é apresentada como rendimento.
- A consulta GET da carteira é somente leitura. Persistência e reversão ocorrem na confirmação e na reversão da importação.
- Posições confirmadas antes desta etapa continuam visíveis a partir dos registros importados, sem gravar na leitura.

## Atualização da Etapa B

- Cada posição vigente é uma versão completa da conta e da data. Uma segunda importação da mesma conta e data exige comparação e substituição explícita, auditada e reversível. O histórico das versões permanece.
- Só existe uma versão vigente por workspace, conta e data. Lotes distintos do mesmo ativo não se confundem com reenvio da posição completa.
- Seção da XP sem layout observado marca a posição como incompleta. A carteira não é tratada como integralmente conferida até validação auditada.
- A validação manual registra usuário, data, documento, justificativa e evidência. Enquanto a posição vigente estiver incompleta, o fechamento não a trata como conferida e o patrimônio sinaliza parcialidade.
- A rentabilidade usa o patrimônio financeiro: ativos mais caixa disponível. Os fluxos externos são os aportes líquidos entre as datas efetivas das duas posições.
- Sem duas posições distintas e comparáveis, com fluxos suficientes e posição conferida, o percentual definitivo fica indisponível.
- Tela, relatório e PDF usam o mesmo cálculo. Conjuntos de contas diferentes omitem o retorno consolidado. Ausência de extrato de movimentações não vira fluxo zero: o retorno permanece indeterminado até a cobertura do intervalo.
- Aportes do dashboard respeitam conta, titular e instituição. A data reconhecida continua sendo a da ponta de investimento.
- Conciliação parcial reconhece só o valor conciliado no indicador, no detalhe e na evolução. O residual permanece pendente.
- Reverter uma versão intermediária da posição é recusado enquanto houver versão posterior vigente. Reverter a vigente recupera a última versão válida, inclusive em cadeia migrada.
- O percentual do período é o ganho dividido pelo patrimônio financeiro inicial mais os aportes líquidos positivos do intervalo. A fórmula não é ponderada pelo tempo e não anualiza o resultado.
- O relatório distingue aportes líquidos do período e aportes líquidos acumulados.

## Atualização da Etapa E

- O histórico da carteira inclui lançamentos confirmados mesmo sem linha persistida, e a classificação acompanha a conciliação atual. Ver ADR 0023.

## Consequências

- Sem segunda posição, o valor de mercado aparece e a rentabilidade fica indisponível.
- O patrimônio líquido referencia a carteira e não recadastra o valor de mercado nem o caixa da posição.
