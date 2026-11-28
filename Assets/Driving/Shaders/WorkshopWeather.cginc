float hashCell(float2 p)
{
    float3 q = frac(p.xyx * .1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float weatherNoise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(hashCell(cell), hashCell(cell + float2(1,0)), f.x),
                lerp(hashCell(cell + float2(0,1)), hashCell(cell + 1), f.x), f.y);
}

