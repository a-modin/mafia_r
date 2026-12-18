#ifndef DRIVING_PACKED_FOOTPATHS
#define DRIVING_PACKED_FOOTPATHS

float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
// Smooth value and its analytic gradient, without pixel-sized speckling.
float3 field(float2 p) {
    float2 i=floor(p),f=frac(p),u=f*f*(3-2*f),du=6*f*(1-f);
    float a=hash(i),b=hash(i+float2(1,0)),c=hash(i+float2(0,1)),d=hash(i+1);
    float k=a-b-c+d;
    return float3(a+(b-a)*u.x+(c-a)*u.y+k*u.x*u.y,
        du.x*(b-a+k*u.y),du.y*(c-a+k*u.x));
}
float2 surfaceSlope(float2 p, float height)
{
    float2 dx=ddx(p), dy=ddy(p);
    float2 crossY=float2(dy.y,-dy.x), crossX=float2(-dx.y,dx.x);
    float area=dot(dx,crossY);
    float2 slope=(crossY*ddx(height)+crossX*ddy(height))*area/max(area*area,1e-12);
    return clamp(slope,-.42,.42);
}
sampler2D _SoleRelief,_Footpaths;
float4 _RoadFieldMap;
float2 pathLayers(float2 p)
{
    return tex2Dlod(_Footpaths,float4((p+_RoadFieldMap.xy)*_RoadFieldMap.zw,0,0)).rg;
}
float footpathAt(float2 p) { return pathLayers(p).r; }

float soleImpression(float2 shoe, float pixelSize)
{
    float toe=length((shoe-float2(.004,.054))/float2(.063,.106));
    float heel=length((shoe+float2(0,.089))/float2(.049,.056));
    float aa=clamp(pixelSize*8,.09,.70);
    float sole=1-smoothstep(1-aa,1+aa,min(toe,heel));
    float tread=cos((shoe.y+abs(shoe.x)*.46)*188);
    sole*=1-.18*smoothstep(.12,.86,tread)*(1-smoothstep(.012,.035,pixelSize));
    return sole;
}

// Each group can hold a faint older step and a deeper crossing step.
float shoulderPrint(float2 p, float pixelSize)
{
    float2 grid=float2(dot(p,float2(.8,.6)),dot(p,float2(-.6,.8))) / .82;
    grid.x+=hash(float2(floor(grid.y),37));
    float2 cell=floor(grid);
    float2 seed=float2(hash(cell+13),hash(cell+47));
    float2 local=(frac(grid)-.5-(seed-.5)*.26)*.82;
    float2 delta=float2(.8*local.x-.6*local.y,.6*local.x+.8*local.y);
    float2 centre=p-delta;
    float left=footpathAt(centre-float2(.46,0)), right=footpathAt(centre+float2(.46,0));
    float back=footpathAt(centre-float2(0,.46)), front=footpathAt(centre+float2(0,.46));
    float2 tangent=float2(front-back,left-right);
    float strength=length(tangent);
    tangent/=max(.001,strength);
    float2 side=float2(-tangent.y,tangent.x);
    tangent=normalize(tangent+side*((seed.y-.5)*1.1)+float2(.00001,0));
    tangent*=seed.x>.49 ? 1 : -1;
    float2 shoe=float2(dot(delta,float2(-tangent.y,tangent.x)),dot(delta,tangent));
    float first=soleImpression(shoe/lerp(.89,1.14,seed.x),pixelSize)*lerp(.5,.95,seed.y);
    float overlap=hash(cell+83);
    float2 offset=float2(lerp(-.075,.08,seed.x),lerp(.045,.105,seed.y));
    float2 crossed=shoe-offset;
    float angle=(overlap-.6)*2.8;
    float sn,cs;
    sincos(angle,sn,cs);
    crossed=float2(cs*crossed.x-sn*crossed.y,sn*crossed.x+cs*crossed.y);
    float second=soleImpression(-crossed,pixelSize)*smoothstep(.42,.55,overlap);
    float group=lerp(.48,1,smoothstep(.12,.36,hash(cell+19)));
    return saturate(max(first,second)+.15*min(first,second))*group
        *smoothstep(.035,.24,strength)*(1-smoothstep(.10,.25,pixelSize));
}

struct FootpathShading
{
    float packed,shoulder,wall,boot,stamped,displaced,cavity,churn,mud,ice,lip;
};

FootpathShading sampleFootpath(float2 p,float2 ragged,float3 worldPos,float footprint,
    float3 powder,float3 crust,float3 broad,inout float2 gradient,inout float wetness,
    float shallow, float streetBrush)
{
    // One parallax step for the compressed bed and displaced snow. Keep
    // the offset bounded at grazing angles, including in the orbit camera.
    float2 pathUV=p+ragged*.78;
    float2 pathSample=pathLayers(pathUV);
    float wear=pathSample.g;
    // Road distance also covers entrance walkways and roads buried under snow.
    // Only the stroke's own end taper should fade a painted path.
    float fade=pathSample.r/max(.004,wear);
    float3 eye=lerp(normalize(UnityWorldSpaceViewDir(worldPos)),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w);
    float bed=smoothstep(.26,.82,wear);
    float crest=smoothstep(.01,.17,wear)*(1-smoothstep(.17,.48,wear));
    float reliefScale=1-.84*shallow;
    float2 shift=reliefScale*eye.xz/max(.48,eye.y)*(.025*crest-.066*bed)*fade;
    // Fade the complete cross-section into the underlying material, including the lip.
    float pathMask=pathLayers(pathUV+shift).g;
    float churn=powder.x*.53+crust.x*.30+broad.x*.17;
    float packed=fade*smoothstep(.46,.91,pathMask+.28*(churn-.5)+.14*(broad.x-.5));
    float shoulder=fade*smoothstep(.012,.17,pathMask)*(1-smoothstep(.19,.56,pathMask));
    float wall=fade*smoothstep(.19,.49,pathMask)*(1-smoothstep(.49,.84,pathMask));
    float boot=shoulderPrint(p,footprint);
    // Preserve individual heel and toe impressions through the centre.
    // The second, shallower layer breaks up repeats of the newer prints.
    float2 soleUV=(p+shift+.025*broad.yz+.003*powder.yz)/3.35;
    float3 soleField=tex2Dbias(_SoleRelief,float4(soleUV,0,-.32)).rgb;
    float2 crossedUV=float2(-soleUV.y,soleUV.x)*.91+float2(.37,.61);
    float3 crossed=tex2D(_SoleRelief,crossedUV).rgb;
    float trafficCore=smoothstep(.18,.72,pathMask);
    float stamped=fade*smoothstep(.008,.42,pathMask);
    float wornDepth=saturate((.50-crossed.b)*2.5);
    float cavity=saturate((.50-soleField.b)*2.65);
    float pressure=lerp(.34,.86,smoothstep(.26,.74,.65*broad.x+.35*crust.x));
    float older=trafficCore*(1-cavity)*.30;
    cavity+=older*wornDepth;
    float displaced=saturate((soleField.b-.50)*4.0);
    float2 slopes=soleField.rg-.5+older*float2(crossed.g-.5,.5-crossed.r);
    gradient+=stamped*slopes*pressure*(1-.46*shallow);
    cavity*=pressure;
    displaced*=pressure;
    float sediment=.37*broad.x+.44*churn+.19*wornDepth;
    float mud=packed*(.45+.32*sediment);
    float ice=packed*(1-smoothstep(.30,.58,sediment))*.32;
    boot*=1-trafficCore;
    // Suppress isolated high-contrast stamps outside the worn fringe.
    boot*=lerp(1,smoothstep(.0,.21,pathSample.r),streetBrush);
    float lip=4*boot*(1-boot);
    float relief=.003*packed*(powder.x-.5)+.003*ice+.014*lip-.029*boot
                +shoulder*(.024+.029*(crust.x-.5)+.014*(powder.x-.5))
                -.067*fade*smoothstep(.22,.81,pathMask);
    gradient+=surfaceSlope(p,relief)*reliefScale;
    wetness=lerp(wetness,.36+.16*cavity,packed);
    FootpathShading path={packed,shoulder,wall,boot,stamped,displaced,cavity,churn,mud,ice,lip};
    return path;
}

// Keep the original city's snow profile.
FootpathShading sampleFootpath(float2 p,float2 ragged,float3 worldPos,float footprint,
    float3 powder,float3 crust,float3 broad,inout float2 gradient,inout float wetness)
{
    return sampleFootpath(p,ragged,worldPos,footprint,powder,crust,broad,gradient,wetness,0,0);
}

void shadeFootpath(FootpathShading path,float3 snowTint,float stone,float stoneDetail,
    float fine,float detail,float crust,inout SurfaceOutputStandard o)
{
    float3 dirtySnow=snowTint*lerp(float3(.77,.74,.70),float3(.65,.62,.58),path.churn);
    float grit=saturate(.5+(stone-.5)*stoneDetail+(fine-.5)*.65*detail);
    float3 slush=lerp(float3(.32,.285,.25),float3(.48,.435,.39),grit);
    o.Albedo=lerp(o.Albedo,dirtySnow,path.packed);
    o.Albedo=lerp(o.Albedo,slush,path.mud*.82);
    o.Albedo=lerp(o.Albedo,snowTint*.93,path.ice*.72);
    float powderLip=saturate(path.shoulder*(.18+.55*crust)+.48*path.lip);
    o.Albedo=lerp(o.Albedo,snowTint*1.035,powderLip);
    // Soft path.cavity shading remains visible under diffuse night lighting.
    o.Albedo*=1+path.stamped*(.14*path.displaced-.20*path.cavity)+.065*path.shoulder-.10*path.wall;
    o.Occlusion*=1-.24*path.cavity*path.stamped-.13*path.boot-.11*path.packed-.18*path.wall;
}
#endif
