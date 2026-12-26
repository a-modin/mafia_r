float shardHash(float n, float seed) { return frac(sin(n + seed) * 4375.13); }
// The nearest two shard centres define a fine fractured edge.
float2 shards(float2 p, float seed)
{
    float2 cell = floor(p), f = frac(p);
    float first = 8, second = 8, tint = 0;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 offset = float2(x,y);
        float id = dot(cell + offset, float2(1,157));
        float2 shift = float2(shardHash(id,seed), shardHash(id+39,seed));
        float2 delta = offset + .1 + .8*shift - f;
        float dist = dot(delta,delta);
        second = min(second,max(first,dist));
        tint = dist < first ? shift.x : tint;
        first = min(first,dist);
    }
    return float2(sqrt(second)-sqrt(first), tint);
}
