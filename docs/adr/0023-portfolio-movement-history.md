# ADR 0023 — Histórico de movimentações da carteira

## Status

Aceito. Etapa E da correção de auditoria.

## Contexto

A consulta da carteira lia só as movimentações persistidas em `InvestmentTransaction` quando existia qualquer registro. Movimentações antigas sem essa linha desapareciam do histórico. A classificação gravada na importação também podia ficar desatualizada depois de uma conciliação. A consulta GET precisa continuar somente leitura.

## Decisão

- O histórico da carteira parte dos lançamentos confirmados das contas de investimento até a data de referência.
- A linha persistida, quando existe, só identifica a movimentação. Valor, data, direção e descrição vêm do lançamento vigente.
- A classificação é recalculada na leitura com os aportes, resgates e conciliações atuais. A consulta não grava essa reclassificação.
- Lançamento antigo sem registro persistido continua visível. A leitura não cria o registro ausente.
- Registro persistido sem lançamento correspondente só aparece se o lançamento ainda existir e não estiver revertido.

## Consequências

- A primeira importação nova, uma base anterior e uma conciliação posterior mostram o mesmo histórico completo.
- Totais de rendimento, dividendo e capital aportado da evolução usam a classificação atual.
- Aporte e resgate externo mostram o valor conciliado. Conciliação parcial deixa o residual pendente e não infla o capital aportado.
- Histórico de metas e patrimônio, portabilidade e desempenho ficam para a Etapa F.
