# ADR 0020 — Backup e restauração

## Status

Aceito

## Contexto

A etapa de segurança antes de hospedagem pede backup e restauração do PostgreSQL e dos documentos originais. Os backups não entram no Git e os testes automatizados não usam dados reais.

## Decisão

- O backup gera um zip com manifesto, dump customizado do PostgreSQL e a cópia dos documentos originais.
- Somente o responsável do workspace pode criar, listar, baixar, apagar e restaurar backups.
- A listagem GET é somente leitura. Criação, exclusão e restauração são operações de escrita.
- A restauração exige confirmação explícita e rejeita caminhos inválidos no zip.
- Os arquivos ficam na pasta local `backups/`, fora do Git. O sistema conserva os 10 backups mais recentes.
- O dump usa `pg_dump`/`pg_restore`. No desenvolvimento local, a API pode executar essas ferramentas no container do PostgreSQL.
- Os testes usam apenas dados sintéticos.

## Consequências

- A restauração substitui o banco e os documentos atuais. A sessão pode precisar ser renovada.
- Open Finance continua fora desta etapa.
- Hospedagem continua depois desta etapa de segurança.
