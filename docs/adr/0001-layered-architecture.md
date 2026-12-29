# ADR 0001 — Arquitetura em camadas

## Status

Aceito

## Contexto

O sistema precisa crescer por fases, com importação, conciliação, dashboards e patrimônio, sem complexidade desnecessária para uso familiar.

## Decisão

Usar arquitetura em camadas:

- Core
- Application
- Infrastructure
- API
- Client Angular

Evitar CQRS, mediadores obrigatórios e abstrações genéricas além do necessário. Casos de uso ficam em serviços de aplicação.

## Consequências

- Regras de negócio permanecem independentes de HTTP e EF Core.
- Parsers e persistência podem evoluir sem alterar o domínio.
- A solução permanece compreensível para manutenção pessoal.
