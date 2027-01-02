using UnityEditor;
using UnityEngine;
using System.IO;
using System.Reflection;
using UnityEngine.SceneManagement;
[InitializeOnLoad]
static class RingoHoverCheck {
 const string path="Assets/Prefabs/Ringo.prefab";
 static string log=Path.Combine(Path.GetTempPath(),"RingoHover012.log");
 static void Log(object o){File.AppendAllText(log,o+"\n");}
 static RingoHoverCheck(){EditorApplication.delayCall+=Check;}
 static void Check(){
 if(!File.Exists("Assets/Editor/RingoHoverCheck.cs") || File.Exists(log))return;
 if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating || EditorApplication.isCompiling){EditorApplication.delayCall+=Check;return;}
 try{
 Log("init "+SceneManager.GetActiveScene().name);
 var clip=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/RingoEngine.wav");
 var ringo=AssetDatabase.LoadAssetAtPath<GameObject>(path);
 var src=ringo.GetComponent<CarController>().carEngineSound;
 Log("Ringo source "+src.clip+" new "+clip.samples);
 if(!AssetDatabase.GetAssetPath(src.clip).EndsWith("/Sounds/CarEngine.wav"))return;
 src.clip=clip;
 EditorUtility.SetDirty(src);
 PrefabUtility.SavePrefabAsset(ringo,out bool ok);
 Log("saved "+ok+" loop "+src.loop);
 var r=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/JetpackRanger.prefab");
 var scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
 var rand=Random.state;
 try{
 var go=(GameObject)PrefabUtility.InstantiatePrefab(r,scene);
 var pack=go.GetComponent<HordeJetpackAttack>();
 var t=pack.GetType();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
 var reset=t.GetMethod("ResetForSpawn",flags);
 var hover=t.GetField("hover",flags);
 var clearance=t.GetField("hoverClearance",flags);
 float min=100,max=0;int n=0;
 for(int k=0;k<2000;k++){
 reset.Invoke(pack,null);
 if(!(bool)hover.GetValue(pack))continue;
 float h=(float)clearance.GetValue(pack);
 min=Mathf.Min(h,min);max=Mathf.Max(h,max);n++;
 }
 Log("hover "+n+" range "+min+" to "+max);
 }finally{Random.state=rand; UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);}
 Log("done");
 }catch(System.Exception e){Log(e);}
 }
}
