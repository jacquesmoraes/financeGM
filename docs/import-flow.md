# Fluxo de importação

A importação é o principal módulo do sistema. A Fase 2 entrega upload, hash, detecção, parsers, prévia, confirmação e reversão. A Fase 3 acrescenta categorização por regras, revisão de pendências e sugestão de conciliação.

## Etapas

1. Upload de um ou mais documentos.
2. Cálculo do hash SHA-256 e validação de tipo e tamanho.
3. Identificação automática da instituição, do tipo e da versão de layout.
4. Seleção manual quando a identificação não for confiável.
5. Extração pelo parser específico.
6. Normalização de datas, valores e descrições.
7. Validação de saldos e totais, quando o arquivo informar esses valores.
8. Identificação de possíveis duplicidades.
9. Identificação de transferências internas e pagamentos de fatura.
10. Categorização automática com pontuação de confiança.
11. Prévia da importação.
12. Revisão de inconsistências.
13. Confirmação transacional.
14. Persistência, competência do cartão, faturas, parcelas projetadas e atualização do fechamento mensal.

O usuário pode cancelar a prévia. O cancelamento apaga o lote, os registros extraídos e o arquivo original. Uma importação confirmada pode ser revertida: os lançamentos ficam estornados, a auditoria permanece e o lote some da lista. Cancelamento e reversão liberam o reenvio do mesmo arquivo.

A consulta da prévia apenas lê o lote. A categorização ocorre no envio, na escolha de destino, no mapeamento de colunas e na atribuição manual de categoria.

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
- Mesma data, descrição e valor geram suspeita, nunca exclusão automática nem restrição única.
- Duplicidade suspeita nasce desmarcada. O usuário inclui o item só se o lançamento for legítimo.
- Documento com o mesmo hash fica bloqueado enquanto houver prévia ou importação confirmada. Cancelamento e reversão apagam o lote e liberam o reenvio.
- A lista de importações mostra as prévias. As confirmadas ficam ocultas até o usuário pedir para mostrá-las.
- Linhas inválidas de CSV, XLSX, OFX e PDF institucional aparecem na prévia com número da linha ou página, conteúdo e motivo.
- Linha não interpretada impede a confirmação até ser revisada ou ignorada explicitamente.
- Extrato exige conta; fatura exige cartão. Movimentação de investimento exige conta de investimento.
- Cada documento do lote tem destino, tipo, mapeamento de colunas e pendências próprios. Envio com vários arquivos não reutiliza um único destino.
- Instituição identificada no documento precisa coincidir com a instituição da conta ou do cartão, salvo confirmação explícita do usuário.
- O mapeamento de colunas escolhido pelo usuário é preservado para CSV e XLSX e pode incluir coluna de saldo.
- No extrato, o sinal sugere receita ou despesa, mas PIX, TED e transferência genérica ficam pendentes até revisão. Pagamento de fatura reconhecido no texto vira pagamento, não despesa nova. Na fatura, compra vira despesa; crédito pode ser pagamento, estorno ou outro ajuste.
- Na fatura Amex do Bradesco, o crédito é marcado pelo traço após o valor. Quando o valor é curto, esse traço pode cair sozinho na linha seguinte e continua pertencendo ao lançamento anterior. Pagamento reconhecido no texto segue como pagamento; o demais crédito fica pendente de natureza até revisão.
- Na fatura OFX do Banco do Brasil, compra com moeda diferente de `CURDEF` é convertida pela cotação do próprio arquivo. A linha fica marcada como compra internacional. Se a cotação faltar, o valor original permanece e a prévia pede o valor em reais.
- Na fatura OFX sem saldo anterior, o total declarado (`LEDGERBAL`) é conferido com a soma das compras, tarifas e IOF, sem o pagamento da fatura anterior. Diferença impede a confirmação até o valor em reais da compra internacional ser ajustado na prévia.
- Totais de receita e despesa consideram apenas lançamentos já classificados. Transferências, pagamentos de fatura e itens `Other` ficam separados.
- Quando o OFX, o CSV ou o XLSX informa saldo inicial e saldo final, a prévia confere se o saldo inicial mais o movimento líquido fecha com o saldo final.
- O intervalo de cobertura do extrato vem de `DTSTART`/`DTEND` no OFX ou das datas de saldo anterior e saldo final no CSV. A primeira e a última movimentação não definem esse intervalo.
- Divergência de saldo aparece na prévia e impede a confirmação. Sem os dois saldos, o valor declarado é só exibido.
- Total de fatura declarado permanece separado do total calculado dos lançamentos extraídos. A soma das compras atuais só confere o total quando a fatura anterior foi paga ou quando o resumo declarado fecha com saldo anterior, créditos e compras.
- A confirmação reavalia duplicidades e usa bloqueio transacional por workspace. Fingerprint novo é independente de cultura; lançamentos antigos continuam reconhecidos pelo formato anterior.
- Depois da confirmação, a prévia do lote mostra a categoria e a pendência atuais do lançamento. Categorizar ou alterar a natureza na movimentação atualiza também o registro importado.
- A conferência usa todos os lançamentos extraídos do documento, inclusive duplicidades, e preserva o saldo original informado no arquivo.
- Com o dia de fechamento informado, a compra no cartão entra na competência da fatura correspondente.
- Parcelas são lidas da descrição quando o texto traz um marcador genérico como `n/m` ou `PARC n/m`.
- Parcelas futuras ficam projetadas e não entram como despesa realizada.
- PDF composto apenas por imagens deve informar a necessidade de OCR.
- Parsers institucionais cobrem apenas layouts observados em amostra local.
- Layouts bancários não serão inventados.
- Arquivos reais não entram no Git. Os testes usam documentos sintéticos.

## Parsers

Cada parser declara instituição, tipo de documento, formato e versão de layout. Novos parsers entram por registro, sem alterar as regras centrais de negócio.

Documentos previstos para o ambiente pessoal:

1. Extrato de conta corrente do Banco do Brasil
2. Fatura Mastercard do Banco do Brasil
3. Fatura American Express do Bradesco
4. Extrato de movimentações da XP Investimentos
5. Relatório de posição de investimentos da XP

Os layouts observados cobrem extrato e fatura Mastercard do BB via OFX/CSV genéricos, fatura Amex do Bradesco em PDF, movimentações da XP em CSV/OFX, posição da XP em XLSX e extrato/fatura do Inter. Planilhas XLSX tabulares usam o parser genérico e o mesmo mapeamento de colunas do CSV. A posição da XP reconhece a aba observada, as seções de fundos e ações e os totais declarados. A confirmação registra o documento sem criar lançamentos de caixa e grava a posição dos ativos reconhecidos. Se já existir posição vigente da mesma conta e data, a prévia compara as duas versões e a confirmação só substitui com autorização explícita. Seção sem layout observado marca a posição como incompleta até validação.
