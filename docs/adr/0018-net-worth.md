# ADR 0018 — Patrimônio líquido

## Status

Aceito

## Contexto

A especificação pede bens, passivos, avaliações ao longo do tempo e o cálculo de patrimônio líquido, sem contar investimentos e saldos bancários duas vezes. O workspace já isola o patrimônio pessoal do empresarial.

## Decisão

- Bens cadastrados cobrem imóvel, terreno, veículo e outro bem. Passivos cobrem financiamento, empréstimo e outra obrigação.
- Cada bem e cada passivo recebe avaliações datadas. O valor corrente é a última avaliação até a data de referência.
- Saldos de conta corrente e poupança entram pelo último extrato confirmado com saldo declarado. Conta de investimentos fica de fora, porque o caixa da posição já entra na carteira.
- A carteira entra pelo patrimônio financeiro da posição confirmada: valor de mercado mais saldo disponível informado no relatório.
- Atualização da Etapa B: transferência interna conciliada com datas diferentes nas duas contas entra no patrimônio como valor em trânsito entre a primeira e a segunda data, para evitar queda patrimonial artificial. Não há módulo próprio para isso.
- Faturas de cartão não entram automaticamente, para não duplicar uma obrigação que o usuário cadastre à mão.
- Sem bem, passivo, saldo declarado ou posição confirmada, o módulo não inventa valor.
- A consulta GET é somente leitura. Cadastro e avaliação são operações de escrita.
- Patrimônio pessoal e empresarial continuam isolados pelo workspace.

## Consequências

- Recadastrar investimento ou saldo bancário como bem duplicaria o patrimônio. A tela orienta a usar a referência.
- Relatório e visão geral reutilizam o mesmo cálculo.
- As metas de patrimônio e de quitação reutilizam bens e passivos já cadastrados.

## Atualização da Etapa F

- O patrimônio de uma data passada usa avaliações e saldos até essa data, sem apagar o valor só porque o cadastro foi desativado depois. Ver ADR 0024.
