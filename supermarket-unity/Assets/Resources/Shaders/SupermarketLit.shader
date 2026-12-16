// Lit surface shader used for everything solid: vertex colors (from the web version's models) x texture,
// optional normal map and emission (night windows; lamps use the vertex color as the glow color). Built-in render pipeline.
Shader "Supermarket/Lit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        _Glossiness ("Smoothness", Range(0,1)) = 0.2
        _Metallic ("Metallic", Range(0,1)) = 0
        _EmissionMap ("Emission", 2D) = "white" {}
        _EmissionColor ("Emission (linear, set with SetVector)", Vector) = (0,0,0,0)
        [Toggle] _EmissionVC ("Emission x Vertex Color", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _EmissionMap;
        half _BumpScale;
        half _Glossiness;
        half _Metallic;
        fixed4 _Color;
        half4 _EmissionColor;
        half _EmissionVC;
        struct Input
        {
            float2 uv_MainTex;
            float4 vcol;
        };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.vcol = v.color;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color * IN.vcol;
            o.Albedo = c.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb * lerp(half3(1, 1, 1), IN.vcol.rgb, _EmissionVC);
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
