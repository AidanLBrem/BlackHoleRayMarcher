Shader "BlackHoleRayMarcher/Demo/Ellis Wormhole"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"
            #include "CelestialSky.hlsl"

            float _ObserverDistance; // Signed proper distance, in throat radii b.
            float _Aspect;

            float4 Frag(v2f_img input) : SV_Target
            {
                float2 screen = (input.uv * 2.0 - 1.0) * float2(_Aspect, 1.0);
                float3 view = normalize(float3(screen * 0.65, 1.0));
                float transverse = length(view.xy);
                float2 tangent = view.xy / max(transverse, 1e-8);

                // Ellis metric: ds² = -dt² + dl² + (l² + b²) dOmega², b = 1.
                // Compactify both infinities with x = atan(l), and reparameterize
                // the ray by dt/ds = 1+l². Then x' = v, v' = B² sin(x)cos(x),
                // and phi' = B, where B is the conserved impact parameter.
                float l = _ObserverDistance;
                float B = sqrt(1.0 + l*l) * transverse;
                float x = atan(l);
                float v = -view.z; // Camera always faces decreasing l through the throat.
                float phi = 0.0;
                float h = 0.055 / max(1.0, B);
                const float infinityAngle = 1.570796327;

                [loop] for (int i = 0; i < 384; i++)
                {
                    float halfV = v + 0.5*h*B*B*sin(x)*cos(x);
                    float nextX = x + h*halfV;
                    if (abs(nextX) >= infinityAngle)
                    {
                        float fraction = (sign(nextX)*infinityAngle - x) / (nextX - x);
                        phi += fraction*h*B;
                        float3 skyDir = float3(tangent * sin(phi), cos(phi));
                        return float4(CelestialSky(skyDir, nextX < 0.0), 1.0);
                    }
                    x = nextX;
                    v = halfV + 0.5*h*B*B*sin(x)*cos(x);
                    phi += h*B;
                }
                // Unresolved near-critical rays circling the throat.
                return float4(0.12, 0.13, 0.15, 1.0);
            }
            ENDCG
        }
    }
}
