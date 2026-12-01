Shader "EmpireAtWar/UI/Squadron Frame"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _PlateColor ("Plate Color", Color) = (0, 0, 0, 0.6)
        _SelectionColor ("Selection Glow Color", Color) = (1, 1, 1, 0.85)
        _GlowWidth ("Selection Glow Width", Float) = 8
        _MarkColor ("Attack Mark Color", Color) = (1, 0.16, 0.12, 1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            // UV1 packs the position relative to the frame centre (xy) and the frame half size (zw).
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float4 frame : TEXCOORD1; };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float4 position : TEXCOORD0;
                float4 frame : TEXCOORD1;
            };
            half4 _PlateColor;
            half4 _SelectionColor;
            half4 _MarkColor;
            float _GlowWidth;
            float4 _ClipRect;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.position = v.vertex;
                o.frame = v.frame;
                o.color = v.color;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 halfSize = i.frame.zw;
                float2 uv = i.frame.xy / (2 * halfSize) + 0.5;
                float minHalf = min(halfSize.x, halfSize.y);

                // Rounded plate inside the frame quad; the quad margin outside it holds the selection glow.
                float2 aspect = halfSize / minHalf;
                float radius = 0.07;
                // The plate fills the frame rect exactly, so a square rect draws a square plate.
                float2 edge = (abs(uv - 0.5) - 0.5) * aspect + radius;
                float plateDistance = length(max(edge, 0)) + min(max(edge.x, edge.y), 0) - radius;
                float platePixels = plateDistance / max(fwidth(plateDistance), 0.00001);
                float plate = saturate(0.5 - platePixels);
                // Vertex alpha carries selection and the attack mark (BattleMarker.ApplyColor):
                // idle 0.5 + 0.2 * mark, selected 0.8 + 0.2 * mark.
                float selected = step(0.75, i.color.a);
                float mark = saturate((i.color.a - lerp(0.5, 0.8, selected)) / 0.2);

                // Idle: see-through black plate, team-coloured rim. Selected: the same plate fully opaque, white rim.
                // The attack mark turns the rim red and thickens it from 3 to 5 pixels.
                float edgeBlend = saturate(3 + 2 * mark + platePixels);
                half4 fillColor = _PlateColor;
                fillColor.a = lerp(fillColor.a, 1, selected);
                half3 rimColor = lerp(i.color.rgb, half3(1, 1, 1), selected);
                rimColor = lerp(rimColor, _MarkColor.rgb, mark);
                half4 plateColor = lerp(fillColor, half4(rimColor, 1), edgeBlend);
                float plateAlpha = plate * plateColor.a;
                half4 result = half4(plateColor.rgb * plateAlpha, plateAlpha);

                // Selection and attack-mark glow sit behind the plate and fades out over _GlowWidth frame units.
                float glowDistance = max(plateDistance, 0) * 2 * minHalf;
                float glow = saturate(1 - glowDistance / _GlowWidth);
                glow = glow * glow * max(selected * _SelectionColor.a, mark);
                half3 glowColor = lerp(_SelectionColor.rgb, _MarkColor.rgb, saturate(mark * 4));
                // Outside the plate only: a see-through plate would otherwise show the glow through it.
                result += half4(glowColor * glow, glow) * (1 - plate);
                #ifdef UNITY_UI_CLIP_RECT
                result *= UnityGet2DClipping(i.position.xy, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
