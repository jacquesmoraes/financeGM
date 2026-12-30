# ADR 0010 — Confiabilidade das importações

## Status

Aceito

## Contexto

O lote de importação reutilizava um destino e formulários compartilhados. Parsers OFX e PDF ainda podiam descartar linhas em silêncio. A fatura Amex usava a data corrente quando o vencimento não era lido. A confirmação não reavaliava duplicidades e dois envios simultâneos do mesmo arquivo podiam passar pela checagem de hash.

## Decisão

- Cada documento do lote tem instituição, tipo, conta, cartão, mapeamento CSV e pendências próprios.
- Envio com vários arquivos não aplica um destino único ao lote.
- Destino incompatível com tipo de documento, tipo de conta ou instituição identificada é recusado, salvo confirmação explícita quando a instituição divergir.
- Linhas não interpretadas entram na prévia com linha ou página, conteúdo e motivo. A confirmação fica bloqueada até revisão ou exclusão explícita.
- Data ausente no PDF da fatura Amex gera pendência. A data corrente não substitui o vencimento.
- Total declarado da fatura permanece separado do total calculado. A soma das compras atuais não confere o fechamento da fatura.
- Fingerprint novo usa cultura invariante e inclui moeda, direção, competência e parcelamento. Duplicidade com lançamentos antigos continua usando o formato anterior.
- Upload, confirmação, cancelamento e reversão serializam por workspace com bloqueio transacional no PostgreSQL.
- Layouts bancários continuam restritos ao que já foi observado em amostra.

## Consequências

- Um extrato e uma fatura no mesmo lote podem seguir para destinos diferentes.
- Fatura com linhas não reconhecidas não é confirmada como integralmente interpretada.
- Duas confirmações simultâneas de movimentos sobrepostos persistem o lançamento uma única vez, salvo inclusão explícita da suspeita.
- A composição completa da fatura Amex, com IOF, saldo anterior e compras internacionais, permanece pendente de amostra e não foi inventada.
