# ADR 0011 — Inteligência financeira

## Status

Aceito

## Contexto

A natureza do lançamento ainda seguia o sinal do valor. PIX genérico virava receita ou despesa. Crédito de fatura virava sempre pagamento. Pagamento de fatura no extrato continuava despesa. A conciliação usava valor e proximidade de data, confirmava o primeiro candidato e não desfazia o vínculo. Regras desativadas continuavam classificando por estabelecimento criado automaticamente. Meses fechados podiam ser recategorizados em silêncio.

## Decisão

- Natureza, categoria, estabelecimento, origem, titular, competência e revisão ficam separados. O sinal do valor não define sozinho a natureza.
- PIX, TED, DOC e transferência genérica no extrato ficam `Other` até revisão ou conciliação.
- Crédito de fatura pode ser pagamento, estorno ou outro ajuste. Estorno reduz despesa. Crédito sem texto reconhecível permanece pendente.
- Pagamento de fatura no extrato é fluxo de caixa e não uma nova despesa de consumo. Compra no cartão continua sendo a despesa.
- Transferência entre contas próprias não é receita nem despesa. Movimento entre conta e corretora, depois de conciliado, é transferência interna. Compra de ativo com saldo já na corretora permanece para a fase de investimentos.
- Aporte líquido desconta resgate externo. Aplicação, resgate interno, rendimento e transferência entre contas de investimento não entram como novo aporte. Indicadores avisam quando a natureza ainda está pendente ou quando a posição da XP não foi importada.
- Conciliação considera instituição, conta, cartão, descrição, natureza, direção e identidade da fatura quando existirem. Empate não é confirmado sozinho.
- Confirmar atualiza a natureza. Desfazer restaura a classificação anterior e preserva correção manual posterior. Reverter importação invalida o vínculo, guarda o histórico e reavalia a contraparte.
- Pagamento parcial usa o valor conciliado e não pode ultrapassar o saldo de cada lançamento.
- A descrição original do documento é preservada depois da correção manual.
- Aprendizado de categoria não usa textos genéricos como PIX, TRANSFERENCIA, PAGAMENTO, COMPRA, DEBITO ou MERCADO.
- Regra inativa ou com escopo de conta/cartão não classifica por estabelecimento residual. Categoria inativa não entra em classificação nova.
- Aplicação retroativa de regra é explícita, auditada e não altera mês fechado.

## Consequências

- Receitas, despesas e aportes podem ficar incompletos enquanto houver pendência de natureza.
- A associação do pagamento a uma fatura específica foi tratada na etapa de cartões.
- Visões separadas de competência, caixa e data original da compra foram definidas na etapa de dashboard.
- Relatório de posição da XP é lido do XLSX observado e não gera lançamento de caixa.
