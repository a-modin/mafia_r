float4 _ShrubBend;

void BendShrub(inout appdata_full v)
{
    float2 push = _ShrubBend.xz;
    float pressure = dot(push, push);
    UNITY_BRANCH if (pressure > 0)
    {
        // A passing flank bows the tips. Under the chassis the stems fold
        // forward too, keeping the crown below the bonnet.
        float h = max(0, v.vertex.y);
        float fold = saturate(_ShrubBend.y);
        float strength = sqrt(pressure);
        float2 direction = push / strength;
        float arc = .07 * h * strength;
        float s, c;
        sincos((.21 + .91 * fold) * strength + arc, s, c);
        v.vertex.xz += direction * (h * s);
        v.vertex.y -= h * (1 - c);
        // Transform normals by the inverse transpose of the bend.
        v.normal.y = (v.normal.y - (s + arc * c) * dot(v.normal.xz, direction)) / max(.08, c - arc * s);
        v.normal = normalize(v.normal);
    }
}
