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
            int _StepLimit;
            float3 _Profile; // log10 lapse at throat, log10 lapse at shell, shell distance

            // Cubic interpolation in log lapse; both ends approach exactly N = 1.
            float2 LapseAndLogSlope(float l)
            {
                float depth = abs(l)/_Profile.z;
                if (depth >= 2.0) return float2(1, 0);
                float start = depth < 1.0 ? _Profile.x : _Profile.y;
                float end = depth < 1.0 ? _Profile.y : 0.0;
                float t = depth < 1.0 ? depth : depth - 1.0;
                float logN = lerp(start, end, t*t*(3.0-2.0*t));
                float slope = 2.302585093*(end-start)*6.0*t*(1.0-t)*sign(l)/_Profile.z;
                return float2(pow(10.0, logN), slope);
            }

            float RadialForce(float x, float impact, float2 profile)
            {
                float bn = impact * profile.x;
                return bn*bn*(sin(x)*cos(x) - profile.y);
            }
            float4x4 _ViewRotation;
            float3 _ObserverRadial;

            float4 Frag(v2f_img input) : SV_Target
            {
                float2 screen = (input.uv * 2.0 - 1.0) * float2(_Aspect, 1.0);
                float3 view = mul((float3x3)_ViewRotation, normalize(float3(screen * 0.65, 1.0)));
                // The demo sky uses +Z for the starting observer; Unity looks along +Z.
                view.z = -view.z;
                float3 n = normalize(_ObserverRadial * float3(1, 1, -1));
                float radialSpeed = dot(view, n);
                float3 tangent = view - n*radialSpeed;
                float transverse = length(tangent);
                tangent /= max(transverse, 1e-8);

                // ds² = -N(l)²dt² + dl² + (1+l²)dOmega². In x=atan(l),
                // v²=1-(B*N*cos(x))² and phi'=B*N. Differentiate to get RadialForce.
                float l = _ObserverDistance;
                float2 profile = LapseAndLogSlope(l);
                float B = sqrt(1.0 + l*l) * transverse / profile.x;
                float x = atan(l);
                float v = radialSpeed;
                float phi = 0.0;
                const float infinityAngle = 1.570796327;

                [loop] for (int i = 0; i < _StepLimit; i++)
                {
                    float h = 0.045 / max(1.0, B*profile.x);
                    // Resolve the log-lapse gradient in proper distance, especially at a slow shell.
                    if (abs(l) < 2.0*_Profile.z + 0.5 && any(_Profile.xy != 0.0))
                        h = min(h, 0.08 / ((1.0+l*l)*(1.0/_Profile.z + abs(profile.y))*max(1.0, B*profile.x)));
                    float halfV = v + 0.5*h*RadialForce(x, B, profile);
                    float nextX = x + h*halfV;
                    if (abs(nextX) >= infinityAngle)
                    {
                        float fraction = (sign(nextX)*infinityAngle - x) / (nextX - x);
                        phi += fraction*h*B*profile.x;
                        float3 skyDir = n*cos(phi) + tangent*sin(phi);
                        return float4(CelestialSky(skyDir, nextX < 0.0), 1.0);
                    }
                    x = nextX;
                    l = tan(x);
                    float2 nextProfile = LapseAndLogSlope(l);
                    v = halfV + 0.5*h*RadialForce(x, B, nextProfile);
                    phi += 0.5*h*B*(profile.x + nextProfile.x);
                    profile = nextProfile;
                }
                // Unresolved near-critical rays circling the throat.
                return float4(0.12, 0.13, 0.15, 1.0);
            }
            ENDCG
        }
    }
}
