using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Platform.Graphics;
using VContainer;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>
    /// Composes team color, highlight flags and hull damage without changing shared materials.
    /// Bit layout matches ShipLitInput.hlsl.
    /// </summary>
    public sealed class UnitRenderStateComponent : MonoBehaviour, IUnitRenderStateComponent
    {
        // Matches NO_TEAM_USER_VALUE in ShipLitInput.hlsl: 0 means "no owner", n means palette index n - 1.
        private const uint FIRST_TEAM_USER_VALUE = 1u;
        private const uint TEAM_USER_VALUE_MASK = 0xFFu;
        private const int HIGHLIGHT_SHIFT = 8;
        private const uint HIGHLIGHT_MASK = 0x7u << HIGHLIGHT_SHIFT;
        private const int HULL_DAMAGE_LEVEL_SHIFT = 11;
        private const uint HULL_DAMAGE_LEVEL_MASK = 0x1Fu << HULL_DAMAGE_LEVEL_SHIFT;
        private const int HULL_DAMAGE_MAX_LEVEL = 31;
        private const int HULL_DAMAGE_SEED_SHIFT = 16;
        private const uint HULL_DAMAGE_SEED_MASK = 0x1Fu << HULL_DAMAGE_SEED_SHIFT;
        private const int OUTLINE_OWNER_SHIFT = 21;
        private const uint OUTLINE_OWNER_COUNT = 0x7FFu;

        [SerializeField] private MeshRenderer[] meshRenderers;
        // "Ship Light Overlay" renderers: hull damage bits plus the light blink (ShipLightUserValue), no highlight.
        [SerializeField] private MeshRenderer[] lightRenderers;

        private uint _userValue;
        private uint _lightTransition;
        private int _enabledFrame = -1;
        private bool _ionStunned;

        /// <summary>Team, hull damage and pattern seed, without the live highlight: what a wreck inherits.</summary>
        public uint WreckUserValue => _userValue & ~HIGHLIGHT_MASK;

        [Inject]
        private void Construct(IPlayerRoster playerRoster, PlayerId owner)
        {
            ApplyUserValue(GetTeamUserValue(owner, playerRoster) | GetSeedBits() | GetOutlineOwnerBits() |
                (_userValue & (HIGHLIGHT_MASK | HULL_DAMAGE_LEVEL_MASK)));
        }

        public void SetHighlight(UnitHighlight flags)
        {
            ApplyUserValue((_userValue & ~HIGHLIGHT_MASK) | ((uint)flags << HIGHLIGHT_SHIFT));
        }

        /// <summary>Quantizes hull (1 = intact) into 32 damage levels (0-31); any lost hull shows at least level 1.</summary>
        public void SetHullDamage(float hullPercentage)
        {
            uint level = (uint)GetHullDamageLevel(hullPercentage);
            ApplyUserValue((_userValue & ~HULL_DAMAGE_LEVEL_MASK) | (level << HULL_DAMAGE_LEVEL_SHIFT));
        }

        /// <summary>Puts the hull on the ion stun layer, so UnitIonStunRenderPass draws electricity over it.</summary>
        public void SetIonStunned(bool stunned)
        {
            if (_ionStunned == stunned)
            {
                return;
            }

            _ionStunned = stunned;
            WriteUserValue();
            // Lights blink out / on with the stun. A view that is inactive (spawn, pool reuse) or appeared this frame
            // (save load restores stuns right after the rebuild) settles at once, so no blink replays when it appears.
            // Shader sync clock, as ShipEngineGlowComponent.
            float now = Time.timeSinceLevelLoad;
            bool animate = gameObject.activeInHierarchy && Time.frameCount != _enabledFrame;
            _lightTransition = animate
                ? ShipLightUserValue.Start(stunned, now, ShipLightUserValue.GetProgress(_lightTransition, now))
                : ShipLightUserValue.Settled(stunned);
            WriteLightValue();
        }

        /// <summary>Hull scorch level 0-31 shown for this hull; each higher level switches on more marks.</summary>
        private static int GetHullDamageLevel(float hullPercentage) =>
            Mathf.Clamp(Mathf.CeilToInt((1f - hullPercentage) * HULL_DAMAGE_MAX_LEVEL), 0, HULL_DAMAGE_MAX_LEVEL);

        // The entity factory writes team and damage while the unit is still inactive. The GPU Resident Drawer
        // registers renderers on activation into reused instance slots, so a value written before that can lose to
        // the slot's previous (dead, damaged) unit. Writing again once enabled keeps the drawer in sync.
        private void OnEnable()
        {
            _enabledFrame = Time.frameCount;
            WriteUserValue();
            WriteLightValue();
        }

        private void ApplyUserValue(uint userValue)
        {
            if (_userValue == userValue)
            {
                return;
            }

            bool damageChanged = ((_userValue ^ userValue) & ShipLightUserValue.DAMAGE_MASK) != 0u;
            _userValue = userValue;
            WriteUserValue();
            // Highlight changes skip the lights: they carry only damage bits and the blink.
            if (damageChanged)
                WriteLightValue();
        }

        private void WriteLightValue()
        {
            uint lightValue = (_userValue & ShipLightUserValue.DAMAGE_MASK) | _lightTransition;
            foreach (MeshRenderer lightRenderer in lightRenderers)
                lightRenderer.SetShaderUserValue(lightValue);
        }

        private void WriteUserValue()
        {
            uint userValue = _userValue;
            foreach (MeshRenderer meshRenderer in meshRenderers)
            {
                meshRenderer.SetShaderUserValue(userValue);
                uint layers = meshRenderer.renderingLayerMask;
                uint stateLayers = layers & ~(UnitOutlineRendererFeature.OUTLINE_RENDERING_LAYER |
                                              UnitIonStunRendererFeature.ION_STUN_RENDERING_LAYER);
                if ((userValue & HIGHLIGHT_MASK) != 0)
                    stateLayers |= UnitOutlineRendererFeature.OUTLINE_RENDERING_LAYER;
                if (_ionStunned)
                    stateLayers |= UnitIonStunRendererFeature.ION_STUN_RENDERING_LAYER;
                if (layers != stateLayers)
                    meshRenderer.renderingLayerMask = stateLayers;
            }
        }

        // Stable per unit, no shared random state: ships of one class get different scorch patterns.
        private uint GetSeedBits()
        {
            uint seed = unchecked((uint)GetEntityId().GetHashCode() * 2654435761u) >> 27;
            return seed << HULL_DAMAGE_SEED_SHIFT;
        }

        // 1-2047, shared by all of this unit's renderers: an outline hides only over its own unit's pixels.
        private uint GetOutlineOwnerBits()
        {
            uint owner = 1u + unchecked((uint)GetEntityId().GetHashCode() * 2246822519u) % OUTLINE_OWNER_COUNT;
            return owner << OUTLINE_OWNER_SHIFT;
        }

        private static uint GetTeamUserValue(PlayerId owner, IPlayerRoster playerRoster)
        {
            return FIRST_TEAM_USER_VALUE + (uint)playerRoster.Get(owner).ColorIndex;
        }
    }
}
