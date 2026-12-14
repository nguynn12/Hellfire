#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace Hellfire.Editor {
 public static class ExcavationExpansionQA {
  [InitializeOnLoadMethod] static void Queue(){EditorApplication.delayCall+=()=>{
   const string request="Temp/RunExpandedQA.request";
   if(!File.Exists(request)||EditorApplication.isPlayingOrWillChangePlaymode)return;
   if(SceneManager.GetActiveScene().path!=ExcavationMapBuilder.ScenePath)return;
   File.Delete(request);File.WriteAllText("Temp/TestExcavation.request","expanded");
   Run();
  };}
  public static void Run(){
   if(SceneManager.GetActiveScene().path!=ExcavationMapBuilder.ScenePath)ExcavationMapBuilder.OpenBuilt();
   File.WriteAllText("Temp/TestExcavation.request","expanded");
   Application.runInBackground=true;
   if (!File.Exists("Temp/SkipExcavationCaptures"))
   {
    var type=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
    EditorWindow.GetWindow(type).Focus();
   }
   EditorApplication.delayCall+=()=>EditorApplication.isPlaying=true;
  }
 }
}
#endif
