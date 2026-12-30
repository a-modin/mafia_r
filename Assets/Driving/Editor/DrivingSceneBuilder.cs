using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Editor
{
    public static class DrivingSceneBuilder
    {
        public const string ScenePath="Assets/Driving/Scenes/DrivingPlayground.unity";
        static Material asphalt,paint,blue,glass,rubber,metal,orange,grass,concrete,cyan;
        [MenuItem("Driving/Play playground")]
        public static void Play()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            if(!File.Exists(ScenePath)) Build();
            else EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying=true;
        }
        [MenuItem("Driving/Build playground",true)]
        static bool CanBuild() => !EditorApplication.isPlayingOrWillChangePlaymode;
        [MenuItem("Driving/Build playground")]
        public static void Build()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            Directory.CreateDirectory("Assets/Driving/Scenes");
            Directory.CreateDirectory("Assets/Driving/Materials");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            MakeMaterials();
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(0.6f,0.65f,0.73f);
            RenderSettings.fog=false;
            var sun=new GameObject("Sun").AddComponent<Light>();
            sun.type=LightType.Directional; sun.intensity=1.25f; sun.shadows=LightShadows.Soft;
            sun.transform.rotation=Quaternion.Euler(48,-35,0);
            QualitySettings.shadowDistance=130; QualitySettings.shadows=ShadowQuality.All;
            Time.fixedDeltaTime=0.02f;
            var ground=Box("Ground",new Vector3(0,-0.8f,0),new Vector3(360,1,360),grass,true);
            var surface=Box("Asphalt",new Vector3(0,-0.1f,0),new Vector3(330,0.2f,330),asphalt,true);
            Box("West district asphalt",new Vector3(-257.5f,-.1f,0),new Vector3(185,.2f,410),asphalt,true);
            Box("East district asphalt",new Vector3(257.5f,-.1f,0),new Vector3(185,.2f,410),asphalt,true);
            Box("North district asphalt",new Vector3(0,-.1f,185),new Vector3(330,.2f,40),asphalt,true);
            Box("South district asphalt",new Vector3(0,-.1f,-185),new Vector3(330,.2f,40),asphalt,true);
            surface.GetComponent<Renderer>().enabled=false; // Keep one seamless physics surface.
            for(int x=0;x<11;x++) for(int z=0;z<11;z++)
                Box("Asphalt lighting tile",new Vector3(-150+x*30,-0.1f,-150+z*30),new Vector3(30,0.2f,30),asphalt).transform.SetParent(surface.transform,true);
            for(int i=-65;i<=65;i+=10)
            {
                Box("Center dash",new Vector3(0,0.015f,i),new Vector3(0.18f,0.025f,4),paint);
                Box("West edge",new Vector3(-9,0.015f,i),new Vector3(0.12f,0.025f,9.8f),paint);
                Box("East edge",new Vector3(9,0.015f,i),new Vector3(0.12f,0.025f,9.8f),paint);
            }
            for(int i=0;i<8;i++)
            {
                float z=-43+i*12;
                Box("Slalom guide",new Vector3(-32,0.014f,z),new Vector3(0.15f,0.02f,3f),cyan);
            }
            for(int i=0;i<48;i++)
            {
                float a=i*Mathf.PI*2/48;
                var p=new Vector3(36+Mathf.Cos(a)*19,0.02f,8+Mathf.Sin(a)*19);
                var mark=Box("Circle marking",p,new Vector3(0.18f,0.025f,1.8f),paint);
                mark.transform.rotation=Quaternion.Euler(0,-a*Mathf.Rad2Deg,0);
            }
            for(int x=-60;x<=60;x+=8)
            {
                Box("Parking bay",new Vector3(x,0.018f,-60),new Vector3(0.12f,0.025f,8),paint);
            }
            Box("Start line",new Vector3(4.5f,0.02f,-40),new Vector3(8.8f,0.025f,0.35f),cyan);
            Label("START / BRAKE TEST",new Vector3(4,0.04f,-46),1.6f,paint);
            Label("SLALOM",new Vector3(-32,0.04f,-52),2f,paint);
            Label("SKID CIRCLE",new Vector3(36,0.04f,-17),1.8f,paint);
            Label("DRIVE / 01",new Vector3(36,0.04f,8),2f,cyan);
            Label("CRASH TEST",new Vector3(4.5f,0.04f,49),1.4f,paint);
            ApartmentBlockBuilder.Create();
            CourtyardPlaygroundBuilder.Create();
            CourtyardTreesBuilder.Create();
            DistrictBuilder.Create();
            PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Street litter"));
            var sedanPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var mercedesPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab");
            string[] paints={"377 Мурена","107 Баклажан","215 Сафари","180 Гранат","456 Тёмно-синий","210 Примула","202 Снежно-белый"};
            int[] colours={6,1,3,-1,2,5,4,4,2,1,3,4,2,5,-1};
            var palette=System.Array.ConvertAll(paints, colour=>AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Driving/Materials/Vehicles/Colours/"+colour+".mat"));
            var cars=new System.Collections.Generic.List<VehicleController>();
            VehicleController Sedan(Vector3 position,int colour,string role)
            {
                var sedan=PlaceCar(sedanPrefab,position,"VAZ-2107 · "+paints[colour]+" · "+role);
                var paint=sedan.gameObject.AddComponent<VehiclePaint>();
                paint.palette=palette;
                paint.Apply(colour);
                foreach(var panel in sedan.GetComponentsInChildren<MeshRenderer>())
                    PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
                return sedan;
            }
            for(int i=0;i<colours.Length;i++)
            {
                var parked=colours[i]<0 ? PlaceCar(mercedesPrefab,Vector3.zero,
                    i == EntranceSpace ? "Mercedes-Benz S 600 W140 · house 14" : "Mercedes-Benz S 600 W140")
                    : Sedan(Vector3.zero,colours[i],i==0?"player":"parked");
                ParkOnLot(parked,i);
                cars.Add(parked);
            }
            var samara = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab");
            cars.Add(PlaceCar(samara, new Vector3(12.25f, .08f, -30.24f), "VAZ-2109 · Франкония · house 14"));
            var car=cars[0];
            Object.DestroyImmediate(car.GetComponent<ParkedVehicle>());
            var driver=car.gameObject.AddComponent<VehicleInput>(); driver.vehicle=car;
            var gathering = new GameObject("Гопники у девятки").AddComponent<GopnikGathering>();
            gathering.driver = driver;
            gathering.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GopnikInstaller.PrefabPath).GetComponent<BoxingOpponent>();
            gathering.car = PlaceSamaraBySecondEntrance(samara);
            cars.Add(gathering.car);
            var seeds=new TrafficDriver[4];
            for(int i=0;i<seeds.Length;i++)
            {
                var route=RingRoad.TrafficRoute(i%2==1);
                int start=i*route.Length/seeds.Length;
                var sedan=Sedan(route[start]+Vector3.up*.08f,colours[10+i],"traffic");
                Object.DestroyImmediate(sedan.GetComponent<ParkedVehicle>());
                sedan.transform.rotation=Quaternion.LookRotation(route[(start+1)%route.Length]-route[start]);
                PrefabUtility.RecordPrefabInstancePropertyModifications(sedan.transform);
                var traffic=sedan.gameObject.AddComponent<TrafficDriver>(); traffic.vehicle=sedan;
                traffic.waypoints=route; traffic.cruisingSpeed=54+(i%3)*3;
                seeds[i]=traffic;
                sedan.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(sedan.gameObject);
                cars.Add(sedan);
            }
            CreateCrashWall();
            driver.vehicles=cars.ToArray();
            driver.walker=CreateWalker(cars[EntranceSpace].transform.position);
            PlacePlayerAtMercedes(driver);
            var cube = Box("Burning parking cube", new Vector3(-72.85f, .5f, -134.4f), Vector3.one,
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Bench wood.mat"), true);
            cube.AddComponent<ParkingFire>();
            foreach(var vehicle in driver.vehicles)
            {
                var audio = vehicle.GetComponent<VehicleAudio>();
                foreach(var source in vehicle.GetComponentsInChildren<AudioSource>(true))
                {
                    VehicleAudio.SetPerspective(source, audio, vehicle == car);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(source);
                }
            }
            var camera=new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag="MainCamera"; camera.orthographic=true; camera.orthographicSize=14;
            camera.nearClipPlane=0.1f; camera.farClipPlane=250;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(0.19f,0.26f,0.29f);
            camera.allowHDR=true; camera.gameObject.AddComponent<AudioListener>();
            camera.transform.rotation=Quaternion.Euler(60,TopDownCamera.StartingOnFootYaw,0);
            camera.transform.position=driver.walker.transform.position-camera.transform.forward*32;
            var follow=camera.gameObject.AddComponent<TopDownCamera>(); follow.target=driver.walker.transform; follow.targetBody=null;
            CourtyardPlaygroundBuilder.InstallObjectEditor(camera);
            AtmosphereBuilder.Create(sun,follow,driver.vehicles);
            var population=new GameObject("Traffic population").AddComponent<TrafficPopulation>(); population.driver=driver;
            population.world=Object.FindFirstObjectByType<WorldAtmosphere>(); population.world.traffic=population;
            population.seeds=seeds; population.desiredCount=20; population.useRingTraffic=true;
            var hud=new GameObject("Driving HUD").AddComponent<DrivingHUD>(); hud.vehicle=car; hud.driver=driver;
            PlayerSettings.companyName="Driving Lab"; PlayerSettings.productName="Drive 01";
            PlayerSettings.defaultScreenWidth=1440; PlayerSettings.defaultScreenHeight=900;
            PlayerSettings.runInBackground=false;
            var serialized=new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var input=serialized.FindProperty("activeInputHandler");
            if(input!=null) { input.intValue=2; serialized.ApplyModifiedPropertiesWithoutUndo(); }
            SnowPrototypeTools.Install();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(WinterWomanInstaller.PrefabPath))
                WinterWomanInstaller.PlaceInScene();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(GopnikInstaller.PrefabPath))
                GopnikInstaller.PlaceInScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),ScenePath);
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(scene => scene.path == SceneModeSwitch.RagdollPath || scene.path == ScenePath || scene.path == SceneModeSwitch.ViewerPath ||
                scene.path == SceneModeSwitch.WorkshopPath || scene.path == SceneModeSwitch.BenchWorkshopPath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            scenes.Insert(1, new EditorBuildSettingsScene(SceneModeSwitch.RagdollPath, true));
            scenes.Insert(2, new EditorBuildSettingsScene(SceneModeSwitch.ViewerPath, true));
            scenes.Insert(3, new EditorBuildSettingsScene(SceneModeSwitch.WorkshopPath, true));
            scenes.Insert(4, new EditorBuildSettingsScene(SceneModeSwitch.BenchWorkshopPath, true));
            scenes.RemoveAll(scene => scene.path == SceneModeSwitch.CourtyardPath);
            scenes.Insert(0, new EditorBuildSettingsScene(SceneModeSwitch.CourtyardPath, true));
            scenes.RemoveAll(scene => scene.path == SceneModeSwitch.StartupPath);
            scenes.Insert(0, new EditorBuildSettingsScene(SceneModeSwitch.StartupPath, true));
            scenes.RemoveAll(scene => scene.path == SceneModeSwitch.LoadingPath);
            scenes.Insert(0, new EditorBuildSettingsScene(SceneModeSwitch.LoadingPath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("DRIVING_SCENE_READY: "+ScenePath);
        }
        const int EntranceSpace = 14;

        static VehicleController PlaceSamaraBySecondEntrance(GameObject prefab)
        {
            var car = PlaceCar(prefab, new Vector3(11.15f, .08f, -17.15f), "VAZ-2109 · Вишнёвая · подъезд 2");
            var controls = new SerializedObject(car.GetComponent<VehicleInteractions>());
            controls.FindProperty("startEngineOff").boolValue = false;
            controls.ApplyModifiedPropertiesWithoutUndo();
            return car;
        }

        static void PlacePlayerAtMercedes(VehicleInput driver)
        {
            var mercedes = driver.vehicles[EntranceSpace].transform;
            driver.startOnFoot = false;
            driver.useSceneWalkingSpawn = true;
            driver.walker.transform.SetPositionAndRotation(mercedes.TransformPoint(-1.75f, 0f, .4f),
                Quaternion.LookRotation(mercedes.right));
            PrefabUtility.RecordPrefabInstancePropertyModifications(driver.walker.transform);
            EditorUtility.SetDirty(driver);
        }

        internal static void ParkOnLot(VehicleController car,int space)
        {
            var lot=SnowRoadNetwork.PracticeLot;
            Vector3 position;
            Quaternion rotation;
            if(space == EntranceSpace)
            {
                // House 14, beside the third entrance. Keep the walkway and the pedestrian route clear.
                var house = CourtyardHouseLayout.Houses[1];
                position = house.position + Quaternion.Euler(0, house.yaw, 0) * new Vector3(1.45f, .08f, -8.6f);
                rotation = Quaternion.Euler(0, house.yaw + 90f, 0);
            }
            else if(space<5)
            {
                position=new Vector3(lot.center.x+105f+space*4.2f,.08f,lot.yMin+6f);
                rotation=Quaternion.identity;
            }
            else if(space<10)
            {
                position=new Vector3(10.5f,.08f,-48f+(space-5)*12f);
                rotation=Quaternion.identity;
            }
            else
            {
                position=new Vector3(-31.5f,.08f,-45f+(space-10)*11f);
                rotation=Quaternion.Euler(0f,180f,0f);
            }
            car.transform.SetPositionAndRotation(position,rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(car.transform);
            var snow=car.GetComponent<VehicleSnowCover>();
            snow.covered=space == EntranceSpace || space%2==0;
            PrefabUtility.RecordPrefabInstancePropertyModifications(snow);
            var controls=new SerializedObject(car.GetComponent<VehicleInteractions>());
            controls.FindProperty("startEngineOff").boolValue=true;
            controls.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Driving/Arrange parked cars")]
        public static void ArrangeParkedCars()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorSceneManager.OpenScene(ScenePath);
            var driver=Object.FindFirstObjectByType<VehicleInput>();
            if(!driver || driver.vehicles==null || driver.vehicles.Length<=EntranceSpace ||
                !driver.vehicles[EntranceSpace].GetComponent<ParkedVehicle>())
                throw new System.InvalidOperationException("The driving scene has no parked fleet.");
            for(int i=0;i<=EntranceSpace;i++) ParkOnLot(driver.vehicles[i],i);
            var population=Object.FindFirstObjectByType<TrafficPopulation>();
            if(population)
            {
                population.desiredCount=20;
                population.useRingTraffic=true;
                for(int i=0;i<population.seeds.Length;i++)
                {
                    var ai=population.seeds[i];
                    ai.waypoints=RingRoad.TrafficRoute(i%2==1);
                    var index=i*ai.waypoints.Length/population.seeds.Length;
                    ai.transform.SetPositionAndRotation(ai.waypoints[index]+Vector3.up*.08f,
                        Quaternion.LookRotation(ai.waypoints[(index+1)%ai.waypoints.Length]-ai.waypoints[index]));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(ai.transform);
                }
            }
            PlacePlayerAtMercedes(driver);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("PARKED_CARS_ARRANGED");
        }

        internal static void CreateCrashWall()
        {
            var lot=SnowRoadNetwork.PracticeLot;
            var position=new Vector3(lot.xMax-5f,1.3f,lot.yMin+12f);
            var size=new Vector3(.65f,2.6f,16f);
            var brick=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/BrickKhrushchevka/Beige silicate brick.mat");
            var wall=Box("Practice lot brick crash wall",position,size,brick,true);
            BrickKhrushchevkaBuilder.ApplyBrickUVs(wall,position,size);
        }

        static VehicleController PlaceCar(GameObject prefab,Vector3 position,string name)
        {
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name=name;
            instance.transform.position=position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            return instance.GetComponent<VehicleController>();
        }
        public static VehicleController CreateVehicle(Vector3 position,bool luxury=false,bool hatchback=false)
        {
            if(!blue) MakeMaterials();
            var root=new GameObject(hatchback?"White VAZ-2109 · FWD":luxury ? "Black W140 · parked and idling" : "Green Sedan · RWD"); root.transform.position=position;
            var body=root.AddComponent<Rigidbody>();
            body.mass=hatchback?1050:luxury?1950:1400; body.linearDamping=0.02f; body.angularDamping=0.25f;
            body.interpolation=RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            body.solverIterations=12; body.solverVelocityIterations=6;
            var collider=root.AddComponent<BoxCollider>(); collider.center=new Vector3(0,0.1f,0); collider.size=hatchback?new Vector3(1.65f,0.55f,4.0f):luxury?new Vector3(2.02f,0.6f,5.15f):new Vector3(1.78f,0.55f,4.35f);
            if(hatchback) CreateHatchbackBody(root.transform);
            else if(luxury) CreateLuxuryBody(root.transform);
            else
            {
            ChildBox(root.transform,"Body",new Vector3(0,0.08f,0),new Vector3(1.84f,0.55f,4.45f),blue);
            ChildBox(root.transform,"Cabin",new Vector3(0,0.56f,-0.25f),new Vector3(1.54f,0.52f,2.1f),glass);
            ChildBox(root.transform,"Roof",new Vector3(0,0.84f,-0.35f),new Vector3(1.55f,0.07f,1.27f),blue);
            ChildBox(root.transform,"Hood",new Vector3(0,0.37f,1.47f),new Vector3(1.75f,0.06f,1.35f),blue);
            ChildBox(root.transform,"Trunk",new Vector3(0,0.37f,-1.76f),new Vector3(1.75f,0.06f,0.7f),blue);
            ChildBox(root.transform,"Front bumper",new Vector3(0,-0.02f,2.24f),new Vector3(1.83f,0.17f,0.12f),metal);
            ChildBox(root.transform,"Rear bumper",new Vector3(0,-0.02f,-2.24f),new Vector3(1.83f,0.17f,0.12f),metal);
            for(int sign=-1;sign<=1;sign+=2)
            {
                ChildBox(root.transform,"Headlight",new Vector3(sign*0.62f,0.17f,2.242f),new Vector3(0.45f,0.15f,0.04f),paint);
                ChildBox(root.transform,"Tail light",new Vector3(sign*0.65f,0.16f,-2.242f),new Vector3(0.35f,0.15f,0.04f),orange);
                ChildBox(root.transform,"Mirror",new Vector3(sign*0.94f,0.57f,0.55f),new Vector3(0.2f,0.12f,0.25f),blue);
                ChildBox(root.transform,"Door handle",new Vector3(sign*0.93f,0.32f,-0.4f),new Vector3(0.03f,0.04f,0.22f),metal);
            }
            }
            var controller=root.AddComponent<VehicleController>(); controller.body=body;
            if(luxury)
            {
                controller.rearWheelTorque=1950f; controller.maxSpeedKph=155f;
                controller.brakeTorque=3800f; controller.handbrakeTorque=5500f;
                controller.lowSpeedSteer=29f; controller.highSpeedSteer=7f; controller.steeringResponse=2.2f;
                controller.centerOfMass=new Vector3(0,-0.28f,0.08f);
                controller.frontGrip=2.05f; controller.rearGrip=2f;
                controller.antiRoll=4900f; controller.yawDamping=0.6f;
            }
            if(hatchback)
            {
                controller.frontWheelDrive=true; controller.rearWheelTorque=850f; controller.maxSpeedKph=125f;
                controller.lowSpeedSteer=35f; controller.highSpeedSteer=10f; controller.steeringResponse=3.6f;
                controller.frontGrip=1.85f; controller.rearGrip=1.9f; controller.antiRoll=3300f;
            }
            controller.wheels=new WheelCollider[4]; var visuals=new Transform[4];
            for(int i=0;i<4;i++)
            {
                bool front=i<2; float track=hatchback?0.84f:luxury?1.01f:0.93f; float axle=hatchback?1.23f:luxury?1.58f:1.4f;
                float x=i%2==0 ? -track : track; float z=front ? axle : -axle;
                var wheelObject=new GameObject(front ? (x<0?"Wheel FL":"Wheel FR") : (x<0?"Wheel RL":"Wheel RR"));
                wheelObject.transform.SetParent(root.transform,false); wheelObject.transform.localPosition=new Vector3(x,-0.12f,z);
                var wheel=wheelObject.AddComponent<WheelCollider>(); wheel.radius=0.34f; wheel.mass=24;
                wheel.suspensionDistance=luxury?0.3f:0.24f; wheel.forceAppPointDistance=0.12f; wheel.wheelDampingRate=1.4f;
                wheel.suspensionSpring=new JointSpring{spring=luxury?39000:34000,damper=luxury?5400:4800,targetPosition=0.5f};
                wheel.forwardFriction=new WheelFrictionCurve{extremumSlip=0.35f,extremumValue=1,asymptoteSlip=0.8f,asymptoteValue=0.75f,stiffness=1.4f};
                wheel.sidewaysFriction=new WheelFrictionCurve{extremumSlip=0.22f,extremumValue=1,asymptoteSlip=0.7f,asymptoteValue=0.8f,stiffness=front?1.9f:1.75f};
                controller.wheels[i]=wheel;
                var pivot=new GameObject("Wheel visual "+i).transform; pivot.SetParent(root.transform,false); pivot.localPosition=wheelObject.transform.localPosition-new Vector3(0,0.12f,0); visuals[i]=pivot;
                var tire=Primitive("Tire",PrimitiveType.Cylinder,Vector3.zero,new Vector3(0.68f,0.13f,0.68f),rubber,false);
                tire.transform.SetParent(pivot,false); tire.transform.localRotation=Quaternion.Euler(0,0,90);
                var rim=Primitive("Rim",PrimitiveType.Cylinder,new Vector3(x<0?-0.14f:0.14f,0,0),new Vector3(0.43f,0.02f,0.43f),metal,false);
                rim.transform.SetParent(pivot,false); rim.transform.localRotation=Quaternion.Euler(0,0,90);
            }
            body.centerOfMass=controller.centerOfMass;
            controller.wheels[0].ConfigureVehicleSubsteps(5,12,15);
            var view=root.AddComponent<VehicleVisuals>(); view.wheels=controller.wheels; view.visuals=visuals;
            AddEffects(controller,hatchback?-0.22f:luxury?0.36f:0f);
            AddAudio(controller,luxury);
            root.AddComponent<VehicleDamage>().brokenLampMaterial=BrokenLampMaterial();
            root.AddComponent<TireMarks>().material=TreadMaterial();
            controller.CaptureSpawnPose(); return controller;
        }
        public static VehicleController CreateHatchback(Vector3 position) => CreateVehicle(position,false,true);
        static void CreateHatchbackBody(Transform root)
        {
            var white=Mat("VAZ 2109 White",new Color(0.91f,0.92f,0.87f),0.88f,0.32f);
            ChildBox(root,"Body",new Vector3(0,0.08f,0),new Vector3(1.68f,0.55f,4.05f),white);
            ChildBox(root,"Cabin",new Vector3(0,0.58f,-0.36f),new Vector3(1.48f,0.6f,2.25f),glass);
            ChildBox(root,"Roof",new Vector3(0,0.91f,-0.36f),new Vector3(1.5f,0.07f,1.36f),white);
            ChildBox(root,"Hood",new Vector3(0,0.38f,1.32f),new Vector3(1.6f,0.07f,1.35f),white);
            ChildBox(root,"Trunk",new Vector3(0,0.39f,-1.77f),new Vector3(1.61f,0.09f,0.48f),white);
            var hatch=Box("Sloped hatch glass",Vector3.zero,new Vector3(1.44f,0.04f,0.85f),glass);
            hatch.transform.SetParent(root,false); hatch.transform.localPosition=new Vector3(0,0.62f,-1.57f); hatch.transform.localRotation=Quaternion.Euler(-38,0,0);
            ChildBox(root,"Front bumper",new Vector3(0,-0.04f,2.04f),new Vector3(1.73f,0.19f,0.13f),rubber);
            ChildBox(root,"Rear bumper",new Vector3(0,-0.04f,-2.04f),new Vector3(1.73f,0.19f,0.13f),rubber);
            ChildBox(root,"Black grille",new Vector3(0,0.18f,2.035f),new Vector3(0.65f,0.16f,0.04f),rubber);
            ChildBox(root,"Rear number plate",new Vector3(0,0.16f,-2.033f),new Vector3(0.45f,0.11f,0.025f),paint);
            for(int sign=-1;sign<=1;sign+=2)
            {
                ChildBox(root,"Headlight",new Vector3(sign*0.6f,0.18f,2.036f),new Vector3(0.39f,0.17f,0.04f),paint);
                ChildBox(root,"Tail light",new Vector3(sign*0.62f,0.18f,-2.036f),new Vector3(0.36f,0.18f,0.04f),orange);
                ChildBox(root,"Mirror",new Vector3(sign*0.91f,0.6f,0.56f),new Vector3(0.19f,0.13f,0.25f),rubber);
                ChildBox(root,"Black side molding",new Vector3(sign*0.85f,0.12f,0),new Vector3(0.035f,0.08f,3.9f),rubber);
                ChildBox(root,"B pillar",new Vector3(sign*0.75f,0.64f,-0.3f),new Vector3(0.035f,0.54f,0.09f),rubber);
                for(int door=0;door<2;door++) ChildBox(root,"Door handle",new Vector3(sign*0.854f,0.31f,0.12f-door*0.9f),new Vector3(0.035f,0.045f,0.2f),rubber);
            }
        }
        static WalkingPlayer CreateWalker(Vector3 position)
        {
            var root=new GameObject("Player · on foot"); root.transform.position=position;
            var controller=root.AddComponent<CharacterController>(); controller.height=1.8f; controller.radius=0.29f;
            controller.center=Vector3.up*0.9f; controller.stepOffset=0.22f; controller.skinWidth=0.025f;
            controller.slopeLimit=45f; controller.enabled=false;
            var walker=root.AddComponent<WalkingPlayer>(); walker.controller=controller;
            // The courtyard needs the same humanoid contact bones as the sparring arena.
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"), root.transform);
            hero.name = "Tripo hero visual";
            hero.transform.localScale = Vector3.one * 1.8f;
            walker.walkSpeed = 1.5f;
            walker.runSpeed = 5f;
            walker.visual = hero.transform;
            walker.animator = hero.GetComponent<Animator>();
            walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
            walker.animator.applyRootMotion = false;
            hero.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(hero);
            PrefabUtility.RecordPrefabInstancePropertyModifications(hero.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(walker.animator);
            return walker;
        }
        static void CreateLuxuryBody(Transform root)
        {
            var black=Mat("W140 Obsidian Black",new Color(0.018f,0.022f,0.028f),0.92f,0.35f);
            var cladding=Mat("W140 Lower Cladding",new Color(0.055f,0.063f,0.07f),0.4f);
            var chrome=Mat("W140 Chrome",new Color(0.76f,0.79f,0.82f),0.8f,0.85f);
            ChildBox(root,"Body",new Vector3(0,0.1f,0),new Vector3(2.06f,0.6f,5.2f),black);
            ChildBox(root,"Lower cladding",new Vector3(0,-0.13f,0),new Vector3(2.08f,0.22f,5.12f),cladding);
            ChildBox(root,"Cabin",new Vector3(0,0.64f,-0.27f),new Vector3(1.78f,0.57f,2.65f),glass);
            ChildBox(root,"Roof",new Vector3(0,0.96f,-0.35f),new Vector3(1.8f,0.08f,1.65f),black);
            ChildBox(root,"Hood",new Vector3(0,0.43f,1.72f),new Vector3(1.96f,0.08f,1.68f),black);
            ChildBox(root,"Trunk",new Vector3(0,0.43f,-2.1f),new Vector3(1.98f,0.08f,0.95f),black);
            ChildBox(root,"Front bumper",new Vector3(0,-0.03f,2.63f),new Vector3(2.09f,0.22f,0.18f),cladding);
            ChildBox(root,"Rear bumper",new Vector3(0,-0.03f,-2.63f),new Vector3(2.09f,0.22f,0.18f),cladding);
            ChildBox(root,"Chrome grille surround",new Vector3(0,0.25f,2.612f),new Vector3(0.79f,0.34f,0.055f),chrome);
            ChildBox(root,"Grille inset",new Vector3(0,0.25f,2.646f),new Vector3(0.7f,0.27f,0.025f),rubber);
            for(int i=0;i<5;i++)
                ChildBox(root,"Grille horizontal slat",new Vector3(0,0.145f+i*0.052f,2.665f),new Vector3(0.7f,0.015f,0.012f),chrome);
            ChildBox(root,"Grille center strip",new Vector3(0,0.25f,2.674f),new Vector3(0.018f,0.27f,0.012f),chrome);
            ChildBox(root,"Hood ornament stem",new Vector3(0,0.53f,2.25f),new Vector3(0.025f,0.14f,0.025f),chrome);
            ChildBox(root,"Front plate",new Vector3(0,-0.04f,2.733f),new Vector3(0.54f,0.12f,0.02f),paint);
            ChildBox(root,"Rear plate",new Vector3(0,0.16f,-2.622f),new Vector3(0.54f,0.13f,0.02f),paint);
            for(int sign=-1;sign<=1;sign+=2)
            {
                ChildBox(root,"Headlight",new Vector3(sign*0.72f,0.25f,2.617f),new Vector3(0.57f,0.25f,0.055f),paint);
                ChildBox(root,"Front indicator",new Vector3(sign*0.98f,0.25f,2.62f),new Vector3(0.09f,0.23f,0.06f),orange);
                ChildBox(root,"Tail light",new Vector3(sign*0.75f,0.23f,-2.622f),new Vector3(0.49f,0.24f,0.045f),orange);
                ChildBox(root,"Mirror",new Vector3(sign*1.06f,0.64f,0.72f),new Vector3(0.25f,0.16f,0.34f),black);
                ChildBox(root,"Chrome beltline",new Vector3(sign*1.035f,0.3f,0),new Vector3(0.025f,0.035f,5.05f),chrome);
                ChildBox(root,"Window sill",new Vector3(sign*0.9f,0.47f,-0.27f),new Vector3(0.025f,0.035f,2.62f),chrome);
                ChildBox(root,"B pillar",new Vector3(sign*0.9f,0.73f,-0.26f),new Vector3(0.035f,0.5f,0.09f),black);
                for(int door=0;door<2;door++)
                    ChildBox(root,"Door handle",new Vector3(sign*1.042f,0.27f,0.35f-door*1.25f),new Vector3(0.035f,0.045f,0.25f),chrome);
                ChildBox(root,"Bumper chrome front",new Vector3(sign*0.67f,0.02f,2.728f),new Vector3(0.6f,0.035f,0.02f),chrome);
                ChildBox(root,"Bumper chrome rear",new Vector3(sign*0.67f,0.02f,-2.728f),new Vector3(0.6f,0.035f,0.02f),chrome);
            }
        }
        static void AddAudio(VehicleController car,bool luxury=false)
        {
            var audio=car.gameObject.AddComponent<VehicleAudio>(); audio.vehicle=car;
            audio.idleEngine=AudioLoop(car.transform,"Engine · idle",luxury?"LuxuryIdle":"EngineIdle");
            audio.loadedEngine=AudioLoop(car.transform,"Engine · under load",luxury?"LuxuryPull":"EnginePull");
            audio.tireSlip=AudioLoop(car.transform,"Tires · skid","RecordedTireSlip");
            audio.brakeFriction=AudioLoop(car.transform,"Brakes · friction","RecordedBrakeFriction");
        }
        static AudioSource AudioLoop(Transform parent,string name,string clip)
        {
            var o=new GameObject(name); o.transform.SetParent(parent,false);
            var source=o.AddComponent<AudioSource>();
            source.clip=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Driving/Audio/"+clip+".wav");
            source.loop=true; source.playOnAwake=true; source.volume=0;
            source.spatialBlend=0; source.dopplerLevel=0;
            return source;
        }
        static void AddEffects(VehicleController car,float rearExtension=0f)
        {
            var effects=car.gameObject.AddComponent<VehicleEffects>(); effects.vehicle=car;
            var lenses=new System.Collections.Generic.List<Renderer>();
            var lamps=new System.Collections.Generic.List<Light>();
            var tail=Mat("Brake Red",new Color(0.28f,0.012f,0.008f),0.5f);
            tail.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None; tail.EnableKeyword("_EMISSION"); tail.SetColor("_EmissionColor",new Color(0.15f,0,0));
            foreach(var renderer in car.GetComponentsInChildren<Renderer>())
                if(renderer.name=="Tail light")
                {
                    renderer.sharedMaterial=tail; lenses.Add(renderer);
                    var lamp=new GameObject("Brake glow").AddComponent<Light>();
                    lamp.transform.SetParent(car.transform,false);
                    lamp.transform.localPosition=renderer.transform.localPosition+new Vector3(0,0,-0.15f);
                    lamp.type=LightType.Point; lamp.color=new Color(1f,0.025f,0.01f); lamp.range=2.2f; lamp.intensity=0;
                    lamp.shadows=LightShadows.None; lamp.renderMode=LightRenderMode.ForcePixel; lamps.Add(lamp);
                }
            effects.brakeLenses=lenses.ToArray(); effects.brakeLights=lamps.ToArray();
            var reverseLenses=new System.Collections.Generic.List<Renderer>();
            var reverseLights=new System.Collections.Generic.List<Light>();
            var reverseGlass=Mat("Reverse lamp glass",new Color(0.48f,0.5f,0.52f),0.7f);
            reverseGlass.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None; reverseGlass.EnableKeyword("_EMISSION"); reverseGlass.SetColor("_EmissionColor",Color.black);
            foreach(var lens in lenses)
            {
                var position=lens.transform.localPosition;
                position.x-=Mathf.Sign(position.x)*lens.transform.localScale.x*0.28f;
                position.z-=0.026f;
                ChildBox(car.transform,"Reverse light",position,new Vector3(lens.transform.localScale.x*0.25f,lens.transform.localScale.y*0.85f,0.025f),reverseGlass);
                var reverseLens=car.transform.GetChild(car.transform.childCount-1).GetComponent<Renderer>(); reverseLenses.Add(reverseLens);
                var reverseLight=new GameObject("Reverse glow").AddComponent<Light>(); reverseLight.transform.SetParent(car.transform,false);
                reverseLight.transform.localPosition=position+new Vector3(0,0,-0.06f);
                reverseLight.type=LightType.Point; reverseLight.color=Color.white; reverseLight.range=4; reverseLight.intensity=0; reverseLight.renderMode=LightRenderMode.ForcePixel;
                reverseLights.Add(reverseLight);
            }
            effects.reverseLenses=reverseLenses.ToArray(); effects.reverseLights=reverseLights.ToArray();
            var pipe=Primitive("Exhaust pipe",PrimitiveType.Cylinder,new Vector3(-0.57f,-0.12f,-2.28f-rearExtension),new Vector3(0.1f,0.15f,0.1f),metal,false);
            pipe.transform.SetParent(car.transform,false); pipe.transform.localRotation=Quaternion.Euler(90,0,0);
            var emitter=new GameObject("Exhaust · subtle smoke"); emitter.transform.SetParent(car.transform,false);
            emitter.transform.localPosition=new Vector3(-0.57f,-0.12f,-2.45f-rearExtension);
            emitter.transform.localRotation=Quaternion.Euler(-12,180,0);
            var particles=emitter.AddComponent<ParticleSystem>(); particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=particles.main; main.loop=true; main.playOnAwake=true; main.duration=3;
            main.startLifetime=new ParticleSystem.MinMaxCurve(1.4f,2.1f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(0.35f,0.65f);
            main.startSize=new ParticleSystem.MinMaxCurve(0.14f,0.24f);
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            main.startColor=new Color(0.75f,0.79f,0.82f,1f); main.gravityModifier=-0.025f;
            main.simulationSpace=ParticleSystemSimulationSpace.World; main.maxParticles=80;
            var emission=particles.emission; emission.rateOverTime=5f;
            var shape=particles.shape; shape.shapeType=ParticleSystemShapeType.Cone; shape.angle=9; shape.radius=0.025f;
            var size=particles.sizeOverLifetime; size.enabled=true; size.size=new ParticleSystem.MinMaxCurve(1f,AnimationCurve.Linear(0,0.5f,1,2.8f));
            var fade=particles.colorOverLifetime; fade.enabled=true;
            var gradient=new Gradient(); gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0f,0f),new GradientAlphaKey(0.16f,0.15f),new GradientAlphaKey(0f,1f)});
            fade.color=new ParticleSystem.MinMaxGradient(gradient);
            var rendererParticles=particles.GetComponent<ParticleSystemRenderer>();
            rendererParticles.sharedMaterial=SmokeMaterial(); rendererParticles.renderMode=ParticleSystemRenderMode.Billboard;
            rendererParticles.shadowCastingMode=ShadowCastingMode.Off; rendererParticles.receiveShadows=false;
            effects.exhaust=particles;
        }
        static Material SmokeMaterial()
        {
            const string texturePath="Assets/Driving/Materials/Soft Smoke.asset";
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if(!texture)
            {
                texture=new Texture2D(64,64,TextureFormat.RGBA32,false); texture.name="Soft Smoke";
                var pixels=new Color[64*64];
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                {
                    float radius=new Vector2((x-31.5f)/31.5f,(y-31.5f)/31.5f).magnitude;
                    float alpha=Mathf.Pow(Mathf.Clamp01(1f-radius*radius),2f);
                    pixels[y*64+x]=new Color(1,1,1,alpha);
                }
                texture.SetPixels(pixels); texture.Apply(); texture.wrapMode=TextureWrapMode.Clamp;
                AssetDatabase.CreateAsset(texture,texturePath);
            }
            const string materialPath="Assets/Driving/Materials/Exhaust Smoke.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(!material) { material=new Material(Shader.Find("Driving/SoftSmoke")); AssetDatabase.CreateAsset(material,materialPath); }
            material.mainTexture=texture; EditorUtility.SetDirty(material); return material;
        }
        static Material BrokenLampMaterial()
        {
            const string path="Assets/Driving/Materials/Cracked Lamp Glass.asset";
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!texture)
            {
                texture=new Texture2D(64,64,TextureFormat.RGBA32,false); texture.name="Cracked lamp glass";
                var pixels=new Color[64*64];
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                {
                    float dx=x-27f,dy=y-30f; float a=Mathf.Atan2(dy,dx);
                    float ray=Mathf.Abs(Mathf.Sin(a*5.5f+0.1f*Mathf.Sin(dx*0.7f)));
                    bool crack=ray<0.07f||Mathf.Abs(new Vector2(dx,dy).magnitude-17f)<0.65f;
                    pixels[y*64+x]=crack?new Color(0.38f,0.4f,0.39f):new Color(0.035f,0.04f,0.045f);
                }
                texture.SetPixels(pixels); texture.Apply(); AssetDatabase.CreateAsset(texture,path);
            }
            var material=Mat("Broken lamp glass",Color.white,0.35f); material.mainTexture=texture;
            EditorUtility.SetDirty(material); return material;
        }
        static Material TreadMaterial()
        {
            const string texturePath="Assets/Driving/Materials/Tire Tread.asset";
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if(!texture)
            {
                texture=new Texture2D(64,64,TextureFormat.RGBA32,false); texture.name="Tire tread blocks";
                var pixels=new Color[64*64];
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                {
                    float edge=Mathf.SmoothStep(0,1,Mathf.Min(x,63-x)/6f);
                    bool groove=x%16<3 || (y+(x<32?x:-x)/2+64)%16<4;
                    pixels[y*64+x]=new Color(1,1,1,edge*(groove?0.28f:1f));
                }
                texture.SetPixels(pixels); texture.Apply(); texture.wrapMode=TextureWrapMode.Repeat;
                AssetDatabase.CreateAsset(texture,texturePath);
            }
            const string path="Assets/Driving/Materials/Tire Marks.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material) { material=new Material(Shader.Find("Driving/TireMarks")); AssetDatabase.CreateAsset(material,path); }
            material.mainTexture=texture; EditorUtility.SetDirty(material); return material;
        }
        static void MakeMaterials()
        {
            Directory.CreateDirectory("Assets/Driving/Materials");
            asphalt=Mat("Asphalt",new Color(0.16f,0.19f,0.22f),0.05f);
            paint=Mat("Ivory",new Color(0.89f,0.91f,0.84f),0.15f);
            blue=Mat("Forest Green",new Color(0.025f,0.16f,0.075f),0.88f,0.35f);
            glass=Mat("Smoked Glass",new Color(0.12f,0.22f,0.29f,0.38f),0.96f,0.15f);
            glass.SetFloat("_Mode",3); glass.SetInt("_SrcBlend",(int)BlendMode.One);
            glass.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha); glass.SetInt("_ZWrite",0);
            glass.DisableKeyword("_ALPHATEST_ON"); glass.DisableKeyword("_ALPHABLEND_ON"); glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            glass.SetOverrideTag("RenderType","Transparent"); glass.renderQueue=3000;
            rubber=Mat("Rubber",new Color(0.025f,0.032f,0.04f),0.05f);
            metal=Mat("Alloy",new Color(0.62f,0.68f,0.7f),0.6f,0.8f);
            orange=Mat("Safety Orange",new Color(1f,0.26f,0.055f),0.2f);
            grass=Mat("Surround",new Color(0.32f,0.39f,0.32f),0f);
            concrete=Mat("Concrete",new Color(0.48f,0.53f,0.55f),0.1f);
            cyan=Mat("Cyan",new Color(0.15f,0.8f,0.82f),0.1f);
        }
        static Material Mat(string name,Color color,float smooth,float metallic=0)
        {
            string path="Assets/Driving/Materials/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material) { material=new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(material,path); }
            material.color=color; material.SetFloat("_Glossiness",smooth); material.SetFloat("_Metallic",metallic);
            EditorUtility.SetDirty(material); return material;
        }
        static GameObject Primitive(string name,PrimitiveType shape,Vector3 position,Vector3 scale,Material material,bool collision)
        {
            var o=GameObject.CreatePrimitive(shape); o.name=name; o.transform.localPosition=position; o.transform.localScale=scale;
            o.GetComponent<Renderer>().sharedMaterial=material;
            if(!collision) Object.DestroyImmediate(o.GetComponent<Collider>());
            return o;
        }
        static GameObject Box(string name,Vector3 pos,Vector3 size,Material material,bool collision=false)
            => Primitive(name,PrimitiveType.Cube,pos,size,material,collision);
        static void ChildBox(Transform parent,string name,Vector3 pos,Vector3 size,Material material)
        { var o=Box(name,pos,size,material); o.transform.SetParent(parent,false); }
        static void Cone(Vector3 pos)
        {
            var root=new GameObject("Cone"); root.transform.position=pos;
            var collision=root.AddComponent<BoxCollider>(); collision.center=new Vector3(0,0.05f,0); collision.size=new Vector3(0.55f,0.1f,0.55f);
            var tip=root.AddComponent<CapsuleCollider>(); tip.center=new Vector3(0,0.31f,0); tip.radius=0.16f; tip.height=0.55f;
            var body=root.AddComponent<Rigidbody>(); body.mass=2.8f; body.centerOfMass=new Vector3(0,0.1f,0);
            body.linearDamping=0.15f; body.angularDamping=0.6f;
            body.interpolation=RigidbodyInterpolation.Interpolate; body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            ChildBox(root.transform,"Base",new Vector3(0,0.04f,0),new Vector3(0.55f,0.08f,0.55f),rubber);
            var shape=Primitive("Marker",PrimitiveType.Cylinder,new Vector3(0,0.3f,0),new Vector3(0.23f,0.27f,0.23f),orange,false); shape.transform.SetParent(root.transform,false);
            ChildBox(root.transform,"Reflector",new Vector3(0,0.36f,0),new Vector3(0.245f,0.08f,0.245f),paint);
        }
        static void Label(string text,Vector3 pos,float size,Material material)
        {
            var o=new GameObject(text); o.transform.position=pos; o.transform.rotation=Quaternion.Euler(90,0,0);
            var label=o.AddComponent<TextMesh>(); label.text=text; label.fontSize=64; label.characterSize=size/16f; label.anchor=TextAnchor.MiddleCenter;
            label.color=material.color;
        }
    }
    [InitializeOnLoad]
    public static class DrivingFirstOpen
    {
        public static void SetStartScene()
        {
            var path = Application.isBatchMode ? SceneModeSwitch.LastScenePath : SceneModeSwitch.LoadingPath;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }

        static DrivingFirstOpen()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                    SessionState.SetFloat(LoadingScreen.PlayStartKey, (float)EditorApplication.timeSinceStartup);
                if (state == PlayModeStateChange.EnteredEditMode && !Application.isBatchMode)
                    SetStartScene();
            };
            EditorApplication.delayCall+=()=>
            {
                if (!File.Exists(DrivingSceneBuilder.ScenePath))
                {
                    if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
                    DrivingSceneBuilder.Build();
                }
                SetStartScene();
            };
        }
    }
}
