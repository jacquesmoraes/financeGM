# Family Finance

Sistema web de gestão financeira familiar. A alimentação dos dados ocorre por importação de extratos, faturas e relatórios, sem Open Finance.

A fundação cobre autenticação, workspace, contas e cartões. A importação aceita OFX/CSV/PDF/XLSX, com parsers para os layouts observados de BB, Bradesco Amex, XP e Inter, inclusive a posição da XP em XLSX. Categorização, conciliação, dashboard, despesas, faturas, fechamento mensal, relatórios, orçamento, investimentos, patrimônio, metas e backup já usam apenas lançamentos confirmados.

## Stack

- Backend: .NET 10, ASP.NET Core, EF Core, PostgreSQL, Identity, JWT
- Frontend: Angular 22, TypeScript, Signals, SCSS
- Infra local: Docker Compose

## Pré-requisitos

- .NET SDK 10
- Node.js 22.22.3+, 24.15+ ou 26+
- Docker Desktop

## Subir o ambiente

```powershell
docker compose up -d postgres
```

O PostgreSQL local fica em `localhost:5433` para não conflitar com outras instâncias na porta 5432. O perfil `full` sobe também a API, com o volume de arquivos em `/data/files` e os backups em `/data/backups`. Os documentos originais ficam em `current` dentro do diretório pai.

```powershell
dotnet restore
dotnet ef database update --project src/FamilyFinance.Infrastructure --startup-project src/FamilyFinance.API
dotnet run --project src/FamilyFinance.API
```

Em outro terminal:

```powershell
cd src/FamilyFinance.Client
npm install
npm start
```

- API: http://localhost:5080
- Swagger: http://localhost:5080/swagger
- Client: http://localhost:4200

Na primeira execução, crie o usuário inicial e o workspace pessoal. O segundo membro entra por convite.

## Testes

```powershell
dotnet test
```

Os testes de integração usam Testcontainers e precisam do Docker em execução.

## Documentação

- [Arquitetura](docs/architecture.md)
- [Modelagem](docs/domain-model.md)
- [Fluxo de importação](docs/import-flow.md)
- [Bibliotecas](docs/libraries.md)
- [Decisões arquiteturais](docs/adr)
- [Competência, caixa e dashboard](docs/adr/0013-dashboard-competence-and-cash.md)
- [Orçamento familiar](docs/adr/0016-family-budget.md)
- [Carteira de investimentos](docs/adr/0017-investment-portfolio.md)
- [Planejamento](docs/roadmap.md)

## Segurança

- Não commitar documentos financeiros reais.
- Não armazenar senhas bancárias.
- Não enviar documentos a serviços externos.
- Restaure backup sem o outro usuário operando o sistema. A recuperação manual depois de falha dupla está em [docs/backup-manual-recovery.md](docs/backup-manual-recovery.md).
