Shader "EmpireAtWar/UI/Squadron Frame"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _PlateColor ("Plate Color", Color) = (0.063, 0.102, 0.161, 0.98)
        _SelectionColor ("Selection Glow Color", Color) = (1, 1, 1, 0.85)
        _GlowWidth ("Selection Glow Width", Float) = 8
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
                float radius = 0.14;
                float2 edge = (abs(uv - 0.5) - float2(0.445, 0.405)) * aspect + radius;
                float plateDistance = length(max(edge, 0)) + min(max(edge.x, edge.y), 0) - radius;
                float platePixels = plateDistance / max(fwidth(plateDistance), 0.00001);
                float plate = saturate(0.5 - platePixels);
                // Vertex alpha carries selection.
                float selected = step(0.75, i.color.a);

                // Team-coloured rim; selection tints the plate.
                float edgeBlend = saturate(1.75 + platePixels);
                half4 fillColor = _PlateColor;
                fillColor.rgb = lerp(fillColor.rgb, half3(0.16, 0.045, 0.45), 0.13 * selected);
                half4 plateColor = lerp(fillColor, half4(i.color.rgb, 1), edgeBlend);
                float plateAlpha = plate * plateColor.a;
                half4 result = half4(plateColor.rgb * plateAlpha, plateAlpha);

                // Selection glow sits behind the plate and fades out over _GlowWidth frame units.
                float glowDistance = max(plateDistance, 0) * 2 * minHalf;
                float glow = saturate(1 - glowDistance / _GlowWidth);
                glow = glow * glow * selected * _SelectionColor.a;
                result += half4(_SelectionColor.rgb * glow, glow) * (1 - plateAlpha);
                #ifdef UNITY_UI_CLIP_RECT
                result *= UnityGet2DClipping(i.position.xy, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
