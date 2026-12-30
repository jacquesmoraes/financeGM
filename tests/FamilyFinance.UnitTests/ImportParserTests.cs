using System.Globalization;
using System.Text;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using FamilyFinance.Infrastructure.Import;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace FamilyFinance.UnitTests;

public sealed class ImportParserTests
{
    [Theory]
    [InlineData("10,50", 10.50)]
    [InlineData("-1.234,56", -1234.56)]
    [InlineData("R$ 20,00", 20.00)]
    [InlineData("15.10", 15.10)]
    public void Brazilian_money_parser_accepts_local_formats(string raw, decimal expected)
    {
        Assert.True(BrazilianMoneyParser.TryParse(raw, out var amount));
        Assert.Equal(expected, amount);
    }

    [Fact]
    public void Classifier_separates_statement_and_invoice_movements()
    {
        var outflow = TransactionClassifier.Classify(-10.50m);
        var other = TransactionClassifier.Classify(-10.50m, "OTHER");
        var income = TransactionClassifier.Classify(1000m, "OTHER");
        var payment = TransactionClassifier.Classify(-200m, "PAYMENT");
        var transfer = TransactionClassifier.Classify(-50m, "XFER");
        var invoicePurchase = TransactionClassifier.Classify(-10.50m, "PAYMENT", FinancialDocumentType.CreditCardInvoice);
        var invoicePayment = TransactionClassifier.Classify(200m, "CREDIT", FinancialDocumentType.CreditCardInvoice);

        Assert.Equal(TransactionKind.Expense, outflow.Kind);
        Assert.Equal(TransactionKind.Expense, other.Kind);
        Assert.Equal(TransactionKind.Income, income.Kind);
        Assert.Equal(TransactionKind.InvoicePayment, payment.Kind);
        Assert.Equal(TransactionKind.Transfer, transfer.Kind);
        Assert.Equal(TransactionKind.Expense, invoicePurchase.Kind);
        Assert.Equal(TransactionKind.InvoicePayment, invoicePayment.Kind);
        Assert.Equal(CashDirection.Outflow, outflow.Direction);
        Assert.Equal(CashDirection.Inflow, invoicePayment.Direction);
    }

    [Fact]
    public void Brazilian_date_parser_reads_day_month_year()
    {
        Assert.True(BrazilianDateParser.TryParse("15/01/2026", out var date));
        Assert.Equal(new DateOnly(2026, 1, 15), date);
    }

    [Fact]
    public void Brazilian_date_parser_reads_ofx_timestamp_with_timezone()
    {
        Assert.True(BrazilianDateParser.TryParse("20261201120000[-3:BRT]", out var date));
        Assert.Equal(new DateOnly(2026, 12, 1), date);
    }

    [Fact]
    public async Task Generic_csv_parser_reads_semicolon_file()
    {
        const string csv = """
            data;descricao;valor
            15/01/2026;Padaria;-10,50
            16/01/2026;Salario;1000,00
            """;

        var parser = new GenericCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.False(result.RequiresCsvMapping);
        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal("Padaria", result.Transactions[0].Description);
        Assert.Equal(TransactionKind.Other, result.Transactions[0].Kind);
    }

    [Fact]
    public async Task Generic_csv_parser_keeps_invalid_lines_for_preview()
    {
        const string csv = """
            data;descricao;valor
            15/01/2026;Padaria;-10,50
            xx/01/2026;Linha quebrada;abc
            """;

        var parser = new GenericCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Single(result.Transactions);
        Assert.NotNull(result.RejectedLines);
        Assert.Single(result.RejectedLines!);
        Assert.Equal(3, result.RejectedLines![0].LineNumber);
        Assert.Contains("Linha quebrada", result.RejectedLines[0].Content);
    }

    [Fact]
    public async Task Generic_csv_parser_reads_windows1252_headers()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var csv = "\"Data\",\"Histórico\",\"Valor\"\r\n\"01/12/2026\",\"Padaria\",\"-10.50\"\r\n\"30/11/2026\",\"Saldo Anterior\",\"-100.00\"\r\n\"31/12/2026\",\"S A L D O\",\"-90.00\"\r\n";
        var parser = new GenericCsvParser();
        await using var stream = new MemoryStream(Encoding.GetEncoding(1252).GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.False(result.RequiresCsvMapping);
        Assert.Single(result.Transactions);
        Assert.Equal("Padaria", result.Transactions[0].Description);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Contains("Histórico", result.CsvHeaders!);
        Assert.Equal(-100.00m, result.Balances?.OpeningBalance);
        Assert.Equal(-90.00m, result.Balances?.ClosingBalance);
        var check = DocumentBalanceCheck.Evaluate(
            result.Balances?.OpeningBalance,
            result.Balances?.ClosingBalance,
            result.Transactions.Select(x => x.SignedAmount));
        Assert.Equal(BalanceValidationStatus.Divergent, check.Status);
    }

    [Fact]
    public async Task Generic_csv_parser_requests_mapping_when_headers_are_unknown()
    {
        const string csv = """
            colA;colB;colC
            1;2;3
            """;

        var parser = new GenericCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "arquivo.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.True(result.RequiresCsvMapping);
        Assert.Empty(result.Transactions);
    }

    [Fact]
    public async Task Generic_ofx_parser_reads_standard_statement()
    {
        const string ofx = """
            OFXHEADER:100
            DATA:OFXSGML
            VERSION:102
            SECURITY:NONE
            ENCODING:UTF-8
            CHARSET:NONE
            COMPRESSION:NONE
            OLDFILEUID:NONE
            NEWFILEUID:NONE

            <OFX>
            <SIGNONMSGSRSV1>
            <SONRS>
            <STATUS><CODE>0<SEVERITY>INFO</STATUS>
            <DTSERVER>20260131120000
            <LANGUAGE>POR
            </SONRS>
            </SIGNONMSGSRSV1>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <TRNUID>1
            <STATUS><CODE>0<SEVERITY>INFO</STATUS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM>
            <BANKID>001
            <ACCTID>12345
            <ACCTTYPE>CHECKING
            </BANKACCTFROM>
            <BANKTRANLIST>
            <DTSTART>20260101
            <DTEND>20260131
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>20260115
            <TRNAMT>-10,50
            <FITID>ABC1
            <MEMO>Padaria
            </STMTTRN>
            </BANKTRANLIST>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var parser = new GenericOfxParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ofx));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal("BB", result.InstitutionCode);
        Assert.Single(result.Transactions);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal("ABC1", result.Transactions[0].ExternalId);
        Assert.Equal(TransactionKind.Expense, result.Transactions[0].Kind);
    }

    [Fact]
    public async Task Generic_csv_parser_reads_declared_opening_and_closing_balances()
    {
        const string csv = """
            data;descricao;valor
            01/01/2026;Saldo Anterior;100,00
            15/01/2026;Padaria;-10,50
            31/01/2026;Saldo Final;89,50
            """;

        var parser = new GenericCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Single(result.Transactions);
        Assert.Equal(100.00m, result.Balances?.OpeningBalance);
        Assert.Equal(89.50m, result.Balances?.ClosingBalance);
        var check = DocumentBalanceCheck.Evaluate(
            result.Balances?.OpeningBalance,
            result.Balances?.ClosingBalance,
            result.Transactions.Select(x => x.SignedAmount));
        Assert.Equal(BalanceValidationStatus.Matched, check.Status);
    }

    [Fact]
    public async Task Generic_ofx_parser_reads_ledger_balance()
    {
        const string ofx = """
            OFXHEADER:100
            <OFX>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM><BANKID>001<ACCTID>12345</BANKACCTFROM>
            <BANKTRANLIST>
            <DTSTART>20260101
            <DTEND>20260131
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>20260115
            <TRNAMT>-10.50
            <FITID>ABC1
            <MEMO>Padaria
            </STMTTRN>
            </BANKTRANLIST>
            <LEDGERBAL>
            <BALAMT>89.50
            <DTASOF>20260131
            </LEDGERBAL>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var parser = new GenericOfxParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ofx));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal(89.50m, result.Balances?.ClosingBalance);
        Assert.Equal(new DateOnly(2026, 1, 31), result.Balances?.ClosingBalanceDate);
        Assert.Null(result.Balances?.OpeningBalance);
    }

    [Fact]
    public void Balance_check_detects_divergence_and_skips_when_balances_are_missing()
    {
        var matched = DocumentBalanceCheck.Evaluate(100m, 89.50m, [-10.50m]);
        var divergent = DocumentBalanceCheck.Evaluate(100m, 90m, [-10.50m]);
        var declaredOnly = DocumentBalanceCheck.Evaluate(null, 89.50m, [-10.50m]);
        var missing = DocumentBalanceCheck.Evaluate(null, null, [-10.50m]);

        Assert.Equal(BalanceValidationStatus.Matched, matched.Status);
        Assert.Equal(BalanceValidationStatus.Divergent, divergent.Status);
        Assert.Equal(0.50m, divergent.Divergence);
        Assert.Equal(BalanceValidationStatus.DeclaredOnly, declaredOnly.Status);
        Assert.Equal(BalanceValidationStatus.NotProvided, missing.Status);
    }

    [Fact]
    public async Task Generic_ofx_parser_reads_windows1252_charset()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        const string ofx = """
            OFXHEADER:100
            DATA:OFXSGML
            VERSION:102
            SECURITY:NONE
            ENCODING:USASCII
            CHARSET:1252
            COMPRESSION:NONE
            OLDFILEUID:NONE
            NEWFILEUID:NONE

            <OFX>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM>
            <BANKID>1
            <ACCTID>123
            <ACCTTYPE>CHECKING
            </BANKACCTFROM>
            <BANKTRANLIST>
            <DTSTART>20261201
            <DTEND>20261231
            <STMTTRN>
            <TRNTYPE>OTHER
            <DTPOSTED>20261201120000[-3:BRT]
            <TRNAMT>-10.50
            <FITID>ABC1
            <MEMO>Cartão
            </STMTTRN>
            </BANKTRANLIST>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var parser = new GenericOfxParser();
        await using var stream = new MemoryStream(Encoding.GetEncoding(1252).GetBytes(ofx));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal("BB", result.InstitutionCode);
        Assert.Single(result.Transactions);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal(new DateOnly(2026, 12, 1), result.Transactions[0].Date);
        Assert.Equal("Cartão", result.Transactions[0].Description);
    }

    [Fact]
    public async Task Generic_ofx_parser_reads_invariant_decimal_amounts()
    {
        const string ofx = """
            OFXHEADER:100
            DATA:OFXSGML
            VERSION:102
            SECURITY:NONE
            ENCODING:UTF-8
            CHARSET:NONE
            COMPRESSION:NONE
            OLDFILEUID:NONE
            NEWFILEUID:NONE

            <OFX>
            <SIGNONMSGSRSV1>
            <SONRS>
            <STATUS><CODE>0<SEVERITY>INFO</STATUS>
            <DTSERVER>20260131120000
            <LANGUAGE>POR
            </SONRS>
            </SIGNONMSGSRSV1>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <TRNUID>1
            <STATUS><CODE>0<SEVERITY>INFO</STATUS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM>
            <BANKID>237
            <ACCTID>999
            <ACCTTYPE>CHECKING
            </BANKACCTFROM>
            <BANKTRANLIST>
            <DTSTART>20260101
            <DTEND>20260131
            <STMTTRN>
            <TRNTYPE>CREDIT
            <DTPOSTED>20260120
            <TRNAMT>250.75
            <FITID>XYZ9
            <MEMO>Ted recebida
            </STMTTRN>
            </BANKTRANLIST>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var parser = new GenericOfxParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ofx));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal("BRADESCO", result.InstitutionCode);
        Assert.Single(result.Transactions);
        Assert.Equal(250.75m, result.Transactions[0].SignedAmount);
    }

    [Fact]
    public async Task Inter_invoice_csv_parser_reads_signed_rows()
    {
        const string csv = """
            "Descricao","Data","Cartao","Lançamento","Categoria","Tipo","Valor"
            "Cartão Principal","","","","","",""
            "Vencimento","10/11","","","","",""
            "","","","","","",""
            "","15/01/2026","","PAGAMENTO ON LINE","OUTROS","","R$ 200,00"
            "","16/01/2026","","Padaria","COMPRAS","Compra à vista","-R$ 10,50"
            "Total","","","","","","R$ 10,50"
            """;

        var parser = new InterInvoiceCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-inter.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(200.00m, result.Transactions[0].SignedAmount);
        Assert.Equal(-10.50m, result.Transactions[1].SignedAmount);
        Assert.Equal("Padaria", result.Transactions[1].Description);
        Assert.Empty(result.RejectedLines ?? []);
        Assert.Equal(10.50m, result.Balances?.ClosingBalance);
    }

    [Fact]
    public async Task Inter_checking_ofx_parser_treats_payment_as_statement_outflow()
    {
        const string ofx = """
            OFXHEADER:100
            DATA:OFXSGML
            VERSION:102
            SECURITY:NONE
            ENCODING:UTF-8
            CHARSET:NONE
            COMPRESSION:NONE
            OLDFILEUID:NONE
            NEWFILEUID:NONE

            <OFX>
            <SIGNONMSGSRSV1>
            <SONRS>
            <STATUS><CODE>0<SEVERITY>INFO</STATUS>
            <DTSERVER>20260131120000
            <LANGUAGE>POR
            </SONRS>
            </SIGNONMSGSRSV1>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <TRNUID>1
            <STATUS><CODE>0<SEVERITY>INFO</STATUS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM>
            <BANKID>077
            <ACCTID>12345
            <ACCTTYPE>CHECKING
            </BANKACCTFROM>
            <BANKTRANLIST>
            <DTSTART>20260101
            <DTEND>20260131
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260115
            <TRNAMT>-10.50
            <FITID>PIX1
            <MEMO>Pix enviado
            </STMTTRN>
            </BANKTRANLIST>
            <LEDGERBAL>
            <BALAMT>89.50
            <DTASOF>20260131
            </LEDGERBAL>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var parser = new InterCheckingOfxParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ofx));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato-inter.ofx", DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal("INTER", result.InstitutionCode);
        Assert.Equal(FinancialDocumentType.BankStatement, result.DocumentType);
        Assert.Single(result.Transactions);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal("DEBIT", result.Transactions[0].SourceType);
        Assert.Equal(TransactionKind.Expense, result.Transactions[0].Kind);
    }

    [Fact]
    public async Task Xp_movements_csv_parser_reads_reverse_order_balances()
    {
        const string csv = """
            Data;Hora;Descricao;Valor;Saldo
            23/09/26;07:00:53;Resgate;80,00;80,00
            22/09/26;19:56:24;Aplicacao;-10,00;0,00
            """;

        var parser = new XpMovementsCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "xp.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Equal("XP", result.InstitutionCode);
        Assert.Equal(FinancialDocumentType.InvestmentMovements, result.DocumentType);
        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(10.00m, result.Balances?.OpeningBalance);
        Assert.Equal(80.00m, result.Balances?.ClosingBalance);
    }

    [Fact]
    public async Task Inter_checking_csv_parser_skips_preamble_and_reads_balances()
    {
        const string csv = """
            Extrato Conta Corrente
            Conta ;000
            Periodo ;01/01/2026 a 31/01/2026
            Saldo: ;89,50

            Data Lançamento;Descrição;Valor;Saldo
            15/01/2026;Padaria;-10,50;89,50
            """;

        var parser = new InterCheckingCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato-inter.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Single(result.Transactions);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal(100.00m, result.Balances?.OpeningBalance);
        Assert.Equal(89.50m, result.Balances?.ClosingBalance);
    }

    [Fact]
    public async Task Bradesco_amex_pdf_parser_reads_invoice_lines()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Banco Bradesco American Express", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 800), font);
        page.AddText("Vencimento 10/01/2026", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 780), font);
        page.AddText("Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 740), font);
        page.AddText("Historico de Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 720), font);
        page.AddText("15/01 Padaria 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 700), font);
        page.AddText("TAXA 1,99%", 12, new UglyToad.PdfPig.Core.PdfPoint(400, 700), font);
        page.AddText("16/01 Pagamento 200,00 -", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 680), font);
        page.AddText("Total da fatura em Real 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 640), font);
        var bytes = builder.Build();

        var parser = new BradescoAmexInvoicePdfParser(new PdfPigTextExtractor());
        await using var stream = new MemoryStream(bytes);
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-amex.pdf", DocumentFormat.Pdf, null),
            CancellationToken.None);

        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal(200.00m, result.Transactions[1].SignedAmount);
        Assert.Equal(new DateOnly(2026, 1, 15), result.Transactions[0].Date);
        Assert.Equal("Padaria", result.Transactions[0].Description);
        Assert.Equal(10.50m, result.Balances?.ClosingBalance);
    }

    [Fact]
    public async Task Bradesco_amex_pdf_parser_does_not_use_today_when_reference_date_is_missing()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Banco Bradesco American Express", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 800), font);
        page.AddText("Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 740), font);
        page.AddText("15/01 Padaria 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 700), font);
        page.AddText("Total da fatura em Real 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 640), font);
        var bytes = builder.Build();

        var parser = new BradescoAmexInvoicePdfParser(new PdfPigTextExtractor());
        await using var stream = new MemoryStream(bytes);
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-amex.pdf", DocumentFormat.Pdf, null),
            CancellationToken.None);

        Assert.Empty(result.Transactions);
        Assert.NotNull(result.RejectedLines);
        Assert.Contains(result.RejectedLines!, x => x.Reason.Contains("referência", StringComparison.OrdinalIgnoreCase) && x.Page == 1);
        Assert.Contains(result.Warnings, x => x.Contains("vencimento", StringComparison.OrdinalIgnoreCase) || x.Contains("referência", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Generic_ofx_parser_keeps_invalid_blocks_for_preview()
    {
        const string ofx = """
            OFXHEADER:100
            <OFX>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM><BANKID>001<ACCTID>12345</BANKACCTFROM>
            <BANKTRANLIST>
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>20260115
            <TRNAMT>-10.50
            <FITID>ABC1
            <MEMO>Padaria
            </STMTTRN>
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>data-ruim
            <TRNAMT>xx
            <FITID>BAD1
            <MEMO>Linha quebrada
            </STMTTRN>
            </BANKTRANLIST>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var parser = new GenericOfxParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ofx));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Single(result.Transactions);
        Assert.NotNull(result.RejectedLines);
        Assert.Contains(result.RejectedLines!, x => x.Content.Contains("Linha quebrada") || x.Reason.Contains("OFX"));
    }

    [Fact]
    public async Task Inter_invoice_csv_parser_keeps_invalid_transaction_rows()
    {
        const string csv = """
            "Descricao","Data","Cartao","Lançamento","Categoria","Tipo","Valor"
            "","15/01/2026","","Padaria","COMPRAS","Compra à vista","-R$ 10,50"
            "","data-ruim","","Linha quebrada","COMPRAS","Compra à vista","-R$ 1,00"
            "Total","","","","","","R$ 11,50"
            """;

        var parser = new InterInvoiceCsvParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-inter.csv", DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Single(result.Transactions);
        Assert.Contains(result.RejectedLines!, x => x.Content.Contains("Linha quebrada"));
    }

    [Fact]
    public void Fingerprint_is_invariant_and_keeps_legacy_candidates()
    {
        var workspaceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            var current = TransactionFingerprint.Create(workspaceId, workspaceId, null, new DateOnly(2026, 1, 15), 10.50m, "PADARIA", null, "BRL", "Outflow", "2026-01", null, null);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var again = TransactionFingerprint.Create(workspaceId, workspaceId, null, new DateOnly(2026, 1, 15), 10.50m, "PADARIA", null, "BRL", "Outflow", "2026-01", null, null);
            Assert.Equal(current, again);

            var candidates = TransactionFingerprint.Candidates(workspaceId, workspaceId, null, new DateOnly(2026, 1, 15), 10.50m, "PADARIA", null, "BRL", "Outflow", "2026-01", null, null);
            Assert.Contains(TransactionFingerprint.CreateLegacy(workspaceId, workspaceId, null, new DateOnly(2026, 1, 15), 10.50m, "PADARIA", null), candidates);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Pdf_extractor_flags_image_only_document()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(PageSize.A4);
        var bytes = builder.Build();

        var extractor = new PdfPigTextExtractor();
        using var stream = new MemoryStream(bytes);
        var result = extractor.Extract(stream);

        Assert.True(result.RequiresOcr);
    }

    [Fact]
    public void Detector_recognizes_pdf_magic_bytes()
    {
        var detector = new DocumentFormatDetector();
        var detection = detector.Detect("fatura.pdf", "%PDF-1.4"u8);
        Assert.Equal(DocumentFormat.Pdf, detection.Format);
    }
}
