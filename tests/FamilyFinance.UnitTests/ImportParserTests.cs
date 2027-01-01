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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.False(result.RequiresCsvMapping);
        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal("Padaria", result.Transactions[0].Description);
        Assert.Equal(TransactionKind.Other, result.Transactions[0].Kind);
        Assert.Null(result.Balances?.CoverageStartDate);
        Assert.Null(result.Balances?.CoverageEndDate);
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "arquivo.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal("BB", result.InstitutionCode);
        Assert.Single(result.Transactions);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal("ABC1", result.Transactions[0].ExternalId);
        Assert.Equal(TransactionKind.Expense, result.Transactions[0].Kind);
        Assert.Equal(new DateOnly(2026, 1, 1), result.Balances?.CoverageStartDate);
        Assert.Equal(new DateOnly(2026, 1, 31), result.Balances?.CoverageEndDate);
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
            CancellationToken.None);

        Assert.Single(result.Transactions);
        Assert.Equal(100.00m, result.Balances?.OpeningBalance);
        Assert.Equal(89.50m, result.Balances?.ClosingBalance);
        Assert.Equal(new DateOnly(2026, 1, 1), result.Balances?.CoverageStartDate);
        Assert.Equal(new DateOnly(2026, 1, 31), result.Balances?.CoverageEndDate);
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
            CancellationToken.None);

        Assert.Equal(89.50m, result.Balances?.ClosingBalance);
        Assert.Equal(new DateOnly(2026, 1, 31), result.Balances?.ClosingBalanceDate);
        Assert.Null(result.Balances?.OpeningBalance);
    }

    [Fact]
    public async Task Bb_invoice_ofx_converts_foreign_purchase_and_keeps_national_amount()
    {
        var ofx = BbInvoiceOfx(
            ledger: "-116.91",
            extra: """
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260907
            <TRNAMT>-20.00
            <FITID>USD1
            <MEMO>LOJA EXTERIOR
            <CURRENCY><CURRATE>5.3207</CURRATE><CURSYM>USD</CURSYM></CURRENCY>
            </STMTTRN>
            """);

        var result = await ParseOfxAsync(ofx, "fatura.ofx");
        var national = Assert.Single(result.Transactions, x => x.ExternalId == "NAC1");
        var foreign = Assert.Single(result.Transactions, x => x.ExternalId == "USD1");
        Assert.Equal(-10.50m, national.SignedAmount);
        Assert.Null(national.Note);
        Assert.Equal(-106.41m, foreign.SignedAmount);
        Assert.Equal("BRL", foreign.Currency);
        Assert.StartsWith("Compra internacional:", foreign.Note);
        Assert.Contains("20,00 USD", foreign.Note);
        Assert.Equal(-116.91m, result.Balances?.ClosingBalance);
    }

    [Fact]
    public async Task Bb_invoice_ofx_keeps_foreign_amount_when_rate_is_missing()
    {
        var ofx = BbInvoiceOfx(
            ledger: "-30.50",
            extra: """
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260907
            <TRNAMT>-20.00
            <FITID>USD1
            <MEMO>LOJA EXTERIOR
            <CURRENCY><CURSYM>USD</CURSYM></CURRENCY>
            </STMTTRN>
            """);

        var result = await ParseOfxAsync(ofx, "fatura.ofx");
        var foreign = Assert.Single(result.Transactions, x => x.ExternalId == "USD1");
        Assert.Equal(-20.00m, foreign.SignedAmount);
        Assert.Contains("cotação OFX ausente", foreign.Note);
    }

    [Fact]
    public async Task Bb_checking_ofx_does_not_convert_foreign_currency_block()
    {
        const string ofx = """
            OFXHEADER:100
            <OFX>
            <SIGNONMSGSRSV1><SONRS><FI><ORG>Banco do Brasil</ORG></FI></SONRS></SIGNONMSGSRSV1>
            <BANKMSGSRSV1>
            <STMTTRNRS>
            <STMTRS>
            <CURDEF>BRL
            <BANKACCTFROM><BANKID>001<ACCTID>12345</BANKACCTFROM>
            <BANKTRANLIST>
            <STMTTRN>
            <TRNTYPE>DEBIT
            <DTPOSTED>20260115
            <TRNAMT>-20.00
            <FITID>USD1
            <MEMO>LOJA EXTERIOR
            <CURRENCY><CURRATE>5.3207</CURRATE><CURSYM>USD</CURSYM></CURRENCY>
            </STMTTRN>
            </BANKTRANLIST>
            </STMTRS>
            </STMTTRNRS>
            </BANKMSGSRSV1>
            </OFX>
            """;

        var result = await ParseOfxAsync(ofx, "extrato.ofx");
        Assert.Equal(-20.00m, Assert.Single(result.Transactions).SignedAmount);
        Assert.Null(result.Transactions[0].Note);
    }

    [Fact]
    public async Task Inter_invoice_ofx_does_not_apply_bb_foreign_conversion()
    {
        var ofx = BbInvoiceOfx(
            ledger: "-30.50",
            extra: """
            <STMTTRN>
            <TRNTYPE>PAYMENT
            <DTPOSTED>20260907
            <TRNAMT>-20.00
            <FITID>USD1
            <MEMO>LOJA EXTERIOR
            <CURRENCY><CURRATE>5.3207</CURRATE><CURSYM>USD</CURSYM></CURRENCY>
            </STMTTRN>
            """).Replace("Banco do Brasil", "Banco Inter").Replace("<BANKID>001", "<BANKID>077");

        var result = await ParseOfxAsync(ofx, "fatura.ofx");
        Assert.Equal(-20.00m, Assert.Single(result.Transactions, x => x.ExternalId == "USD1").SignedAmount);
    }

    private static async Task<FamilyFinance.Application.Import.ParseResult> ParseOfxAsync(string ofx, string fileName)
    {
        var parser = new GenericOfxParser();
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ofx));
        return await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, fileName, FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
            CancellationToken.None);
    }

    private static string BbInvoiceOfx(string ledger, string extra) => $"""
        OFXHEADER:100
        <OFX>
        <SIGNONMSGSRSV1><SONRS><FI><ORG>Banco do Brasil</ORG><FID>1</FID></FI></SONRS></SIGNONMSGSRSV1>
        <CREDITCARDMSGSRSV1>
        <CCSTMTTRNRS>
        <CCSTMTRS>
        <CURDEF>BRL
        <CCACCTFROM><ACCTID>999</ACCTID></CCACCTFROM>
        <BANKTRANLIST>
        <STMTTRN>
        <TRNTYPE>CREDIT
        <DTPOSTED>20260901
        <TRNAMT>100.00
        <FITID>PAY1
        <MEMO>PGTO. CASH AG
        </STMTTRN>
        <STMTTRN>
        <TRNTYPE>PAYMENT
        <DTPOSTED>20260902
        <TRNAMT>-10.50
        <FITID>NAC1
        <MEMO>PADARIA
        </STMTTRN>
        {extra}
        </BANKTRANLIST>
        <LEDGERBAL>
        <BALAMT>{ledger}
        <DTASOF>20261005
        </LEDGERBAL>
        </CCSTMTRS>
        </CCSTMTTRNRS>
        </CREDITCARDMSGSRSV1>
        </OFX>
        """;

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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-inter.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato-inter.ofx", FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "xp.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato-inter.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
        page.AddText("Saldo anterior R$ 200,00", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 600), font);
        page.AddText("Creditos/Pagamentos R$ 200,00", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 580), font);
        page.AddText("Compras/Debitos R$ 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 560), font);
        var bytes = builder.Build();

        var parser = new BradescoAmexInvoicePdfParser(new PdfPigTextExtractor());
        await using var stream = new MemoryStream(bytes);
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-amex.pdf", FamilyFinance.Core.Enums.DocumentFormat.Pdf, null),
            CancellationToken.None);

        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal(200.00m, result.Transactions[1].SignedAmount);
        Assert.Equal(new DateOnly(2026, 1, 15), result.Transactions[0].Date);
        Assert.Equal("Padaria", result.Transactions[0].Description);
        Assert.Equal(10.50m, result.Balances?.ClosingBalance);
        Assert.Equal(200.00m, result.Balances?.OpeningBalance);
    }

    [Fact]
    public async Task Bradesco_amex_pdf_parser_reads_credit_mark_on_the_following_line()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Banco Bradesco American Express", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 800), font);
        page.AddText("Vencimento 10/01/2026", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 780), font);
        page.AddText("Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 740), font);
        page.AddText("Historico de Lancamentos", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 720), font);
        page.AddText("03/01 Pagamento 200,00 -", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 700), font);
        page.AddText("15/01 Padaria 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 680), font);
        page.AddText("16/01 Farmacia 11,90", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 660), font);
        page.AddText("-", 12, new UglyToad.PdfPig.Core.PdfPoint(347, 656), font);
        page.AddText("Total da fatura em Real 10,50", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 620), font);
        page.AddText("Saldo anterior R$ 200,00", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 600), font);
        page.AddText("Creditos/Pagamentos R$ 211,90", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 580), font);
        page.AddText("Compras/Debitos R$ 22,40", 12, new UglyToad.PdfPig.Core.PdfPoint(40, 560), font);
        var bytes = builder.Build();

        var parser = new BradescoAmexInvoicePdfParser(new PdfPigTextExtractor());
        await using var stream = new MemoryStream(bytes);
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-amex.pdf", FamilyFinance.Core.Enums.DocumentFormat.Pdf, null),
            CancellationToken.None);

        Assert.Equal(3, result.Transactions.Count);
        Assert.Equal(200.00m, result.Transactions[0].SignedAmount);
        Assert.Equal(-10.50m, result.Transactions[1].SignedAmount);
        Assert.Equal(11.90m, result.Transactions[2].SignedAmount);
        Assert.Equal("Farmacia", result.Transactions[2].Description);
        Assert.Equal(10.50m, result.Balances?.ClosingBalance);
        Assert.Equal(200.00m, result.Balances?.OpeningBalance);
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-amex.pdf", FamilyFinance.Core.Enums.DocumentFormat.Pdf, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.ofx", FamilyFinance.Core.Enums.DocumentFormat.Ofx, null),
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
            new FamilyFinance.Application.Import.ParseRequest(stream, "fatura-inter.csv", FamilyFinance.Core.Enums.DocumentFormat.Csv, null),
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
        Assert.Equal(FamilyFinance.Core.Enums.DocumentFormat.Pdf, detection.Format);
    }

    [Fact]
    public void Detector_recognizes_xlsx_and_rejects_legacy_xls()
    {
        var detector = new DocumentFormatDetector();
        var xlsx = detector.Detect("posicao.xlsx", [0x50, 0x4B, 0x03, 0x04]);
        Assert.Equal(FamilyFinance.Core.Enums.DocumentFormat.Xlsx, xlsx.Format);

        var error = Assert.Throws<InvalidOperationException>(() => detector.Detect("posicao.xls", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]));
        Assert.Contains("xlsx", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Generic_xlsx_parser_reads_header_and_rows()
    {
        await using var stream = CreateWorkbook(
        [
            ["data", "descricao", "valor"],
            ["15/01/2026", "Padaria", "-10,50"],
            ["16/01/2026", "Salario", "1000,00"]
        ]);

        var parser = new GenericXlsxParser();
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.xlsx", FamilyFinance.Core.Enums.DocumentFormat.Xlsx, null),
            CancellationToken.None);

        Assert.False(result.RequiresCsvMapping);
        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal("Padaria", result.Transactions[0].Description);
        Assert.Equal(new DateOnly(2026, 1, 15), result.Transactions[0].Date);
    }

    [Fact]
    public async Task Generic_xlsx_parser_requests_mapping_when_headers_are_unknown()
    {
        await using var stream = CreateWorkbook(
        [
            ["campo a", "campo b", "campo c"],
            ["15/01/2026", "Padaria", "-10,50"]
        ]);

        var parser = new GenericXlsxParser();
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "planilha.xlsx", FamilyFinance.Core.Enums.DocumentFormat.Xlsx, null),
            CancellationToken.None);

        Assert.True(result.RequiresCsvMapping);
        Assert.Empty(result.Transactions);
        Assert.Equal(["campo a", "campo b", "campo c"], result.CsvHeaders);
    }

    [Fact]
    public async Task Xp_position_xlsx_parser_reads_observed_wallet_layout()
    {
        await using var stream = CreateXpPositionWorkbook();
        var sample = XlsxWorkbookReader.ReadSample(stream);
        stream.Position = 0;

        var parser = new XpPositionXlsxParser();
        Assert.True(parser.Score("posicao.xlsx", FamilyFinance.Core.Enums.DocumentFormat.Xlsx, sample) > 0.9m);

        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "posicao.xlsx", FamilyFinance.Core.Enums.DocumentFormat.Xlsx, null),
            CancellationToken.None);

        Assert.Equal("XP", result.InstitutionCode);
        Assert.Equal(FinancialDocumentType.InvestmentPosition, result.DocumentType);
        Assert.Equal(2, result.Transactions.Count);
        Assert.All(result.Transactions, x => Assert.Equal(TransactionKind.Investment, x.Kind));
        Assert.Equal(new DateOnly(2026, 1, 15), result.Transactions[0].Date);
        Assert.Equal(150.00m, result.Balances?.ClosingBalance);
        Assert.Equal(20.00m, result.Balances?.AvailableBalance);
        Assert.Equal(100.00m, result.Transactions[0].SignedAmount);
        Assert.Equal(50.00m, result.Transactions[1].SignedAmount);
        Assert.Equal("Renda Fixa", result.Transactions[0].AssetClass);
        Assert.Equal(90.00m, result.Transactions[0].AppliedAmount);
        Assert.Equal(95.00m, result.Transactions[0].NetAmount);
        Assert.Equal("Renda Variável Brasil", result.Transactions[1].AssetClass);
        Assert.Equal(5m, result.Transactions[1].Quantity);
        Assert.Empty(result.RejectedLines ?? []);
    }

    [Fact]
    public async Task Xp_position_xlsx_parser_reads_historical_header_date_and_totals()
    {
        await using var stream = CreateXpHistoricalPositionWorkbook();
        var parser = new XpPositionXlsxParser();
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "posicao-historica.xlsx", FamilyFinance.Core.Enums.DocumentFormat.Xlsx, null),
            CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 10, 31), result.Transactions[0].Date);
        Assert.All(result.Transactions, x => Assert.Equal(new DateOnly(2026, 10, 31), x.Date));
        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(150.00m, result.Balances?.ClosingBalance);
        Assert.Equal(20.00m, result.Balances?.AvailableBalance);
        Assert.Equal(new DateOnly(2026, 10, 31), result.Balances?.ClosingBalanceDate);
        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("data da posição", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(result.RejectedLines ?? []);
        Assert.Contains("31/10/2026", result.ExtractedTextPreview);
    }

    [Fact]
    public async Task Generic_xlsx_parser_reads_excel_dates_and_numeric_amounts()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Extrato");
        sheet.Cell(1, 1).Value = "data";
        sheet.Cell(1, 2).Value = "descricao";
        sheet.Cell(1, 3).Value = "valor";
        sheet.Cell(2, 1).Value = new DateTime(2026, 1, 15);
        sheet.Cell(2, 2).Value = "Padaria";
        sheet.Cell(2, 3).Value = -10.50;
        sheet.Cell(3, 1).Value = new DateTime(2026, 1, 16);
        sheet.Cell(3, 2).Value = "Salario";
        sheet.Cell(3, 3).Value = 1000.00;

        await using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        var parser = new GenericXlsxParser();
        var result = await parser.ParseAsync(
            new FamilyFinance.Application.Import.ParseRequest(stream, "extrato.xlsx", FamilyFinance.Core.Enums.DocumentFormat.Xlsx, null),
            CancellationToken.None);

        Assert.False(result.RequiresCsvMapping);
        Assert.Equal(2, result.Transactions.Count);
        Assert.Equal(new DateOnly(2026, 1, 15), result.Transactions[0].Date);
        Assert.Equal(-10.50m, result.Transactions[0].SignedAmount);
        Assert.Equal(1000.00m, result.Transactions[1].SignedAmount);
    }

    private static MemoryStream CreateWorkbook(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Planilha");
        for (var row = 0; row < rows.Count; row++)
        {
            for (var column = 0; column < rows[row].Count; column++)
            {
                sheet.Cell(row + 1, column + 1).Value = rows[row][column];
            }
        }

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream CreateXpPositionWorkbook()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Sua carteira");
        sheet.Range("A1:E1").Merge();
        sheet.Range("F1:G1").Merge();
        sheet.Cell(1, 6).Value = "Conta: 000 | 15/01/2026, 10:00";
        sheet.Cell(3, 1).Value = "Posicao detalhada sintetica";
        sheet.Cell(3, 2).Value = "Total investido";
        sheet.Cell(3, 3).Value = "Saldo Disponível";
        sheet.Cell(3, 4).Value = "Saldo projetado";
        sheet.Cell(3, 6).Value = "Código do Assessor";
        sheet.Cell(3, 7).Value = "Nome do assessor";
        sheet.Cell(4, 2).Value = "150,00";
        sheet.Cell(4, 3).Value = "20,00";
        sheet.Cell(4, 4).Value = "170,00";
        sheet.Range("A6:F6").Merge();
        sheet.Cell(6, 1).Value = "Fundos de Investimentos";
        sheet.Cell(6, 7).Value = "100,00";
        sheet.Cell(8, 1).Value = "10% | Renda Fixa";
        sheet.Cell(8, 4).Value = "Saldo";
        sheet.Cell(8, 5).Value = "% Alocação";
        sheet.Cell(8, 6).Value = "Valor aplicado";
        sheet.Cell(8, 7).Value = "Saldo líquido";
        sheet.Cell(9, 1).Value = "Fundo Sintetico RF";
        sheet.Cell(9, 4).Value = "100,00";
        sheet.Cell(9, 5).Value = "66,7%";
        sheet.Cell(9, 6).Value = "90,00";
        sheet.Cell(9, 7).Value = "95,00";
        sheet.Range("A12:F12").Merge();
        sheet.Cell(12, 1).Value = "Ações";
        sheet.Cell(12, 7).Value = "50,00";
        sheet.Cell(14, 1).Value = "5% | Renda Variável Brasil";
        sheet.Cell(14, 2).Value = "Saldo";
        sheet.Cell(14, 3).Value = "% Alocação";
        sheet.Cell(14, 4).Value = "Rentabilidade";
        sheet.Cell(14, 5).Value = "Preço médio";
        sheet.Cell(14, 6).Value = "Último preço (R$)";
        sheet.Cell(14, 7).Value = "Qtd. total";
        sheet.Cell(15, 1).Value = "ABCD3";
        sheet.Cell(15, 2).Value = "50,00";
        sheet.Cell(15, 3).Value = "33,3%";
        sheet.Cell(15, 4).Value = "1,0%";
        sheet.Cell(15, 5).Value = "10,00";
        sheet.Cell(15, 6).Value = "10,00";
        sheet.Cell(15, 7).Value = "5";

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream CreateXpHistoricalPositionWorkbook()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.AddWorksheet("Sua carteira");
        sheet.Range("A1:E1").Merge();
        sheet.Range("F1:G1").Merge();
        sheet.Cell(1, 6).Value = "Conta: 000 | Data da consulta: 01/01/2027 | Data da Posição Histórica: 31/10/2026";
        sheet.Cell(3, 1).Value = "Posicao historica sintetica";
        sheet.Cell(3, 2).Value = "Total investido histórico";
        sheet.Cell(3, 3).Value = "Saldo Disponível histórico";
        sheet.Cell(3, 4).Value = "Saldo projetado histórico";
        sheet.Cell(3, 6).Value = "Código do Assessor";
        sheet.Cell(3, 7).Value = "Nome do assessor";
        sheet.Cell(4, 2).Value = "150,00";
        sheet.Cell(4, 3).Value = "20,00";
        sheet.Cell(4, 4).Value = "170,00";
        sheet.Range("A6:F6").Merge();
        sheet.Cell(6, 1).Value = "Ações";
        sheet.Cell(6, 7).Value = "50,00";
        sheet.Cell(8, 1).Value = "5% | Renda Variável Brasil";
        sheet.Cell(8, 2).Value = "Saldo";
        sheet.Cell(8, 3).Value = "% Alocação";
        sheet.Cell(8, 4).Value = "Rentabilidade";
        sheet.Cell(8, 5).Value = "Preço médio";
        sheet.Cell(8, 6).Value = "Último preço (R$)";
        sheet.Cell(8, 7).Value = "Qtd. total";
        sheet.Cell(9, 1).Value = "ABCD3";
        sheet.Cell(9, 2).Value = "50,00";
        sheet.Cell(9, 3).Value = "33,3%";
        sheet.Cell(9, 4).Value = "1,0%";
        sheet.Cell(9, 5).Value = "10,00";
        sheet.Cell(9, 6).Value = "10,00";
        sheet.Cell(9, 7).Value = "5";
        sheet.Range("A11:F11").Merge();
        sheet.Cell(11, 1).Value = "Fundos de Investimentos";
        sheet.Cell(11, 7).Value = "100,00";
        sheet.Cell(13, 1).Value = "10% | Renda Fixa";
        sheet.Cell(13, 4).Value = "Saldo";
        sheet.Cell(13, 5).Value = "% Alocação";
        sheet.Cell(13, 6).Value = "Valor aplicado";
        sheet.Cell(13, 7).Value = "Saldo líquido";
        sheet.Cell(14, 1).Value = "Fundo Sintetico RF";
        sheet.Cell(14, 4).Value = "100,00";
        sheet.Cell(14, 5).Value = "66,7%";
        sheet.Cell(14, 6).Value = "90,00";
        sheet.Cell(14, 7).Value = "95,00";

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }
}
