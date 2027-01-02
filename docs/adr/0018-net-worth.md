# ADR 0018 — Patrimônio líquido

## Status

Aceito

## Contexto

A especificação pede bens, passivos, avaliações ao longo do tempo e o cálculo de patrimônio líquido, sem contar investimentos e saldos bancários duas vezes. O workspace já isola o patrimônio pessoal do empresarial.

## Decisão

- Bens cadastrados cobrem imóvel, terreno, veículo e outro bem. Passivos cobrem financiamento, empréstimo e outra obrigação.
- Cada bem e cada passivo recebe avaliações datadas. O valor corrente é a última avaliação até a data de referência.
- Conta corrente e poupança não entram no patrimônio. O saldo positivo é capital de giro e o negativo será reposto. O valor continua visível à parte, pelo último extrato confirmado.
- A carteira entra pelo patrimônio financeiro da posição confirmada: valor de mercado mais saldo disponível informado no relatório.
- Transferência interna conciliada com a conta de investimentos e datas diferentes entra no patrimônio como valor em trânsito entre a primeira e a segunda data. Transferência só entre conta corrente e poupança não altera o patrimônio.
- Faturas de cartão não entram automaticamente, para não duplicar uma obrigação que o usuário cadastre à mão.
- Sem bem, passivo ou posição confirmada, o módulo não inventa valor. Saldo de conta corrente sozinho não cria patrimônio.
- A consulta GET é somente leitura. Cadastro e avaliação são operações de escrita.
- Patrimônio pessoal e empresarial continuam isolados pelo workspace.

## Consequências

- Recadastrar investimento como bem duplicaria o patrimônio. A tela orienta a usar a referência da carteira.
- Relatório e visão geral reutilizam o mesmo cálculo.
- As metas de patrimônio e de quitação reutilizam bens e passivos já cadastrados.

## Atualização da Etapa F

- O patrimônio de uma data passada usa avaliações e saldos até essa data, sem apagar o valor só porque o cadastro foi desativado depois. Ver ADR 0024.
