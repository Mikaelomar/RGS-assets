// Realistic characters (Rocketbox): colour, tangent-space normal map and a grey specular map that drives
// smoothness. Opaque, Standard lighting with shadows. Built-in render pipeline.
Shader "Supermarket/Character"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        _SpecMap ("Specular (grey)", 2D) = "gray" {}
        _Smooth ("Smoothness at full specular", Range(0,1)) = 0.45
        _SmoothMin ("Minimum smoothness", Range(0,1)) = 0.06
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _SpecMap;
        fixed4 _Color;
        half _BumpScale, _Smooth, _SmoothMin;
        struct Input
        {
            float2 uv_MainTex;
        };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            half s = tex2D(_SpecMap, IN.uv_MainTex).r;
            o.Smoothness = max(_SmoothMin, s * _Smooth);
            o.Metallic = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
