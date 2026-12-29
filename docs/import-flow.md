# Fluxo de importação

A importação é o principal módulo do sistema. A Fase 2 entrega upload, hash, detecção, parsers genéricos de OFX/CSV, extração PdfPig, prévia, confirmação e reversão. Categorização e conciliação de transferências ficam para a Fase 3. Parsers de BB, Bradesco e XP dependem de amostras anonimizadas.

## Etapas

1. Upload de um ou mais documentos.
2. Cálculo do hash SHA-256 e validação de tipo e tamanho.
3. Identificação automática da instituição, do tipo e da versão de layout.
4. Seleção manual quando a identificação não for confiável.
5. Extração pelo parser específico.
6. Normalização de datas, valores e descrições.
7. Validação de saldos e totais.
8. Identificação de possíveis duplicidades.
9. Identificação de transferências internas e pagamentos de fatura.
10. Categorização automática com pontuação de confiança.
11. Prévia da importação.
12. Revisão de inconsistências.
13. Confirmação transacional.
14. Persistência e atualização dos indicadores.

O usuário pode cancelar a prévia. Uma importação confirmada pode ser revertida, mantendo auditoria.

## Resumo da prévia

- Movimentações encontradas
- Movimentações novas
- Duplicidades
- Movimentações categorizadas
- Movimentações pendentes
- Total de receitas
- Total de despesas
- Total de transferências
- Inconsistências

## Regras

- Nenhum lançamento vira transação definitiva antes da confirmação.
- Inconsistência relevante impede persistência silenciosa do item.
- Mesma data, descrição e valor geram suspeita, nunca exclusão automática.
- PDF composto apenas por imagens deve informar a necessidade de OCR.
- Parsers de instituições só serão escritos após amostras anonimizadas.
- Layouts bancários não serão inventados.

## Parsers

Cada parser declara instituição, tipo de documento, formato e versão de layout. Novos parsers entram por registro, sem alterar as regras centrais de negócio.

Documentos previstos para o ambiente pessoal:

1. Extrato de conta corrente do Banco do Brasil
2. Fatura Mastercard do Banco do Brasil
3. Fatura American Express do Bradesco
4. Extrato de movimentações da XP Investimentos
5. Relatório de posição de investimentos da XP

O Banco Inter PJ fica preparado para o futuro, sem implementação nesta etapa.
