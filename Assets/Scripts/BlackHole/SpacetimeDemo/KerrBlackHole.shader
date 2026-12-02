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
            float _ObserverRadius; // Equatorial Boyer-Lindquist radius, in M = GM/c².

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
                float3 view = normalize(float3(screen * 0.65, 1.0));
                // Following light backwards is equivalent to a future ray with reversed spin.
                float a = -_Spin;
                float a2 = a*a;
                float r = _ObserverRadius;
                float delta = r*r - 2.0*r + a2;
                float rho = sqrt(r*r + a2 + 2.0*a2/r);
                float lapse = sqrt(delta)/rho;
                float angularMomentum = rho * view.x;
                float energy = lapse + (2.0*a/(r*rho*rho))*angularMomentum;
                float L = angularMomentum/energy;
                float polar = r*view.y/energy;
                float Q = polar*polar;
                float quadratic = a2 - L*L - Q;
                float cubic = (L-a)*(L-a) + Q;
                float quartic = a2*Q;
                float horizonU = 1.0/(1.0 + sqrt(1.0-a2));

                // Integrate in energy-normalized Mino time using u = 1/r.
                float u = 1.0/r;
                float du = sqrt(delta)*view.z/(r*energy);
                float3 n = float3(0, 0, 1);
                float3 velocity = float3(L, polar, 0);
                float twist = 0.0;
                float h = 0.04/max(1.0, length(velocity));
                [loop] for (int i = 0; i < 448; i++)
                {
                    float halfDu = du + 0.5*h*RadialAcceleration(u, quadratic, cubic, quartic);
                    float nextU = u + h*halfDu;
                    if (nextU >= horizonU)
                        return float4(0.001, 0.002, 0.004, 1);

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
