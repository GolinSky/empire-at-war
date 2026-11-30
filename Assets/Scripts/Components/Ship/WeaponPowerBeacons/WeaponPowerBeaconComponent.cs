using EmpireAtWar.Components.Combat;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Mvc;
using UnityEngine;
using VContainer;

namespace EmpireAtWar.Components.Ship.WeaponPowerBeacons
{
    /// <summary>
    /// Red battle-alert lamps that blink on the hull while weapon power is boosted
    /// (<see cref="CombatModifiers.IsWeaponPowerBoosted"/>). AlertBeacon.shader billboards and blinks each lamp on the GPU;
    /// this component writes the renderer user value only when the boost starts or stops.
    /// Every lamp gets the same value, so the whole ship blinks in sync.
    /// Fog hides the lamps through FogVisibilityComponent; no other user value writer lists them.
    /// </summary>
    public sealed class WeaponPowerBeaconComponent : MonoBehaviour, IMonoComponent, IInitializable
    {
        public const uint OFF = 0u;
        public const uint ON_BIT = 0x1u;
        public const int TIME_SHIFT = 10;
        public const uint TIME_MASK = 0x3FFFFFu;
        private const float TICKS_PER_SECOND = 100f;

        [SerializeField] private MeshRenderer[] beacons;

        private CombatModifiers _modifiers;
        private uint _userValue;
        private bool _isOn;
        private bool _isReleased = true;

        [Inject]
        private void Construct(CombatModifiers modifiers)
        {
            _modifiers = modifiers;
        }

        public void Initialize()
        {
            _isReleased = false;
            _modifiers.Changed += Refresh;
            Refresh();
        }

        public void Release()
        {
            if (_isReleased) return;
            _isReleased = true;
            _modifiers.Changed -= Refresh;
            // A reused ship view starts its next life with dark lamps.
            Apply(false);
        }

        /// <summary>Same layout as AlertBeacon.shader; _Time.y there is the time since level load.</summary>
        public static uint EncodeUserValue(float startSeconds)
        {
            uint ticks = (uint)(startSeconds * TICKS_PER_SECOND) & TIME_MASK;
            return ON_BIT | (ticks << TIME_SHIFT);
        }

        // The GPU Resident Drawer registers renderers on activation into reused instance slots, so a value
        // written while inactive can lose to the slot's previous unit (see UnitRenderStateComponent).
        private void OnEnable()
        {
            WriteUserValue();
        }

        private void Refresh() => Apply(_modifiers.IsWeaponPowerBoosted);

        private void Apply(bool isOn)
        {
            if (_isOn == isOn) return;
            _isOn = isOn;
            _userValue = isOn ? EncodeUserValue(Time.timeSinceLevelLoad) : OFF;
            WriteUserValue();
        }

        private void WriteUserValue()
        {
            for (int i = 0; i < beacons.Length; i++) beacons[i].SetShaderUserValue(_userValue);
        }
    }
}
