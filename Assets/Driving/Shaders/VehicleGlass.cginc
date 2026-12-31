#include "GlassShards.cginc"
float4 _FractureState, _FractureU, _FractureV;
sampler2D _FractureMask;
float4 _FractureMask_TexelSize;
fixed4 _Color;
half _Glossiness, _Metallic, _WindowTint, _WindowGrime, _GlassMelt, _PowderRetention;

half _CoachSnow;
float _GlassSnowClock;
float4 _WiperU, _WiperV, _GlassPowderU, _GlassPowderV;
float4 _GlassPowderBounds, _GlassPowderDiagonalBounds;
sampler2D _WiperContactMap, _GlassWipeTimes;
struct Input { float2 pane; float2 snowPane; float2 contactUV; float2 fracture; float facing : VFACE; };
void vert(inout appdata_full v, out Input o)
{
    UNITY_INITIALIZE_OUTPUT(Input,o);
    o.fracture = float2(dot(_FractureU,v.vertex),dot(_FractureV,v.vertex));
    // Anchor the dirt to the pane as the window slides or its door swings.
    o.contactUV = float2(dot(_WiperU,v.vertex), dot(_WiperV,v.vertex));
    float3 metres = v.vertex.xyz * float3(length(unity_ObjectToWorld._m00_m10_m20),
        length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
    o.snowPane = metres.xy + metres.z * float2(.71,-.68);
    if (any(_GlassPowderU.xyz))
        o.snowPane = float2(dot(_GlassPowderU, v.vertex), dot(_GlassPowderV, v.vertex));
    o.pane = v.vertex.xy + v.vertex.z * float2(.63,.84);
    if (_CoachSnow > 0) o.pane = v.texcoord1.xy;
}

float hash(float2 cell)
{
    float3 p = frac(cell.xyx * float3(.1031,.1030,.0973));
    p += dot(p,p.yzx + 33.33);
    return frac((p.x+p.y)*p.z);
}
float noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f*f*(3-2*f);
    return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
}
float powderNoise(float2 p, float frequency, float pixelSize)
{
    // Average unresolved crystals as the gameplay camera pulls away.
    return lerp(noise(p * frequency), .5, smoothstep(.35,1.25,pixelSize * frequency));
}

half settledPowder(Input IN)
{
    if (_GlassSnowClock <= 0) return 0;
    float code = round(tex2D(_WiperContactMap, IN.contactUV).r * 255);
    float wipedAt = code < 254 ? tex2D(_GlassWipeTimes,float2((code+.5)/254,.5)).r : 0;
    float exposure = max(0, _GlassSnowClock - wipedAt);

    float2 p = IN.snowPane;
    float2 diagonal = float2(p.x+p.y,p.x-p.y);
    float2 gap = min(p-_GlassPowderBounds.xy, _GlassPowderBounds.zw-p);
    float2 bevel = .7071 * min(diagonal-_GlassPowderDiagonalBounds.xy, _GlassPowderDiagonalBounds.zw-diagonal);
    float toSeal = min(min(gap.x,gap.y),min(bevel.x,bevel.y));
    float aboveBase = p.y-_GlassPowderBounds.y;

    float pixelSize = max(length(ddx(p)),length(ddy(p)));
    float2 rotated = float2(.8*p.x-.6*p.y,.6*p.x+.8*p.y);
    float cloud = .63*noise(rotated*5.3+13) + .37*powderNoise(p+7,17,pixelSize);
    float clusters = powderNoise(rotated+2,64,pixelSize);
    float grit = powderNoise(p+3,209,pixelSize);
    float crystals = powderNoise(rotated+8,487,pixelSize);
    float edge = 1-smoothstep(.002,.022+.045*clusters,toSeal);
    float sill = 1-smoothstep(.006,.04+.045*cloud,aboveBase);
    float deposit = .36*cloud + .22*clusters + .29*grit + .13*crystals;
    // The windshield has a blade projection across the whole pane. Fresh powder
    // should be visible again during the two-second pause between strokes.
    float halfLife = any(_WiperU.xyz) ? .65 : 14;
    float mass = 1-exp2(-exposure / halfLife);
    // The first grains catch in patches. A translucent veil builds between them.
    float coverage = smoothstep(.69-.36*mass,.94-.27*mass,deposit+.12*edge+.09*sill);
    // A clear centre can still catch snow along the seal and lower lip.
    half retention = lerp(_PowderRetention, 1, max(edge, sill));
    return retention * saturate(mass * (.04 + .74*coverage + .12*edge + .09*sill)) / 3;
}
void surf(Input IN, inout SurfaceOutputStandard o)
{
    o.Normal = half3(0, 0, IN.facing >= 0 ? 1 : -1);
    float2 p = IN.pane;
    half smudges = smoothstep(.32,.83,noise(p*7)*.65 + noise(p*21)*.35);
    float2 grain = float2(p.x + .31*p.y,p.y);
    half scratches = smoothstep(.76,.94,noise(grain*float2(14,330))) *
                     saturate(1-max(fwidth(grain.y)*330,0));
    half haze = _WindowGrime*(.032 + .11*smudges + .044*scratches);
    // Film darkens the pane beneath dust, snow and fractures. Keep its
    // highlights and the existing per-pixel holes on both rendering paths.
    half3 glassColour = lerp(_Color.rgb, half3(.018,.022,.026), _WindowTint);
    o.Albedo = lerp(glassColour,half3(.53,.51,.47),haze*2);
    o.Metallic = _Metallic;
    o.Smoothness = saturate(_Glossiness-haze*1.65);
    UNITY_BRANCH if (_FractureState.x > 0)
    {
        half frost, opacity;
        UNITY_BRANCH if (_FractureState.y > 0 && _FractureState.x < 1.5)
        {
            float2 cell = (IN.fracture - _FractureState.zw) * _FractureState.y;
            float2 pieces = shards(cell, 1.37);
            float pixel = max(length(ddx(cell)), length(ddy(cell)));
            half seam = 1 - smoothstep(.015,.13,pieces.x);
            half detail = 1 - smoothstep(.35,1.3,pixel);
            half facets = lerp(.5,pieces.y,detail);
            frost = .39 + .32 * facets + .39 * lerp(.21,seam,detail);
            frost += .35 * (1 - smoothstep(.2,3,length(cell)));
            opacity = .92;
        }
        else
        {
            half2 fracture = tex2D(_FractureMask, IN.fracture).rg;
            clip(.25 - fracture.g);
            half veil = _FractureState.z;
            // Recover subpixel contrast at driving distance without thickening
            // the fine branches when inspecting a car up close.
            float2 footprint = fwidth(IN.fracture) * _FractureMask_TexelSize.zw;
            half fissure = fracture.r * lerp(.95, 2.45, smoothstep(1,7,max(footprint.x,footprint.y)));
            frost = .43 * veil + fissure;
            opacity = veil + 1.25 * fissure;
            if (_FractureState.x > 1.5)
            {
                float2 uv = IN.fracture;
                float field = .57*noise(uv*8) + .28*noise(uv*27) + .15*noise(uv*95);
                float2 delta = uv - _FractureState.zw;
                float crush = 1 - smoothstep(.04,.44,length(delta * float2(.88,1.3)) + .2*(field-.5));
                half milk = .08 + .115*_FractureState.y + .44*crush + .33*(field-.5);
                frost = milk + fissure;
                opacity = .34 + .67*milk + 1.1*fissure;
            }
        }
        frost = saturate(frost);
        // Crushed glass scatters incident light, even the whitest cracks stay dark at night.
        o.Albedo = lerp(o.Albedo, half3(.82,.91,.94), frost);
        o.Smoothness = lerp(o.Smoothness,.34,frost);
        o.Metallic *= 1-frost;
        haze = lerp(haze,1,saturate(opacity));
    }
    half snow = settledPowder(IN) * (1 - _GlassMelt);
    if (_CoachSnow > 0)
    {
        // Per-opening UV2, retained even on the narrow hinged door panes.
        float2 edge = min(p,1-p);
        float2 seal = p + .27*IN.snowPane;
        float clouds = noise(seal*float2(9,18)+.6);
        float flakes = powderNoise(seal,127,max(length(ddx(seal)),length(ddy(seal))));
        float ridge = .013+.088*_CoachSnow+(.058*clouds+.036*flakes-.047);
        float sill = 1-smoothstep(ridge-.016,ridge+.025,p.y);
        float rim = 1-smoothstep(.002,.012+.034*_CoachSnow*clouds,min(edge.x,edge.y));
        float mass = max(sill,.62*rim)*(.44+.48*flakes);
        snow = max(snow, mass * sqrt(_CoachSnow) * (1-_GlassMelt));
    }
    half glassAlpha = lerp(lerp(_Color.a,1,_WindowTint),1,haze) * (1-snow);
    o.Alpha = glassAlpha + snow;
    half3 powder = half3(.91,.95,1);
    o.Albedo = (o.Albedo * glassAlpha + powder * snow) / max(o.Alpha,.0001h);
    o.Emission = powder * (.055h * snow);
    o.Smoothness = lerp(o.Smoothness, .26, snow);
    o.Metallic *= 1-snow;
}
