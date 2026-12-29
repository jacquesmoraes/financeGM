# ADR 0007 — Angular 22 e .NET 10

## Status

Aceito

## Contexto

O requisito pedia .NET 10 LTS e Angular 21 ou versão estável compatível, após consulta à documentação oficial.

Em 29/12/2026:

- .NET 10 é LTS, com suporte até novembro de 2028.
- Angular 22 é a versão ativa.
- Angular 21 está em LTS até junho de 2027.
- Angular 22 exige Node.js `^22.22.3 || ^24.15.0 || ^26.0.0`.

## Decisão

- Backend: .NET 10 LTS, conforme o requisito.
- Frontend: Angular 22.3.x, versão estável ativa.
- Atualizar o Node.js local quando a versão instalada for inferior ao mínimo do Angular 22.

## Consequências

- O frontend acompanha a versão ativa e o ecossistema `ngx-echarts@22`.
- O backend permanece na LTS pedida, sem migrar para .NET 11 nesta etapa.
