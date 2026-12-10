// ShipLit.shader
// -----------------------------------------------------------------------------
// One lit shader for every ship, station and platform, with per-owner team colors.
//
// Design goals
//   * Standard unit materials share a shader variant with neutral texture defaults.
//     Projected hull markings opt into a separate forward variant.
//   * Team color without extra materials: the owner's palette index arrives through
//     MeshRenderer.SetShaderUserValue (see UnitRenderStateComponent.cs), which keeps both the
//     SRP Batcher and the GPU Resident Drawer working. The same per-renderer value carries
//     the hover/selection/attack outline bits (see ShipLitInput.hlsl).
//   * "Simplified lit": URP's physically based lighting, but only the features ships
//     use - metallic workflow, normal, occlusion, emission. No parallax, detail maps,
//     clear coat, transparency, alpha clipping or lightmaps.
//
// Property names match URP/Lit (_BaseMap, _BumpMap, _MetallicGlossMap, ...) so switching
// an existing material to this shader keeps its textures.
// -----------------------------------------------------------------------------
Shader "EmpireAtWar/Ship Lit"
{
    Properties
    {
        [Header(Surface)]
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _MetallicGlossMap("Metallic (R) Smoothness (A)", 2D) = "white" {}
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        [NoScaleOffset][Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Float) = 1.0
        [NoScaleOffset] _OcclusionMap("Occlusion (G)", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 1.0
        [Enum(UV0, 0, UV2, 1)] _OcclusionUV("Occlusion UV Set", Float) = 0
        [NoScaleOffset] _EmissionMap("Emission", 2D) = "white" {}
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Team Color)]
        [NoScaleOffset] _TeamMaskMap("Team Mask (R)", 2D) = "black" {}
        _TeamMaskStrength("Mask Strength", Range(0.0, 1.0)) = 1.0
        _TeamEmissionTint("Emission Tint", Range(0.0, 1.0)) = 0.5

        // Painted livery recolored to the team color. Filled in by Tools/Rendering/Detect Team Livery Colors.
        [Header(Team Livery)]
        _TeamLiveryHue("Livery Hue", Range(0.0, 1.0)) = 0.0
        _TeamLiveryHueRange("Livery Hue Range", Range(0.01, 0.5)) = 0.07
        _TeamLiveryMinSaturation("Livery Min Saturation", Range(0.0, 1.0)) = 0.4
        _TeamLiveryStrength("Livery Strength", Range(0.0, 1.0)) = 0.0

        [Header(Hull Markings)]
        [Toggle(_RADIAL_HULL_MARKINGS)] _RadialHullMarkings("Three Radial Markings", Float) = 0
        [NoScaleOffset] _HullMarkingMap("Marking (Centered Circle, 46% Width)", 2D) = "white" {}
        _HullMarkingInk("Marking Ink (Alpha = Tint Strength)", Color) = (1, 1, 1, 0)
        _HullMarkingSpacing("Distance From Center", Float) = 1.0
        _HullMarkingDiameter("Diameter", Float) = 1.0

        // Per-ship look of ShipHullDamage.hlsl on top of the shared HullDamageSettings. 1 = shared look.
        [Header(Hull Damage)]
        _HullDamageMarkScale("Mark Scale", Range(0.05, 32.0)) = 1.0
        _HullDamageOpacityScale("Soot Opacity Scale", Range(0.0, 2.0)) = 1.0

        // URP's shared shadow/depth passes read _Cutoff; ships never clip, so it stays hidden.
        [HideInInspector] _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // ---------------------------------------------------------------------
        // Color pass: lighting, shadows received, fog, team color.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            // ReinforcementZone uses bit 4 to keep zone graphics behind visible hulls.
            Stencil
            {
                Ref 4
                WriteMask 4
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShipLitPassVertex
            #pragma fragment ShipLitPassFragment
            #pragma shader_feature_local_fragment _RADIAL_HULL_MARKINGS

            // Pipeline keywords: URP turns these on and off from the quality settings and
            // the scene (shadows, light count, SSAO, Forward+). multi_compile compiles a
            // variant for each combination; the "_" entry means "keyword off".
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            // Instancing. "renderinglayer" makes Unity send each instance's rendering-layer
            // data, which is where the renderer user value (our team index) is stored.
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "ShipLitInput.hlsl"
            #include "ShipLitForwardPass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Drawn by UnitOutlineRenderPass for highlighted ships only, into its own owner-id
        // target and depth, right before ShipOutline. Each pixel keeps the id of the nearest
        // highlighted unit, so an outline skips its own interior (hard-normal seams,
        // overlapping parts) yet stays visible over every other hull, highlighted or not.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "ShipOutlineOwner"
            Tags { "LightMode" = "ShipOutlineOwner" }

            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShipOutlineOwnerVertex
            #pragma fragment ShipOutlineOwnerFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "ShipLitInput.hlsl"
            #include "ShipOutlinePass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Drawn after ShipOutlineOwner by UnitOutlineRenderPass.
        // Both faces are expanded: many imported hulls are open, single-sided meshes, so back
        // faces alone leave view-dependent gaps. The owner ids already hide the interior, and
        // the pass claims each pixel in stencil bit 8 so overlapping expanded faces blend once.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "ShipOutline"
            Tags { "LightMode" = "ShipOutline" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 8
                ReadMask 8
                WriteMask 8
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShipOutlineVertex
            #pragma fragment ShipOutlineFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "ShipLitInput.hlsl"
            #include "ShipOutlinePass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Drawn by UnitIonStunRenderPass for ion-disabled units only: electricity crawling over the hull,
        // added on top of the lit color. Same mesh and transform as ForwardLit, so depth matches exactly.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "ShipIonStun"
            Tags { "LightMode" = "ShipIonStun" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend One One

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShipIonStunVertex
            #pragma fragment ShipIonStunFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "ShipLitInput.hlsl"
            #include "ShipIonStunPass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Shadow map pass: ships cast shadows. Standard URP code, reused as-is because
        // it only needs the declarations from ShipLitInput.hlsl.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            // Imported unit meshes are open and single-sided: culling back faces here
            // leaves holes in the cast shadow wherever a part faces away from the sun.
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            // Point/spot lights need the light position instead of a direction.
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "ShipLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Depth prepass: fills the depth buffer early when URP asks for it.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "ShipLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Depth + normals: used by SSAO.
        // ---------------------------------------------------------------------
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShipLitDepthNormalsVertex
            #pragma fragment ShipLitDepthNormalsFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "ShipLitInput.hlsl"
            #include "ShipLitDepthNormalsPass.hlsl"
            ENDHLSL
        }

        // ---------------------------------------------------------------------
        // Per-object motion vectors: TAA, STP, DLSS and FSR 3 reproject moving
        // hulls with them; without this pass moving ships smear. Includes the
        // ship input so the material CBUFFER matches (SRP Batcher).
        // ---------------------------------------------------------------------
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull Back

            HLSLPROGRAM
            #include "ShipLitInput.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }

    // If this shader cannot run, Unity draws the error shader instead of silently falling back.
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
