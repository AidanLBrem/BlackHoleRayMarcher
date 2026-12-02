Shader "BlackHoleRayMarcher/Demo/Kerr Black Hole"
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

            float _Spin;
            float _Aspect;
            float4x4 _ViewRotation;
            float3 _ObserverRadial;
            float _ObserverRadius; // Boyer-Lindquist radius, in M = GM/c².

            float RadialAcceleration(float u, float quadratic, float cubic, float quartic)
            {
                // Half the derivative of the separated Kerr potential (du/ds)².
                return u * (quadratic + u * (3.0*cubic - 2.0*quartic*u));
            }

            float3 AngularAcceleration(float3 n, float3 velocity, float a2)
            {
                // Motion on the auxiliary unit sphere, before azimuthal frame dragging.
                float3 north = float3(0.0, 1.0, 0.0);
                return a2*n.y*(north - n.y*n) - dot(velocity, velocity)*n;
            }

            float4 Frag(v2f_img input) : SV_Target
            {
                float2 screen = (input.uv * 2.0 - 1.0) * float2(_Aspect, 1.0);
                float3 view = mul((float3x3)_ViewRotation, normalize(float3(screen * 0.65, 1.0)));
                // The demo sky uses +Z for the starting observer; Unity looks along +Z.
                view.z = -view.z;
                float3 n = normalize(_ObserverRadial * float3(1, 1, -1));
                float radialSpeed = dot(view, n);
                // Following light backwards is equivalent to a future ray with reversed spin.
                float a = -_Spin;
                float a2 = a*a;
                float r = _ObserverRadius;
                float delta = r*r - 2.0*r + a2;
                bool hasHorizon = a2 <= 1.0;
                // The positive-r demo ends at an artificial inner boundary for super-extremal Kerr.
                float innerRadius = hasHorizon ? 1.0 + sqrt(max(0.0, 1.0-a2)) : 0.25;
                float4 innerColor = hasHorizon ? float4(0.001, 0.002, 0.004, 1) : float4(0.35, 0.08, 0.025, 1);
                if (r <= innerRadius) return innerColor;
                float sinTheta = length(n.xz);
                float3 east = sinTheta > 1e-7 ? float3(n.z, 0, -n.x)/sinTheta : float3(1, 0, 0);
                float3 north = cross(n, east);
                float sigma = r*r + a2*n.y*n.y;
                float A = (r*r+a2)*sigma + 2.0*r*a2*sinTheta*sinTheta;
                float azimuth = sqrt(A/sigma)*dot(view, east);
                float angularMomentum = sinTheta*azimuth;
                float energy = sqrt(sigma*delta/A) + 2.0*a*r/A*angularMomentum;
                // Non-positive Killing energy rays cannot escape to infinity.
                if (energy <= 1e-6) return float4(0.001, 0.002, 0.004, 1);
                float L = angularMomentum/energy;
                float polar = sqrt(sigma)*dot(view, north)/energy;
                float3 velocity = east*(azimuth/energy) + north*polar;
                float Q = polar*polar + n.y*n.y*((azimuth/energy)*(azimuth/energy) - a2);
                float quadratic = a2 - L*L - Q;
                float cubic = (L-a)*(L-a) + Q;
                float quartic = a2*Q;
                float innerU = 1.0/innerRadius;

                // Integrate in energy-normalized Mino time using u = 1/r.
                float u = 1.0/r;
                float du = -sqrt(sigma*delta)*radialSpeed/(r*r*energy);
                float twist = 0.0;
                float baseStep = 0.04/max(1.0, max(abs(a), length(velocity)));
                [loop] for (int i = 0; i < 448; i++)
                {
                    float stiffness = abs(quadratic) + 6.0*u*(cubic + quartic*u);
                    float h = min(baseStep, 0.07/sqrt(max(1.0, stiffness)));
                    float halfDu = du + 0.5*h*RadialAcceleration(u, quadratic, cubic, quartic);
                    float nextU = u + h*halfDu;
                    if (nextU >= innerU) return innerColor;

                    // Stop precisely at infinity, including the final angular increment.
                    float stepSize = nextU <= 0.0 ? h*u/(u-nextU) : h;
                    float midU = 0.5*(u + max(nextU, 0.0));
                    twist += stepSize*a*midU*(2.0-a*L*midU) /
                             (1.0-2.0*midU+a2*midU*midU);

                    float3 acceleration = AngularAcceleration(n, velocity, a2);
                    float3 midVelocity = velocity + 0.5*stepSize*acceleration;
                    float3 midN = normalize(n + 0.5*stepSize*velocity);
                    n = normalize(n + stepSize*midVelocity);
                    velocity += stepSize*AngularAcceleration(midN, midVelocity, a2);
                    velocity -= dot(n, velocity)*n;
                    if (nextU <= 0.0)
                    {
                        float s, c;
                        sincos(twist, s, c);
                        float3 skyDir = float3(c*n.x + s*n.z, n.y, c*n.z - s*n.x);
                        return float4(CelestialSky(skyDir, false), 1);
                    }
                    u = nextU;
                    du = halfDu + 0.5*h*RadialAcceleration(u, quadratic, cubic, quartic);
                }
                return float4(0.12, 0.13, 0.15, 1); // Unresolved photon-ring ray.
            }
            ENDCG
        }
    }
}
