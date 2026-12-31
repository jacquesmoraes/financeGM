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

## Consequências

- Sem segunda posição, o valor de mercado aparece e a rentabilidade fica indisponível.
- O patrimônio líquido referencia a carteira e não recadastra o valor de mercado nem o caixa da posição.
