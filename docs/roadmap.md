# Planejamento

Este roteiro posiciona o que já existe, a etapa intermediária de correções e os requisitos ainda não implementados.

## Concluído

- Fase 1: autenticação, workspace, instituições, contas e cartões.
- Fase 2 inicial: upload, prévia, parsers genéricos OFX/CSV/XLSX e extração de PDF.
- Etapa intermediária: correções de segurança, confiabilidade de importação e integridade financeira.
- Fase 2: validação de totais e saldos em OFX/CSV, quando o arquivo trouxer esses valores. Divergência aparece na prévia e não persiste em silêncio.

- Fase 2: parsers institucionais dos layouts observados, inclusive a posição da XP em XLSX.
- Fase 3: categorias, regras, revisão de pendências, conciliação sugerida e rastreabilidade inicial.
- Fase 4: dashboard, filtros, histórico de movimentações e análise de despesas.
- Fase 5: faturas, competência do cartão, parcelas e projeções.
- Fase 6: fechamento mensal e qualidade dos dados.

## Fases seguintes

### Fase 2 restante

- A posição da XP em XLSX já é importada e alimenta a carteira de investimentos.

### Fase 3

Concluída nesta etapa: categorização por regras, revisão de pendências, conciliação de transferências e pagamentos de fatura, e rastreabilidade documento → registro → lançamento → categoria.

### Fase 4

Concluída nesta etapa: dashboard com indicadores e gráficos reais, filtros, histórico de movimentações com revisão de categorias e análise de despesas por competência.

O indicador de patrimônio líquido usa o módulo de patrimônio. O progresso das metas usa o módulo de metas. O saldo disponível só aparece quando um extrato confirmado declara o saldo da conta.

### Fase 5

Concluída nesta etapa: faturas por competência, parcelas identificadas na descrição e projeções futuras que não entram como despesa realizada.

### Fase 6

Concluída nesta etapa: fechamento mensal com documentos esperados derivados das contas e cartões ativos, qualidade dos dados e bloqueio do fechamento enquanto a cobertura documental ou as pendências não estiverem conferidas.

### Fase 7

Concluída nesta etapa: relatórios mensais e anuais, exportação em PDF, CSV e JSON, e rastreio do total até o documento de origem. A seção de patrimônio usa o fim do período. A seção de metas usa o mesmo acompanhamento da tela de metas.

### Orçamento

Concluído nesta etapa: limite mensal de despesas familiares, tetos por categoria e subcategoria, metas mensal e anual de aportes, planejado versus realizado, percentual consumido, valor restante, categorias acima do orçamento, evolução mensal e projeção de fechamento quando houver dados suficientes. Os limites só existem depois de gravados.

### Investimentos

Concluído nesta etapa: posições confirmadas viram carteira, com valor de mercado, valor aplicado quando informado, distribuição por classe e instituição, evolução do patrimônio financeiro e do capital aportado, histórico de movimentações e rentabilidade apenas quando houver duas posições e os fluxos externos do intervalo.

Etapa B da correção de auditoria: o indicador oficial passa a ser o aporte líquido externo; a data oficial é a entrada ou saída da conta de investimentos; uma posição completa da mesma conta e data só é substituída com confirmação explícita; a rentabilidade usa o patrimônio financeiro e só publica percentual com duas posições comparáveis e dados suficientes.

### Patrimônio

Concluído nesta etapa: cadastro de bens e passivos com avaliações ao longo do tempo, composição do patrimônio líquido, referência a saldos bancários e à carteira sem duplicar valor, evolução patrimonial, indicador na visão geral e seção no relatório. Sem cadastro e sem documento confirmado, o sistema não inventa valor.

### Metas

Concluído nesta etapa: metas financeiras, qualitativas e recorrentes, com acompanhamento automático quando há dados suficientes e acompanhamento manual nos demais casos. As metas só existem depois de cadastradas. A reserva de emergência não recebe valor sem confirmação.

### Segurança contínua, antes de qualquer hospedagem

Concluído nesta etapa: backup e restauração do PostgreSQL e dos documentos originais. Somente o responsável gerencia os arquivos. Os backups ficam fora do Git e os testes usam dados sintéticos.

Etapa A da correção de auditoria: o backup continua global da instalação, com alcance declarado na tela. A restauração valida o pacote em banco temporário, distingue backup vazio de pacote incompleto e recupera o estado anterior se a troca falhar. Com mais de um workspace, a administração global fica bloqueada até existir administrador da instalação. O perfil Docker `full` persiste uploads e backups.

Etapa 1 da estabilização `b4b4369`: o volume persistente fica no diretório pai, a troca usa subpastas, a cópia de emergência sobrevive à falha dupla, os limites de criação e restauração consideram o envelope multipart e a conferência isolada aplica as migrations atuais. A restauração Docker só se considera liberada depois dessa validação isolada.

Correções complementares da Etapa 1: o banco restaurado recebe as migrations atuais antes do uso, o backup só é publicado depois da gravação completa, pacotes incompletos ficam fora da listagem e da retenção, os limites de criação e restauração usam a mesma configuração, e a falha dupla mantém bloqueio persistente até a recuperação manual. A hospedagem deverá incluir backup automático diário, cópia externa criptografada, política de retenção e teste periódico de restauração.

Etapa C da correção de auditoria: a cobertura do mês usa intervalo declarado, documentos complementares ou confirmação manual auditada. Conciliação parcial devolve o residual à revisão, mês fechado bloqueia alteração até reabrir, e a fatura mostra original, aplicado e residual do pagamento.

Etapa D da correção de auditoria: metas de despesa e aporte distinguem sem dados, dentro da meta até o momento, atingida e ultrapassada. A conclusão definitiva exige cobertura e fechamento. O relatório anual lista os meses que impedem conclusão. Orçamento, exportação e patrimônio da visão geral respeitam a competência e o período já carregados.

Etapa E da correção de auditoria: o histórico da carteira mantém movimentações antigas sem registro persistido e reclassifica o aporte depois da conciliação, sem gravar na consulta.

Etapa F da correção de auditoria: o histórico de metas e patrimônio respeita a data do relatório; a exportação inclui direção e moeda; o desempenho com 24 meses foi medido sem otimização antecipada. Os parsers continuam limitados aos layouts observados.

## Estabilização técnica e financeira

Etapa 1 concluída: consultas GET deixam de gravar recategorização, faturas, parcelas, sugestões de conciliação e reabertura de mês. Os dados derivados passam a ser atualizados na confirmação e na reversão de importação, na alteração de cartão e na atribuição de categoria.

Etapa 2 concluída nesta passagem: o fechamento age só sobre a competência carregada; mês fechado usa fontes congeladas e vigência financeira; reversão exige reabertura dos meses afetados; confirmação bloqueia omissão ou divergência; duplicidade aceita não bloqueia o fechamento; posição incompleta não cobre o mês.

Etapa 3 concluída nesta passagem: aportes do dashboard respeitam o filtro; tela, relatório e PDF compartilham a regra de retorno; ausência de extrato de movimentações deixa o retorno indeterminado; conciliação parcial usa só o valor conciliado; reversão de posição intermediária não reativa a versão errada.

Etapa 4 concluída nesta passagem: status, contador e PDF de metas respeitam a data do relatório; meta automática não aceita conclusão manual; Despesas e o relatório anual usam a mesma cobertura da visão geral; a meta anual mostra progresso durante o ano e só conclui com 12 meses fechados e cobertos.

Etapa 2 concluída nesta passagem: cada documento do lote tem destino e mapeamento próprios; linhas não interpretadas aparecem na prévia; a data da fatura Amex não cai no dia corrente; totais declarados ficam separados dos conferidos; duplicidades são reavaliadas na confirmação com proteção transacional.

Etapa 3 concluída nesta passagem: natureza financeira separada da categoria e do sinal; PIX genérico permanece pendente; pagamento de fatura e transferência interna não entram como nova despesa; conciliação pode ser desfeita, parcial, rejeitada ou invalidada na reversão; regras respeitam escopo, desativação e mês fechado.

Etapa 4 concluída nesta passagem: fatura atual só aparece com dados da competência corrente; pagamento pode quitar fatura anterior; status inclui parcial e vencida; competência histórica não muda com o dia de fechamento; parcelamentos mantêm identidade estável; o limite disponível é apresentado como estimativa.

Etapa 5 concluída nesta passagem: dashboard, despesas e movimentações usam competência ou data do lançamento de forma explícita; o gráfico mensal segue o mesmo critério dos indicadores; intervalo de datas não inclui o mês inteiro da fatura; saldo respeita a data de referência do período; indicadores parciais e comparação sem cobertura ficam sinalizados.

Correções de auditoria nesta passagem: aportes líquidos distinguem dinheiro novo, resgate externo e giro interno da carteira; faturas são reconstruídas após natureza e conciliação; parcelas usam competência e data; pagamento respeita o saldo em aberto; conciliação parcial não reclassifica o lançamento inteiro; desfazer conciliação restaura a pendência de revisão.

O fechamento mensal, o dashboard, as metas, o orçamento e os relatórios usam a mesma regra de cobertura documental.

## Próxima fase funcional, depois da estabilização

O módulo de caixas e reservas financeiras entra no roadmap para separar recursos de viagens, impostos, manutenção, aquisição de bens, despesas futuras e outras finalidades. Ele deverá distinguir saldo bancário, saldo reservado e saldo livre, sem duplicar despesas nem aportes patrimoniais. Esse módulo não será implementado durante a estabilização. O planejamento detalhado fica para depois.

## Fora desta etapa

Open Finance continua depois da estabilização das fases acima. A hospedagem continua depois desta etapa de segurança. Antes da operação multiworkspace, a administração global dos backups exige autorização específica de administrador da instalação.
