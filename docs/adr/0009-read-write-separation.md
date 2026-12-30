# ADR 0009 — Separação entre leitura e escrita

## Status

Aceito

## Contexto

Consultas GET do dashboard, das movimentações, dos cartões, da prévia de importação e do fechamento mensal gravavam no banco. Abrir uma tela recategorizava lançamentos, reconstruía faturas, apagava e recriava planos de parcelamento e podia reabrir um mês fechado.

## Decisão

- Consultas GET apenas leem o estado persistido.
- Recategorização, reconstrução de faturas e parcelas, sugestão de conciliação e reabertura de mês ocorrem em operações de escrita explícitas.
- A confirmação e a reversão de importação, a alteração de cartão e a atribuição de categoria atualizam os dados derivados.
- O status da fatura pode ser recalculado na leitura para refletir a data corrente, sem persistir essa atualização.
- O catálogo de categorias é garantido no bootstrap, na inicialização da API e nos fluxos de escrita de importação.

## Consequências

- Abrir o dashboard ou a tela de cartões deixa de alterar competências, faturas ou planos.
- Dados derivados ficam estáveis entre consultas.
- A reconstrução dos planos de parcelamento ocorre na escrita e atualiza o plano existente, sem apagar e recriar todos os identificadores.
