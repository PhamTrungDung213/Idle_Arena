Shader "AIArena/PixelHeroFX"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FlashColor ("Flash Color", Color) = (1,1,1,1)
        _FlashAmount ("Flash Amount", Range(0, 1)) = 0
        _AuraColor ("Aura Color", Color) = (1,0.2,0.2,1)
        _AuraAmount ("Aura Amount", Range(0, 1)) = 0
        _ShimmerColor ("Rarity Shimmer Color", Color) = (1,0.85,0.25,1)
        _ShimmerAmount ("Rarity Shimmer", Range(0, 1)) = 0
        _Grayscale ("Dead Grayscale", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "RenderPipeline"="UniversalPipeline"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "SpriteUnlitFX"
            Tags { "LightMode"="Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FlashColor;
                half _FlashAmount;
                half4 _AuraColor;
                half _AuraAmount;
                half4 _ShimmerColor;
                half _ShimmerAmount;
                half _Grayscale;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * IN.color;

                // Pixel-crisp 1px neighbor alpha sample for GPU aura/outline
                float2 px = _MainTex_TexelSize.xy;
                half aL = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(-px.x, 0)).a;
                half aR = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2( px.x, 0)).a;
                half aU = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(0,  px.y)).a;
                half aD = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(0, -px.y)).a;
                half neighborMax = max(max(aL, aR), max(aU, aD));
                half outlineMask = saturate(neighborMax - tex.a);

                // Dead grayscale desaturation
                if (_Grayscale > 0.01)
                {
                    half lum = dot(tex.rgb, half3(0.299, 0.587, 0.114));
                    tex.rgb = lerp(tex.rgb, half3(lum, lum, lum) * 0.65, _Grayscale);
                }

                // Legendary/Epic diagonal GPU shimmer wave
                if (_ShimmerAmount > 0.01 && tex.a > 0.1)
                {
                    float wave = sin((IN.uv.x + IN.uv.y) * 14.0 - _Time.y * 5.0) * 0.5 + 0.5;
                    half shine = pow(wave, 5.0) * _ShimmerAmount * 0.65;
                    tex.rgb += _ShimmerColor.rgb * shine;
                }

                // Berserk / Shield / Active-turn pulsing GPU aura on 1px outline
                if (_AuraAmount > 0.01)
                {
                    half pulse = 0.65 + 0.35 * sin(_Time.y * 7.5);
                    half auraAlpha = outlineMask * _AuraAmount * pulse;
                    tex.rgb = lerp(tex.rgb, _AuraColor.rgb * (1.25 * pulse), auraAlpha);
                    tex.a = max(tex.a, auraAlpha);
                }

                // Hit flash on GPU
                tex.rgb = lerp(tex.rgb, _FlashColor.rgb, _FlashAmount * step(0.05, tex.a));
                return tex;
            }
            ENDHLSL
        }

        // Fallback pass for Universal Forward (in case 3D URP renderer is active)
        Pass
        {
            Name "SpriteForwardFallback"
            Tags { "LightMode"="SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FlashColor;
                half _FlashAmount;
                half4 _AuraColor;
                half _AuraAmount;
                half4 _ShimmerColor;
                half _ShimmerAmount;
                half _Grayscale;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * IN.color;
                float2 px = _MainTex_TexelSize.xy;
                half neighborMax = max(
                    max(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(-px.x, 0)).a,
                        SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2( px.x, 0)).a),
                    max(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(0,  px.y)).a,
                        SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(0, -px.y)).a));
                half outlineMask = saturate(neighborMax - tex.a);

                if (_Grayscale > 0.01)
                {
                    half lum = dot(tex.rgb, half3(0.299, 0.587, 0.114));
                    tex.rgb = lerp(tex.rgb, half3(lum, lum, lum) * 0.65, _Grayscale);
                }

                if (_ShimmerAmount > 0.01 && tex.a > 0.1)
                {
                    float wave = sin((IN.uv.x + IN.uv.y) * 14.0 - _Time.y * 5.0) * 0.5 + 0.5;
                    tex.rgb += _ShimmerColor.rgb * (pow(wave, 5.0) * _ShimmerAmount * 0.65);
                }

                if (_AuraAmount > 0.01)
                {
                    half pulse = 0.65 + 0.35 * sin(_Time.y * 7.5);
                    half auraAlpha = outlineMask * _AuraAmount * pulse;
                    tex.rgb = lerp(tex.rgb, _AuraColor.rgb * (1.25 * pulse), auraAlpha);
                    tex.a = max(tex.a, auraAlpha);
                }

                tex.rgb = lerp(tex.rgb, _FlashColor.rgb, _FlashAmount * step(0.05, tex.a));
                return tex;
            }
            ENDHLSL
        }
    }
}
