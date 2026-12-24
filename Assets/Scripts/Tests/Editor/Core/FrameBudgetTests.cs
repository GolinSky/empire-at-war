using EmpireAtWar.Core;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class FrameBudgetTests
    {
        private const double HOUR_MILLISECONDS = 3_600_000.0;

        [Test]
        public void ZeroBudget_IsSpentAtOnce_SoEveryPieceOfWorkWaitsAFrame()
        {
            var budget = new FrameBudget(0);

            Assert.That(budget.IsSpent, Is.True);
            budget.Restart();
            Assert.That(budget.IsSpent, Is.True);
        }

        [Test]
        public void BudgetLongerThanTheTest_IsNotSpent()
        {
            var budget = new FrameBudget(HOUR_MILLISECONDS);

            Assert.That(budget.IsSpent, Is.False);
        }
    }
}
