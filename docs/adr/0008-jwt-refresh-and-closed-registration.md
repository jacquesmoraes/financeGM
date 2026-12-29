# ADR 0008 — JWT, refresh token e cadastro fechado

## Status

Aceito

## Contexto

O sistema manipula dados financeiros pessoais de um núcleo familiar reduzido. Cadastro público aumentaria a superfície de ataque sem benefício.

## Decisão

- Autenticação com ASP.NET Core Identity e JWT Bearer.
- Access token de curta duração.
- Refresh token em cookie `httpOnly`, `Secure` em produção e `SameSite=Lax`.
- Bootstrap único: o primeiro usuário cria o workspace pessoal.
- Cadastro posterior somente por convite.
- Endpoints autenticados por padrão.

## Consequências

- O segundo membro entra por convite emitido pelo owner.
- O client Angular renova a sessão sem armazenar o refresh token em `localStorage`.
- CORS local precisa permitir credenciais apenas para a origem do client.
