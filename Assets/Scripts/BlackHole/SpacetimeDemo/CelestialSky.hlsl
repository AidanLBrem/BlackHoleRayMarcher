// Two deterministic celestial spheres. The warmer sky marks the far mouth.
float3 CelestialSky(float3 direction, bool farSide)
{
    float3 d = normalize(direction);
    if (farSide)
        d = float3(d.y, -d.z, d.x);

    float band = exp(-6.0 * abs(dot(d, normalize(float3(0.34, 0.86, 0.38)))));
    float clouds = 0.5 + 0.5 * sin(13.0*d.x + sin(9.0*d.z)) * cos(8.0*d.y);
    float3 base = farSide ? float3(0.24, 0.085, 0.037) : float3(0.028, 0.080, 0.18);
    float3 color = base * (0.42 + band * (0.8 + clouds));

    // Pick a cube face to scatter stars without polar stretching.
    float3 ad = abs(d);
    float2 uv;
    float face;
    if (ad.x > max(ad.y, ad.z)) { uv = d.yz / ad.x; face = sign(d.x); }
    else if (ad.y > ad.z) { uv = d.zx / ad.y; face = 2.0 * sign(d.y); }
    else { uv = d.xy / ad.z; face = 3.0 * sign(d.z); }
    float2 grid = uv * 24.0;
    float2 cell = floor(grid);
    float seed = frac(sin(dot(cell, float2(12.9898, 78.233)) + face * 11.7) * 43758.5453);
    float2 center = 0.25 + 0.5 * frac(seed * float2(31.7, 79.1));
    float dist = length(frac(grid) - center);
    float star = (1.0 - smoothstep(0.025, 0.145, dist)) * smoothstep(0.55, 0.98, seed);
    return color + star * float3(0.97, 0.94, 0.86);
}
