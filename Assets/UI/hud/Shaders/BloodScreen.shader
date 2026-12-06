// Full-screen blood for the player's damage feedback (drawn by BloodScreen on a RawImage; _MainTex = tiling noise).
//  - _Coverage (0-1, from missing health): blotchy blood creeps in from the screen edges, eating into the view,
//    and the edges darken so you see less and less.
//  - _Hit (0-1, decays after each hit): a fresh splatter with its own random pattern (_HitSeed).
// The blood shapes come from noise, so every life (_Seed) and every hit look different.
Shader "Devils Harvest/UI/Blood Screen"
{
    Properties
    {
        _MainTex ("Noise (tiling)", 2D) = "gray" {}
        _Coverage ("Coverage", Range(0, 1)) = 0
        _Hit ("Hit Splatter", Range(0, 1)) = 0
        _Seed ("Seed (xy)", Vector) = (0, 0, 0, 0)
        _HitSeed ("Hit Seed (xy)", Vector) = (0.5, 0.5, 0, 0)
        _Aspect ("Screen Aspect", Float) = 1.78
        _Scale ("Blob Scale", Float) = 0.85
        _BloodColor ("Blood (fresh, at the edge of a splatter)", Color) = (0.55, 0.02, 0.02, 1)
        _DeepColor ("Blood (thick)", Color) = (0.2, 0.0, 0.005, 1)
        _DarkColor ("Vision Darkening", Color) = (0.05, 0.0, 0.0, 1)
        _Opacity ("Blood Opacity", Range(0, 1)) = 0.93
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Coverage, _Hit, _Aspect, _Scale, _Opacity;
            float4 _Seed, _HitSeed;
            fixed4 _BloodColor, _DeepColor, _DarkColor;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float Noise(float2 p, float2 seed, float t)
            {
                float a = tex2D(_MainTex, p + seed).r;
                float b = tex2D(_MainTex, p * 2.3 + seed * 1.7 + float2(t * 0.004, -t * 0.006)).r;
                float c = tex2D(_MainTex, p * 5.1 - seed + float2(0, t * 0.01)).r;
                return a * 0.6 + b * 0.28 + c * 0.12;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 centred = (i.uv - 0.5) * 2.0;
                float r = length(centred) * 0.7071;              // 0 centre, ~0.7 edges, 1 corners
                float2 p = i.uv * float2(_Aspect, 1.0) * _Scale;

                // Blood that stays while you're hurt: noise plus distance from centre, cut at a threshold that
                // drops as coverage rises, so blotches grow inward from the edges.
                float n = Noise(p, _Seed.xy, t);
                float v = r * 1.05 + n * 0.8;
                float thr = lerp(1.55, 0.55, _Coverage);
                float soak = smoothstep(thr - 0.05, thr + 0.015, v);
                float depth = saturate((v - thr) / 0.35);

                // A fresh splatter on each hit.
                float nh = Noise(p * 1.15, _HitSeed.xy, 0);
                float vh = r * 0.95 + nh * 0.85;
                float thrH = lerp(1.75, 0.85, _Hit);
                float splat = smoothstep(thrH - 0.04, thrH + 0.01, vh) * step(0.001, _Hit);
                depth = max(depth, saturate((vh - thrH) / 0.3) * splat);

                float blood = max(soak, splat);
                fixed3 col = lerp(_BloodColor.rgb, _DeepColor.rgb, depth);
                // A darker, wetter rim right at the blood's edge, and a faint glossy sheen inside.
                float rim = 1.0 - saturate(abs(v - thr) / 0.025);
                col *= 1.0 - rim * soak * 0.45;
                col += (1.0 - depth) * 0.06 * smoothstep(0.55, 0.75, n);

                // Vision narrows: the edges sink into darkness as health drops.
                float dark = saturate((r - lerp(0.9, 0.12, _Coverage)) / 0.5) * _Coverage * 0.95;

                float a = blood * _Opacity;
                fixed3 outCol = lerp(_DarkColor.rgb, col, a / max(a + dark * (1.0 - a), 0.0001));
                float outA = a + dark * (1.0 - a);
                return fixed4(outCol, outA * i.color.a);
            }
            ENDCG
        }
    }
}
