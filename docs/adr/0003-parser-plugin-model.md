# ADR 0003 — Parsers como plugins declarativos

## Status

Aceito

## Contexto

Cada instituição e documento possui estrutura própria. Novos formatos, inclusive Inter PJ no futuro, devem entrar sem modificar as regras centrais.

## Decisão

Cada parser implementa `IDocumentParser` e declara:

- instituição
- tipo de documento
- formato
- versão de layout

Um detector pontua os parsers candidatos. Sem confiança suficiente, o usuário escolhe instituição, conta e tipo.

Formatos estruturados (OFX, CSV e XLSX) têm prioridade sobre PDF quando disponíveis.

## Consequências

- O núcleo de importação permanece estável.
- Parsers específicos só serão escritos com layouts observados em amostra.
- Layouts bancários não serão inventados.
