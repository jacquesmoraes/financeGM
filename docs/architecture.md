# Arquitetura — Family Finance

## Visão geral

Family Finance é uma aplicação web de gestão financeira familiar. O backend é uma API ASP.NET Core em camadas. O frontend é uma SPA Angular. O banco é PostgreSQL.

Não há integração com Open Finance, Pluggy, Belvo ou qualquer agregador bancário. A alimentação de dados ocorre por importação de arquivos (PDF, OFX, CSV, XLSX).

## Camadas

```text
FamilyFinance.Client  →  FamilyFinance.API  →  FamilyFinance.Application  →  FamilyFinance.Core
                                                              ↓
                                                   FamilyFinance.Infrastructure
                                                              ↓
                                                         PostgreSQL
```

| Projeto | Responsabilidade |
| --- | --- |
| `FamilyFinance.Core` | Entidades, enums, objetos de valor, interfaces de domínio e regras de negócio. |
| `FamilyFinance.Application` | Casos de uso, DTOs, serviços de aplicação e validações. |
| `FamilyFinance.Infrastructure` | Persistência, repositórios, armazenamento de arquivos, parsers e integrações locais. |
| `FamilyFinance.API` | Controllers, autenticação, autorização e configuração. |
| `FamilyFinance.Client` | Interface Angular. |

A API depende de Application e Infrastructure apenas para composição. Application depende de Core. Infrastructure depende de Core e Application.

## Isolamento por FinancialWorkspace

Todo dado financeiro pertence a um `FinancialWorkspace`. A primeira entrega usa apenas o tipo `Personal`. O tipo `Business` existe no modelo para extensibilidade futura, sem funcionalidades empresariais nesta etapa.

O isolamento combina:

1. Autorização: o usuário só acessa workspaces dos quais é membro.
2. Filtro global do Entity Framework Core por `WorkspaceId`. Sem workspace válido, o filtro não devolve registros financeiros.
3. Checagem explícita nos casos de uso.

Bootstrap, login, refresh e aceite de convite usam `IgnoreQueryFilters` apenas nos fluxos que precisam localizar usuário, membership ou token antes de existir um workspace na requisição.

O motor de importação, parsers, normalização, categorização e conciliação é compartilhado. Os dados permanecem isolados por workspace.

## Autenticação

- ASP.NET Core Identity para usuários.
- JWT de acesso de curta duração.
- Refresh token em cookie `httpOnly`.
- Cadastro público fechado após o bootstrap.
- O primeiro usuário cria o workspace pessoal. O segundo entra por convite.
- Tentativas repetidas de login usam o lockout do ASP.NET Core Identity: 5 falhas bloqueiam o acesso por 15 minutos.
- Convite para e-mail já cadastrado exige a senha atual desse usuário.

## Frontend

Angular standalone, signals, Reactive Forms e SCSS. Design system próprio. Angular Material apenas onde reduzir atrito. Gráficos ECharts entram na Fase 4.

A interface é em português brasileiro, com formatação monetária `pt-BR` e estados vazios sem valores fictícios.

## Leitura e escrita

Consultas GET não alteram dados financeiros. Recategorização, faturas, parcelas, sugestões de conciliação e reabertura de mês fechado ocorrem em operações de escrita, como confirmação de importação, atribuição de categoria e alteração de cartão. O status exibido da fatura pode ser recalculado na leitura a partir da data corrente, sem gravar essa mudança.

A importação valida destino por documento, preserva o mapeamento de colunas de CSV e XLSX e reavalia duplicidades na confirmação sob bloqueio transacional do workspace.

Natureza, categoria e conciliação são decisões distintas. Pagamento de fatura e transferência interna não duplicam despesa. A descrição original do documento permanece depois da correção manual.

A fatura do cartão guarda competência, datas importadas, total declarado e total calculado. O pagamento é associado a uma fatura específica. Parcelamentos mantêm o plano original e só projetam parcelas ainda não lançadas. O limite disponível exibido é uma estimativa com data de referência.

O dashboard escolhe competência ou caixa de forma explícita. A data da compra permanece no lançamento. Intervalo de datas não expande o mês da fatura. Saldo usa a data de referência do período, e comparação sem documentos no período anterior não vira despesa zero.

Os relatórios mensais e anuais reutilizam esses totais. Cada linha aponta para o lançamento, a categoria e o documento de origem. PDF, CSV e JSON são gerados na leitura e não gravam dados financeiros.

O orçamento compara limites gravados com o realizado da competência. Sem valor salvo, o sistema não inventa teto. Aportes usam o líquido externo. A consulta do orçamento não grava dados.

A carteira de investimentos usa a posição vigente de cada conta e data. Uma nova posição completa da mesma conta e data só substitui a anterior com confirmação explícita. A rentabilidade usa o patrimônio financeiro e desconta aportes líquidos externos entre as datas das posições. O histórico de movimentações reconstrói lançamentos confirmados e reclassifica a natureza na leitura. A consulta da carteira não grava dados.

O patrimônio líquido soma bens avaliados, a carteira por referência e transferências em trânsito com investimentos, e subtrai os passivos. Conta corrente e poupança não entram no total. A consulta histórica usa a data de referência, inclusive para cadastros depois desativados. A consulta do patrimônio não grava dados.

As metas usam acompanhamento automático quando despesas, aportes, patrimônio ou passivos já confirmados bastam. Despesa e aporte só ficam atingidos depois da cobertura e do fechamento. Qualitativas e recorrentes ficam no acompanhamento manual até a data de referência. A consulta das metas não grava dados.

O backup empacota o dump do PostgreSQL e os documentos originais da instalação inteira. A listagem não grava dados e ignora pacotes incompletos. A administração global fica com o responsável enquanto existir um único workspace. A restauração valida o pacote em banco temporário, aplica as migrations atuais nesse banco descartável, substitui o estado atual e só então aplica as migrations no banco definitivo. Os documentos ficam em `current` dentro de um diretório pai persistente; a troca usa subpastas do mesmo volume. A criação publica o zip só depois da gravação completa. Em falha dupla, a cópia de emergência e `restore.lock` permanecem até a recuperação manual. Os arquivos de backup não entram no Git.

## Infraestrutura local

Docker Compose sobe o PostgreSQL. A API e o client Angular rodam no host durante o desenvolvimento. No perfil `full`, a API persiste o volume de arquivos em `/data/files` e os backups em `/data/backups`. Dockerfiles ficam preparados para hospedagem futura no Render (API e banco) e na Vercel (frontend). Não há deploy nesta etapa.

## Segurança

- Endpoints protegidos por padrão.
- Segredos fora do Git.
- Logs sem descrições, valores, CPF, contas ou cartões.
- Upload futuro com limite de tamanho e validação de tipo.
- Nunca armazenar senhas bancárias.
- Documentos financeiros reais nunca entram no repositório.
- Backups ficam no armazenamento da API, na pasta `backups/` no desenvolvimento local, e também não entram no repositório.
- Restauração exige confirmação, rejeita caminhos inválidos e só troca o estado atual depois da conferência isolada do pacote, inclusive hashes e migrations em banco descartável.
- Durante a restauração, novas escritas ficam bloqueadas. A restauração deve ser feita sem o outro usuário operando o sistema.
- Em falha dupla, a cópia de emergência e o bloqueio persistente permanecem até a recuperação manual descrita em `docs/backup-manual-recovery.md`.
- A administração global dos backups permanece bloqueada quando houver mais de um workspace, até existir autorização de administrador da instalação.
