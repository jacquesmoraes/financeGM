# ADR 0015 — Relatórios mensais e anuais

## Status

Aceito

## Contexto

A Fase 7 pede relatórios mensais e anuais, exportação em PDF e portabilidade da base de movimentações. Patrimônio e metas ainda não existem. Os totais do dashboard já distinguem competência e caixa.

## Decisão

- O relatório reutiliza os mesmos totais, comparação e critério de data da visão geral. Não há um segundo cálculo paralelo.
- Relatório mensal e anual ficam em consultas GET somente leitura.
- Cada linha do relatório aponta para o lançamento, a categoria e o documento de origem.
- PDF usa QuestPDF sob Community License, adequada ao uso pessoal deste sistema. PDFsharp a partir de 6.5 passou a AGPL e não entra.
- CSV e JSON exportam a base confirmada do período, com identificadores de rastreio.
- Sem orçamento gravado, a seção correspondente permanece indisponível. Sem posição confirmada, a carteira também fica indisponível. Patrimônio e metas aparecem como seções indisponíveis, sem valores fictícios.
- Backup e restauração do PostgreSQL e dos arquivos originais continuam para a etapa de segurança antes de hospedagem.

## Consequências

- Relatórios parciais permanecem sinalizados enquanto houver pendência, documento faltante ou mês aberto.
- A tela de Relatórios deixa de ser um aviso vazio e passa a gerar o documento do período escolhido.
