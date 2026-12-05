// UnitUserValue.hlsl
// -----------------------------------------------------------------------------
// Decodes the renderer user value (MeshRenderer.SetShaderUserValue) written by UnitRenderStateComponent.cs.
// Shared by "EmpireAtWar/Ship Lit" (hull) and "EmpireAtWar/Ship Light Overlay" (lights): the hull damage
// level and seed sit at the same bits in both layouts, so ShipHullDamage.hlsl reads them the same way.
//
// Hull renderers:
//   bits 0-7 : team. 0 -> the renderer has no owner (prefab preview, editor): no team color.
//                    n > 0 -> palette index n - 1.
//   bit 8    : hovered
//   bit 9    : selected
//   bit 10   : attack-order feedback
//   bits 11-15: hull damage level, 0 = intact, 31 = destroyed (see ShipHullDamage.hlsl)
//   bits 16-20: hull damage pattern seed
//   bits 21-31: outline owner id, 1-2047, shared by every renderer of one unit (see ShipOutlinePass.hlsl)
//
// Light renderers (ShipLightUserValue.cs):
//   bit 0    : light target, 0 = on, 1 = off
//   bits 1-10 : transition start, low 10 bits of 10 ms ticks
//   bits 11-20: hull damage level and seed (as above)
//   bits 21-31: transition start, high 11 bits. Start 0 = settled at the target.
// -----------------------------------------------------------------------------
#ifndef UNIT_USER_VALUE_INCLUDED
#define UNIT_USER_VALUE_INCLUDED

#define NO_TEAM_USER_VALUE 0u
#define TEAM_USER_VALUE_MASK 0xFFu
#define HIGHLIGHT_USER_VALUE_SHIFT 8u
#define HIGHLIGHT_USER_VALUE_MASK 0x7u
#define HOVERED_FLAG 1u
#define SELECTED_FLAG 2u
#define ATTACKED_FLAG 4u
#define HULL_DAMAGE_LEVEL_SHIFT 11u
#define HULL_DAMAGE_LEVEL_MASK 0x1Fu
#define HULL_DAMAGE_MAX_LEVEL 31.0
#define HULL_DAMAGE_SEED_SHIFT 16u
#define HULL_DAMAGE_SEED_MASK 0x1Fu
#define OUTLINE_OWNER_USER_VALUE_SHIFT 21u
#define OUTLINE_OWNER_USER_VALUE_MASK 0x7FFu

#define LIGHT_OFF_FLAG 1u
#define LIGHT_LOW_TICKS_SHIFT 1u
#define LIGHT_LOW_TICKS_MASK 0x3FFu
#define LIGHT_LOW_TICKS_BITS 10u
#define LIGHT_HIGH_TICKS_SHIFT 21u
#define LIGHT_TICK_MASK 0x1FFFFFu
#define LIGHT_TICKS_PER_SECOND 100.0
// Mirrors ShipLightUserValue.BLINK_OUT_SECONDS / BLINK_ON_SECONDS.
#define LIGHT_BLINK_OUT_SECONDS 0.8
#define LIGHT_BLINK_ON_SECONDS 0.5

// Same as UnitIonStunRendererFeature.ION_STUN_RENDERING_LAYER: set on hull renderers while the unit is stunned.
#define ION_STUN_RENDERING_LAYER (1u << 30)

// 0 = intact, 1 = destroyed.
half GetHullDamageLevel()
{
    uint level = (unity_RendererUserValue >> HULL_DAMAGE_LEVEL_SHIFT) & HULL_DAMAGE_LEVEL_MASK;
    return (half)(level / HULL_DAMAGE_MAX_LEVEL);
}

uint GetHullDamageSeed()
{
    return (unity_RendererUserValue >> HULL_DAMAGE_SEED_SHIFT) & HULL_DAMAGE_SEED_MASK;
}

#endif // UNIT_USER_VALUE_INCLUDED
