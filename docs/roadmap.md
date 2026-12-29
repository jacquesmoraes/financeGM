# Planejamento

Este roteiro posiciona o que já existe, a etapa intermediária de correções e os requisitos ainda não implementados.

## Concluído

- Fase 1: autenticação, workspace, instituições, contas e cartões.
- Fase 2 inicial: upload, prévia, parsers genéricos OFX/CSV e extração de PDF.
- Etapa intermediária: correções de segurança, confiabilidade de importação e integridade financeira.
- Fase 2: validação de totais e saldos em OFX/CSV, quando o arquivo trouxer esses valores. Divergência aparece na prévia e não persiste em silêncio.

- Fase 2: parsers institucionais dos layouts observados, com o relatório de posição da XP ainda pendente de amostra.
- Fase 3: categorias, regras, revisão de pendências, conciliação sugerida e rastreabilidade inicial.

## Fases seguintes

### Fase 2 restante

- Relatório de posição de investimentos da XP, quando houver amostra.

### Fase 3

Concluída nesta etapa: categorização por regras, revisão de pendências, conciliação de transferências e pagamentos de fatura, e rastreabilidade documento → registro → lançamento → categoria.

### Fase 4

- Movimentações com filtros, categorias e revisão.
- Indicadores reais da visão geral, sem valores fictícios.

### Fase 5

- Faturas, competência do cartão, parcelas e projeções.

### Fase 6

- Fechamento mensal: documentos esperados, importados, instituições pendentes, revisões, divergências, status, data e responsável.
- Qualidade dos dados: percentual categorizado, duplicidades pendentes, inconsistências, documentos sem interpretação, movimentações sem conciliação e cobertura documental do mês.
- Um mês só pode ser considerado completo com documentos esperados conferidos, não apenas porque existem lançamentos.

### Fase 7

- Relatórios mensais e anuais.
- Rastreabilidade completa até o relatório: documento → registro → lançamento → categoria → relatório.

### Segurança contínua, antes de qualquer hospedagem

- Backup e restauração do PostgreSQL e dos documentos originais.
- Os backups não entram no Git e não usam dados reais em testes automatizados.

## Fora desta etapa

Patrimônio, investimentos, orçamento, metas e Open Finance continuam depois da estabilização das fases acima.
