Shader "DesktopGame/InkWindowHalftone"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Viewport ("Viewport", Vector) = (1000, 600, 0, 0)
        _Phase ("Phase", Float) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Vertex
            {
                float4 position : POSITION;
                fixed4 color : COLOR;
            };

            struct Fragment
            {
                float4 position : SV_POSITION;
                float2 localPoint : TEXCOORD0;
                fixed4 color : COLOR;
            };

            float4 _Viewport;
            float4 _ClipRect;
            float _Phase;

            Fragment vert(Vertex input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.localPoint = input.position.xy;
                output.color = input.color;
                return output;
            }

            fixed4 frag(Fragment input) : SV_Target
            {
                float2 field = input.localPoint / max(_Viewport.xy, float2(1, 1));
                float along = dot(field, float2(.86, .51));
                float across = dot(field, float2(-.51, .86));
                float bend = .065 * sin(along * 5.5 + _Phase * .38);
                float distanceFromLight = abs(across - bend);
                float shade = smoothstep(.025, .39, distanceFromLight);
                float arc = 1 - smoothstep(.013, .083, abs(across + .37 - along * along * .54 + bend * .35));
                shade = saturate(shade + arc * smoothstep(-.2, .55, along) * .29);

                // The lattice stays fixed. Changing only the dot radii keeps its motion crisp.
                float2 grid = input.localPoint / 7.5;
                float2 dotPoint = frac(grid + .5) - .5;
                float grain = frac(sin(dot(floor(grid + .5), float2(127.1, 311.7))) * 4375.85);
                float radius = lerp(.042, .694, shade) + (grain - .5) * .024;
                float edge = clamp(max(fwidth(grid.x), fwidth(grid.y)) * .52, .012, .15);
                float paper = smoothstep(radius - edge, radius + edge, length(dotPoint));
                fixed4 color = fixed4(paper, paper, paper, input.color.a);
                #ifdef UNITY_UI_CLIP_RECT
                    color.a *= UnityGet2DClipping(input.localPoint, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - .001);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
