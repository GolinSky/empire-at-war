using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Platform.Saves;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class HangarBayFitTests
    {
        private const long CARRIER_ID = 1;

        private static HangarBay Bay(SquadronType type, int reserve) => new HangarBay(type, reserve, 1);

        private static HangarBaySave[] ToSave(HangarBay[] bays) => bays.Select(HangarBaySave.From).ToArray();

        [Test]
        public void Fit_SameBays_ReturnsSavedHangar()
        {
            HangarBay[] bays = { Bay(SquadronType.TIEFighter, 5), Bay(SquadronType.TIEBomber, 4) };
            HangarSave saved = HangarSave.Create(new[] { 2, 4 }, 3f,
                new[] { LaunchedSquadronSave.Create(7, 0) }, ToSave(bays));

            Assert.That(HangarBayFit.Fit(saved, bays, CARRIER_ID, out int released), Is.SameAs(saved));
            Assert.That(released, Is.Zero);
        }

        [Test]
        public void Fit_MiddleBayRemoved_MatchesBaysByTypeKeepsSpentAndReleasesItsSquadron()
        {
            HangarBay[] savedBays =
            {
                Bay(SquadronType.TIEFighter, 5), Bay(SquadronType.TIEBomber, 4), Bay(SquadronType.TIEInterceptor, 3)
            };
            HangarSave saved = HangarSave.Create(new[] { 3, 4, 1 }, 2.5f, new[]
            {
                LaunchedSquadronSave.Create(10, 1), LaunchedSquadronSave.Create(11, 2)
            }, ToSave(savedBays));
            HangarBay[] bays = { Bay(SquadronType.TIEFighter, 8), Bay(SquadronType.TIEInterceptor, 3) };

            HangarSave fitted = HangarBayFit.Fit(saved, bays, CARRIER_ID, out int released);

            // Fighters: 2 of 5 spent → 6 of 8 left. Interceptors: 2 of 3 spent → 1 left.
            Assert.That(fitted.Reserve, Is.EqualTo(new[] { 6, 1 }));
            Assert.That(fitted.Cooldown, Is.EqualTo(2.5f));
            Assert.That(fitted.Launched.Single().SquadronId, Is.EqualTo(11));
            Assert.That(fitted.Launched.Single().Bay, Is.EqualTo(1));
            Assert.That(released, Is.EqualTo(1));
            Assert.That(fitted.Bays.Select(bay => bay.ToBay()), Is.EqualTo(bays));
            Assert.That(saved.Reserve, Is.EqualTo(new[] { 3, 4, 1 }), "The saved hangar is not changed.");
        }

        [Test]
        public void Fit_TwoBaysOfOneType_UsesEachSavedBayOnceAndFillsNewBay()
        {
            HangarBay[] savedBays = { Bay(SquadronType.XWing, 4), Bay(SquadronType.XWing, 4) };
            HangarSave saved = HangarSave.Create(new[] { 1, 2 }, 0f, Array.Empty<LaunchedSquadronSave>(), ToSave(savedBays));
            HangarBay[] bays = { Bay(SquadronType.AWing, 3), Bay(SquadronType.XWing, 4), Bay(SquadronType.XWing, 4) };

            HangarSave fitted = HangarBayFit.Fit(saved, bays, CARRIER_ID, out _);

            Assert.That(fitted.Reserve, Is.EqualTo(new[] { 3, 1, 2 }));
        }

        [Test]
        public void Fit_SaveWithoutBayTypes_MatchesByPositionWithinNewStock()
        {
            HangarSave saved = HangarSave.Create(new[] { 6, 2, 1 }, 0f, new[]
            {
                LaunchedSquadronSave.Create(20, 0), LaunchedSquadronSave.Create(21, 2)
            });
            HangarBay[] bays = { Bay(SquadronType.XWing, 4), Bay(SquadronType.YWing, 4) };

            HangarSave fitted = HangarBayFit.Fit(saved, bays, CARRIER_ID, out int released);

            Assert.That(fitted.Reserve, Is.EqualTo(new[] { 4, 2 }));
            Assert.That(fitted.Launched.Single().SquadronId, Is.EqualTo(20));
            Assert.That(released, Is.EqualTo(1));
        }

        [Test]
        public void Fit_SaveWithoutBayTypesAndSameCount_ReturnsSavedHangar()
        {
            HangarSave saved = HangarSave.Create(new[] { 1, 2 }, 0f, Array.Empty<LaunchedSquadronSave>());
            HangarBay[] bays = { Bay(SquadronType.XWing, 4), Bay(SquadronType.YWing, 4) };

            Assert.That(HangarBayFit.Fit(saved, bays, CARRIER_ID, out _), Is.SameAs(saved));
        }

        [Test]
        public void Fit_HangarRemoved_ReturnsNullAndReleasesEverySquadron()
        {
            HangarSave saved = HangarSave.Create(new[] { 1 }, 0f, new[]
            {
                LaunchedSquadronSave.Create(30, 0), LaunchedSquadronSave.Create(31, 0)
            });

            Assert.That(HangarBayFit.Fit(saved, Array.Empty<HangarBay>(), CARRIER_ID, out int released), Is.Null);
            Assert.That(released, Is.EqualTo(2));
        }

        [Test]
        public void Fit_HangarAdded_StartsEveryBayFull()
        {
            HangarBay[] bays = { Bay(SquadronType.XWing, 4), Bay(SquadronType.YWing, 2) };

            HangarSave fitted = HangarBayFit.Fit(null, bays, CARRIER_ID, out _);

            Assert.That(fitted.Reserve, Is.EqualTo(new[] { 4, 2 }));
            Assert.That(fitted.Launched, Is.Empty);
        }

        [Test]
        public void Fit_CorruptHangar_Throws()
        {
            HangarBay[] bays = { Bay(SquadronType.XWing, 4) };
            HangarSave mismatched = HangarSave.Create(new[] { 1, 2 }, 0f, Array.Empty<LaunchedSquadronSave>(), ToSave(bays));
            HangarSave negative = HangarSave.Create(new[] { -1, 2 }, 0f, Array.Empty<LaunchedSquadronSave>());
            HangarSave badBay = HangarSave.Create(new[] { 1, 2 }, 0f, new[] { LaunchedSquadronSave.Create(40, 5) });

            Assert.Throws<InvalidDataException>(() => HangarBayFit.Fit(mismatched, bays, CARRIER_ID, out _));
            Assert.Throws<InvalidDataException>(() => HangarBayFit.Fit(negative, bays, CARRIER_ID, out _));
            Assert.Throws<InvalidDataException>(() => HangarBayFit.Fit(badBay, bays, CARRIER_ID, out _));
        }
    }
}
