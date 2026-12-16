// Procedural sky (skybox material): gradient, sun glow, drifting clouds and stars at night.
// Port of the web version's sky dome shader (world/Daylight.ts). Built-in render pipeline.
Shader "Supermarket/Sky"
{
    Properties
    {
        // linear colors, set with Material.SetVector (no color space conversion)
        _Top ("Top", Vector) = (0.03, 0.21, 0.67, 1)
        _Horizon ("Horizon", Vector) = (0.49, 0.72, 0.89, 1)
        _Bottom ("Bottom", Vector) = (0.04, 0.07, 0.09, 1)
        _SunDir ("Sun Direction", Vector) = (0.3, 0.8, -0.4, 0)
        _SunColor ("Sun Color", Vector) = (1, 0.9, 0.67, 1)
        _Stars ("Stars", Range(0, 1)) = 0
        _Cloud ("Clouds", Range(0, 1)) = 0.6
        _SkyTime ("Time", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            // colors are given as linear values in vectors (no gamma conversion)
            float4 _Top, _Horizon, _Bottom, _SunColor, _SunDir;
            float _Stars, _Cloud, _SkyTime;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            float hash3(float3 p) { return frac(sin(dot(p, float3(12.9898, 78.233, 37.719))) * 43758.5453); }
            float noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = frac(sin(dot(i, float2(127.1, 311.7))) * 43758.5453);
                float b = frac(sin(dot(i + float2(1.0, 0.0), float2(127.1, 311.7))) * 43758.5453);
                float c = frac(sin(dot(i + float2(0.0, 1.0), float2(127.1, 311.7))) * 43758.5453);
                float d = frac(sin(dot(i + float2(1.0, 1.0), float2(127.1, 311.7))) * 43758.5453);
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float3 col = h > 0.0
                    ? lerp(_Horizon.rgb, _Top.rgb, pow(smoothstep(0.0, 0.55, h), 0.7))
                    : lerp(_Horizon.rgb, _Bottom.rgb, smoothstep(0.0, -0.2, h));
                float sd = max(dot(d, normalize(_SunDir.xyz)), 0.0);
                col += _SunColor.rgb * (pow(sd, 900.0) * 3.0 + pow(sd, 18.0) * 0.35 + pow(sd, 3.0) * 0.08);
                if (h > 0.0)
                {
                    float2 uv = d.xz / (h + 0.25) * 1.6 + float2(_SkyTime * 0.004, 0.0);
                    float n = noise2(uv * 2.0) * 0.55 + noise2(uv * 4.3) * 0.3 + noise2(uv * 9.1) * 0.15;
                    float cl = smoothstep(0.52, 0.78, n) * _Cloud * smoothstep(0.02, 0.25, h);
                    float3 cloudCol = lerp(_Horizon.rgb * 1.05, float3(1, 1, 1), 0.6) * (0.55 + 0.45 * (1.0 - _Stars));
                    col = lerp(col, cloudCol, cl * 0.85);
                    if (_Stars > 0.01)
                    {
                        float3 g = floor(d * 260.0);
                        float s = step(0.9975, hash3(g));
                        float tw = 0.6 + 0.4 * sin(_SkyTime * 3.0 + hash3(g + 1.0) * 30.0);
                        col += s * tw * _Stars * (1.0 - cl) * smoothstep(0.05, 0.3, h);
                    }
                }
                return float4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
