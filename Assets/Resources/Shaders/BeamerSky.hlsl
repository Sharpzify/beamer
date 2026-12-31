// The colour of the sky in any direction. Shared by the sky itself and by the clouds, which fade into it far away.
#ifndef BEAMER_SKY
#define BEAMER_SKY
float4 _SkyZenith, _SkyHorizon, _SkyGround, _SkySun, _SkyMoon, _SkySunColor, _SkyState; // state: night, glow, grey, clock

float SkyHash(float3 p) { p = frac(p * 0.1031); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }

// The sky is a huge box of square tiles, so it has the same chunky look as the land.
float3 SkyTile(float3 d, float cells, out float3 id, out float2 inside)
{
    float3 a = abs(d);
    float2 uv; float face;
    if (a.y >= a.x && a.y >= a.z) { uv = d.xz / a.y; face = d.y > 0 ? 1 : 2; }
    else if (a.x >= a.z) { uv = d.zy / a.x; face = d.x > 0 ? 3 : 4; }
    else { uv = d.xy / a.z; face = d.z > 0 ? 5 : 6; }
    float2 grid = uv * cells, cell = floor(grid);
    inside = grid - cell - 0.5;
    id = float3(cell + 200, face * 17);
    float2 c = (cell + 0.5) / cells;
    if (face < 2.5) return normalize(float3(c.x, face < 1.5 ? 1 : -1, c.y));
    if (face < 4.5) return normalize(float3(face < 3.5 ? 1 : -1, c.y, c.x));
    return normalize(float3(c.x, c.y, face < 5.5 ? 1 : -1));
}

float3 SkyBase(float3 d)
{
    float up = saturate(d.y);
    float3 color = lerp(_SkyHorizon.rgb, _SkyZenith.rgb, pow(up, 0.6));
    color = lerp(color, _SkyGround.rgb, saturate(-d.y * 5));
    float near = saturate(dot(d, _SkySun.xyz));
    color += _SkySunColor.rgb * (pow(near, 5) * 0.28 * _SkyState.y + pow(near, 40) * 0.22) * (1 - _SkyState.z) * _SkySun.w;
    return color;
}
#endif
