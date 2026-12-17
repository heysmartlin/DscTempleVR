using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using static DscContact15;
public static class DscRoute16Check {
 const string A="Assets/Temple/Scenes/Temple_摆放_1213.unity",H="Assets/Temple/Scenes/Temple_头显预览.unity";
 const string D="C:/3DProjects/DengShichang/人物资产_自动绕行_20261216/03 场景/";
 const string file="Assets/DscContact15/Resources/DscFurniture15.json";
 static readonly List<string> log=new List<string>();
 static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path)));}
 static void L(string x){log.Add(x);Debug.Log(x);}
 static void Check(bool x,string label){if(!x)throw new Exception(label);}
 static float Dist(Vector3 a,Vector3 b,Vector3 p){return (p-a-Vector3.Project(p-a,b-a)).magnitude;}
 
 public static void Cache(){
   var sc=SceneManager.GetActiveScene();
   Check(sc.path==A,"请先打开摆放场景");
   var bank=Bake(sc);
   Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,JsonUtility.ToJson(bank));AssetDatabase.ImportAsset(file);
 }
 static Bank Bake(Scene sc){
   var bank=new Bank();var root=sc.GetRootGameObjects().First(x=>x.name=="宗祠摆放_1213");
   foreach(Transform room in root.transform)foreach(Transform it in room){
      if(!Match(it.name))continue;
      var p=Make(it);if(p!=null)bank.items.Add(p);else L("NO_RENDERER "+it.name);
   }
   return bank;
 }
 static Actor Spawn(string code,Vector3 at){
   var go=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DscZouwei/DSC/DSC_"+code+".fbx"));
   var hip=go.GetComponentsInChildren<Transform>(true).First(t=>Actor.IsHip(t.name));
   go.transform.position+=at-hip.position;
   var a=new Actor(go.transform,hip);a.Step(new List<Piece>());return a;
 }
 static void Trips(List<Piece> selected){
   var lines=new List<string>{"试验,人物,帧,X,Z,半径,目标X,目标Z,最小间隙,人体侵入"};
   int fail=0,tests=0;
   foreach(var code in new[]{"C01","C04","C06","C10"}){
    for(int m=0;m<selected.Count+8;m++){
       var props=new List<Piece>();var actors=new List<Route16>();var goals=new List<Vector2>();
       var mid=Vector3.up;float span=3.1f;string label="";int t=m-selected.Count;
       if(t<0||t>=4){
          var p=selected[t<0?m:t==5?5:0];props.Add(p);mid=p.frame.TransformPoint(p.all.center);label=t<0?p.name:new[]{"方桌与迎面行人","屏风与行人","方桌连续位移","方桌逐帧走位"}[t-4];
          span=Vector3.Scale(p.all.size,p.frame.lossyScale).magnitude*.55f+2.1f;
       }else label=new[]{"迎面","交叉","行人静止","逐帧行走"}[t];
       void Add(Vector3 start,Vector3 end,bool stop){
          var a=Spawn(actors.Count==0?code:"C06",start);
          var r=a.route;actors.Add(r);r.commanded=!stop;r.finish=Route16.Flat(end);goals.Add(r.finish);r.speed=1.32f;
       }
       Add(mid-Vector3.forward*span,mid+Vector3.forward*span,false);
       if(t==0||t==4)Add(mid+Vector3.forward*span,mid-Vector3.forward*span,false);
       if(t==1)Add(mid-Vector3.right*span,mid+Vector3.right*span,false);
       if(t==5)Add(mid+Vector3.right*1.4f,mid+Vector3.right*1.4f,true);
       if(t==2||t==3)Add(mid,mid,true);
       if(t==3||t>=6)actors[0].commanded=false;
       float min=99,max=0,side=0,endDist=0;int f=0;
       var orig=actors[0].rig.root.position;
       for(;f<560;f++){
          if(t==3&&f<155)actors[0].rig.root.position=orig+Vector3.forward*((f+1)*.04f);
          if(t==6&&f<160)actors[0].rig.root.position+=Vector3.forward*(span/80f);
          if(t==7&&f<160)actors[0].rig.root.position=orig+Vector3.forward*((f+1)*span/80f);
          foreach(var a in actors)a.Read(1f/30);
          foreach(var a in actors)a.Advance(1f/30,props,actors);
          if(actors.Count==2)min=Mathf.Min(min,Vector2.Distance(actors[0].position,actors[1].position)-actors[0].radius-actors[1].radius);
          side=Mathf.Max(side,Mathf.Abs(actors[0].position.x-mid.x));endDist=0;
          for(int j=0;j<actors.Count;j++){
             var r=actors[j];float d=r.rig.MaxIntrusion(props);max=Mathf.Max(max,d);
             endDist=Mathf.Max(endDist,Vector2.Distance(r.position,goals[j]));
             if(f%3==0)lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2},{3:F4},{4:F4},{5:F4},{6:F4},{7:F4},{8:F4},{9:F4}",label.Replace(",","，"),code+"_"+j,f,r.position.x,r.position.y,r.radius,goals[j].x,goals[j].y,min,d));
          }
          if(endDist<.04f)break;
       }
       foreach(var r in actors)UnityEngine.Object.DestroyImmediate(r.rig.root.gameObject);
       bool ok=endDist<.05f&&min>=-.001f&&max<.0005f&&side>.08f;
       L((ok?"OK16 ":"FAIL16 ")+code+" "+label+" frames="+f+" side="+side+" end="+endDist+" min="+min+" penetration="+max);
       if(!ok)fail++;tests++;
    }
   }
   File.WriteAllLines(D+"轨迹.csv",lines,new System.Text.UTF8Encoding(true));L("SUMMARY16 "+tests+" failed "+fail);
 }
 public static void Run(){
   Directory.CreateDirectory(D);int code=1;
   try {
     var ha=Hash(A);var hh=Hash(H);
     var scene=EditorSceneManager.OpenScene(A,OpenSceneMode.Single);
     var bank=Bake(scene);Check(bank.items.Count>10,"furniture");
     L("BAKED "+bank.items.Count+" shapes "+bank.items.Sum(p=>p.boxes.Count));
     Cache();File.Copy(file,D+"DscFurniture15.json",true);
     var rows=new List<string>{"物件,碰撞盒数,世界中心X,世界中心Y,世界中心Z,宽,高,深"};
     int probes=0;
     foreach(var p in bank.items){
        var x=p.frame.TransformPoint(p.all.center);var v=Vector3.Scale(p.all.size,p.frame.lossyScale);
        rows.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2:F4},{3:F4},{4:F4},{5:F4},{6:F4},{7:F4}",p.name.Replace(",","，"),p.boxes.Count,x.x,x.y,x.z,v.x,v.y,v.z));
        var k=p.frame.TransformPoint(p.boxes[0].center);
        if(Actor.Against(k,.06f,p).sqrMagnitude>0)probes++;
     }
     File.WriteAllLines(D+"实际家具.csv",rows,new System.Text.UTF8Encoding(true));L("SOLIDS "+probes);
     var selected=new List<Piece>();
     foreach(var pick in new[]{"方桌","鼓凳","扶手椅","书柜","罗汉床","折叠屏风"}){
       var p=bank.items.FirstOrDefault(x=>x.name.Split('（')[0].Contains(pick)&&x.frame.gameObject.activeInHierarchy&&Vector3.Scale(x.all.size,x.frame.lossyScale).magnitude<4);
       if(p!=null)selected.Add(p);
     }
     Check(selected.Distinct().Count()==6,"six props");var tests=new List<string>{"模型,物件,初始侵入毫米,修正后侵入毫米,站位移动毫米,响应次数"};
     foreach(string name in new[]{"C01","C04","C06","C10"}){
       var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DscZouwei/DSC/DSC_"+name+".fbx");
       var go=UnityEngine.Object.Instantiate(prefab);var rig=go.GetComponentsInChildren<Transform>(true).First(t=>Actor.IsHip(t.name));
       var actor=new Actor(go.transform,rig);Check(actor.Valid,"rig "+name);
       var h=actor.hand[0];var u=actor.arm[0];var e=actor.elbow[0];var ar=u.localRotation;var el=e.localRotation;
       var aim=Vector3.Lerp(actor.hip.position,actor.chest.position,.5f);
       for(int n=0;n<18;n++)foreach(var pivot in new[]{e,u})pivot.rotation=Quaternion.FromToRotation(h.position-pivot.position,aim-pivot.position)*pivot.rotation;
       var d=Dist(actor.hip.position,actor.chest.position,h.position);
       actor.Step(new List<Piece>());var after=Dist(actor.hip.position,actor.chest.position,h.position);
       L("SELF "+name+" hand-axis mm "+(d*1000).ToString("F1")+" -> "+(after*1000).ToString("F1")+" hits "+actor.selfHits+" size "+actor.size);
       Check(after>d+.01f&&actor.selfHits>0,"self "+name);
       u.localRotation=ar;e.localRotation=el;
       foreach(var p in selected){
          var box=p.boxes[0];var t=p.frame;var surface=t.TransformPoint(box.center+Vector3.right*box.extents.x);
          var start=surface+t.right*(actor.size*.129f-.045f);
          go.transform.position+=start-rig.position;actor.init=false;
          float pre=actor.MaxIntrusion(new List<Piece>{p});var from=go.transform.position;
          actor.Step(new List<Piece>{p});float end=actor.MaxIntrusion(new List<Piece>{p});
          tests.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2:F2},{3:F2},{4:F2},{5}",name,p.name.Replace(",","，"),pre*1000,end*1000,Vector3.Distance(from,go.transform.position)*1000,actor.worldHits));
          L("MOVE "+name+" "+p.name+" "+pre+" -> "+end); Check(end<.0005f,"residual "+name+" "+p.name);
       }
     // Continuous traversal aimed through a real screen, then return to the initial pose.
       var screen=selected.First(s=>s.name.Contains("屏风"));
       Vector3 axis=screen.frame.forward;
       var group=new List<Piece>{screen};
       var rigStart=screen.frame.TransformPoint(screen.all.center)-axis*.85f;
       go.transform.position+=rigStart-rig.position;actor.init=false;actor.Step(group);
       var desired=go.transform.position;
       float gap=0;int blocked=0;
       for(int step=1;step<=40;step++){
          go.transform.position=desired+axis*(step*.04f);actor.Step(group);
          if(actor.worldHits>0)blocked++;
          gap=Mathf.Max(gap,actor.MaxIntrusion(group));
       }
       var progress=Vector3.Dot(rig.position-rigStart,axis);
       L("WALK "+name+" progress="+progress+" requested=1.6 blocked="+blocked+" maxResidual="+gap);
       Check(blocked>0&&progress<1.50f,"screen sweep "+name);
       UnityEngine.Object.DestroyImmediate(go);
     }
     File.WriteAllLines(D+"进场测试.csv",tests,new System.Text.UTF8Encoding(true));
     Trips(selected);var mgr=new GameObject("test").AddComponent<DscContact15>();mgr.Scan();
     L("MAIN furniture "+mgr.FCount+" actors "+mgr.ACount);
     mgr.Report(0);
     // Add a known actor in the preview in memory only.
     var preview=EditorSceneManager.OpenScene(H,OpenSceneMode.Single);
     var pm=new GameObject("preview test").AddComponent<DscContact15>();pm.LoadData();pm.Scan();
     L("PREVIEW furniture "+pm.FCount+" actors "+pm.ACount);
     var guest=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DscZouwei/DSC/DSC_C01.fbx"));pm.Scan();L("SPAWN "+pm.ACount);Check(pm.ACount>0,"spawn");pm.Report(1);
     Check(pm.FCount>10,"preview");Check(ha==Hash(A)&&hh==Hash(H),"scene changed");
     L("PASS16 scene files unchanged");code=0;
   }catch(Exception ex){L(ex.ToString());}
   finally{File.WriteAllLines(D+"Unity核验.txt",log);EditorApplication.Exit(code);}
 }
}
