using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // 2026-12-05: the player's own actions (orders, purchases) go to the battle log as playerAction rows, so a human
    // battle can be read like the AI's.
    [Category("BattleInput")]
    public sealed class PlayerActionTelemetryTests
    {
        [Test]
        public void Purchase_NamesTheUnitType()
        {
            string row = PlayerActionTelemetry.Describe(
                new PurchaseUnitCommand(TestPlayers.Human, UnitRequestKind.Ship, (int)ShipType.Venator, 0));

            Assert.That(row, Is.EqualTo("action=Purchase; kind=Ship; unit=Venator; tier=0"));
        }

        [Test]
        public void Order_CountsOwnedReceiversAndUsesInvariantNumbers()
        {
            var command = new UnitOrderCommand(TestPlayers.Human, UnitOrderAction.AttackMove, new long[] { 4, 7 },
                new Vector3(1250.6f, 0f, -300.2f));

            string row = PlayerActionTelemetry.Describe(command, 1);

            StringAssert.StartsWith("action=AttackMove; ships=1/2; ids=4 7;", row);
            StringAssert.Contains("at=(1251 -300)", row);
            StringAssert.Contains("waypoints=0", row);
        }

        [Test]
        public void UnitName_FallsBackToTheKeyForKindsWithoutATypeEnum()
        {
            Assert.That(PlayerActionTelemetry.UnitName(UnitRequestKind.Level, 3), Is.EqualTo("3"));
        }
    }
}
