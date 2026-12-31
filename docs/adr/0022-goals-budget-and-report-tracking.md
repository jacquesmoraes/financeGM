# ADR 0022 — Metas, orçamento e relatórios

## Status

Aceito. Etapa D da correção de auditoria.

## Contexto

A meta de teto podia aparecer como cumprida em mês sem fonte, só porque o histórico já tinha lançamentos. O percentual do teto ia a 100% assim que a despesa ficava dentro do limite. O relatório anual consolidava o ano sem listar os meses que impediam conclusão. A tela de orçamento podia gravar a competência anterior se o campo mudasse sem recarregar. A exportação usava o filtro atual, não o relatório visível. O patrimônio da visão geral usava a data de hoje e era consultado duas vezes.

## Decisão

- Metas de despesa e de aporte distinguem quatro estados: sem dados suficientes, dentro da meta até o momento, meta atingida e meta ultrapassada. O acompanhamento manual usa estado próprio.
- Sem cobertura documental da competência, a meta automática fica sem dados. Despesa zero só vale quando a competência está comprovada, inclusive sem movimento.
- Dentro do teto, a meta permanece “até o momento” enquanto o mês não estiver fechado. Ultrapassar o teto marca imediatamente a meta como ultrapassada.
- Aportes do mês seguem a mesma regra de cobertura e fechamento. Aportes do ano exigem cobertura do ano e os doze meses fechados para a conclusão definitiva.
- O percentual do teto é a parcela do limite já usada, não 100% automático quando ainda está dentro da meta.
- O relatório anual lista os meses que impedem conclusão: mês aberto ou cobertura documental incompleta.
- O dashboard passa a considerar `HasTransactions` pelo período consultado, não pelo histórico inteiro.
- O orçamento só grava a competência já carregada. Respostas atrasadas de recarga são ignoradas.
- A exportação usa o filtro do relatório já gerado. Se o filtro da tela mudou, a exportação espera uma nova geração.
- O patrimônio da visão geral usa a data final do período e uma única consulta. A tela de metas usa o fim do mês selecionado, limitado ao dia corrente.

## Consequências

- Fevereiro sem fonte, com janeiro importado, aparece como sem dados. Janeiro dentro do teto e ainda aberto aparece como dentro da meta até o momento.
- Relatório anual continua parcial enquanto algum mês impedir a conclusão.
- A comparação de Despesas usa a mesma cobertura da visão geral. Mês sem movimento com cobertura confirmada entra como base válida.
- O selo de parcialidade do relatório anual, na API, na tela e no PDF, fica ativo enquanto a lista de meses impeditivos não estiver vazia.
- A meta anual de aportes mostra o progresso do ano até a competência, com cobertura desse intervalo. A conclusão definitiva exige os 12 meses fechados e cobertos.
- Aporte é mínimo e despesa é máxima. Mês já fechado abaixo do mínimo de aporte não usa o rótulo “até o momento”.
- O orçamento só escreve “Meta atingida” depois do fechamento do mês ou dos 12 meses, conforme a meta.
- Caixa, reservas e os itens N1 a N5 ficam para etapas seguintes.
- Não há migração nesta etapa: os estados são calculados na consulta.
