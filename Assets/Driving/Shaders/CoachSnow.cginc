#ifndef DRIVING_COACH_SNOW
#define DRIVING_COACH_SNOW
half _CoachSnow;
float coachGrain(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f*f*(3-2*f);
    float4 x = i.x + float4(0,1,0,1);
    float4 y = i.y + float4(0,0,1,1);
    float4 a = frac(x*.1031), b = frac(y*.0973);
    float4 h = frac((a*33.3+b*17.1)*(a+b+.71));
    return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
}

// Metres from the sill in the closed pose. Project each face without
// shearing the noise vertically along the length of the bus.
float2 coachSurface(float3 pos, float up)
{
    if (abs(up) > .71) return pos.xz;
    return float2(pos.z + pos.x, pos.y);
}

half coachDeposit(float3 pos, float up, inout half3 colour, inout half gloss)
{
    if (_CoachSnow <= 0 || pos.y > .38) return 0;
    float2 p = coachSurface(pos,up);
    float px = max(length(ddx(p)),length(ddy(p)));
    float broad = coachGrain(p * 5.2 + 2.6);
    float grain = coachGrain(p*19 + broad*.67);
    float crystals = lerp(coachGrain(p*91),.5,smoothstep(.003,.018,px));
    float clump = .50*broad + .30*grain + .20*crystals;
    float spread = _CoachSnow;
    // Roof snow now settles and blows away with the other vehicle caps.
    float lip = .022 + .18*spread + (clump-.5)*.27;
    float low = 1-smoothstep(lip-.025,lip+.022,pos.y);
    float underside = (1-smoothstep(.26,.39,pos.y)) * saturate(-up);
    half amount = max(low,underside) * smoothstep(.55-.35*spread,.69-.33*spread,clump+.07);
    amount *= smoothstep(0,.19,spread);
    half3 wet = lerp(half3(.22,.19,.15),half3(.68,.68,.63),saturate(.6*grain+.72*crystals-.16));
    colour = lerp(colour,wet,amount);
    gloss = lerp(gloss,.64h-.24h*grain,amount);
    return amount;
}
#endif
