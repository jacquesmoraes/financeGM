namespace FamilyFinance.Core.Investments;

public static class InvestmentMath
{
    public static decimal Gain(decimal startValue, decimal endValue, decimal netExternalContributions) =>
        endValue - startValue - netExternalContributions;

    public static decimal? PeriodReturnPercent(decimal startValue, decimal endValue, decimal netExternalContributions)
    {
        var basis = startValue + Math.Max(netExternalContributions, 0m);
        if (basis <= 0)
        {
            return null;
        }

        return Math.Round(Gain(startValue, endValue, netExternalContributions) / basis * 100m, 1, MidpointRounding.AwayFromZero);
    }

    public const string MethodologyNote =
        "A rentabilidade percentual usa o ganho do intervalo dividido pelo patrimônio financeiro inicial mais os aportes líquidos positivos do mesmo intervalo. O ganho é o patrimônio financeiro final menos o inicial, descontados os aportes líquidos externos reconhecidos entre as datas efetivas das duas posições. O patrimônio financeiro soma ativos e caixa disponível da posição. A fórmula não é ponderada pelo tempo, não anualiza o resultado e fica indisponível sem duas posições distintas e comparáveis, com fluxos suficientes e posição conferida.";
}
