Shader "Driving/Deformable Snow"
{
    Properties
    {
        [Toggle(COURTYARD_ROAD)] _CourtyardRoad ("Packed courtyard road", Float) = 0
        [HideInInspector] _OldTrackMap ("Wheel path coordinates", Vector) = (0,0,0,0)
        [HideInInspector] _RingTracks ("Ring traffic tracks", 2D) = "black" {}
        [HideInInspector] _OldTracks ("Past wheel paths", 2D) = "black" {}
        [HideInInspector] _JunctionTracks ("Turning wheel tracks", 2D) = "black" {}
        [HideInInspector] _SoleRelief ("Overlapping sole slopes and height", 2D) = "gray" {}
        [HideInInspector] _Footpaths ("Packed footpaths", 2D) = "black" {}
        [HideInInspector] _AuthoredRoads ("Edited road direction", 2D) = "black" {}
        [HideInInspector] _RoadField ("Road distances", 2D) = "white" {}
        [HideInInspector] _RoadFieldMap ("Road field coordinates", Vector) = (0,0,0,0)
        [HideInInspector] _RingRoad ("Ring road geometry", Vector) = (0,0,0,0)
        [HideInInspector] _TrackMask ("Wheel and foot impressions", 2D) = "black" {}
        [HideInInspector] _TrackMap ("Track mapping", Vector) = (0,0,0,0)
        _Color ("Fresh snow", Color) = (.9,.92,.94,1)
        [HideInInspector] _WeatherOffset ("Snow pattern", Vector) = (0,0,0,0)
        [HideInInspector] _Amount ("Accumulation", Range(0,1)) = .45
        _TrackColor ("Compacted snow", Color) = (.64,.69,.73,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.0
        #pragma multi_compile_local __ BUILDING_SNOW
        #pragma shader_feature_local __ COURTYARD_ROAD
        #pragma multi_compile_local __ SNOW_ROAD_NETWORK
        struct Input {
            float4 color:COLOR;
            float3 worldPos;
            #ifdef BUILDING_SNOW
            float3 snowUV;
            #endif
        };
        #ifdef BUILDING_SNOW
        #include "WorkshopWeather.cginc"
        float _Amount;
        float4 _WeatherOffset;
        float drift(float2 p)
        {
            float warp = weatherNoise(p * .39);
            return .53 * weatherNoise(p * float2(.45,.73) + warp)
                 + .34 * weatherNoise(p * float2(1.1,2.2) + warp)
                 + .13 * weatherNoise(p * 5.7);
        }
        // Wind bends the crests and changes their spacing across a slope.
        float windWave(float2 p)
        {
            float bend = weatherNoise(p * .31) * 3.6;
            return .68 * sin(dot(p, float2(1.75,3.4)) + bend)
                 + .32 * sin(dot(p, float2(.82,1.95)) - bend * .7);
        }
        float snowHeight(float2 p, float thickness, float scale)
        {
            float depth = smoothstep(.49 - .82 * _Amount, .88 - .35 * _Amount, drift(p));
            return thickness * (.13 + .87 * _Amount) * depth * (.84 + .24 * windWave(p * scale));
        }
        #endif
        sampler2D _TrackMask;
        float4 _TrackMap, _TrackMask_TexelSize;
        fixed4 _Color,_TrackColor;
        float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
        // Smooth value and its analytic gradient, without pixel-sized speckling.
        float3 field(float2 p) {
            float2 i=floor(p),f=frac(p),u=f*f*(3-2*f),du=6*f*(1-f);
            float a=hash(i),b=hash(i+float2(1,0)),c=hash(i+float2(0,1)),d=hash(i+1);
            float k=a-b-c+d;
            return float3(a+(b-a)*u.x+(c-a)*u.y+k*u.x*u.y,
                du.x*(b-a+k*u.y),du.y*(c-a+k*u.x));
        }
        #if defined(COURTYARD_ROAD) && !defined(BUILDING_SNOW)
        float2 surfaceSlope(float2 p, float height)
        {
            float2 dx=ddx(p), dy=ddy(p);
            float2 crossY=float2(dy.y,-dy.x), crossX=float2(-dx.y,dx.x);
            float area=dot(dx,crossY);
            float2 slope=(crossY*ddx(height)+crossX*ddy(height))*area/max(area*area,1e-12);
            return clamp(slope,-.42,.42);
        }
        #endif
        #ifdef SNOW_ROAD_NETWORK
        sampler2D _SoleRelief,_Footpaths,_RoadField,_OldTracks,_RingTracks,_AuthoredRoads,_JunctionTracks;
        float4 _OldTrackMap, _RoadFieldMap, _RingRoad;
        float4 networkProfile(float2 p, out float paintedRoad, out float graded)
        {
            float4 fieldSample=tex2Dlod(_RoadField,float4((p + _RoadFieldMap.xy) * _RoadFieldMap.zw,0,0));
            paintedRoad=fieldSample.g;
            graded=fieldSample.b;
            float distance=fieldSample.r*7;
            float pile=field(p*.39).x, chips=field(p*4.7).x;
            float edge=distance-4.65+(field(p*.13).x-.5)*.83+(pile-.5)*.54+(chips-.5)*.32+(field(p*1.7+29).x-.5)*.26;
            float road=1-smoothstep(-.14,.10,edge);
            // Fade to plain snow before the road distance field reaches its outer limit.
            float apron=1-smoothstep(5.05,6.75,distance+(pile-.5)*.32);
            float ridge=apron*smoothstep(.22,1.38,fieldSample.a*(255.0/64.0));
            return float4(fieldSample.a*(255.0/64.0),road,edge,ridge);
        }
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
        // Layer several wheel passes inside each lane, with powder between them.
        float2 editedWheelWear(float2 p, float4 track, bool turning)
        {
            float2 direction = normalize(track.gb * 2 - 1 + float2(.0001, 0));
            float across = track.r * 26 - 13;
            float station = dot(p, direction);
            float halfWidth = track.a * 20;
            float laneCentre = turning ? 0 : clamp(halfWidth * .46, .75, 2.25);
            float2 wander = float2(field(float2(station * .12, .7)).x,
                field(float2(station * .15, 9.7)).x) - .5;
            float2 lanes = across - float2(-laneCentre, laneCentre) + wander * .95;
            float2 wheels = abs(abs(lanes) - min(.68, halfWidth * .38));
            float2 packed = 1 - smoothstep(.17, 1.05, wheels);
            float streaks = field(float2(station * .24, across * 5.7)).x;
            float scuffs = field(float2(station * 1.65 + 10, across * 3.4)).x;
            float fineTracks = smoothstep(.24,.68,.8*streaks + .2*scuffs);
            float packedLane = max(packed.x, packed.y);
            float dustedLane = max(packedLane * (.61 + .30 * streaks), .10 + .21 * streaks);
            return float2(packedLane * (.24 + .65 * fineTracks), dustedLane);
        }
        #endif
        void vert(inout appdata_full v, out Input data) {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            #ifdef BUILDING_SNOW
            data.snowUV = float3(v.texcoord.xy + _WeatherOffset.xy + v.vertex.y * .13, max(v.texcoord1.z, v.texcoord1.w));
            float scale = clamp(.28 / max(v.texcoord1.y,.06), 1, 3);
            float h = snowHeight(data.snowUV.xy, v.texcoord1.x, scale);
            // Canopy meshes include the full trapezoidal profile for bevel lighting.
            if (v.texcoord1.w > .5)
            {
                float fill = lerp(.12 * drift(data.snowUV.xy), 1, _Amount);
                float wave = .055 * windWave(data.snowUV.xy);
                h = v.texcoord1.x * fill * (1 + wave);
                v.vertex.y -= v.texcoord1.x;
                v.normal.xz *= fill;
            }
            v.vertex.y += h;
            float2 slope = float2(snowHeight(data.snowUV.xy + float2(.03,0), v.texcoord1.x, scale) - h,
                                  snowHeight(data.snowUV.xy + float2(0,.03), v.texcoord1.x, scale) - h) / .03;
            if (v.texcoord1.w > .5)
                slope = .055 * h * float2(windWave(data.snowUV.xy + float2(.03,0)) - windWave(data.snowUV.xy),
                                          windWave(data.snowUV.xy + float2(0,.03)) - windWave(data.snowUV.xy)) / .03;
            v.normal = normalize(v.normal - float3(slope.x, 0, slope.y) * v.normal.y);
            #endif
            // Height-field meshes have no UV tangents; supply a stable surface basis.
            float3 t=normalize(float3(1,0,0)-v.normal*v.normal.x);
            v.tangent=float4(t,-1);
        }
        void surf(Input IN,inout SurfaceOutputStandard o) {
            #ifdef BUILDING_SNOW
            float grain = weatherNoise(IN.snowUV.xy * 57);
            float roofMelt = IN.snowUV.z * (1 - smoothstep(0, .30, _Amount));
            clip(drift(IN.snowUV.xy) - (.45 - .54 * _Amount) + .05 * (grain - .5) - .60 * roofMelt);
            float mask=0;
            float compact = 0;
            #else
            float2 trackUV=(IN.worldPos.xz-_TrackMap.xy)*_TrackMap.z+_TrackMap.w;
            float2 impression=tex2D(_TrackMask,trackUV).rg;
            float mask=impression.r;
            float compact=max(saturate(IN.color.r),mask);
            #endif
            float2 p=IN.worldPos.xz;
            float3 broad=field(p*.7);
            float footprint=max(length(ddx(p)),length(ddy(p)));
            #ifdef COURTYARD_ROAD
            float road=IN.color.g;
            #ifdef SNOW_ROAD_NETWORK
            float paintedRoad, graded;
            float4 surfaceProfile=networkProfile(p,paintedRoad,graded);
            road=surfaceProfile.y;
            float2 ragged=float2(field(p*3.1).x-.5,field(p*3.7+49).x-.5)*.075;
            float2 track=(p+ragged-_OldTrackMap.xy)*_OldTrackMap.zw;
            float tyre=tex2D(_OldTracks,track).r;
            float traffic=tex2Dlod(_OldTracks,float4(track,0,3)).r;
            float splashTraffic=tex2Dlod(_OldTracks,float4(track,0,6)).r;
            float2 corner = abs(p) - (_RingRoad.xy - _RingRoad.z);
            float2 arc = max(corner,0);
            float offset = length(arc) + min(max(corner.x,corner.y),0) - _RingRoad.z;
            if (abs(offset) < _RingRoad.w)
            {
                float radius = _RingRoad.z;
                float2 straight = _RingRoad.xy - radius;
                float quarter = straight.x + straight.y + radius * 1.57079633;
                float station = straight.y + min(corner.y,0) - min(corner.x,0)
                    + radius * atan2(arc.y,max(arc.x,.0001));
                if (p.x < 0) station = 2*quarter-station;
                if (p.y < 0) station = 4*quarter-station;
                float lap = station/(4*quarter);
                float2 uv = float2(lap, .5+.5*offset/_RingRoad.w);
                float2 dx=ddx(uv), dy=ddy(uv);
                dx.x-=round(dx.x); dy.x-=round(dy.x);
                tyre=tex2Dgrad(_RingTracks,uv,dx,dy).r;
                traffic=tex2Dlod(_RingTracks,float4(uv,0,3)).r;
                splashTraffic=tex2Dlod(_RingTracks,float4(uv,0,5)).r;
            }
            if (paintedRoad > .01)
            {
                // A later snow brush can bury these tracks without changing the road layout.
                float powderCover = 1 - smoothstep(.28,.85,surfaceProfile.x);
                float2 roadUV = (p + _RoadFieldMap.xy) * _RoadFieldMap.zw;
                float4 segment = tex2D(_AuthoredRoads, roadUV);
                float4 turn = tex2D(_JunctionTracks, roadUV);
                float2 authored = editedWheelWear(p, segment, false) * smoothstep(.015,.05,segment.a);
                float curveWidth = turn.a * 20;
                float turning = smoothstep(.025,.075,turn.a)
                    * (1-smoothstep(curveWidth*.45,curveWidth + .12,abs(turn.r*26-13)));
                if (turning > .001)
                    authored = lerp(authored, editedWheelWear(p, turn, true), turning * .85);
                authored *= paintedRoad * powderCover;
                tyre = max(tyre, authored.x);
                traffic = max(traffic, authored.y);
                splashTraffic = max(splashTraffic, authored.y * .45);
            }
            #else
            float lane=p.x<5.5?3.35:7.45;
            float wander=field(float2(lane+9,p.y*.082+23)).x-.5;
            float lateral=abs(p.x-lane-wander+.48)-.65;
            float tyre=max(IN.color.b,1-smoothstep(.055,.19,abs(lateral)));
            float traffic=1-smoothstep(.10,.68,abs(lateral));
            #endif
            float scuffs=field(p*float2(2.6,1.35)+11).x;
            float nearLane=smoothstep(.035,.36,traffic);
            float worn=smoothstep(.10,.73,tyre);
            float drifts=field(p*.47+31).x;
            float dust=smoothstep(.25,.75,.60*drifts+.40*broad.x);
            float asphalt=road*saturate(.67*nearLane+.27*worn+.34*mask)*(1-.59*dust);
            float rim=smoothstep(.055,.27,tyre)*(1-smoothstep(.32,.69,tyre));
            float rimPresence=smoothstep(.23,.75,.62*scuffs+.38*broad.x);
            rim*=road*rimPresence;
            asphalt*=1-.26*rim;
            #ifdef SNOW_ROAD_NETWORK
            // Snow-removal marks expose the underlying paving through thin powder.
            asphalt=max(asphalt, graded * (1-smoothstep(.008,.16,surfaceProfile.x)) * .95);
            #endif
            compact=saturate(compact+(1-compact)*road*(.10+.25*nearLane));
            #endif
            float2 q=float2(.8*p.x-.6*p.y,.6*p.x+.8*p.y);
            #ifndef BUILDING_SNOW
            // Irregular clump centres soften the alignment of the value-noise cells.
            q+=.09*(broad.x-.5)*float2(1,-.7)+.036*broad.yz;
            #endif
            float3 powder=field(q*5.3+17.7);
            float3 fine=field(q*16.1+43.2);
            float2 gradient=broad.yz*.025;
            #ifdef BUILDING_SNOW
            float detail=1-smoothstep(.025,.12,footprint);
            float2 rotated=powder.yz*.018+fine.yz*.006*detail;
            #else
            // Fade each band as its cells approach pixel size, keeping the larger snow
            // grains visible from the driving camera after the fine frost has faded.
            float powderDetail=1-smoothstep(.30,.85,footprint*5.3);
            float detail=1-smoothstep(.25,.75,footprint*16.1);
            float grainContrast=.067*(powder.x-.5)*powderDetail+.028*(fine.x-.5)*detail;
            float2 rotated=powder.yz*(.045*powderDetail)+fine.yz*(.022*detail);
            // Damp clumps vary across the snow. Compaction and exposed slush collect
            // the smoothest patches in the ruts.
            float dampPatches=smoothstep(.30,.73,.78*broad.x+.22*lerp(.5,powder.x,powderDetail));
            float wetness=.12+.33*saturate(compact)+.27*dampPatches;
            #ifdef COURTYARD_ROAD
            wetness*=1-.54*road;
            #endif
            wetness=saturate(wetness);
            rotated*=lerp(1,.45,wetness);
            #endif
            gradient+=float2(.8*rotated.x+.6*rotated.y,-.6*rotated.x+.8*rotated.y);
            gradient*=lerp(1,.25,compact);
            #ifndef BUILDING_SNOW
            if(_TrackMap.z>0) {
                float2 stepUV=_TrackMask_TexelSize.xy;
                float2 walls=float2(tex2D(_TrackMask,trackUV+float2(stepUV.x,0)).r-tex2D(_TrackMask,trackUV-float2(stepUV.x,0)).r,
                                    tex2D(_TrackMask,trackUV+float2(0,stepUV.y)).r-tex2D(_TrackMask,trackUV-float2(0,stepUV.y)).r);
                gradient-=walls*(.33+.30*impression.g);
            }
            #endif
            #ifdef COURTYARD_ROAD
            // Lit coarse faces and small fractured grains on the displaced bank crest.
            #ifdef SNOW_ROAD_NETWORK
            float bank=surfaceProfile.w;
            #else
            float bank=IN.color.a;
            #endif
            float3 crust=field(p*9.3+powder.x*.55);
            #ifdef BUILDING_SNOW
            gradient+=bank*(.16*powder.yz+.085*crust.yz+.045*fine.yz*detail);
            #else
            float crustDetail=1-smoothstep(.27,.8,footprint*9.3);
            crust.x=lerp(.5,crust.x,crustDetail);
            gradient+=bank*(.14*powder.yz*powderDetail+.11*crust.yz*crustDetail+.024*fine.yz*detail);
            grainContrast+=bank*(.045*(crust.x-.5));
            #endif
            #ifndef BUILDING_SNOW
            // The raised lips and shallow rut floor exist only in the lighting normal.
            float rutHeight=.012*rim-.007*road*worn*rimPresence;
            gradient+=surfaceSlope(p,rutHeight)*(1-smoothstep(.075,.22,footprint));
            float3 stone=field(q*12.7+53);
            float stoneDetail=1-smoothstep(.29,.84,footprint*12.7);
            gradient+=asphalt*stone.yz*(.074*stoneDetail);
            #ifdef SNOW_ROAD_NETWORK
            // One parallax step for the compressed bed and displaced snow. Keep
            // the offset bounded at grazing angles, including in the orbit camera.
            float2 pathUV=p+ragged*.78;
            float2 pathSample=pathLayers(pathUV);
            float wear=pathSample.g;
            // Road distance also covers entrance walkways and roads buried under snow.
            // Only the stroke's own end taper should fade a painted path.
            float fade=pathSample.r/max(.004,wear);
            float3 eye=lerp(normalize(UnityWorldSpaceViewDir(IN.worldPos)),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w);
            float bed=smoothstep(.26,.82,wear);
            float crest=smoothstep(.01,.17,wear)*(1-smoothstep(.17,.48,wear));
            float2 shift=eye.xz/max(.48,eye.y)*(.025*crest-.066*bed)*fade;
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
            gradient+=stamped*slopes*pressure;
            cavity*=pressure;
            displaced*=pressure;
            float sediment=.37*broad.x+.44*churn+.19*wornDepth;
            float mud=packed*(.45+.32*sediment);
            float ice=packed*(1-smoothstep(.30,.58,sediment))*.32;
            boot*=1-trafficCore;
            float lip=4*boot*(1-boot);
            float relief=.003*packed*(powder.x-.5)+.003*ice+.014*lip-.029*boot
                        +shoulder*(.024+.029*(crust.x-.5)+.014*(powder.x-.5))
                        -.067*fade*smoothstep(.22,.81,pathMask);
            gradient+=surfaceSlope(p,relief);
            wetness=lerp(wetness,.36+.16*cavity,packed);
            #endif
            #endif
            #endif
            o.Normal=normalize(float3(-gradient.x,-gradient.y,1));
            float trackTint=compact;
            #ifndef BUILDING_SNOW
            // Green stores the skidding part of the tyre imprint, including its feathered edge.
            trackTint+=.5*impression.g;
            #endif
            o.Albedo=max(0,lerp(_Color.rgb,_TrackColor.rgb,trackTint))*(1+(broad.x-.5)*.018);
            #if defined(COURTYARD_ROAD) && !defined(BUILDING_SNOW)
            float aggregate=.78+.22*broad.x+.34*(stone.x-.5)*stoneDetail;
            float3 asphaltColor=float3(.39,.363,.338)*aggregate;
            o.Albedo=lerp(o.Albedo,asphaltColor,asphalt);
            o.Albedo=lerp(o.Albedo,_Color.rgb*float3(.98,.958,.926),.20*rim);
            #ifdef SNOW_ROAD_NETWORK
            // Splash clusters collect on the road-facing snow and thin out away from traffic.
            float splashBand=(1-road)*(1-smoothstep(.26,1.45,surfaceProfile.z));
            float splashSource=smoothstep(.018,.16,splashTraffic);
            float clumps=smoothstep(.53,.79,.63*crust.x+.37*powder.x);
            float flecks=smoothstep(.63,.86,fine.x)*detail;
            float splash=splashBand*splashSource*(.62+.38*drifts)*saturate(.92*clumps+.47*flecks);
            o.Albedo=lerp(o.Albedo,float3(.42,.335,.264),splash);
            #endif
            #endif
            #if defined(SNOW_ROAD_NETWORK) && defined(COURTYARD_ROAD)
            // Distance and station along a quarter of the rounded ring, mirrored on each axis.
            if (abs(offset) < _RingRoad.w * .55)
            {
                float station = min(corner.y,0) - min(corner.x,0) + _RingRoad.z * atan2(arc.y, max(arc.x,.0001));
                float dash = 1-smoothstep(1.8,2.05,abs(frac(station/12+.5)-.5)*12);
                float divider = min(abs(offset), abs(abs(offset)-_RingRoad.w*.5));
                float paint = (1-smoothstep(.07,.07+max(.025,footprint),divider)) * dash;
                o.Albedo = lerp(o.Albedo,float3(.85,.84,.74),paint*road*(.36+.38*scuffs));
            }
            // Sole pressure brushes the thin powder aside. Retain grit and the
            // variation of the underlying surface, including painted lines below.
            float brushed=saturate(IN.color.b)*road*(1-.35*dust);
            #endif
            o.Metallic=0;
            #ifdef BUILDING_SNOW
            o.Smoothness=lerp(.025,.055,compact);
            #endif
            o.Occlusion=lerp(1,.82,compact);
            #ifdef COURTYARD_ROAD
            o.Albedo*=1-bank*(.045+.11*(1-crust.x));
            #endif
            #if defined(SNOW_ROAD_NETWORK) && defined(COURTYARD_ROAD)
            o.Albedo*=1-brushed*.29;
            #ifndef BUILDING_SNOW
            float3 dirtySnow=_Color.rgb*lerp(float3(.77,.74,.70),float3(.65,.62,.58),churn);
            float grit=saturate(.5+(stone.x-.5)*stoneDetail+(fine.x-.5)*.65*detail);
            float3 slush=lerp(float3(.32,.285,.25),float3(.48,.435,.39),grit);
            o.Albedo=lerp(o.Albedo,dirtySnow,packed);
            o.Albedo=lerp(o.Albedo,slush,mud*.82);
            o.Albedo=lerp(o.Albedo,_Color.rgb*.93,ice*.72);
            float powderLip=saturate(shoulder*(.18+.55*crust.x)+.48*lip);
            o.Albedo=lerp(o.Albedo,_Color.rgb*1.035,powderLip);
            // Soft cavity shading remains visible under diffuse night lighting.
            o.Albedo*=1+stamped*(.14*displaced-.20*cavity)+.065*shoulder-.10*wall;
            o.Occlusion*=1-.24*cavity*stamped-.13*boot-.11*packed-.18*wall;
            #endif
            #endif
            #ifndef BUILDING_SNOW
            o.Albedo*=(1-.095*wetness)*(1+grainContrast*(1-.65*mask)*(1-.45*wetness));
            o.Smoothness=lerp(.19,.76,wetness);
            #ifdef COURTYARD_ROAD
            o.Smoothness=lerp(o.Smoothness,lerp(.22,.12,asphalt),road);
            #endif
            #endif
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
