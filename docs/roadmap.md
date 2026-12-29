# Planejamento

Este roteiro posiciona o que já existe, a etapa intermediária de correções e os requisitos ainda não implementados.

## Concluído

- Fase 1: autenticação, workspace, instituições, contas e cartões.
- Fase 2 inicial: upload, prévia, parsers genéricos OFX/CSV e extração de PDF.

## Etapa intermediária atual

Correções de segurança, confiabilidade de importação e integridade financeira sobre o que já existe. Não inclui categorização completa, faturas, parcelas, dashboards nem parsers institucionais.

## Fases seguintes

### Fase 2 restante

- Parsers institucionais depois de amostras anonimizadas, começando pelos documentos pessoais previstos.
- Contratos e testes do parser da fatura American Express do Bradesco.
- Validação de totais e saldos dos documentos, quando o arquivo trouxer esses valores. Divergência deve aparecer na prévia e não pode persistir em silêncio.

### Fase 3

- Categorização por regras.
- Conciliação de transferências internas e pagamentos de fatura.
- Rastreabilidade inicial: documento original → registro extraído → lançamento → categoria.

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
