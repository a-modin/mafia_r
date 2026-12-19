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


// Runoff starts at the sill ends and breaks up into vertical trails.
float sillRunoff(float4 opening, float2 p, float rain)
{
    float below = -opening.y;
    float dx = abs(opening.x) - opening.z;
    float ends = 1-smoothstep(.01,.21,abs(dx + .045 + .04*(rain-.5)));
    float apron = 1-smoothstep(-.04,.10,dx);
    float falloff = 1-smoothstep(.04,.44+1.12*rain,below);
    float rivulets = weatherNoise(p * float2(54,2.5));
    return step(0,below)*falloff*saturate((.85*ends+.38*apron)*(.31+.76*rain+.42*rivulets));
}
