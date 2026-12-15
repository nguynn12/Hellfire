#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Hellfire.AI;
using UnityEngine.SceneManagement;
namespace Hellfire.Combat {
 public sealed class ExcavationMapPlaytest:MonoBehaviour {
  const string Dir="Docs/MapConcepts/ExcavationEvidence/";
  [InitializeOnLoadMethod]static void Register(){EditorApplication.playModeStateChanged+=state=>{
   if(state!=PlayModeStateChange.EnteredPlayMode||!File.Exists("Temp/TestExcavation.request")||SceneManager.GetActiveScene().name!="Hellfire_Infected_Excavation_Floor01")return;
   File.Move("Temp/TestExcavation.request","Temp/TestExcavation."+DateTime.UtcNow.Ticks+".started");new GameObject("Transient_Map_QA").AddComponent<ExcavationMapPlaytest>();
  };}
  void Record(string s){File.AppendAllText(Dir+"Playtest.txt",s+"\n");Debug.Log("[ExcavationQA] "+s);}
  IEnumerator Start(){
   yield return new WaitForSeconds(1);Directory.CreateDirectory(Dir);File.WriteAllText(Dir+"Playtest.txt","");
   var run=FindFirstObjectByType<ExcavationRunController>();run.PlayerHealth.IsInvulnerable=true;
   foreach(var ai in run.HallEnemies)ai.enabled=false;foreach(var ai in run.PumpEnemies)ai.enabled=false;run.Boss.enabled=false;
   var walls=FindObjectsByType<BoxCollider>().Where(c=>c.name=="Stone_Wall_Collider").ToArray();
   Record("Solid wall colliders and meshes match="+(walls.Length>0&&walls.All(c=>Mathf.Approximately(c.size.x,.8f)&&c.GetComponent<MeshFilter>()!=null&&Vector3.Distance(c.GetComponent<MeshFilter>().sharedMesh.bounds.size,c.size)<.001f)));
   foreach(var a in FindObjectsByType<NavMeshAgent>())Record(a.name+" on NavMesh="+a.isOnNavMesh);
   foreach(var pair in new[]{new[]{new Vector3(0,0,-20),new Vector3(0,0,0)},new[]{new Vector3(0,0,0),new Vector3(-18,0,0)},new[]{new Vector3(0,0,0),new Vector3(11.5f,3,0)},new[]{new Vector3(0,0,0),new Vector3(0,0,37)},new[]{new Vector3(0,0,37),new Vector3(0,0,52)},new[]{new Vector3(0,0,52),new Vector3(-24,0,64)},new[]{new Vector3(0,0,52),new Vector3(24,0,64)},new[]{new Vector3(0,0,52),new Vector3(16,3,64)},new[]{new Vector3(0,0,52),new Vector3(0,0,106)},new[]{new Vector3(0,0,106),new Vector3(0,0,133)},new[]{new Vector3(0,0,133),new Vector3(0,0,152)}}){
    var path=new NavMeshPath();NavMesh.SamplePosition(pair[0],out var start,1,NavMesh.AllAreas);NavMesh.SamplePosition(pair[1],out var end,1,NavMesh.AllAreas);Record("Sampled destination="+end.position);bool valid=NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path);Record("Route "+pair[0]+" -> "+pair[1]+" = "+(valid&&path.status==NavMeshPathStatus.PathComplete));
   }
   CheckBentPassage(32);
   CheckBentPassage(100);
   bool capture=!File.Exists("Temp/SkipExcavationCaptures");
   var cam=run.PlayerRoot.GetComponentInChildren<Camera>();var oldPos=cam.transform.position;var oldRot=cam.transform.rotation;
   if(run.PlayerRoot.TryGetComponent<Hellfire.Player.ExcavationPlayerView>(out var playerView)){
    var initialPosition=run.PlayerRoot.position;
    Record("Starts in first person="+!playerView.IsThirdPerson);
    Move(run.PlayerRoot,new Vector3(0,.12f,-13.5f));
    playerView.SetThirdPerson(true);
    playerView.GetShotRay(50,out var origin,out var direction);
    Record("Shoulder camera and independent shot origin="+(playerView.IsThirdPerson&&Vector3.Distance(cam.transform.position,origin)>1&&direction.sqrMagnitude>.99f));
    var soldier=run.PlayerRoot.Find("Tactical_Soldier").GetComponent<Animator>();
    var playerWeapon=run.PlayerRoot.GetComponent<WeaponController>();
    var hips=soldier.GetBoneTransform(HumanBodyBones.Hips);
    yield return new WaitForSeconds(.2f);
    float standingHeight=hips.position.y;
    int ammo=playerWeapon.CurrentAmmo;
    playerWeapon.ExecuteFire();
    float lowest=standingHeight;
    for(float until=Time.time+.3f;Time.time<until;){yield return null;lowest=Mathf.Min(lowest,hips.position.y);}
    Record("Firing uses ammo and keeps standing="+(playerWeapon.CurrentAmmo==ammo-1&&standingHeight-lowest<.07f&&soldier.GetCurrentAnimatorStateInfo(0).IsName("Rifle locomotion")));
    if(capture){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Dir+"10_ThirdPerson.png");}yield return new WaitForSeconds(.25f);
    playerView.GetShotRay(50,out origin,out direction);
    playerView.SetThirdPerson(false);
    Record("Returns to eye position="+(Vector3.Distance(cam.transform.position,origin)<.01f));
    if(capture){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Dir+"11_FirstPerson.png");}yield return new WaitForSeconds(.25f);
    Move(run.PlayerRoot,new Vector3(0,.12f,-23.2f));playerView.SetThirdPerson(true);
    playerView.GetShotRay(50,out origin,out direction);
    Record("Shoulder camera retracts at wall="+(Vector3.Distance(cam.transform.position,origin)<1));
    playerView.SetThirdPerson(false);Move(run.PlayerRoot,initialPosition);
   }
   var ceiling=GameObject.Find("02_Ceiling");
   foreach(var shot in new[]{(new Vector3(0,1.8f,-10),new Vector3(0,2.8f,8),"01_PillarHall.png"),(new Vector3(8.5f,4.5f,-5),new Vector3(-2,2.5f,5),"02_Catwalk.png"),(new Vector3(-6,2,18),new Vector3(0,1.8f,28),"03_BruteChamber.png"),(new Vector3(0,2,50),new Vector3(0,3,74),"06_PumpStation.png"),(new Vector3(16,4.6f,59),new Vector3(-6,2,67),"07_PumpCatwalk.png"),(new Vector3(-7,2,86),new Vector3(0,2,96),"08_FinalArena.png"),(new Vector3(21.5f,1.7f,58.7f),new Vector3(19.8f,1.7f,60.8f),"09_WallThickness.png")}){cam.transform.position=shot.Item1;cam.transform.LookAt(shot.Item2);yield return new WaitForSeconds(.15f);if(capture){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Dir+shot.Item3);}yield return new WaitForSeconds(.2f);}
   ceiling.SetActive(false);cam.orthographic=true;cam.orthographicSize=94;cam.farClipPlane=200;cam.transform.position=new Vector3(0,110,66);cam.transform.rotation=Quaternion.Euler(90,0,0);if(capture){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Dir+"04_Layout.png");}yield return new WaitForSeconds(.3f);cam.orthographic=false;ceiling.SetActive(true);
   cam.transform.SetPositionAndRotation(new Vector3(0,1.8f,-10),Quaternion.LookRotation(new Vector3(0,.7f,18)));
   if(capture){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Dir+"05_GameView.png");}yield return new WaitForSeconds(.3f);cam.transform.SetPositionAndRotation(oldPos,oldRot);
   Move(run.PlayerRoot,new Vector3(0,.1f,-10));
   yield return null;
   Record("Hall Brute activates with regular wave="+(run.CombatStarted&&run.HallEnemies.All(e=>e.enabled)&&run.HallEnemies.Count(e=>e is BruteAI)==1));
   var runner=run.HallEnemies.First(e=>e.name.Contains("Runner"));
   var archer=run.HallEnemies.First(e=>e.name.Contains("Archer"));
   var brute=run.HallEnemies.First(e=>e is BruteAI);
   foreach(var ai in run.HallEnemies.Where(e=>e!=brute)) Kill(ai);
   yield return null;
   Record("Hall gate waits for surviving Brute="+run.HallGate.activeSelf);
   Kill(brute);
   yield return null;
   Record("Hall clear opens gate="+(run.HallCleared&&!run.HallGate.activeSelf));
   yield return new WaitForSeconds(1.65f);
   CheckCorpse(runner);CheckCorpse(archer);CheckCorpse(brute);

   Move(run.PlayerRoot,new Vector3(0,.1f,50));
   yield return null;
   Record("Pump Brutes activate with regular wave="+(run.PumpStarted&&run.PumpEnemies.All(e=>e.enabled)&&run.PumpEnemies.Count(e=>e is BruteAI)==2));
   foreach(var ai in run.PumpEnemies) Kill(ai);
   yield return null;
   Record("Pump clear opens Furnace route="+(run.PumpCleared&&!run.PumpExitGate.activeSelf));

   Move(run.PlayerRoot,new Vector3(0,.1f,106));
   yield return null;
   var bossHealth=run.Boss.GetComponent<Health>();
   Record("Boss sleeps and is protected before entry="+(!run.BossAwakened&&!run.Boss.enabled&&bossHealth.IsInvulnerable));
   Move(run.PlayerRoot,new Vector3(0,.1f,118));
   yield return null;
   Record("Furnace activates distinct boss="+(run.BossAwakened&&run.Boss is BossStateMachine&&!bossHealth.IsInvulnerable));
   Record("Descent locked while boss lives="+run.FinalGate.activeSelf);
   bossHealth.TakeDamage(bossHealth.MaxHealth*.55f,HitboxType.Torso,0);
   yield return new WaitForSeconds(2.3f);
   Record("Boss reaches phase two="+(((BossStateMachine)run.Boss).CurrentPhase==BossPhase.Phase2));
   var bossAnimator=run.Boss.GetComponentInChildren<Animator>();
   Record("Furnace boss has humanoid animation="+(bossAnimator!=null&&bossAnimator.isHuman&&bossAnimator.runtimeAnimatorController!=null));
   Move(run.PlayerRoot,run.Boss.transform.position+new Vector3(0,.1f,-3));
   var furnace=(BossStateMachine)run.Boss;
   for(float deadline=Time.time+4;Time.time<deadline&&!furnace.IsWindingUp;)yield return null;
   Record("Phase two announces shockwave="+(furnace.IsWindingUp&&GameObject.Find("Furnace Shockwave Warning")!=null));
   yield return new WaitForSeconds(.2f);
   Record("Shockwave plays attack animation="+bossAnimator.GetCurrentAnimatorStateInfo(0).IsName("Slam"));
   var slamCenter=run.Boss.transform.position;
   Move(run.PlayerRoot,slamCenter+new Vector3(0,.1f,-8));
   float hpBeforeDodge=run.PlayerHealth.CurrentHealth.Value;
   run.PlayerHealth.IsInvulnerable=false;
   yield return new WaitForSeconds(1f);
   run.PlayerHealth.IsInvulnerable=true;
   Record("Outside shockwave ring takes no damage="+(run.PlayerHealth.CurrentHealth.Value==hpBeforeDodge));

   Move(run.PlayerRoot,slamCenter+new Vector3(0,.1f,-2.8f));
   for(float deadline=Time.time+11;Time.time<deadline&&!furnace.IsWindingUp;)yield return null;
   Record("Shockwave can repeat="+furnace.IsWindingUp);
   float hpBeforeHit=run.PlayerHealth.CurrentHealth.Value;
   run.PlayerHealth.IsInvulnerable=false;
   yield return new WaitForSeconds(1.23f);
   run.PlayerHealth.IsInvulnerable=true;
   Record("Inside shockwave ring takes one 36 HP hit="+Mathf.Approximately(hpBeforeHit-run.PlayerHealth.CurrentHealth.Value,36f));
   Kill(run.Boss);
   yield return null;
   Record("Boss death opens descent="+(run.BossDefeated&&!run.FinalGate.activeSelf));
   Move(run.PlayerRoot,new Vector3(0,.1f,152));
   yield return null;
   if (run.LiftGate != null)
   {
    Record("Old lift leads to the depths="+!run.Completed);
    Move(run.PlayerRoot,new Vector3(0,.1f,159));
    yield return null;
    foreach(var enemy in run.Gallery) Kill(enemy);
    yield return null;
    Record("Gallery cleared="+(run.GalleryCleared&&!run.GalleryGate.activeSelf));
    Move(run.PlayerRoot,new Vector3(0,.1f,214));
    yield return null;
    foreach(var enemy in run.Crypt) Kill(enemy);
    yield return null;
    Record("Crypt cleared="+(run.CryptCleared&&!run.CryptGate.activeSelf));
    Move(run.PlayerRoot,new Vector3(0,.1f,265));
    yield return null;
    var hp=run.Warden.GetComponent<Health>();
    hp.TakeDamage(hp.MaxHealth*.55f,HitboxType.Torso,0);
    yield return new WaitForSeconds(2.6f);
    Record("Warden guards engaged="+run.Guards.All(g=>g.enabled));
    Kill(run.Warden);
    yield return null;
    Record("Lift waits for guards="+run.LiftGate.activeSelf);
    foreach(var enemy in run.Guards) Kill(enemy);
    yield return null;
    Move(run.PlayerRoot,new Vector3(0,.1f,302));
    yield return null;
   }
   Record("Floor objective complete="+run.Completed);
   Record("COMPLETE");EditorApplication.isPlaying=false;
  }
  static void Kill(EnemyStateMachine enemy) => enemy.GetComponent<Health>().TakeDamage(10000,HitboxType.Torso,0);

  void CheckBentPassage(float start)
  {
   var path = new NavMeshPath();
   bool startFound = NavMesh.SamplePosition(new Vector3(0,0,start+1), out var entry, .8f, NavMesh.AllAreas);
   bool endFound = NavMesh.SamplePosition(new Vector3(0,0,start+15), out var exit, .8f, NavMesh.AllAreas);
   bool connected = startFound && endFound && NavMesh.CalculatePath(entry.position, exit.position, NavMesh.AllAreas, path)
    && path.status == NavMeshPathStatus.PathComplete;
   bool blockedView = Physics.Raycast(new Vector3(0,1.6f,start+1), Vector3.forward, out var hit, 14)
    && hit.collider.name == "Stone_Wall_Collider";
   Record("Bent passage "+start+" has walkable turns="+(connected&&path.corners.Length>=4));
   Record("Bent passage "+start+" blocks straight sightline="+blockedView);
  }

  void CheckCorpse(EnemyStateMachine enemy)
  {
   var animator=enemy.GetComponentInChildren<Animator>();
   var state=animator.GetCurrentAnimatorStateInfo(0);
   var head=animator.GetBoneTransform(HumanBodyBones.Head);
   var hips=animator.GetBoneTransform(HumanBodyBones.Hips);
   float poseSlope=head!=null&&hips!=null?Mathf.Abs((head.position-hips.position).normalized.y):1;
   float lowest=float.PositiveInfinity;
   var mesh=new Mesh();
   foreach(var renderer in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
   {
    renderer.BakeMesh(mesh);
    foreach(var vertex in mesh.vertices)lowest=Mathf.Min(lowest,renderer.transform.TransformPoint(vertex).y);
   }
   Destroy(mesh);
   float relativeFloor=lowest-enemy.transform.position.y;
   Record(enemy.name+" death pose="+state.IsName("Death")+" root upright="+(Vector3.Dot(enemy.transform.up,Vector3.up)>.99f)+" head-hips slope="+poseSlope.ToString("F2")+" mesh-floor delta="+relativeFloor.ToString("F2"));
  }
  static void Move(Transform player,Vector3 p){var cc=player.GetComponent<CharacterController>();if(cc!=null)cc.enabled=false;player.position=p;if(cc!=null)cc.enabled=true;}
 }
}
#endif
