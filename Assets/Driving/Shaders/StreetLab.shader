Shader "Driving/Street Lab"
{
    Properties
    {
        [HideInInspector] _VehicleSoot ("Soot on paving", 2D) = "black" {}
        [HideInInspector] _SootMap ("Soot coordinates", Vector) = (0,0,0,0)
        _Asphalt ("Patched road", 2D) = "gray" {}
        _Footway ("Weathered footway", 2D) = "gray" {}
        _KerbConcrete ("Kerb concrete", 2D) = "gray" {}
        _Footpaths ("Painted paths", 2D) = "black" {}
        _SoleRelief ("Packed footpath prints", 2D) = "gray" {}
        _SnowNoise ("Snow grains", 2D) = "gray" {}
        [HideInInspector] _RoadPaint ("Crosswalks", 2D) = "black" {}
        [HideInInspector] _PaintMap ("Paint coordinates", Vector) = (0,0,0,0)
        _Traffic ("Earlier traffic", 2D) = "black" {}
        _BootTrail ("Painted boot prints", 2D) = "black" {}
        _Tracks ("Tyres and boots", 2D) = "black" {}
        [HideInInspector] _SnowRelief ("Snow depressions and ridges", 2D) = "black" {}
        [HideInInspector] _ReliefMap ("Relief coordinates", Vector) = (0,0,0,0)
        [HideInInspector] _SnowTextureBlend ("Snow relief crossfade", Range(0,1)) = 0
        _TrackOrigin ("Tile coordinates", Vector) = (0,0,0,0)
        _TrafficMap ("Earlier traffic origin and scale", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow fullforwardshadows
        #pragma target 3.5
        sampler2D _BootTrail, _SnowNoise, _Traffic, _Tracks, _Asphalt, _Footway, _KerbConcrete;
        #include "PackedFootpaths.cginc"
        float4 _TrackOrigin, _BootTrail_TexelSize;
        float4 _TrafficMap;
        float _ClearSunlight;
        float4 _SnowNoise_TexelSize;
        float snowNoise(float2 p)
        {
            return tex2D(_SnowNoise, p*_SnowNoise_TexelSize.xy).r;
        }
        // Match the courtyard snow material in clear daylight. The weather
        // controller fades this global to zero at night and in overcast light.
        float3 snowTint()
        {
            return lerp(float3(.594,.64,.694), float3(.90,.92,.94), _ClearSunlight);
        }
        sampler2D _SnowRelief;
        float4 _ReliefMap;
        float _SnowTextureBlend;
        sampler2D _RoadPaint;
        float4 _PaintMap;
        sampler2D _VehicleSoot;
        float4 _SootMap;
        struct Input { float3 worldPos; float3 geoNormal; float4 layers; float4 detail; float bootProfile; };

        float2 liveMarks(float2 p)
        {
            return tex2D(_Tracks,(p-_TrackOrigin.xy)*_TrackOrigin.z).rg;
        }

        float sootAt(float2 p)
        {
            UNITY_BRANCH if (_SootMap.z<=0) return 0;
            return tex2Dlod(_VehicleSoot, float4((p - _SootMap.xy) * _SootMap.z + _SootMap.w, 0, 0)).r;
        }

        float _ParkingCount;
        float4 _ParkingData[48];
        float parkingShelter(float2 p)
        {
            float shelter = 0;
            [loop] for (int n = 0; n < (int)_ParkingCount; n++)
            {
                float4 pose = _ParkingData[2*n];
                float2 d = p - pose.xy;
                float2 local = float2(dot(d,float2(pose.w,-pose.z)),dot(d,pose.zw));
                float2 q = abs(local) - _ParkingData[2*n+1].xy + .24;
                float edge = length(max(q,0)) + min(max(q.x,q.y),0) - .24;
                shelter = max(shelter, 1-smoothstep(-.30,.19,edge));
            }
            return shelter;
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            float3 t = abs(v.normal.x)<.98 ? float3(1,0,0) : float3(0,0,1);
            v.tangent=float4(normalize(t-v.normal*dot(t,v.normal)),-1);
            o.geoNormal=UnityObjectToWorldNormal(v.normal);
            o.layers = v.color;
            o.detail = v.texcoord;
            o.bootProfile = v.texcoord1.z;
            // All visible tiles transition together, including the far edge of the view.
            if (v.texcoord1.y>.001)
                v.vertex.y=lerp(v.vertex.y,v.texcoord1.x,_SnowTextureBlend);
            // Lower loose powder only to the existing support, including on ploughed tiles.
            UNITY_BRANCH if (_ParkingCount>0 && v.texcoord.w>=-.5 && v.texcoord1.y>.001)
            {
                float loose=max(0,v.vertex.y-v.texcoord1.x+v.texcoord1.y);
                v.vertex.y-=loose*parkingShelter(v.vertex.xz);
            }
            // Loose snow already has a physical rut. Add the shallow print only on packed surfaces.
            if (v.texcoord.w >= -.5 && v.texcoord.z > 0 && v.texcoord1.y <= .001)
            {
                float print = tex2Dlod(_Tracks,float4((v.vertex.xz - _TrackOrigin.xy)*_TrackOrigin.z,0,0)).r;
                v.vertex.y -= print * v.texcoord.z * .022;
            }
        }

        float streetHash(float2 p)
        {
            float3 q = frac(p.xyx * float3(.1031,.103,.0973));
            q += dot(q, q.yzx + 33.33);
            return frac((q.x+q.y)*q.z);
        }
        float noise(float2 p)
        {
            float2 a=floor(p), t=frac(p);
            t=t*t*(3-2*t);
            return lerp(lerp(streetHash(a),streetHash(a+float2(1,0)),t.x),
                lerp(streetHash(a+float2(0,1)),streetHash(a+1),t.x),t.y);
        }
        // Use a rotated sample through the edges of the first tile. Suppress its
        // edges in turn, avoiding a visible grid between neighbouring texture repeats.
        float interior(float2 uv)
        {
            float2 d = abs(frac(uv) - .5);
            return 1 - smoothstep(.38,.5,max(d.x,d.y));
        }
        float3 paving(sampler2D source, float2 uv, float variation)
        {
            float2 alt=float2(.8*uv.y+.6*uv.x,.6*uv.y-.8*uv.x)*.83+.37;
            float blend=lerp(1, smoothstep(.35,.66,variation),interior(uv));
            blend*=interior(alt);
            return lerp(tex2Dbias(source,float4(uv,0,-.55)).rgb,tex2Dbias(source,float4(alt,0,-.55)).rgb,blend);
        }

        // Distances to the two nearest fragments. Warp the fault lines and
        // break them up locally so intact stretches survive between cracks.
        float fissure(float2 p)
        {
            float2 nearest=10;
            [unroll] for (int y=-1; y<=1; y++)
            [unroll] for (int x=-1; x<=1; x++)
            {
                float2 id=floor(p)+float2(x,y);
                float2 d=id+.12+.76*float2(streetHash(id+32),streetHash(id+77))-p;
                float r=dot(d,d);
                nearest=float2(min(nearest.x,r),min(nearest.y,max(nearest.x,r)));
            }
            return sqrt(nearest.y)-sqrt(nearest.x);
        }

        // The vehicle heat mask stays on the tile after the wreck moves.
        // Reuse the surface grain to break up the soot without another texture.
        float scorch(float heat, float coarse, float fine)
        {
            return smoothstep(.08,.98,heat)*saturate(.81+.32*(coarse-.5)+.19*(fine-.5));
        }

        void streetSurface(Input i, inout SurfaceOutputStandard o)
        {
            o.Normal=float3(0,0,1);
            UNITY_BRANCH if (i.detail.w < -2.5)
            {
                float2 q=i.detail.xy;
                float r=length(q);
                float pixel=max(.001,length(fwidth(q)));

                if (i.detail.z>.5)
                {
                    // Actual bars and walls. Vertex shade falls off into the sump.
                    float2 castingUV=q+i.worldPos.y*float2(.83,.57);
                    float fleck=noise(castingUV*112)-.5;
                    float oxide=smoothstep(.37,.76,noise(castingUV*21)+.28*fleck);
                    float light=i.layers.r;
                    o.Albedo=light*(lerp(float3(.16,.172,.18),float3(.254,.155,.095),oxide)+.144*fleck);
                    o.Metallic=.34*light;
                    o.Smoothness=.44*light;
                    o.Occlusion=lerp(.18,1,light);
                    return;
                }
                // Keep the broad casting features readable after the narrow
                // chevrons fall below two pixels. Filter each scale separately.
                float aa=min(.036,pixel*.55);
                float joint=abs(r-.326);
                float gap=1-smoothstep(.002,.007+aa,joint);
                float rim=1-smoothstep(.004,.012+aa,abs(r-.351));
                float k=min(abs(q.x+.038),abs(q.x+.035-.94*abs(q.y))*.72);
                float mark=max(k-.010,max(abs(q.y)-.078,abs(q.x)-.055));
                float ring=min(abs(r-.111),abs(r-.305))-.007;
                float crest=1-smoothstep(-aa,.003+aa,min(mark,ring));
                float wave=abs(frac((q.y+.012*sin(q.x*44))*22)-.5)/22;
                float band=smoothstep(.114,.129,r)*(1-smoothstep(.287,.301,r));
                float ribs=band*lerp(1-smoothstep(.003,.009+aa,wave),.29,smoothstep(.015,.035,pixel));
                float raised=max(crest,max(rim,ribs));
                float grain=(noise(q*119)-.5)*(1-smoothstep(.003,.012,pixel));
                float patina=noise(i.worldPos.xz*14);
                // Rust covers roughly four fifths of the casting. Shoes
                // wear through the oxide first on the high points.
                float rust=smoothstep(.16,.46,.72*patina+.28*noise(q*39)+.21*grain-.18*raised);
                float polish=raised*(1-rust)*(.55+.45*patina);
                float3 metal=lerp(float3(.23,.244,.257),float3(.32,.197,.122),rust);
                float fade=1-smoothstep(.034,.072,pixel);
                float h=(.008*crest+.0065*ribs+.009*rim-.005*gap+.001*grain)*fade;
                float2 slope=surfaceSlope(i.worldPos.xz,h);
                o.Normal=normalize(float3(-slope,1));
                o.Albedo=(metal+(.081+.072*polish)*raised+.063*(patina-.5)+.105*grain)*(1-.49*gap);
                o.Metallic=(.21+.19*polish-.14*rust)*(1-gap);
                o.Smoothness=(.26+.34*polish-.11*rust+.06*grain)*(1-.55*gap);
                o.Occlusion=1-.23*gap;
                return;
            }
            if (i.detail.w < -1.5)
            {
                o.Albedo=i.layers.rgb;
                return;
            }
            if (i.detail.w < -.5)
            {
                float tint=i.detail.x, age=i.layers.w;
                float3 q=i.worldPos*1.27+tint*float3(.74,.47,.83);
                float3 weights=pow(abs(i.geoNormal),4);
                weights/=max(.001,weights.x+weights.y+weights.z);
                float3 stone=tex2D(_KerbConcrete,q.zy).rgb*weights.x
                    +tex2D(_KerbConcrete,q.xz).rgb*weights.y
                    +tex2D(_KerbConcrete,q.xy).rgb*weights.z;
                float2 face=q.xz+q.y*abs(i.geoNormal.xz);
                float clumps=noise(face*19), grit=noise(face*71);
                float edge=smoothstep(.77,1,i.layers.z);
                float scar=age*(.38*clumps+.39*grit+.23*noise(face*117));
                float fracture=edge*saturate(i.layers.x*1.9+scar*1.3-.41);
                float joint=min(-i.detail.y,1+i.detail.y);
                float foot=1-smoothstep(.01,.13,i.worldPos.y);
                float gaps=1-smoothstep(.0,.046,joint);
                float moss=smoothstep(1.0,1.25,i.layers.y*.87+clumps*.88+grit*.56-joint*10);
                moss*=age;
                moss*=smoothstep(.11,.64,abs(i.geoNormal.y)+foot);
                float3 concrete=(stone-.45)*(.62+.69*age+fracture*.91)+float3(.394,.389,.379);
                concrete+=age*((tint-.5)*.12+(clumps-.5)*.1);
                float pits=smoothstep(.44,.69,scar+.19*i.layers.x);
                concrete+=fracture*(float3(.021,.009,-.016)+.31*(grit-.5));
                concrete*=1-edge*(.51*pits+.16*age*clumps);
                concrete+=edge*smoothstep(.43,.65,stone.r)*age*.19;
                concrete=lerp(concrete, float3(.265,.278,.084)*(.29+clumps*.64+grit*.61),moss);
                float frost=smoothstep(.025,.32,i.detail.z+(.18*grit+.19*clumps-.21)*saturate(i.detail.z*8));
                float3 cap=snowTint()+.094*(clumps-.5)+.065*(grit-.5)-.055*gaps;
                // Continue the road tread across the cap without projecting it down the stone.
                float tread=liveMarks(i.worldPos.xz).r*smoothstep(.15,.75,i.geoNormal.y);
                float heat=sootAt(i.worldPos.xz);
                concrete*=1-scorch(heat,clumps,grit);
                cap=lerp(cap,concrete*(.65+.18*grit),tread);
                o.Albedo=lerp(concrete*(1-.24*foot-.26*gaps),cap,frost);
                o.Smoothness=.075+(.08+.09*tread)*frost;
                o.Occlusion=1-(.46*gaps+.23*foot)*(1-.75*frost);
                return;
            }
            float2 p=i.worldPos.xz;
            float aa=max(.0001,length(fwidth(p)));
            // The bare centre and the last grains of melting snow must
            // sample the same noise field, including zero-depth triangles.
            float thaw=saturate(-2.5*i.detail.w);
            float buried=saturate(i.detail.z-1);
            i.detail.z=saturate(i.detail.z);
            bool snowAsphalt=i.layers.x>=.99 && i.detail.z>0;
            float broad, medium, fine, grit, flakes;
            UNITY_BRANCH if (i.detail.z>0 || thaw>0)
            {
                broad=snowNoise(p*.47);
                medium=snowNoise(p*3.7);
                fine=snowNoise(p*24);
                grit=(snowNoise(p*130)-.5)*saturate(1-aa*19);
                flakes=snowNoise(p*61)-.5;
            }
            else
            {
                broad=noise(p*.47);
                medium=noise(p*3.7);
                fine=noise(p*24);
                grit=(streetHash(floor(p*130))-.5)*saturate(1-aa*19);
                flakes=noise(p*61+fine)-.5;
            }
            float3 ground=0;
            float3 trailMask=0;
            // Solid asphalt already hides the grass, dirt and footpath layers.
            UNITY_BRANCH if (!snowAsphalt)
            {
                float3 dirt=float3(.41,.356,.267)*(.71+.34*broad+.18*medium)+.065*(fine-.5)+grit*.12;
                float3 lawn=float3(.36,.394,.245)*(.60+.48*broad+.30*medium)+.10*(fine-.5)+grit*.12;
                ground=lerp(dirt,lawn,saturate(i.layers.w));
                trailMask=tex2Dlod(_Footpaths,float4((p+_RoadFieldMap.xy)*_RoadFieldMap.zw,0,0)).rgb;
                float worn=smoothstep(.14,.93,max(trailMask.r,smoothstep(.34,.94,i.bootProfile))+.16*(fine-.5)+.12*(medium-.5));
                ground=lerp(ground,dirt*.66+.057*(fine-.5),worn);
                if (i.detail.z<=0 && i.layers.x<=0 && i.layers.y<=0 && i.layers.z==0)
                {
                    o.Albedo=ground;
                    o.Smoothness=.12;
                    return;
                }
            }
            float2 marks=liveMarks(p);
            float print=marks.r;
            float sole=marks.g*saturate(i.detail.z*3);
            float3 powder=snowTint()+.055*(broad-.5)+.048*(medium-.5)+.053*(fine-.5)
                +.059*flakes*saturate(1-aa*16)+grit*.062;
            // Thin snow over paving has a cooler shade, without any automatic steps.
            powder-=float3(.082,.074,.063)*i.layers.y;
            powder-=.22*sole;
            // The trail profile extends over the loose banks. Use the same edges
            // as the mesh and break up the packed bed with smaller, gritty clumps.
            UNITY_BRANCH if (i.bootProfile>.02 && i.detail.z>0 && i.layers.x<.01)
            {
                float profile=i.bootProfile;
                // Include height on steep faces to keep grains from stretching vertically.
                float2 faceUV=p+i.worldPos.y*float2(.45,.63);
                float3 lumps=field(faceUV*10.1+medium*.45);
                float3 crumbs=field(faceUV*32.7+float2(3.2,9.1));
                float core=smoothstep(.36,.86,profile+.09*(lumps.x-.5)+.06*(fine-.5));
                float rim=smoothstep(.02,.24,profile)*(1-smoothstep(.24,.50,profile));
                float2 uv=(p-_TrackOrigin.xy)*_TrackOrigin.z;
                float depth=0;
                float2 slope=0;
                UNITY_BRANCH if (_TrackOrigin.w>0)
                {
                    uv+=float2(lumps.y,crumbs.z)*.0015;
                    depth=tex2D(_BootTrail,uv).r;
                    float2 dx=float2(_BootTrail_TexelSize.x,0);
                    slope=float2(tex2D(_BootTrail,uv+dx).r-tex2D(_BootTrail,uv-dx).r,
                                 tex2D(_BootTrail,uv+dx.yx).r-tex2D(_BootTrail,uv-dx.yx).r);
                }
                float edgeFade=smoothstep(.29,.64,profile);
                depth*=edgeFade;
                slope*=edgeFade;
                float worn=saturate(.59*core+.48*depth);
                float gritMix=.41*lumps.x+.24*crumbs.x+.22*medium+.13*fine+.12*flakes;
                float dirt=worn*smoothstep(.25,.78,gritMix+.19*depth);
                float ice=smoothstep(.47,.83,crumbs.x+.16*flakes)*(1-dirt);
                float stain=saturate(.27*worn+.78*dirt-.24*ice*worn)*i.detail.z;
                float3 trailColour=powder*lerp(float3(1,1,1),float3(.46,.36,.28),stain);
                trailColour*=1+(.12*rim*(crumbs.x-.27)-.15*depth+.14*worn*(lumps.x-.5))*i.detail.z;
                powder=lerp(trailColour,powder,.30);
                float relief=saturate(worn+.54*rim)*i.detail.z;
                float2 clumps=lumps.yz*.37*saturate(1-aa*6)+crumbs.yz*.24*saturate(1-aa*17);
                o.Normal=normalize(float3(slope*.49*i.detail.z-clumps*relief,1));
                o.Occlusion=1-.19*dirt*i.detail.z-.08*relief*(1-lumps.x);
                sole=max(sole,worn);
                if (i.detail.z>.999 && i.layers.x<.001 && i.layers.z<=0 && print<.001 && trailMask.b==0)
                {
                    o.Albedo=powder;
                    o.Smoothness=.16+.08*sole+.1*dirt;
                    return;
                }
            }
            // The blue channel includes room for scattered prints beyond the painted edge.
            UNITY_BRANCH if (trailMask.b>0 && i.bootProfile<.43 && i.detail.z>0 && i.layers.x<.01)
            {
                float footprint=max(length(ddx(p)),length(ddy(p)));
                float3 drift=field(p*.7);
                float2 ragged=float2(field(p*3.1).x-.5,field(p*3.7+49).x-.5)*.145;
                float2 q=float2(.8*p.x-.6*p.y,.6*p.x+.8*p.y);
                q+=.09*(drift.x-.5)*float2(1,-.7)+.036*drift.yz;
                float3 dust=field(q*5.3+17.7);
                float3 crust=field(p*9.3+dust.x*.55);
                float2 gradient=0;
                float wetness=.16+.08*sole;
                float shallow=smoothstep(.04,.92,i.layers.y);
                FootpathShading path=sampleFootpath(p,ragged,i.worldPos,footprint,dust,crust,drift,
                    gradient,wetness,shallow,1);
                // Soil collects in overlapping heel/toe hollows. The bed stays
                // snowy in drifts, while scuffs can rub thin pavement snow away.
                float pressure=saturate(path.stamped*path.cavity+.67*path.boot);
                float dirt=saturate(.52*path.churn+.28*medium+.2*fine);
                float scuff=saturate((.54+.26*shallow)*path.packed+pressure+.36*path.wall);
                float stain=scuff*(.23+.45*dirt+.18*shallow);
                float3 clean=powder+.22*sole;
                o.Albedo=lerp(clean,clean*float3(.61,.53,.44),stain);
                o.Albedo*=1-.23*pressure+.11*path.stamped*path.displaced
                    +.075*path.shoulder-.09*path.wall*(1-shallow);
                UNITY_BRANCH if (shallow>0)
                {
                    float rub=shallow*scuff*smoothstep(.38,.93,pressure*.69+.61*dirt+.28*medium+.14*grit+.12*path.packed);
                    float3 asphalt=tex2D(_Footway,p*.32).rgb;
                    o.Albedo=lerp(o.Albedo,max(.05,asphalt*.57+.09*(fine-.5)),rub*.72);
                }
                o.Occlusion=1-.17*pressure-.13*path.wall*(1-shallow);
                o.Albedo-=.22*sole;
                powder=lerp(powder,o.Albedo,i.detail.z);
                o.Normal=normalize(float3(-gradient*i.detail.z*smoothstep(0,.14,trailMask.r),1));
                o.Smoothness=lerp(wetness,.22,scuff);
                if (i.detail.z>.999 && abs(i.layers.z)<.001 && print<.001) return;
            }
            // Unbroken snow hides the ground, repairs and procedural cracks.
            UNITY_BRANCH if (i.detail.z>.999 && i.layers.x<.001 && abs(i.layers.z)<.001 && print<.001)
            {
                o.Albedo=powder;
                o.Smoothness=.16+.08*sole;
                return;
            }
            float wear=i.detail.x;
            float2 warped=p+float2(.06*broad,.025*medium+.04*broad);
            float road=1;
            float variation=broad*.83+medium*.17;
            // A fully asphalt pixel needs neither a procedural boundary nor
            // another three noise fields under the snow.
            UNITY_BRANCH if (!snowAsphalt)
            {
                warped=p+.06*float2(noise(p*.8+13),noise(p*.71+53));
                float edges=(noise(p*6.3)-.5)*.28 + (medium-.5)*.32;
                road=smoothstep(.22,.78,i.layers.x+edges*wear);
                variation=noise(p*.29+11)*.83+medium*.17;
            }
            float3 micro=tex2D(_Footway,p*1.28).rgb;
            float grain=dot(micro,float3(.3,.5,.2))-.51;
            float rubble=tex2D(_Asphalt,p*.95).r;
            UNITY_BRANCH if (i.layers.y > .01)
            {
                float3 walk = paving(_Footway,warped*.32,variation);
                float age=saturate(wear*1.35);
                float2 fault=p+.105*float2(medium,fine*.28+noise(p*5.7))
                    +.032*float2(fine,noise(p*32))+.012*grit;
                float split=fissure(fault*.94);
                float stress=smoothstep(.39,.71,.48*noise(p*1.7)+.24*medium+.16*fine+.16*wear);
                float width=.002+.008*stress*wear;
                float crack=1-smoothstep(width*.28,width+aa*.8,split);
                crack*=age*stress*saturate(.024/aa);
                float dust=1-smoothstep(.002,.042,split);
                walk=lerp(walk,walk.ggg,.48);
                walk=(walk-.5)*(1.19+.21*age)+float3(.32,.307,.302)+.08*(broad-.5)+.24*grain;
                walk-=.115*(1-smoothstep(.15,.255,walk.g));
                walk=lerp(.35+grain*.28+.06*(fine-.5),walk,age);
                walk-=(.208*crack+.082*dust*age*stress);

                // Match the seams to the actual lowered repair, fraying its outline
                // with aggregate and retaining small flecks of the original surface.
                float fill=-i.detail.y+.31*(fine-.5)+.25*(medium-.5)+.22*grain;
                float seam=1-smoothstep(.015,.13,abs(fill-.5));
                float3 tar=float3(.216,.201,.189)+.17*(broad-.5)+.081*(medium-.5)
                    +.64*grain+.77*(rubble-.3)+grit*.11-.092*crack;
                walk=lerp(walk,tar,smoothstep(.42,.56,fill))-.108*seam;
                float margin=i.layers.y+age*(.34*(fine-.5)+.39*(medium-.5)+.41*grain);
                float chipped=(1-smoothstep(.0,.29,abs(margin-.55)))*age;
                walk-=chipped*(.12+.71*(rubble-.3));
                float chips=smoothstep(.53,.67,micro.r+.13*grit);
                walk+=float3(.36,.31,.21)*chips*max(chipped,seam);
                ground*=1-.26*chipped;
                ground=lerp(ground,walk,smoothstep(.27,.56,margin));
            }

            float3 old = paving(_Asphalt,warped*.19,variation);
            old = (old-.3)*1.32+.243 + (broad-.5)*.062 + grain*.42;
            old-=.062*(1-smoothstep(.12,.23,old.g));
            float3 newTar = float3(.206,.207,.219)+grit*.14+.073*(fine-.5)+.039*(medium-.5);
            float3 asphalt=lerp(newTar,old,saturate(wear*1.28));
            // The recess, shoulders and clumps of aggregate follow the actual depth field.
            float damage = max(0,i.detail.y);
            float apron = saturate(-i.layers.w)*(1.05-.5*medium);
            asphalt=lerp(asphalt,old*.64+float3(.082,.052,.018)+grain*.6,apron);
            asphalt-=apron*.066;
            UNITY_BRANCH if (apron>0 && aa<1./23.)
            {
                float2 sand=p*float2(56,71)+float2(fine,medium)*.57;
                float2 cell=floor(sand);
                float2 fleck=frac(sand)-.5+.46*(float2(streetHash(cell+5),streetHash(cell+9))-.5);
                fleck.x+=fleck.y*(streetHash(cell+15)-.5)*1.8;
                float debris=smoothstep(.6,.92,streetHash(cell)) * (1-smoothstep(.07,.34,length(fleck*float2(.94,1.4))));
                asphalt+=float3(.59,.46,.24)*debris*apron*wear*saturate(fine+medium-.3)*saturate(1-aa*23);
            }
            // Recover the face slope at the break instead of interpolating
            // the normals of the intact road and the bottom across the lip.
            // Gate the steep normal by depth, so the edge follows a contour
            // through each triangle instead of tracing the sampling grid.
            float2 face=lerp(i.geoNormal.xz,surfaceSlope(p,damage*.05),.42);
            float cut=damage+.085*(fine-.5)+.076*(rubble-.3);
            float fracture=smoothstep(.048,.17,length(face))*smoothstep(.05,.2,cut)
                *(1-smoothstep(.29,.64,cut))*saturate(18*damage);
            float pit=0, lip=0;
            UNITY_BRANCH if (damage > .001)
            {
                // The irregular fracture line sits on the sloping wall. Keep the centre rough,
                // with light mineral fragments concentrated at the broken edge.
                float fractured=damage + .12*(medium-.5)+.17*(fine-.5)+.19*(rubble-.3);
                float band=saturate(damage*14);
                pit=smoothstep(.169,.202,fractured)*band;
                lip=band*(1-smoothstep(.009,.048,abs(fractured-.175)));
                float2 cells=p*30+float2(fine,medium)*.36;
                float2 id=floor(cells);
                float2 d=frac(cells)-.5+(float2(streetHash(id+17),streetHash(id+45))-.5)*.38;
                float chip=1-smoothstep(.12,.3,length(d*float2(1.2,.85)));
                chip*=smoothstep(.57,.79,streetHash(id+1))*saturate(1-aa*10);
                float3 gravel=float3(.16,.135,.109)+.126*(broad-.5)+.113*(fine-.5)+.108*(medium-.5)
                    +1.19*(rubble-.3)+grain*.5+grit*.11;
                gravel-=.052*smoothstep(.21,.67,damage);
                gravel+=float3(.067,.041,.015)*smoothstep(.3,.65,broad);
                float wall=fracture*band;
                float exposed=wall*(1-smoothstep(.44,.8,damage));
                gravel+=exposed*(.083+.81*(rubble-.3)+.19*(fine-.5));
                asphalt=lerp(asphalt,gravel,pit)-.121*lip-.061*wall*smoothstep(.35,.72,damage);
                asphalt+=float3(.38,.349,.28)*chip*band*(1-.72*smoothstep(.25,.68,damage));
                asphalt+=.19*smoothstep(.41,.63,rubble)*band;
            }
            // Paint lies below slush, soot and snow, and breaks away in potholes.
            UNITY_BRANCH if (_PaintMap.z > 0)
            {
                float paint=tex2D(_RoadPaint,(p-_PaintMap.xy)*_PaintMap.z).r;
                float chips=smoothstep(.15,.55,.49*fine+.31*medium+.20*rubble+grain*.18);
                float3 white=float3(.82,.804,.746)+.13*grain+.07*(fine-.5);
                asphalt=lerp(asphalt,white,paint*(1-pit)*(.96-wear*(.55-.48*chips)));
            }
            ground=lerp(ground,asphalt,road);

            float bank = smoothstep(.012,.23,-i.layers.z);
            // Gravel exposed where a block is missing. Reuse the road samples
            // so a break doesn't require a decal or another texture fetch.
            float bedding=smoothstep(.13,.67,i.layers.z+.29*(fine-.5)+.23*grain);
            float aggregate=rubble-.3+.43*grain+.11*(fine-.5);
            float3 baseRock=float3(.16,.141,.115)+aggregate*1.31+.06*(medium-.5)+.09*grit;
            baseRock+=float3(.19,.15,.12)*smoothstep(.12,.24,aggregate+.075*flakes);
            ground=lerp(ground,baseRock,bedding);
            // Soot darkens exposed paving only. Keep the snow and its tracks intact.
            float soot=scorch(sootAt(p),medium,fine);
            ground*=1-soot;
            ground*=1-.70*smoothstep(.05,.82,thaw);
            UNITY_BRANCH if (i.detail.z<=0 && bank==0 && thaw==0)
            {
                o.Normal=normalize(float3((face*1.38-i.geoNormal.xz)*fracture,1));
                o.Albedo=ground;
                o.Smoothness=.12+pit*.17;
                o.Occlusion=1-.26*apron-.24*pit;
                return;
            }

            float2 uv=(p-_TrafficMap.xy)*_TrafficMap.z;

            float2 trafficUV=uv+float2(fine-.5,medium-.5)*.035*_TrafficMap.z;
            float laneMask=road*(1-buried)*(1-smoothstep(.3,.81,-i.layers.w));
            float tyre=tex2D(_Traffic,trafficUV).r*laneMask;
            float traffic=tex2Dlod(_Traffic,float4(trafficUV,0,3)).r*laneMask;
            float track=max(print,tyre);
            float compact=saturate(.74*track+.58*traffic+.06*max(0,i.detail.w));
            float cover=saturate(i.detail.z-.64*print-.12*sole*i.layers.x-.55*tyre-.20*traffic);
            // Compacted snow breaks into patches. Let the dark aggregate and
            // cracks show first through the shallow film between the grains.
            float gritHeight=clamp((rubble-.30)*2.1+grain*.76+grit*.13,-.42,.42);
            float broken=(broad-.5)*.56+(medium-.5)*.42+(fine-.5)*.38;
            float ploughed=road*saturate(2.7*traffic+print);
            float patch=saturate(.5+broken+(rubble-.3)*1.6);
            float mask=smoothstep(.06,.93,cover+broken-gritHeight*compact);
            mask=lerp(mask,cover,abs(cover*2-1));
            // Vary the width of the exposed bed along the lane. What remains
            // of the powder clings to aggregate rather than a uniform stripe.
            mask=saturate(mask+ploughed*(patch-.63)*.57);
            powder-=compact*float3(.145,.165,.193)+.028*max(0,i.layers.z);
            // A filtered height profile gives the snow between passes a crown.
            // Keep the colour jitter out of the normals, especially at grazing angles.
            float nearFade=1-smoothstep(.045,.21,aa);
            float2 trackNormal=0;
            float rut=0;
            UNITY_BRANCH if (traffic>0 && nearFade>0)
            {
                // Filtered samples span a tyre shoulder. Differentiating the
                // raw bilinear mask directly would reveal every texel under lamps.
                float2 centre=uv+float2(medium-.5,broad-.5)*.055*_TrafficMap.z;
                // Three equidistant samples estimate compression and both
                // slope components on the same 12 cm filtered footprint.
                float r=.073*_TrafficMap.z;
                float3 h=float3(tex2Dlod(_Traffic,float4(centre+float2(r,0),0,1)).r,
                    tex2Dlod(_Traffic,float4(centre+float2(-.5,.866)*r,0,1)).r,
                    tex2Dlod(_Traffic,float4(centre+float2(-.5,-.866)*r,0,1)).r);
                rut=(h.x+h.y+h.z)/3*laneMask;
                trackNormal=float2(h.x-.5*(h.y+h.z),.866*(h.y-h.z))*(.79*laneMask);
            }
            float pressure=max(print, .73*rut+.27*traffic);
            float ridge=smoothstep(.06,.24,pressure)*(1-smoothstep(.24,.53,pressure));
            // A fresh pass displaces a thin lip on each side. Use the same
            // height field for the chip, tread and gravel microrelief.
            float liveLip=4*print*(1-print);
            float fineHeight=(.017*print-.005*liveLip)
                +.0023*gritHeight*compact+.0013*(fine-.5);
            trackNormal*=1-saturate(print*2);
            // The mesh already sinks into every hole. Reinforce the measured
            // wall slope rather than darkening the whole footprint of the pit.
            float recess=smoothstep(.02,.58,damage);
            float rim=saturate(damage*24)*(1-smoothstep(.015,.102,abs(damage-.17+.06*flakes)));
            float crust=saturate(length(i.geoNormal.xz)*2.3)*smoothstep(.05,.19,i.worldPos.y);
            powder+=crust*(.18*(fine-.5)+.12*flakes+.12*(medium-.5)-.075);
            float wall=fracture;
            float2 relief=surfaceSlope(p,fineHeight);
            float2 slope=(trackNormal*(1-.86*max(wall,recess))+relief)*nearFade+(2.15*face-i.geoNormal.xz)*wall;
            float snowRoad=road*saturate(i.detail.z*4);
            o.Normal=normalize(float3(o.Normal.xy+slope*snowRoad,o.Normal.z));
            float shelf=rim*(1-smoothstep(.09,.29,damage));
            float innerWall=wall*smoothstep(.08,.28,cut);
            float scoured=snowRoad*saturate(3*(1-i.detail.z)+traffic+print);
            float crustEdge=nearFade*max(ridge,liveLip);
            // Raking headlights catch the snowy ledge above a bare broken wall.
            // Wet fines settle at the bottom. Undisturbed fresh snow stays white.
            float ledge=shelf*saturate(.69+.64*(medium-.5)+.68*gritHeight);
            powder+=.055*ledge-.035*recess-.09*innerWall-.058*apron;
            powder+=.067*crustEdge;
            mask=saturate(mask+snowRoad*(.29*ledge+.105*crustEdge)
                -scoured*(.48*innerWall+.19*lip));
            // Wheel bands break at the drop. Slush collecting in the bowl
            // follows the damaged asphalt instead of the traffic above it.
            float floorIce=saturate(.19+.38*(medium-.5)+.27*gritHeight);
            mask=lerp(mask,floorIce,.78*scoured*recess*(1-.78*wall));
            // Granular snow catches just above the broken edge, with a
            // dark fissure immediately inside it even in headlight glare.
            float crumbs=ledge*saturate(1.2+3*gritHeight);
            mask=max(mask,scoured*.82*crumbs);
            // Salt, road grit and dirty chunks collect on the ploughed face.
            float churn=saturate(.43*broad+.35*medium+.22*fine+.28*grain+.12*flakes);
            float mud=bank*smoothstep(.58,.84,churn+.06*crust+.12*apron);
            float3 slush=lerp(float3(.30,.302,.303),float3(.53,.55,.58),saturate(fine+grain+grit));
            powder=lerp(powder,slush,mud*.68);
            powder+=bank*((medium-.5)*.115+(fine-.5)*.098+grit*.095-.012);
            mask=max(mask,bank*.95);
            float damp=scoured*saturate(compact+.72*recess-.38*wall);
            float wet=damp*saturate(.82+.51*(medium-.5)-.61*gritHeight);
            ground=max(.015,ground*(1-.34*wet)+.115*gritHeight*scoured);
            ground+=scoured*(.12*crumbs+.038*recess);
            ground*=1-.46*scoured*max(lip,innerWall);
            UNITY_BRANCH if (thaw>0)
            {
                // Shallow aggregate and a ragged lip of granular snow. Only
                // tilt the shading normal; wheel and boot heights stay put.
                float edge=4*mask*(1-mask);
                float height=.0022*grain+.0012*grit+edge*(.008+.005*(medium-.5)+.003*(fine-.5));
                float2 bump=surfaceSlope(p,height)*nearFade*smoothstep(0,.22,thaw);
                o.Normal=normalize(float3(o.Normal.xy-bump,o.Normal.z));
            }
            o.Albedo=lerp(ground,powder,mask);
            float sheen=.17+.55*wet+.06*thaw;
            o.Smoothness=lerp(lerp(sheen,.08,soot),.15+.18*compact,mask)+mud*.11;
            o.Occlusion=1-(.26*apron+.24*pit)*(1-mask)-(.10*recess+.25*innerWall)*mask;
            o.Occlusion*=1-.65*soot*(1-mask);
            o.Occlusion*=1-snowRoad*(.12*max(print,traffic)+.21*innerWall+.12*lip);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            UNITY_BRANCH if (_ParkingCount>0 && i.detail.w>=-.5 && i.detail.z>0)
            {
                float shelter=parkingShelter(i.worldPos.xz);
                // Keep a wind-blown fringe, without revealing a straight rectangular edge.
                float fringe=noise(i.worldPos.xz*6.7)-.5;
                shelter=saturate(shelter+fringe*shelter*(1-shelter)*1.6);
                i.detail.z=lerp(i.detail.z,0,shelter);
                if (i.layers.z<0) i.layers.z*=1-shelter;
            }
            streetSurface(i,o);
            // Apply after the material branches, including the fast path for
            // untouched powder. Leave ironwork and kerb faces alone.
            UNITY_BRANCH if (_SnowTextureBlend > 0 && _ReliefMap.z > 0 && i.detail.w >= -.5 && i.detail.z > 0)
            {
                float2 p = i.worldPos.xz;
                float2 uv = (p - _ReliefMap.xy) * _ReliefMap.z + _ReliefMap.w;
                float2 imprint = tex2D(_SnowRelief,uv).rg;
                float blend = _SnowTextureBlend * saturate(i.detail.z*3);
                float height = dot(imprint, float2(-.32,.08));
                float2 slope = surfaceSlope(p,height);
                float cut = saturate(imprint.r * 1.3);
                float ridge = saturate(imprint.g * 1.35);
                o.Normal = normalize(float3(o.Normal.xy - slope * blend, o.Normal.z));
                o.Albedo *= 1 + blend * (.11*ridge - .34*cut);
                o.Occlusion *= 1 - .18 * blend * cut;
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
