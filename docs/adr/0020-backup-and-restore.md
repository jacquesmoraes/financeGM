# ADR 0020 — Backup e restauração

## Status

Aceito. Atualizado na Etapa A da correção de auditoria.

## Contexto

A etapa de segurança antes de hospedagem pede backup e restauração do PostgreSQL e dos documentos originais. Os backups não entram no Git e os testes automatizados não usam dados reais.

A auditoria do commit `2f2e7ca` mostrou que a restauração validava só o manifesto e o dump, restaurava o banco e só então substituía os documentos. A falta da pasta `documents/` podia deixar o banco restaurado e os originais apagados. O backup também é da instalação inteira, enquanto a autorização usava apenas o papel de responsável do workspace.

## Decisão anterior

- O backup gera um zip com manifesto, dump customizado do PostgreSQL e a cópia dos documentos originais.
- Somente o responsável do workspace pode criar, listar, baixar, apagar e restaurar backups.
- A listagem GET é somente leitura. Criação, exclusão e restauração são operações de escrita.
- A restauração exige confirmação explícita e rejeita caminhos inválidos no zip.
- Os arquivos ficam na pasta local `backups/`, fora do Git. O sistema conserva os 10 backups mais recentes.
- O dump usa `pg_dump`/`pg_restore`. No desenvolvimento local, a API pode executar essas ferramentas no container do PostgreSQL.
- Os testes usam apenas dados sintéticos.

## Decisão atual

- O backup continua global da instalação: banco, usuários e documentos originais. A interface declara esse alcance.
- Enquanto a autorização depender do papel de responsável do workspace, a administração global dos backups só ocorre quando existe exatamente um workspace. A criação de um segundo workspace não concede esse acesso.
- Antes da operação multiworkspace, é obrigatório um administrador da instalação ou solução equivalente.
- O manifesto atual é `familyfinance-backup-v2`, com hash do dump, inventário dos documentos e indicação explícita de backup sem documentos. Pacotes `familyfinance-backup-v1` completos continuam restauráveis.
- A restauração extrai o zip para uma pasta isolada, confere manifesto, integridade do dump, quantidade e hashes dos arquivos, restaura o dump em um banco temporário e compara `StoragePath` e `Sha256` com os originais. O banco real não é usado nessa conferência.
- Backup sem documentos é aceito quando o banco restaurado não referencia originais e o pacote não contém arquivos. Falta de documento referenciado é pacote incompleto.
- Só depois dessa conferência o sistema copia o estado atual, restaura o banco e troca os documentos. Se qualquer etapa falhar, o banco e os documentos anteriores são recuperados.
- Os originais atuais não são apagados antes de o novo conjunto estar preparado.
- Os testes de restauração usam apenas a base isolada dos testes. Não há restauração de teste sobre a base real.
- No perfil Docker `full`, uploads e backups usam volumes persistentes.

## Consequências

- A restauração substitui o banco e os documentos atuais. A sessão pode precisar ser renovada.
- A localização dos arquivos é o armazenamento da API, não uma cópia apenas neste computador.
- Open Finance continua fora desta etapa.
- Hospedagem continua depois desta etapa de segurança.
