using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>
    /// Packs a unit light blink (on / off) into the renderer user value of "EmpireAtWar/Ship Light Overlay" and
    /// mirrors the shader's progress, so a reversal mid-blink can start from what is on screen.
    /// Bit 0: target (0 = on, 1 = off). Bits 1-10 and 21-31: transition start in 10 ms ticks (low 10 / high 11 bits).
    /// Bits 11-20 are the hull damage level and seed, shared with the hull layout (ShipLitInput.hlsl).
    /// Start tick 0 = settled at the target, so a value of 0 is "lights on" for previews and unwired units.
    /// </summary>
    public static class ShipLightUserValue
    {
        // Mirrored as #defines in ShipLightOverlay.shader.
        public const float BLINK_OUT_SECONDS = 0.8f;
        public const float BLINK_ON_SECONDS = 0.5f;
        public const float TICKS_PER_SECOND = 100f;
        public const uint TICK_MASK = 0x1FFFFFu;
        public const uint DAMAGE_MASK = 0x3FFu << 11;
        public const uint SETTLED_ON = 0u;

        private const uint OFF_BIT = 1u;
        private const int LOW_TICKS_SHIFT = 1;
        private const uint LOW_TICKS_MASK = 0x3FFu;
        private const int LOW_TICKS_BITS = 10;
        private const int HIGH_TICKS_SHIFT = 21;

        public static uint Settled(bool off) => off ? OFF_BIT : SETTLED_ON;

        /// <summary>
        /// A transition toward <paramref name="off"/> starting now. <paramref name="fromProgress"/> is the progress of
        /// the running transition (1 = settled): the new one is back-dated so the cells lit now stay lit.
        /// </summary>
        public static uint Start(bool off, float nowSeconds, float fromProgress)
        {
            float startSeconds = nowSeconds - (1f - Mathf.Clamp01(fromProgress)) * GetDuration(off);
            uint ticks = ToTicks(startSeconds);
            // Tick 0 means "settled"; a real transition never uses it.
            if (ticks == 0u)
                ticks = 1u;
            return Settled(off) | ((ticks & LOW_TICKS_MASK) << LOW_TICKS_SHIFT) |
                   ((ticks >> LOW_TICKS_BITS) << HIGH_TICKS_SHIFT);
        }

        public static bool IsOff(uint value) => (value & OFF_BIT) != 0u;

        /// <summary>0 = transition just started, 1 = settled at the target.</summary>
        public static float GetProgress(uint value, float nowSeconds)
        {
            uint startTicks = GetStartTicks(value);
            if (startTicks == 0u)
                return 1f;

            uint elapsedTicks = (ToTicks(nowSeconds) - startTicks) & TICK_MASK;
            return Mathf.Clamp01(elapsedTicks / (TICKS_PER_SECOND * GetDuration(IsOff(value))));
        }

        public static uint GetStartTicks(uint value) =>
            ((value >> LOW_TICKS_SHIFT) & LOW_TICKS_MASK) | ((value >> HIGH_TICKS_SHIFT) << LOW_TICKS_BITS);

        private static float GetDuration(bool off) => off ? BLINK_OUT_SECONDS : BLINK_ON_SECONDS;

        private static uint ToTicks(float seconds) =>
            unchecked((uint)Mathf.FloorToInt(seconds * TICKS_PER_SECOND)) & TICK_MASK;
    }
}
