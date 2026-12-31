# Bibliotecas

## Backend e persistência

| Biblioteca | Uso | Licença |
| --- | --- | --- |
| ASP.NET Core 10 | API | MIT |
| Entity Framework Core 10 | ORM | MIT |
| Npgsql.EntityFrameworkCore.PostgreSQL | Provider PostgreSQL | PostgreSQL License |
| ASP.NET Core Identity | Usuários | MIT |
| JWT Bearer | Autenticação | MIT |
| FluentValidation | Validação | Apache 2.0 |
| xUnit | Testes | Apache 2.0 |
| Testcontainers.PostgreSql | Testes de integração | MIT |

O OpenAPI é gerado pelo suporte nativo do .NET 10, com Swagger UI.

## Importação (Fase 2)

| Biblioteca | Uso | Licença |
| --- | --- | --- |
| PdfPig | Extração de texto e posição em PDF | Apache 2.0 |
| CsvHelper | Leitura de CSV | MS-PL / Apache 2.0 |
| OfxNet | Leitura de OFX | MIT |
| ClosedXML | Leitura de XLSX | MIT |

iText não será usado por causa da licença AGPL. Serviços pagos de PDF estão fora do escopo.

PdfPig não realiza OCR. PDFs somente imagem serão sinalizados para tratamento posterior.

## Categorização (Fase 3)

A correspondência aproximada usará implementação própria ou `Raffinert.FuzzySharp` (MIT), com pré-processamento que preserve caracteres do português.

`ITransactionCategorizationProvider` permanece no domínio. Integração com IA só poderá ocorrer depois, com autorização explícita, e o sistema deve funcionar integralmente sem ela.

## Frontend

| Biblioteca | Uso |
| --- | --- |
| Angular 22 | SPA |
| TypeScript 6 | Tipagem |
| ECharts + ngx-echarts 22 | Gráficos a partir da Fase 4 |
| Angular Material | Uso pontual |

## Relatórios (Fase 7)

| Biblioteca | Uso | Licença |
| --- | --- | --- |
| QuestPDF | Geração do PDF dos relatórios | Community License, uso pessoal deste sistema |

QuestPDF não é licença OSI. A Community License cobre o uso pessoal desta aplicação. PDFsharp a partir de 6.5 passou a AGPL e não é usado.

## Infraestrutura

- Git
- Docker e Docker Compose
- PostgreSQL 17
- `pg_dump` e `pg_restore` do PostgreSQL, no PATH ou no container do banco
- Node.js compatível com Angular 22
