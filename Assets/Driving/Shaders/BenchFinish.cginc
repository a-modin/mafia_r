float benchHash(float3 p)
{
    p = frac(p * .1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float benchNoise(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float4 a = float4(benchHash(i), benchHash(i + float3(0,1,0)),
        benchHash(i + float3(0,0,1)), benchHash(i + float3(0,1,1)));
    float4 b = float4(benchHash(i + float3(1,0,0)), benchHash(i + float3(1,1,0)),
        benchHash(i + float3(1,0,1)), benchHash(i + 1));
    float4 v = lerp(a, b, f.x);
    return lerp(lerp(v.x,v.y,f.y), lerp(v.z,v.w,f.y), f.z);
}

float3 benchOffset(float seed)
{
    return 179 * frac((seed + .213) * float3(.071392, .164327, .246139));
}

float3 benchMetres(float3 p)
{
    return p * float3(length(unity_ObjectToWorld._m00_m10_m20),
        length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
}

// Recover a tangent-space normal from the height gradient of the actual finish.
float3 benchNormal(float3 worldPos, float3 tangent, float3 bitangent, float height)
{
    float3 dx = ddx(worldPos), dy = ddy(worldPos);
    float2 x = float2(dot(dx,tangent), dot(dx,bitangent));
    float2 y = float2(dot(dy,tangent), dot(dy,bitangent));
    float det = x.x * y.y - x.y * y.x;
    if (abs(det) < 1e-10) return float3(0,0,1);
    float2 slope = (ddx(height) * float2(y.y,-y.x) + ddy(height) * float2(-x.y,x.x)) / det;
    return normalize(float3(-clamp(slope,-.8,.8),1));
}
