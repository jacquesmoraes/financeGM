# ADR 0020 — Backup e restauração

## Status

Aceito. Atualizado na Etapa 1 da estabilização após a revisão `b4b4369` e nas correções complementares seguintes.

## Contexto

A etapa de segurança antes de hospedagem pede backup e restauração do PostgreSQL e dos documentos originais. Os backups não entram no Git e os testes automatizados não usam dados reais.

A auditoria do commit `2f2e7ca` mostrou que a restauração validava só o manifesto e o dump, restaurava o banco e só então substituía os documentos. A falta da pasta `documents/` podia deixar o banco restaurado e os originais apagados. O backup também é da instalação inteira, enquanto a autorização usava apenas o papel de responsável do workspace.

A avaliação do commit `b4b4369` confirmou que o perfil Docker `full` montava o volume no próprio diretório de documentos, que a troca tentava renomear esse ponto de montagem, que a cópia de emergência era apagada mesmo em falha dupla e que um backup criado podia nascer acima do limite restaurável.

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
- A restauração extrai o zip para uma pasta isolada, confere manifesto, integridade do dump, quantidade e hashes dos arquivos, restaura o dump em um banco temporário, aplica as migrations da versão atual nesse banco descartável e compara `StoragePath` e `Sha256` com os originais. O banco real não é usado nessa conferência.
- Backup sem documentos é aceito quando o banco restaurado não referencia originais e o pacote não contém arquivos. Falta de documento referenciado é pacote incompleto.
- Os documentos originais ficam em `current`, dentro de um diretório pai persistente. A troca usa `incoming-*` e `previous-*` no mesmo volume. O ponto de montagem não é renomeado.
- Instalações existentes com arquivos no layout antigo são migradas na inicialização só depois de copiar e conferir hashes. O histórico financeiro não é inventado nem reescrito nessa migração de pastas.
- Só depois da conferência isolada o sistema grava uma cópia de emergência durável do banco e dos documentos atuais, restaura o banco e troca os documentos. Se qualquer etapa falhar, o banco e os documentos anteriores são recuperados.
- Depois de restaurar o banco definitivo, a API aplica as migrations atuais antes de liberar o uso. Se essa aplicação falhar, a restauração é tratada como falha e o estado anterior é recuperado.
- A criação grava o zip em arquivo temporário, usa nome único e só publica o backup depois da conclusão bem-sucedida. Arquivo incompleto não entra na listagem nem na retenção.
- Os limites de criação e restauração vêm da mesma configuração. O teto padrão do zip continua 200.000.000 bytes, com margem para o envelope multipart.
- Em falha dupla, a cópia de emergência permanece em `backups/emergency/{slot}`, a API grava `backups/restore.lock` e novas escritas ficam bloqueadas até a recuperação manual. Consultas GET e o login continuam disponíveis. O procedimento está em `docs/backup-manual-recovery.md`.
- Durante a restauração, novas escritas da API ficam bloqueadas. Consultas GET continuam disponíveis. A restauração deve ser feita sem o outro usuário operando o sistema.
- Os originais atuais não são apagados antes de o novo conjunto estar preparado e conferido por hash.
- A criação recusa zip acima do limite configurado. A restauração aceita o mesmo teto de arquivo. Um pacote inválido ou irrestaurável não entra na retenção e não substitui a última cópia válida. A retenção conserva no mínimo a cópia mais recente.
- Os testes de restauração usam apenas base isolada ou Compose descartável. Não há restauração de teste sobre a base real.
- No perfil Docker `full`, o volume de arquivos é montado em `/data/files` e os backups em `/data/backups`. A restauração Docker só é considerada liberada depois da validação isolada de A1 e A2. A3 também precisa estar resolvido antes de produção.
- O contexto de build Docker ignora `bin/`, `obj/` e artefatos locais do ambiente Windows.

## Consequências

- A restauração substitui o banco e os documentos atuais. A sessão pode precisar ser renovada.
- A localização dos arquivos é o armazenamento da API, não uma cópia apenas neste computador.
- Open Finance continua fora desta etapa.
- Hospedagem continua depois desta etapa de segurança.
- Recuperação independente usa o dump e os documentos da cópia de emergência preservada, fora da instalação em uso.
- Esta instalação tem dois usuários, uma instância e baixo volume. Não há máquina de estados completa de restauração, controle distribuído, nem recuperação automática de toda interrupção abrupta.
- Riscos residuais: remover `restore.lock` cedo demais, perder a cópia de emergência, ou gravar sobre um estado ainda inconsistente.
- A hospedagem, quando ocorrer, deverá incluir backup automático diário, cópia externa criptografada, política de retenção e teste periódico de restauração.
