# Modelagem inicial do domínio

A Fase 1 persiste o núcleo de identidade, workspace, instituições, contas, cartões, convites e auditoria. A Fase 2 acrescenta o lote de importação e as transações confirmadas.

## Entidades da Fase 1

### ApplicationUser

Usuário autenticável via ASP.NET Core Identity. Não armazena credenciais bancárias.

### FinancialWorkspace

Limite de isolamento dos dados. Substitui o conceito inicial de `Household` para acomodar ambientes pessoais e, no futuro, empresariais.

Campos principais: nome, tipo (`Personal` ou `Business`), moeda padrão `BRL`, fuso `America/Sao_Paulo`.

### WorkspaceMember

Vínculo entre usuário e workspace, com papel `Owner` ou `Member`.

### WorkspaceInvitation

Convite para o segundo membro. O token é armazenado apenas como hash.

### FinancialInstitution

Catálogo de instituições do workspace. No bootstrap pessoal: Banco do Brasil, Bradesco, XP Investimentos e Banco Inter.

### FinancialAccount

Conta corrente, poupança ou conta de investimentos. Titularidade `Individual` ou `Joint`. Conta conjunta não possui titular único. A vigência financeira de início e fim pode ser informada; a data de cadastro não define o início.

### CreditCard

Cartão de crédito. Pode existir sem conta corrente na mesma instituição (caso Bradesco Amex). Titular obrigatório. Limite, fechamento e vencimento são opcionais. A vigência financeira segue a mesma regra da conta.

### AuditLog

Registro de operações relevantes. Não armazena payload financeiro sensível.

### RefreshToken

Sessão renovável. O valor do token é armazenado apenas como hash.

## Entidades das fases seguintes

A Fase 2 persiste ImportBatch, ImportedDocument, ImportRecord e Transaction.

A Fase 3 persiste Category, CategorizationRule, Merchant e TransactionReconciliation.

A Fase 4 não cria entidades novas. Dashboard e despesas agregam transações confirmadas: caixa por `TransactionDate` e despesas por `CompetenceMonth`. Pagamento de fatura, transferência e investimento ficam fora de receitas e despesas.

A Fase 5 persiste CreditCardInvoice, InstallmentPlan e Installment. A competência do cartão usa o dia de fechamento quando informado. Parcelas projetadas não são despesas realizadas. A fatura guarda total declarado e calculado, documento de origem e pagamentos associados. InvoicePaymentAllocation registra quanto de cada pagamento foi para cada fatura, para o excedente não inflar o valor pago. O plano de parcelamento guarda a primeira competência e o sinal de revisão. O lançamento de pagamento aponta para a fatura quitada quando a associação é única.

A Fase 6 persiste MonthlyClose. MonthlyExpectedSource guarda as fontes esperadas da competência, inclusive depois da desativação da conta ou do cartão. MonthlyCoverageConfirmation registra a confirmação manual auditada. A cobertura usa o intervalo declarado, documentos complementares sem lacuna ou essa confirmação. Um mês só fecha com as fontes conferidas.

A Fase 7 não cria entidades novas. Os relatórios mensais e anuais agregam lançamentos confirmados e apontam cada linha para categoria, registro importado e documento de origem.

O orçamento persiste MonthlyBudget, BudgetCategoryLimit e AnnualBudget. Os limites só entram depois de gravados. O realizado usa despesas da competência e aportes líquidos externos.

A carteira persiste InvestmentAsset, InvestmentPosition, InvestmentPositionSnapshot e InvestmentTransaction. A posição confirmada não vira lançamento de caixa. Quantidade, valor aplicado e classe só entram quando o arquivo os informa. Cada conta e data tem uma versão vigente; substituições preservam o histórico. Aportes oficiais usam a data da conta de investimentos quando a transferência está conciliada. O histórico da carteira usa os lançamentos confirmados e reclassifica a movimentação na leitura.

O patrimônio persiste PatrimonialAsset, AssetValuation, Liability e LiabilityValuation. Investimentos entram por referência. Conta corrente e poupança ficam de fora do total, como capital de giro. A conta de investimentos não soma de novo o caixa já incluído na carteira. Transferência conciliada em trânsito com a conta de investimentos entra como valor referenciado até a data da segunda ponta. A consulta histórica usa avaliações e posições até a data de referência.

As metas persistem FinancialGoal e GoalProgress. O progresso automático usa despesas, aportes, patrimônio e passivos já confirmados. A conclusão de despesa e aporte exige cobertura e fechamento do período. Metas qualitativas e recorrentes usam acompanhamento manual até a data de referência. A reserva de emergência só recebe valor depois da confirmação do usuário.

O backup não cria entidade nova. O arquivo guarda o dump do PostgreSQL e os documentos originais da instalação. A restauração confere o pacote em ambiente isolado, aplica as migrations atuais em banco descartável, substitui o banco e os documentos atuais e aplica de novo as migrations no banco definitivo. Em falha dupla, a cópia de emergência e o bloqueio persistente permanecem fora do estado em uso até a recuperação manual.

Ainda fica para fases seguintes:

- CrossWorkspaceLink

## Relacionamentos

- Um workspace possui membros, instituições, contas, cartões, convites e logs.
- Um usuário pode pertencer a mais de um workspace.
- Uma instituição hospeda contas e emite cartões.
- Uma conta individual pertence a um membro. Uma conta conjunta pertence ao workspace.
- Um cartão sempre possui um titular.
- Movimentações futuras apontam para conta ou cartão, nunca para ambos como origem indistinta.
- Pagamento de fatura é conciliação entre lançamento da conta e obrigação do cartão, não uma nova despesa.
- Investimentos entram no patrimônio por referência, sem duplicar valor. Conta corrente e poupança não entram no patrimônio.

## Decisões de modelagem

- Conta conjunta usa `Ownership = Joint`.
- Cartão não é modelado como conta.
- Competência e caixa são visões distintas: `TransactionDate` para caixa, `CompetenceMonth` para despesa de cartão.
- Valores monetários usam `decimal`.
- Duplicidade suspeita nunca exclui lançamento automaticamente.
- Categorias pertencem ao workspace.
- Importação confirmada pode ser revertida com histórico de auditoria.
- A reversão é lógica: o lançamento permanece no banco com `IsReversed`, fora dos totais e das listagens ativas.
- Duplicidade por data, descrição e valor é só suspeita. Não existe restrição única nesses três campos.
- Natureza financeira, categoria e conciliação são campos distintos. O lançamento guarda a natureza original do documento. Crédito de fatura não é sempre pagamento. Transferência interna e pagamento de fatura conciliados não entram como nova receita ou despesa.
- O documento importado preserva os saldos declarados e o resultado da conferência com os lançamentos extraídos.
