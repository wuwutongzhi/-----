Shader "DesktopGame/UI/PremultipliedAlpha"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Exposure ("Exposure", Range(0.2, 2.0)) = 0.86
        _HighlightShoulder ("Highlight Soft Roll-Off", Range(0.0, 2.0)) = 0.55

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float _Exposure;
            float _HighlightShoulder;
            float4 _ClipRect;
            float4 _MainTex_ST;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 tex = tex2D(_MainTex, IN.texcoord);
                half a = saturate(tex.a);

                // Unpremultiply safely where alpha > 0, apply exposure + soft highlight compression
                // so HDR ZZZ output never clips pale skin / white clothing to flat white, then re-premultiply.
                half3 straight = (a > 0.002h) ? (tex.rgb / a) : tex.rgb;
                half3 exposed = straight * (half)_Exposure;
                half3 over = max(exposed - 0.72h, 0.0h);
                half3 toned = exposed / (1.0h + over * (half)_HighlightShoulder);
                half3 premul = (a > 0.002h) ? (toned * a) : (tex.rgb * (half)(_Exposure * 0.5h));

                half4 col;
                col.rgb = premul * IN.color.rgb * IN.color.a;
                col.a = saturate(a * IN.color.a);

                #ifdef UNITY_UI_CLIP_RECT
                half clip = UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                col *= clip;
                #endif

                return col;
            }
            ENDCG
        }
    }
}
