using FamilyFinance.Core.ValueObjects;

namespace FamilyFinance.Core.Cards;

public static class InvoiceCompetence
{
    public static CompetenceMonth ForPurchase(DateOnly date, int? closingDay)
    {
        if (closingDay is not int day || day is < 1 or > 28)
        {
            return CompetenceMonth.From(date);
        }

        if (date.Day <= day)
        {
            return CompetenceMonth.From(date);
        }

        var next = date.AddMonths(1);
        return new CompetenceMonth(next.Year, next.Month);
    }

    public static CompetenceMonth ForInvoice(DateOnly invoiceReference, int? closingDay, int? dueDay)
    {
        if (closingDay is int close && dueDay is int due && due <= close)
        {
            var previous = new DateOnly(invoiceReference.Year, invoiceReference.Month, 1).AddMonths(-1);
            return CompetenceMonth.From(previous);
        }

        return CompetenceMonth.From(invoiceReference);
    }

    public static DateOnly? ClosingDate(string competenceMonth, int? closingDay)
    {
        if (closingDay is not int day || !TryParse(competenceMonth, out var year, out var month))
        {
            return null;
        }

        return new DateOnly(year, month, day);
    }

    public static DateOnly? DueDate(string competenceMonth, int? closingDay, int? dueDay)
    {
        if (dueDay is not int day || !TryParse(competenceMonth, out var year, out var month))
        {
            return null;
        }

        var due = new DateOnly(year, month, day);
        if (closingDay is int close && day <= close)
        {
            due = due.AddMonths(1);
        }

        return due;
    }

    public static string AddMonths(string competenceMonth, int months)
    {
        if (!TryParse(competenceMonth, out var year, out var month))
        {
            return competenceMonth;
        }

        var date = new DateOnly(year, month, 1).AddMonths(months);
        return new CompetenceMonth(date.Year, date.Month).ToString();
    }

    private static bool TryParse(string competenceMonth, out int year, out int month)
    {
        year = 0;
        month = 0;
        return competenceMonth.Length == 7
            && int.TryParse(competenceMonth[..4], out year)
            && int.TryParse(competenceMonth[5..], out month)
            && month is >= 1 and <= 12;
    }
}
