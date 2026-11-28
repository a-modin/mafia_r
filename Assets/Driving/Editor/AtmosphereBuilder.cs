using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
namespace Driving.Editor
{
    public static class AtmosphereBuilder
    {
        public static void Create(Light sun,TopDownCamera camera,VehicleController[] cars)
        {
            var root=new GameObject("Winter lighting and weather").transform;
            var atmosphere=root.gameObject.AddComponent<WorldAtmosphere>(); atmosphere.sun=sun; atmosphere.follow=camera;
            var moon=new GameObject("Moonlight").AddComponent<Light>(); moon.transform.SetParent(root,false);
            moon.type=LightType.Directional; moon.color=new Color(0.46f,0.62f,1); moon.shadows=LightShadows.Soft; atmosphere.moon=moon;
            RenderSettings.sun=sun;
            const string skyPath="Assets/Driving/Materials/Winter sky.mat";
            var sky=AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if(!sky) { sky=new Material(Shader.Find("Driving/Winter Sky")); AssetDatabase.CreateAsset(sky,skyPath); }
            atmosphere.sky=sky;
            var post=ApartmentBlockBuilder.Mat("Street lamp metal",new Color(0.16f,0.19f,0.21f),0.6f);
            var bulb=ApartmentBlockBuilder.Mat("Street lamp glass",new Color(0.95f,0.79f,0.53f),0.65f); bulb.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None; bulb.EnableKeyword("_EMISSION");
            var lights=new List<Light>(); var bulbs=new List<Renderer>();
            for(int avenue=0;avenue<4;avenue++) for(int i=0;i<8;i++)
            {
                float along=-140+i*40;
                var p=avenue<2?new Vector3(avenue==0?-79:79,0,along):new Vector3(along,0,avenue==2?-79:79);
                Lamp(root,p,post,bulb,lights,bulbs);
            }
            for(int i=0;i<5;i++) Lamp(root,new Vector3(11.8f,0,-55+i*27),post,bulb,lights,bulbs);
            atmosphere.streetLights=lights.ToArray(); atmosphere.streetBulbs=bulbs.ToArray();
            var windows=new List<Renderer>();
            foreach(var renderer in GameObject.Find("Khrushchevka courtyard").GetComponentsInChildren<Renderer>())
                if(renderer.sharedMaterial&&renderer.sharedMaterial.name.StartsWith("Apartment lit windows")) windows.Add(renderer);
            atmosphere.nightWindows=windows.ToArray();
            atmosphere.vehicleEffects=System.Array.Empty<VehicleEffects>();
            atmosphere.headlights=System.Array.Empty<Light>();
            atmosphere.headlightLenses=System.Array.Empty<Renderer>();
            foreach(var car in cars) atmosphere.RegisterVehicle(car);
            var probe=new GameObject("Local environment reflections").AddComponent<ReflectionProbe>(); probe.transform.SetParent(root,false);
            probe.enabled=false; // Activated only by the runtime on a real graphics device.
            probe.mode=ReflectionProbeMode.Realtime; probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces; probe.resolution=128;
            probe.size=new Vector3(400,80,400); probe.boxProjection=true; probe.blendDistance=10;
            probe.cullingMask=~((1<<8)|(1<<9)); probe.nearClipPlane=0.2f; probe.farClipPlane=180;
            atmosphere.reflections=probe;
            atmosphere.snow=Snow(root,camera.target.position);
            WinterMaterial("Surround",new Color(0.67f,0.72f,0.74f));
            WinterMaterial("District lawn",new Color(0.72f,0.77f,0.79f));
            WinterMaterial("Tree foliage",new Color(0.45f,0.55f,0.49f));
            WinterMaterial("Tree foliage light",new Color(0.7f,0.76f,0.72f));
            WinterMaterial("Bitumen roof",new Color(0.73f,0.77f,0.8f));
            var asphalt=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Asphalt.mat");
            asphalt.color=new Color(0.18f,0.22f,0.26f); asphalt.SetFloat("_Glossiness",0.48f); EditorUtility.SetDirty(asphalt);
            QualitySettings.pixelLightCount=6; QualitySettings.antiAliasing=4;
            camera.GetComponent<Camera>().clearFlags=CameraClearFlags.Skybox;
            // Orthographic cameras use Forward. Road tiles and forced pixel lights avoid light-selection popping.
            camera.GetComponent<Camera>().renderingPath=RenderingPath.Forward;
            const string finishPath="Assets/Driving/Materials/Winter camera finish.mat";
            var finish=AssetDatabase.LoadAssetAtPath<Material>(finishPath);
            if(!finish) { finish=new Material(Shader.Find("Hidden/Driving/WinterFinish")); AssetDatabase.CreateAsset(finish,finishPath); }
            camera.gameObject.AddComponent<CameraFinish>().finish=finish;
            atmosphere.ApplyLighting(); atmosphere.FollowWeather(); EditorUtility.SetDirty(sky);
        }
        static void WinterMaterial(string name,Color colour)
        {
            var mat=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/"+name+".mat");
            if(mat) { mat.color=colour; EditorUtility.SetDirty(mat); }
        }
        static void Lamp(Transform root,Vector3 p,Material metal,Material glass,List<Light> lights,List<Renderer> bulbs)
        {
            var lamp=new GameObject("Street light").transform; lamp.SetParent(root,false); lamp.localPosition=p;
            ApartmentBlockBuilder.Cube(lamp,"Pole",new Vector3(0,3.4f,0),new Vector3(0.13f,6.8f,0.13f),metal);
            ApartmentBlockBuilder.Cube(lamp,"Lamp arm",new Vector3(0.65f,6.7f,0),new Vector3(1.4f,0.1f,0.12f),metal);
            var lens=ApartmentBlockBuilder.Cube(lamp,"Warm lamp",new Vector3(1.25f,6.6f,0),new Vector3(0.7f,0.15f,0.35f),glass);
            bulbs.Add(lens.GetComponent<Renderer>());
            var light=lens.AddComponent<Light>(); light.type=LightType.Point; light.color=new Color(1f,0.64f,0.31f);
            light.range=20; light.shadows=LightShadows.None; light.renderMode=LightRenderMode.ForcePixel; lights.Add(light);
        }
        static Mesh SnowMesh()
        {
            const string path="Assets/Driving/Materials/Snow clump.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path); if(mesh) return mesh;
            var vertices=new List<Vector3>(); var triangles=new List<int>();
            var centres=new[]{Vector3.zero,new Vector3(0.25f,0.05f,0.1f),new Vector3(-0.18f,-0.08f,0.18f)};
            foreach(var centre in centres)
            {
                var points=new[]{Vector3.up*0.18f,Vector3.down*0.18f,Vector3.left*0.34f,Vector3.right*0.34f,Vector3.forward*0.34f,Vector3.back*0.34f};
                int[] faces={0,4,3,0,3,5,0,5,2,0,2,4,1,3,4,1,5,3,1,2,5,1,4,2};
                foreach(int index in faces) { triangles.Add(vertices.Count); vertices.Add(points[index]+centre); }
            }
            mesh=new Mesh{name="Three dimensional snow clump"}; mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0);
            var uv=new Vector2[vertices.Count]; for(int i=0;i<uv.Length;i++) uv[i]=new Vector2(0.5f,0.5f);
            mesh.uv=uv; mesh.RecalculateNormals(); mesh.RecalculateBounds(); AssetDatabase.CreateAsset(mesh,path); return mesh;
        }
        static ParticleSystem Snow(Transform root,Vector3 target)
        {
            var snow=new GameObject("Snowfall").AddComponent<ParticleSystem>(); snow.transform.SetParent(root,false); snow.transform.position=target+Vector3.up*22;
            snow.gameObject.layer=9; snow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=snow.main; main.loop=true; main.playOnAwake=true; main.duration=12; main.prewarm=true;
            main.startLifetime=new ParticleSystem.MinMaxCurve(8,11); main.startSpeed=new ParticleSystem.MinMaxCurve(2,3.8f);
            main.startSize=new ParticleSystem.MinMaxCurve(0.055f,0.18f); main.startColor=new Color(0.92f,0.96f,1f,0.9f);
            main.startRotation3D=true;
            main.startRotationX=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            main.startRotationY=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            main.startRotationZ=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            var spin=snow.rotationOverLifetime; spin.enabled=true; spin.separateAxes=true;
            spin.x=new ParticleSystem.MinMaxCurve(0.3f,1.2f); spin.y=new ParticleSystem.MinMaxCurve(-0.7f,0.7f); spin.z=new ParticleSystem.MinMaxCurve(-0.5f,0.5f);
            main.simulationSpace=ParticleSystemSimulationSpace.World; main.maxParticles=6500; main.gravityModifier=0.04f;
            var shape=snow.shape; shape.shapeType=ParticleSystemShapeType.Box; shape.scale=new Vector3(90,1,90);
            snow.transform.rotation=Quaternion.Euler(90,0,0);
            // Rotation makes the default forward emission point down; shape lies across XZ.
            shape.scale=new Vector3(90,90,1);
            var emission=snow.emission; emission.rateOverTime=WorldAtmosphere.DefaultSnowfallRate;
            var velocity=snow.velocityOverLifetime; velocity.enabled=true; velocity.space=ParticleSystemSimulationSpace.World;
            velocity.x=new ParticleSystem.MinMaxCurve(-0.65f); velocity.z=new ParticleSystem.MinMaxCurve(0.35f);
            var noise=snow.noise; noise.enabled=true; noise.strength=0.45f; noise.frequency=0.3f; noise.scrollSpeed=0.25f;
            var collision=snow.collision; collision.enabled=true; collision.type=ParticleSystemCollisionType.World;
            collision.mode=ParticleSystemCollisionMode.Collision3D; collision.quality=ParticleSystemCollisionQuality.Medium;
            collision.enableDynamicColliders=true; collision.collidesWith=~(1<<9);
            collision.bounce=0; collision.lifetimeLoss=1; collision.radiusScale=0.5f;
            const string path="Assets/Driving/Materials/Snowflake.asset";
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!texture)
            {
                texture=new Texture2D(32,32,TextureFormat.RGBA32,false); texture.name="Soft snowflake";
                for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                { float r=Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f))/15.5f; texture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01((1-r)*3))); }
                texture.Apply(); AssetDatabase.CreateAsset(texture,path);
            }
            const string matPath="Assets/Driving/Materials/Falling snow.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if(!material) { material=new Material(Shader.Find("Particles/Standard Unlit")); AssetDatabase.CreateAsset(material,matPath); }
            material.shader=Shader.Find("Particles/Standard Surface");
            material.SetFloat("_Metallic",0); material.SetFloat("_Glossiness",0.1f);
            material.SetColor("_Color",Color.white);
            material.DisableKeyword("_EMISSION"); material.SetColor("_EmissionColor",Color.black);
            material.mainTexture=texture; material.SetFloat("_Mode",2); material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha); material.SetInt("_ZWrite",0); material.EnableKeyword("_ALPHABLEND_ON"); material.renderQueue=3000;
            var renderer=snow.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial=material;
            renderer.renderMode=ParticleSystemRenderMode.Billboard;
            MaterialPolishTools.ConfigureSnow(snow);
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=true; EditorUtility.SetDirty(material);
            return snow;
        }
    }
}
