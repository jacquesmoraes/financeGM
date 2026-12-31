using FamilyFinance.Core.Goals;

namespace FamilyFinance.UnitTests;

public sealed class GoalMathTests
{
    [Fact]
    public void Ceiling_progress_is_the_share_of_the_limit_used()
    {
        Assert.Equal(80.0m, GoalMath.CeilingProgressPercent(100m, 80m));
        Assert.Equal(100m, GoalMath.CeilingProgressPercent(80m, 100m));
        Assert.Equal(0m, GoalMath.CeilingProgressPercent(100m, 0m));
        Assert.Null(GoalMath.CeilingProgressPercent(null, 10m));
    }

    [Fact]
    public void Floor_and_payoff_progress_do_not_invent_missing_targets()
    {
        Assert.Equal(50.0m, GoalMath.FloorProgressPercent(100m, 50m));
        Assert.Equal(100m, GoalMath.FloorProgressPercent(100m, 140m));
        Assert.Equal(100m, GoalMath.PayoffProgressPercent(200m, 0m));
        Assert.Equal(50.0m, GoalMath.PayoffProgressPercent(200m, 100m));
        Assert.Null(GoalMath.PayoffProgressPercent(null, 40m));
    }
}
