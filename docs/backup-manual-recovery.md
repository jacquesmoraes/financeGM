# Recuperação manual de backup

Este procedimento vale quando a restauração falha e a recuperação automática também falha. A instalação fica bloqueada para novas gravações até a recuperação manual.

A restauração normal deve ser feita sem o outro usuário operando o sistema. O bloqueio atual impede novas escritas durante a troca, mas não cancela requisições que já tinham começado.

## O que permanece depois da falha dupla

- A cópia de emergência em `backups/emergency/{slot}/`, com `rollback.dump`, `documents/` e `status.json`.
- O arquivo `backups/restore.lock`, que mantém o bloqueio mesmo depois de reiniciar a API.
- Consultas GET e o login continuam disponíveis para inspeção.

No perfil Docker `full`, esses arquivos ficam no volume `/data/backups`.

## Procedimento

1. Pare a API. Não inicie outra instância enquanto a recuperação não terminar.
2. Confirme que `emergency/{slot}/rollback.dump` e `emergency/{slot}/documents/` existem e que `status.json` indica `preserved`.
3. Restaure o dump de emergência no banco da instalação, no mesmo PostgreSQL usado pela API.
4. Substitua o conteúdo de `current` pelos documentos de `emergency/{slot}/documents/`, conferindo os hashes quando possível.
5. Remova `restore.lock` somente depois de o banco e os documentos anteriores estarem no lugar.
6. Inicie a API. A inicialização aplica as migrations atuais se o bloqueio já tiver sido removido.
7. Entre no sistema, confira contas, lançamentos e a abertura de um documento original.
8. Só então apague a cópia de emergência, se a conferência estiver correta.

Não apague `restore.lock` nem a cópia de emergência antes de concluir os passos 3 e 4.

## Limitações conhecidas

- O bloqueio é local desta instalação. Não há controle distribuído nem suporte a várias instâncias da API.
- Requisições de escrita já iniciadas antes da restauração não são canceladas.
- Interrupção abrupta no meio da troca pode deixar `previous-*` ou `incoming-*`; a inicialização recupera `current` ausente a partir de `previous-*`, mas não reconstrói todos os cenários possíveis.
- A recuperação manual não é automática e não escolhe sozinha entre o dump restaurado e o dump de emergência.

## Riscos residuais

- Se a cópia de emergência for apagada antes da recuperação, o estado anterior pode ficar indisponível.
- Se `restore.lock` for removido com banco e documentos ainda inconsistentes, o sistema pode voltar a aceitar gravações sobre um estado incompleto.
- Um backup gerado por versão futura do esquema pode ser recusado na conferência isolada ou na aplicação das migrations atuais.
