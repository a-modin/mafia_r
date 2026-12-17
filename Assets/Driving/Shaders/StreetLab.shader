Shader "Driving/Street Lab"
{
    Properties
    {
        _Asphalt ("Patched road", 2D) = "gray" {}
        _Footway ("Weathered footway", 2D) = "gray" {}
        _KerbConcrete ("Kerb concrete", 2D) = "gray" {}
        _Traffic ("Earlier traffic", 2D) = "black" {}
        _Tracks ("Tyre prints", 2D) = "black" {}
        _Span ("Area", Float) = 120
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow fullforwardshadows
        #pragma target 3.5
        sampler2D _Traffic, _Tracks, _Asphalt, _Footway, _KerbConcrete;
        float _Span;
        struct Input { float3 worldPos; float3 worldNormal; float4 layers; float4 detail; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.layers = v.color;
            o.detail = v.texcoord;
            if (v.texcoord.w >= 0)
            {
                float print = tex2Dlod(_Tracks,float4(v.vertex.xz / _Span + .5,0,0)).r;
                v.vertex.y -= print * v.texcoord.z * .022;
            }
        }

        float hash(float2 p)
        {
            float3 q = frac(p.xyx * float3(.1031,.103,.0973));
            q += dot(q, q.yzx + 33.33);
            return frac((q.x+q.y)*q.z);
        }
        float noise(float2 p)
        {
            float2 a=floor(p), t=frac(p);
            t=t*t*(3-2*t);
            return lerp(lerp(hash(a),hash(a+float2(1,0)),t.x),
                lerp(hash(a+float2(0,1)),hash(a+1),t.x),t.y);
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
                float2 d=id+.12+.76*float2(hash(id+32),hash(id+77))-p;
                float r=dot(d,d);
                nearest=float2(min(nearest.x,r),min(nearest.y,max(nearest.x,r)));
            }
            return sqrt(nearest.y)-sqrt(nearest.x);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            if (i.detail.w < -1.5)
            {
                o.Albedo=i.layers.rgb;
                return;
            }
            if (i.detail.w < -.5)
            {
                float tint=i.detail.x, age=i.layers.w;
                float3 q=i.worldPos*1.27+tint*float3(.74,.47,.83);
                float3 weights=pow(abs(i.worldNormal),4);
                weights/=max(.001,weights.x+weights.y+weights.z);
                float3 stone=tex2D(_KerbConcrete,q.zy).rgb*weights.x
                    +tex2D(_KerbConcrete,q.xz).rgb*weights.y
                    +tex2D(_KerbConcrete,q.xy).rgb*weights.z;
                float2 face=q.xz+q.y*abs(i.worldNormal.xz);
                float clumps=noise(face*19), grit=noise(face*71);
                float edge=smoothstep(.77,1,i.layers.z);
                float scar=age*(.38*clumps+.39*grit+.23*noise(face*117));
                float fracture=edge*saturate(i.layers.x*1.9+scar*1.3-.41);
                float joint=min(-i.detail.y,1+i.detail.y);
                float foot=1-smoothstep(.01,.13,i.worldPos.y);
                float gaps=1-smoothstep(.0,.046,joint);
                float moss=smoothstep(1.0,1.25,i.layers.y*.87+clumps*.88+grit*.56-joint*10);
                moss*=age;
                moss*=smoothstep(.11,.64,abs(i.worldNormal.y)+foot);
                float3 concrete=(stone-.45)*(.62+.69*age+fracture*.91)+float3(.394,.389,.379);
                concrete+=age*((tint-.5)*.12+(clumps-.5)*.1);
                float pits=smoothstep(.44,.69,scar+.19*i.layers.x);
                concrete+=fracture*(float3(.021,.009,-.016)+.31*(grit-.5));
                concrete*=1-edge*(.51*pits+.16*age*clumps);
                concrete+=edge*smoothstep(.43,.65,stone.r)*age*.19;
                concrete=lerp(concrete, float3(.265,.278,.084)*(.29+clumps*.64+grit*.61),moss);
                float frost=smoothstep(.025,.32,i.detail.z+(.18*grit+.19*clumps-.21)*saturate(i.detail.z*8));
                float3 cap=float3(.59,.64,.70)+.094*(clumps-.5)+.065*(grit-.5)-.055*gaps;
                o.Albedo=lerp(concrete*(1-.24*foot-.26*gaps),cap,frost);
                o.Smoothness=.075+.08*frost;
                o.Occlusion=1-(.46*gaps+.23*foot)*(1-.75*frost);
                return;
            }
            float2 p=i.worldPos.xz;
            float aa=max(.0001,length(fwidth(p)));
            float broad=noise(p*.47), medium=noise(p*3.7), fine=noise(p*24);
            float grit=(hash(floor(p*130))-.5)*saturate(1-aa*19);
            float wear=i.detail.x;
            float2 warped=p+.06*float2(noise(p*.8+13),noise(p*.71+53));
            float edges=(noise(p*6.3)-.5)*.28 + (medium-.5)*.32;
            float road=smoothstep(.22,.78,i.layers.x+edges*wear);
            float3 dirt=float3(.41,.356,.267)*(.71+.34*broad+.18*medium)+.065*(fine-.5)+grit*.12;
            float3 lawn=float3(.36,.394,.245)*(.60+.48*broad+.30*medium)+.10*(fine-.5)+grit*.12;
            float3 ground=lerp(dirt,lawn,saturate(i.layers.w));
            float variation = noise(p*.29+11)*.83 + medium*.17;
            float3 micro=tex2D(_Footway,p*1.28).rgb;
            float grain=dot(micro,float3(.3,.5,.2))-.51;
            float rubble=tex2D(_Asphalt,p*.95).r;
            if (i.layers.y > .01)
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
            float2 sand=p*float2(56,71)+float2(fine,medium)*.57;
            float2 cell=floor(sand);
            float2 fleck=frac(sand)-.5+.46*(float2(hash(cell+5),hash(cell+9))-.5);
            fleck.x+=fleck.y*(hash(cell+15)-.5)*1.8;
            float debris=smoothstep(.6,.92,hash(cell)) * (1-smoothstep(.07,.34,length(fleck*float2(.94,1.4))));
            asphalt+=float3(.59,.46,.24)*debris*apron*wear*saturate(fine+medium-.3)*saturate(1-aa*23);
            float pit=0;
            if (damage > .001)
            {
                // The irregular fracture line sits on the sloping wall. Keep the centre rough,
                // with light mineral fragments concentrated at the broken edge.
                float fractured=damage + .24*(medium-.5)+.26*(fine-.5)+.32*(rubble-.3);
                float band=saturate(damage*14);
                pit=smoothstep(.14,.195,fractured)*band;
                float lip=band*(1-smoothstep(.012,.07,abs(fractured-.158)));
                float2 cells=p*30+float2(fine,medium)*.36;
                float2 id=floor(cells);
                float2 d=frac(cells)-.5+(float2(hash(id+17),hash(id+45))-.5)*.38;
                float chip=1-smoothstep(.12,.3,length(d*float2(1.2,.85)));
                chip*=smoothstep(.57,.79,hash(id+1))*saturate(1-aa*10);
                float3 gravel=float3(.16,.135,.109)+.126*(broad-.5)+.113*(fine-.5)+.108*(medium-.5)
                    +1.19*(rubble-.3)+grain*.5+grit*.11;
                gravel-=.052*smoothstep(.21,.67,damage);
                gravel+=float3(.067,.041,.015)*smoothstep(.3,.65,broad);
                asphalt=lerp(asphalt,gravel,pit)-.121*lip;
                asphalt+=float3(.38,.349,.28)*chip*band*(1-.72*smoothstep(.25,.68,damage));
                asphalt+=.19*smoothstep(.41,.63,rubble)*band;
            }
            ground=lerp(ground,asphalt,road);

            // Recessed bedding visible through the joints.
            ground=lerp(ground,float3(.17,.153,.119)+grain*.6,smoothstep(.18,.69,i.layers.z));

            float2 uv=p/_Span+.5;
            float print=tex2D(_Tracks,uv).r;
            float2 trafficUV=uv+float2(fine-.5,medium-.5)*.035/_Span;
            float laneMask=road*(1-smoothstep(.3,.81,-i.layers.w));
            float tyre=tex2D(_Traffic,trafficUV).r*laneMask;
            float traffic=tex2Dlod(_Traffic,float4(trafficUV,0,3)).r*laneMask;
            float track=max(print,tyre);
            float compact=saturate(.57*track+.58*traffic+.1*i.detail.w);
            float cover=saturate(i.detail.z-.6*print-.43*tyre-.14*traffic);
            float mask=smoothstep(.06,.93,cover+(broad-.5)*.56+(medium-.5)*.42+(fine-.5)*.38);
            mask=lerp(mask,cover,abs(cover*2-1));
            float flakes=noise(p*61+fine)-.5;
            float3 powder=float3(.594,.64,.694)+.055*(broad-.5)+.048*(medium-.5)+.053*(fine-.5)
                +.059*flakes*saturate(1-aa*16)+grit*.062;
            powder-=compact*.155+.037*i.layers.y+.028*i.layers.z;
            // Even under unbroken powder the eroded rim and sunken floor remain legible.
            float recess=smoothstep(.02,.58,damage);
            float rim=saturate(damage*24)*(1-smoothstep(.02,.19,abs(damage-.15+.1*flakes)));
            float crust=saturate(length(i.worldNormal.xz)*2.3)*smoothstep(.05,.19,i.worldPos.y);
            powder+=crust*(.18*(fine-.5)+.12*flakes+.12*(medium-.5)-.075);
            powder-=.082*recess+.089*rim+.058*apron;
            mask*=1-road*rim*smoothstep(.39,.78,fine+grain)*.34;
            o.Albedo=lerp(ground,powder,mask);
            o.Smoothness=.12+pit*.17*(1-mask)+compact*.18+mask*.04;
            o.Occlusion=1-(.26*apron+.24*pit)*(1-mask)-(.11*recess+.1*rim)*mask;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
