#if UNITY_EDITOR
using System;
using System.Linq;
using Hellfire.AI;
using Hellfire.Combat;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hellfire.Editor
{
    public static partial class ExcavationMapBuilder
    {
        public static void AddDepths(ExcavationRunController run)
        {
            if (run.LiftGate != null) return;
            env = GameObject.Find("01_Imported_Environment").transform;
            ceilings = GameObject.Find("02_Ceiling").transform;
            iron = AssetDatabase.LoadAssetAtPath<Material>(Art + "Excavation_Iron.mat");
            red = AssetDatabase.LoadAssetAtPath<Material>(Art + "Infection_Ember.mat");
            green = AssetDatabase.LoadAssetAtPath<Material>(Art + "Guide_Green.mat");
            stone = ConvertMaterial(AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "Individuals/Column.prefab").GetComponentInChildren<Renderer>().sharedMaterial);
            var endWall = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                .Single(c => c.name == "Stone_Wall_Collider" && Vector3.Distance(c.transform.position, new Vector3(0,3.6f,156)) < .1f);
            Object.DestroyImmediate(endWall.gameObject);
            GameObject.Find("DESCENT LIFT").transform.position = new Vector3(0, 3.3f, 303.5f);
            GameObject.Find("Descent_Guide").transform.position = new Vector3(0, .025f, 301);
            var blue = Material("Depths_Azure", new Color(.03f,.15f,.23f), .25f, new Color(.04f,.58f,1.4f));
            Chamber(156,196,24,blue,new Color(.2f,.63f,1));
            foreach (int side in new[] {-1,1})
            {
                // Broken aqueducts form flanking lanes around the central court.
                foreach (int z in new[] {166,186})
                {
                    Wall(11 * side, z, 10, 0);
                    Cylinder("Aqueduct",new Vector3(11 * side,4.5f,z),new Vector3(.55f,5,.55f),Quaternion.Euler(90,0,0),iron);
                    Box("Azure seam", new Vector3(10.55f*side,1.6f,z), new Vector3(.08f,.1f,10),blue,false);
                }
                for (int z = 160; z < 196; z += 8)
                    Fit(Kit+"Props/Barrel.prefab",new Vector3(18*side,0,z),new Vector3(1.3f,1.6f,1.3f),0,true);
            }
            run.GalleryGate = Gate("Aqueduct gate",196,6,4);
            BentPassage(196,1,"05 / ASH CRYPT",true);
            Chamber(212,244,20,red,new Color(1,.37f,.12f));
            foreach (int side in new[] {-1,1})
            foreach (int z in new[] {218,228,238})
            {
                Fit(Kit+"Props/Chest.prefab",new Vector3(12*side,0,z),new Vector3(1.9f,1.3f,3),90,true);
                Lantern(new Vector3(12*side,1.35f,z),true);
                Box("Sarcophagus",new Vector3(5*side,.68f,z),new Vector3(2.5f,1.36f,4),stone,true);
                Box("Seal",new Vector3(5*side,1.38f,z),new Vector3(.25f,.05f,3.9f),red,false);
            }
            run.CryptGate = Gate("Crypt gate",244,6,4);
            BentPassage(244,-1,"06 / CROWN PIT",false);
            Chamber(260,292,20,green,new Color(.33f,1,.65f));
            for (int i=0;i<32;i++)
            {
                float angle = Mathf.PI * 2 * i / 32;
                var pos = new Vector3(Mathf.Sin(angle)*9,.024f,276+Mathf.Cos(angle)*9);
                Box("Crown seal",pos,new Vector3(1.46f,.024f,.15f),green,false).transform.rotation = Quaternion.Euler(0,i*11.25f,0);
            }
            run.LiftGate = Gate("Warden gate",292,6,4);
            Floors(-3,3,292,304);
            Roof(-3,3,292,304,5);
            Wall(-3,298,12,0);
            Wall(3,298,12,0);
            Wall(0,304,6,90);
            Lantern(new Vector3(0,3.6f,300),false);

            EnemyStateMachine SpawnRole(string role, float x, float z)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/Zombie_"+role+"_Showcase.prefab");
                var actor = Enemy(prefab,new Vector3(x,0,z));
                actor.name = "Depths_" + role;
                return actor;
            }
            run.Gallery = new[] {
                SpawnRole("Runner",-5,162),SpawnRole("Runner",6,165),SpawnRole("Runner",-15,174),
                SpawnRole("Runner",15,176),SpawnRole("Archer",-4,180),SpawnRole("Archer",5,185),
                SpawnRole("Brute",-2,173),SpawnRole("Brute",3,190)
            };
            run.Crypt = new[] {
                SpawnRole("Runner",-2,217),SpawnRole("Runner",8,220),SpawnRole("Runner",-8,225),
                SpawnRole("Runner",3,232),SpawnRole("Archer",13,232),SpawnRole("Archer",-13,234),
                SpawnRole("Brute",0,227),SpawnRole("Brute",0,239)
            };
            run.Guards = new[] { SpawnRole("Runner",-6,270),SpawnRole("Runner",6,270),SpawnRole("Archer",0,284) };
            run.Warden = CreateWarden(run.Boss);
            var nav = run.GetComponent<CodexZombieTestSceneNavigation>();
            nav.BuildBounds = new Bounds(new Vector3(0,0,140),new Vector3(160,40,350));
            nav.IgnoreFromBuild = nav.IgnoreFromBuild.Concat(new[]{run.GalleryGate.transform,run.CryptGate.transform,run.LiftGate.transform}).ToArray();
            EditorUtility.SetDirty(run);
            EditorUtility.SetDirty(nav);
        }

        static void Chamber(int start, int end, int halfWidth, Material trim, Color lightColor)
        {
            Floors(-halfWidth,halfWidth,start,end);
            Roof(-halfWidth,halfWidth,start,end,7.2f);
            foreach (int z in new[]{start,end})
            {
                Wall(0,z,halfWidth*2,90,6);
                Arch(new Vector3(0,2.8f,z),3);
                Box("Lintel",new Vector3(0,6,z),new Vector3(6,2.6f,.6f),stone,false);
            }
            foreach (int side in new[]{-1,1})
            {
                Wall(side*halfWidth,(start+end)/2,end-start,0);
                for(int z=start+4;z<end;z+=8)
                {
                    float x=side*(halfWidth-4);
                    Fit(Kit+"Individuals/Column.prefab",new Vector3(x,0,z),new Vector3(2.4f,7,2.4f),0,true);
                    Box("Light band",new Vector3(x,2.7f,z),new Vector3(2.25f,.13f,2.25f),trim,false);
                    var lamp=new GameObject("Vault light").AddComponent<Light>();
                    lamp.transform.SetParent(env);
                    lamp.transform.position=new Vector3(x-side*2,3,z);
                    lamp.color=lightColor;
                    lamp.range=13;
                    lamp.intensity=10;
                }
                for(int z=start+6;z<end;z+=10)
                    Lantern(new Vector3(side*3,3.7f,z),start==212);
            }
        }

        static EnemyStateMachine CreateWarden(EnemyStateMachine original)
        {
            const string kit="Assets/_Project/Art/Bestiary/Bestiary - Dungeon Monsters Kit[Standard]/";
            var source=FurnaceRig(kit+"Exports/FBX (Unity)/Puglin.fbx",Art+"AbyssWarden.fbx");
            var boss=Enemy(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/EnemyBossHellfireLord.prefab"),new Vector3(0,0,277));
            boss.name="Abyss Warden";
            boss.transform.Find("Model").gameObject.SetActive(false);
            var visual=(GameObject)PrefabUtility.InstantiatePrefab(source,boss.transform);
            visual.name="Replaceable_Boss_Visual";
            visual.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            visual.transform.localScale*=3.5f/Bounds(visual).size.y;
            visual.transform.position+=Vector3.up*(boss.transform.position.y-Bounds(visual).min.y);
            var animator=visual.GetComponent<Animator>();
            if (animator==null || !animator.isHuman || !animator.avatar.isValid) throw new InvalidOperationException("Warden avatar invalid");
            animator.runtimeAnimatorController=original.GetComponentInChildren<Animator>().runtimeAnimatorController;
            animator.applyRootMotion=false;
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            var skin=Material("AbyssWarden",Color.white,.12f);
            skin.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(kit+"Textures/T_Puglin_BaseColor_2.png"));
            skin.SetTexture("_EmissionMap",AssetDatabase.LoadAssetAtPath<Texture2D>(kit+"Textures/T_Puglin_Emissive.png"));
            skin.SetColor("_EmissionColor",new Color(.15f,1,.7f));
            skin.EnableKeyword("_EMISSION");
            foreach(var renderer in visual.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial=skin;
            foreach(var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled=false;
            boss.gameObject.AddComponent<ZombieShowcaseFeedback>().Ranged=true;
            var settings=new SerializedObject(boss);
            settings.FindProperty("_impMinionPrefab").objectReferenceValue=null;
            settings.FindProperty("_furnaceShockwave").boolValue=true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var hp=new SerializedObject(boss.GetComponent<Health>());
            hp.FindProperty("_maxHealth").floatValue=1200;
            hp.ApplyModifiedPropertiesWithoutUndo();
            return boss;
        }
    }
}
#endif
