using EmpireAtWar.Battle.Vision;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Vision")]
    public sealed class FogVisibilityModelTests
    {
        [Test]
        public void CalculateSoftVisibility_AtVisionRadius_IsHalfVisible()
        {
            float visibility = FogFalloff.CalculateSoftVisibility(
                10f,
                10f,
                0.25f);

            Assert.That(visibility, Is.EqualTo(0.5f).Within(0.001f));
        }

        [Test]
        public void CalculateSoftVisibility_InsideFeather_IsFullyVisible()
        {
            float visibility = FogFalloff.CalculateSoftVisibility(
                7.5f,
                10f,
                0.25f);

            Assert.That(visibility, Is.EqualTo(1f));
        }

        [Test]
        public void CalculateSoftVisibility_OutsideFeather_IsFullyFogged()
        {
            float visibility = FogFalloff.CalculateSoftVisibility(
                12.5f,
                10f,
                0.25f);

            Assert.That(visibility, Is.EqualTo(0f));
        }

        [Test]
        public void CalculateSoftVisibility_WithoutFeather_UsesHardEdge()
        {
            Assert.That(
                FogFalloff.CalculateSoftVisibility(10f, 10f, 0f),
                Is.EqualTo(1f));
            Assert.That(
                FogFalloff.CalculateSoftVisibility(10.01f, 10f, 0f),
                Is.EqualTo(0f));
        }
    }
}
