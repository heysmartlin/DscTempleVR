using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Text.RegularExpressions;

// Runtime only. No source transform, animation clip or renderer is edited in the asset.
[DefaultExecutionOrder(31000)]
public sealed class DscContact15 : MonoBehaviour {
 [Serializable] public class Piece {
   public string name;
   public List<Bounds> boxes=new List<Bounds>();
   [NonSerialized] public Transform frame;
   [NonSerialized] public Bounds all;
   public void Bind(Transform t){frame=t; all=boxes[0];foreach(var b in boxes)all.Encapsulate(b);}
 }
 [Serializable] public class Bank {public List<Piece> items=new List<Piece>();}
 public static readonly Regex Item=new Regex(@"^WD\d+_\d+_");
 public static bool Match(string n){
    string k=Item.Replace(n,"").Split('（','(')[0];
    return Regex.IsMatch(k,@"桌|床|凳|榻|案几|茶几|花几|条案|畫案|画案|供案|椅|柜|屏风|书架|博古架|格架|货架|木箱|箱笼|长几|梳妆台|坐墩|条几|方几|沙发|[Cc]hair|[Tt]able|[Ss]tool|[Bb]ench|[Cc]abinet|[Cc]ouch|[Ss]ofa|[Ww]ardrobe|[Ss]helf|[Dd]esk|[Bb]ed\b")&&!Regex.IsMatch(k,"桌布|桌旗|床单|椅垫|靠垫|桌垫|床罩|床帘");
 }
 public static Piece Make(Transform t){
    var p=new Piece{name=t.name};
    foreach(var f in t.GetComponentsInChildren<MeshFilter>(true)){
      var m=f.sharedMesh;if(!m||!f.GetComponent<Renderer>())continue;
      Matrix4x4 tr=t.worldToLocalMatrix*f.transform.localToWorldMatrix;
      Bounds b=m.bounds;var bb=new Bounds(tr.MultiplyPoint3x4(b.center),Vector3.zero);
      for(int i=0;i<8;i++)bb.Encapsulate(tr.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
      if(bb.size.sqrMagnitude>1e-10f)p.boxes.Add(bb);
    }
    if(p.boxes.Count==0)return null;p.Bind(t);
    // Preserve leg space under full-height single-mesh tables and the seat in front of a backrest.
    var big=p.all;var dim=Vector3.Scale(big.size,t.lossyScale);string n=Item.Replace(t.name,"").Split('（','(')[0];
    if(p.boxes.Count<=3 && Mathf.Abs(dim.y)>.32f && Mathf.Abs(t.up.y)>.98f){
      var c=big.center;var s=big.size;
      if(Regex.IsMatch(n,"桌|条案|画案|茶几|[Tt]able|[Dd]esk")&&!n.Contains("柜")&&!n.Contains("+")){
        p.boxes.Clear();p.boxes.Add(new Bounds(c+Vector3.up*s.y*.41f,new Vector3(s.x,.18f*s.y,s.z)));
        for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)p.boxes.Add(new Bounds(c+Vector3.Scale(s,new Vector3(x*.40f,-.08f,z*.40f)),Vector3.Scale(s,new Vector3(.14f,.84f,.14f))));
      } else if(Regex.IsMatch(n,"椅|[Cc]hair")&&dim.y>.65f){
        p.boxes.Clear();float a=Mathf.Clamp(.45f/dim.y,.31f,.72f);
        p.boxes.Add(new Bounds(c-Vector3.up*s.y*(1-a)*.5f,new Vector3(s.x,s.y*a,s.z)));
        p.boxes.Add(new Bounds(c+Vector3.Scale(s,new Vector3(0,a*.5f,-.435f)),new Vector3(s.x,s.y*(1-a),s.z*.13f)));
      }
    }
    p.Bind(t);return p;
 }
 static DscContact15 live;
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
 static void Boot(){
   if(live)return;
   var go=new GameObject("DSC15 · 人物常驻碰撞");DontDestroyOnLoad(go);live=go.AddComponent<DscContact15>();
 }
 readonly Dictionary<string,Piece> cache=new Dictionary<string,Piece>();
 readonly Dictionary<Transform,Piece> pieces=new Dictionary<Transform,Piece>();
 readonly Dictionary<Transform,Actor> actors=new Dictionary<Transform,Actor>();
 readonly List<Piece> near=new List<Piece>();
 float refresh;
 public int FCount=>pieces.Count;public int ACount=>actors.Count;
 public void LoadData(){
   var f=Resources.Load<TextAsset>("DscFurniture15");
   if(f)foreach(var p in JsonUtility.FromJson<Bank>(f.text).items)cache[p.name]=p;
 }
 void Awake(){LoadData();
   SceneManager.sceneLoaded+=Loaded;SceneManager.sceneUnloaded+=Unloaded;Scan();
 }
 void OnDestroy(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneUnloaded-=Unloaded;if(live==this)live=null;}
 void Loaded(Scene s,LoadSceneMode m){Scan();}
 void Unloaded(Scene s){Prune();}
 void Prune(){
    foreach(var t in new List<Transform>(pieces.Keys))if(!t)pieces.Remove(t);
    foreach(var t in new List<Transform>(actors.Keys))if(!t)actors.Remove(t);
 }
 public void RegisterFurniture(Transform t){
   if(!t||pieces.ContainsKey(t))return;
   Piece p; if(cache.TryGetValue(t.name,out var old)&&Item.IsMatch(t.name)&&t.gameObject.scene.name.Contains("头显预览")){
      p=new Piece{name=t.name,boxes=old.boxes};p.Bind(t);
   }else p=Make(t);
   if(p!=null)pieces.Add(t,p);
 }
 public void Scan(){
    Prune();
    foreach(var s in UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>(true)){
       var b=s.rootBone;if(!s.sharedMesh||!s.gameObject.scene.IsValid())continue;
       Transform p=null;
       for(var t=b;t;t=t.parent)if(Actor.IsHip(t.name)){p=t;break;}
       if(!p)foreach(var t in s.bones)if(t&&Actor.IsHip(t.name)){p=t;break;}
       if(!p||actors.ContainsKey(p))continue;
       var root=p;while(root.parent && !s.transform.IsChildOf(root)&&s.transform!=root)root=root.parent;
       if(!s.transform.IsChildOf(root)&&s.transform!=root)continue;
       if(root==p&&p.parent&&Actor.N(p.parent.name)=="rig")root=p.parent;
       if(root.name=="Temple"||root.name=="宗祠摆放_1213"||root.GetComponentInChildren<Camera>(true))continue;
       var a=new Actor(root,p);if(a.Valid)actors[p]=a;
    }
    for(int k=0;k<SceneManager.sceneCount;k++)foreach(var root in SceneManager.GetSceneAt(k).GetRootGameObjects()){
       if(root.name=="宗祠摆放_1213"){
          foreach(Transform room in root.transform)foreach(Transform t in room)if(!pieces.ContainsKey(t)&&Match(t.name))RegisterFurniture(t);
       }else if(!pieces.ContainsKey(root.transform)&&Match(root.name)&&!root.GetComponentInChildren<SkinnedMeshRenderer>(true))RegisterFurniture(root.transform);
    }
    refresh=Time.unscaledTime+.45f;
 }
 public void Report(int id){
   foreach(var a in actors.Values){
      near.Clear();
      foreach(var p in pieces.Values)if(p.frame&&p.frame.gameObject.activeInHierarchy&&a.Near(p))near.Add(p);
      var h=a.root.position;float pre=a.MaxIntrusion(near);
      for(int i=0;i<5;i++)a.Step(near);
      Debug.Log("LIVE15 "+id+" "+a.root.name+" near="+near.Count+" pre="+pre+" post="+a.MaxIntrusion(near)+" shift="+(a.root.position-h).ToString("F4"));
   }
 }
 readonly List<Route16> crowd=new List<Route16>();
 public static bool WalkTo(Transform target,Vector3 destination,float metresPerSecond=1.2f){
    if(!live||!target)return false;live.Scan();
    foreach(var a in live.actors.Values)if(a.root==target||a.root.IsChildOf(target)||target.IsChildOf(a.root)){
       var r=a.route;r.finish=Route16.Flat(destination);r.speed=Mathf.Clamp(metresPerSecond,.1f,3.8f);r.commanded=true;r.cooldown=0;return true;
    }
    return false;
 }
 void LateUpdate(){
    if(Time.unscaledTime>=refresh)Scan();
    if(Time.deltaTime<=0)return;
    float dt=Mathf.Clamp(Time.deltaTime,.001f,.08f);
    crowd.Clear();
    foreach(var pair in actors){
       Actor a=pair.Value;if(!pair.Key||!a.root||!a.root.gameObject.activeInHierarchy){a.init=false;continue;}
       a.route.Read(dt);crowd.Add(a.route);
    }
    foreach(var r in crowd){
       var a=r.rig;near.Clear();
       foreach(var p in pieces.Values)if(p.frame&&p.frame.gameObject.activeInHierarchy&&!p.frame.IsChildOf(a.root)&&a.Near(p))near.Add(p);
       r.Advance(dt,near,crowd);
    }
 }

// Ground-plane visibility planner. Geometry is conservative, narrow-phase remains in Step.
public sealed class Route16 {
 public Vector2 position, intent, velocity, oldCommand, way, finish;
 public float radius, height, y, speed, cooldown;
 public bool active, commanded, tracking, moving;
 public Actor rig;
 public static Vector2 Flat(Vector3 p)=>new Vector2(p.x,p.z);
 static Vector3 V(Vector2 p)=>new Vector3(p.x,0,p.y);
 public struct Zone {
   public Vector2 c,d;
   public Zone(Vector2 p,Vector2 h){c=p;d=h;}
   public bool Has(Vector2 p)=>Mathf.Abs(p.x-c.x)<d.x&&Mathf.Abs(p.y-c.y)<d.y;
   static bool Slab(float v,float delta,float h,ref float lo,ref float hi){
     if(Mathf.Abs(delta)<.00001f)return Mathf.Abs(v)<=h;
     float a=(-h-v)/delta,b=(h-v)/delta;
     lo=Mathf.Max(lo,Mathf.Min(a,b));hi=Mathf.Min(hi,Mathf.Max(a,b));return lo<=hi;
   }
   public bool Hits(Vector2 a,Vector2 b){
     var s=a-c;var r=b-a;float l=0,h=1;
     if(!Slab(s.x,r.x,d.x,ref l,ref h)||!Slab(s.y,r.y,d.y,ref l,ref h))return false;
     if(!Has(a))return true;
     return Mathf.Max(Mathf.Abs(b.x-c.x)-d.x,Mathf.Abs(b.y-c.y)-d.y) <= Mathf.Max(Mathf.Abs(s.x)-d.x,Mathf.Abs(s.y)-d.y)+.00001f;
   }
 }
 readonly List<Zone> zones=new List<Zone>();
 readonly List<Vector2> points=new List<Vector2>();
 readonly float[] cost=new float[170];readonly int[] first=new int[170];readonly bool[] used=new bool[170];
 public Route16(Actor a){rig=a;}
 public void Read(float dt){
    var a=rig;var p=Flat(a.hip.position);Vector2 requested=Flat(a.root.position);
    var delta=a.init?requested-Flat(a.previous):Vector2.zero;
    position=p-delta;y=a.hip.position.y;height=1.7f*a.size;
    radius=.318f*a.size+.048f;
    for(int i=0;i<2;i++){
      radius=Mathf.Max(radius,(Flat(a.hand[i].position)-p).magnitude+.065f*a.size);
      radius=Mathf.Max(radius,(Flat(a.elbow[i].position)-p).magnitude+.079f*a.size);
    }
    if(!a.init){intent=position;oldCommand=requested;velocity=Vector2.zero;tracking=false;}
    if(!commanded){
      bool relative=delta.sqrMagnitude<=(requested-oldCommand).sqrMagnitude*1.15f+.00001f;
      var step=relative?delta:requested-oldCommand;
      if(delta.sqrMagnitude<1e-9f)step=Vector2.zero;
      if(step.magnitude>.00005f){
        speed=Mathf.Clamp(step.magnitude/dt,.12f,3.8f);
        if(!tracking||!relative)intent=p;else intent+=delta;
        tracking=true;
      }
      oldCommand=requested;
    }
    if(commanded)intent=finish;
    moving=(tracking||commanded)&&Vector2.Distance(position,intent)>.012f;
    if(!moving){tracking=false;commanded=false;intent=position;}
    a.root.position-=V(delta);
 }
 bool Clear(Vector2 a,Vector2 b){foreach(var z in zones)if(z.Hits(a,b))return false;return true;}
 Vector2 Plan(Vector2 goal){
    if(Clear(position,goal))return goal;
    points.Clear();points.Add(position);points.Add(goal);
    foreach(var z in zones){
      if(points.Count>=166)break;
      for(int i=0;i<4;i++){
        var p=z.c+Vector2.Scale(z.d+Vector2.one*.065f,new Vector2((i&1)==0?1:-1,(i&2)==0?1:-1));
        bool ok=true;foreach(var w in zones)if(w.Has(p)){ok=false;break;}
        if(ok&&(position-p).sqrMagnitude>.0016f)points.Add(p);
      }
    }
    int n=points.Count;
    for(int i=0;i<n;i++){used[i]=false;cost[i]=float.PositiveInfinity;first[i]=0;}
    cost[0]=0;var f=(goal-position).normalized;var right=new Vector2(f.y,-f.x);
    for(int pass=0;pass<n;pass++){
       int j=-1;float low=float.PositiveInfinity;
       for(int i=0;i<n;i++)if(!used[i]&&cost[i]<low){low=cost[i];j=i;}
       if(j<0)break;if(j==1)return points[first[1]];
       used[j]=true;
       for(int i=1;i<n;i++)if(!used[i]){
          float c=low+Vector2.Distance(points[j],points[i]);
          if(j==0&&Vector2.Dot(points[i]-position,right)<-.02f&&Vector2.Distance(points[i],position)>.38f)c+=.22f;
          if(c<cost[i]&&Clear(points[j],points[i])){cost[i]=c;first[i]=j==0?i:first[j];}
       }
    }
    int best=0;float score=Vector2.Distance(position,goal);
    for(int i=2;i<n;i++)if(used[i]){float s=Vector2.Distance(points[i],goal)+.16f*cost[i];if(s<score){score=s;best=i;}}
    return points[first[best]];
 }
 public void Advance(float dt,List<Piece> items,List<Route16> crowd){
    var a=rig;zones.Clear();
    foreach(var p in items){
       var t=p.frame;var m=t.localToWorldMatrix;var ex=p.all.extents;
       var w=m.MultiplyPoint3x4(p.all.center);
       var e=new Vector3(Mathf.Abs(m.m00)*ex.x+Mathf.Abs(m.m01)*ex.y+Mathf.Abs(m.m02)*ex.z,Mathf.Abs(m.m10)*ex.x+Mathf.Abs(m.m11)*ex.y+Mathf.Abs(m.m12)*ex.z,Mathf.Abs(m.m20)*ex.x+Mathf.Abs(m.m21)*ex.y+Mathf.Abs(m.m22)*ex.z);
       if(Mathf.Abs(w.y-y)<e.y+height*.54f)zones.Add(new Zone(Flat(w),Flat(e)+Vector2.one*(radius+.036f)));
    }
    Vector2 separate=Vector2.zero;
    foreach(var o in crowd)if(o!=this&&Mathf.Abs(y-o.y)<(height+o.height)*.41f){
       var diff=position-o.position;float gap=radius+o.radius+.045f;
       if(diff.magnitude>gap+4f)continue;
       if(diff.magnitude<gap){
          var normal=diff.sqrMagnitude<1e-8f?(a.root.GetInstanceID()<o.rig.root.GetInstanceID()?Vector2.left:Vector2.right):diff.normalized;
          separate+=normal*(gap-diff.magnitude+.003f);
       }
       var lead=Vector2.ClampMagnitude(o.velocity*.24f,.29f);
       zones.Add(new Zone(o.position+lead*.5f,Vector2.one*gap+new Vector2(Mathf.Abs(lead.x),Mathf.Abs(lead.y))*.5f));
    }
    var next=position;
    if(moving){
       var goal=intent;
       var f=(goal-position).normalized;
       if(!commanded&&Vector2.Distance(position,goal)<3.5f){
         var ahead=position+f*3.5f;
         foreach(var z in zones)if(z.Has(goal)&&!z.Has(position)){goal=ahead;break;}
       }
       cooldown-=dt;
       if(cooldown<=0||Vector2.Distance(position,way)<.04f||!Clear(position,way)){
          way=Plan(goal);cooldown=.12f;
       }
       next=Vector2.MoveTowards(position,way,dt*speed);
    }
    if(separate.sqrMagnitude>.000001f)next=position+separate;
    foreach(var o in crowd)if(o!=this&&Mathf.Abs(y-o.y)<(height+o.height)*.41f){
       var line=next-position;float t=Mathf.Clamp01(Vector2.Dot(o.position-position,line)/Mathf.Max(line.sqrMagnitude,.000001f));
       float bound=radius+o.radius+.008f;
       if((position+line*t-o.position).magnitude<bound&&Vector2.Distance(next,o.position)<bound&&Vector2.Distance(next,o.position)<=Vector2.Distance(position,o.position))next=position;
    }
    a.root.position+=V(next-position);a.Step(items);
    var actual=Flat(a.hip.position);velocity=(actual-position)/dt;position=actual;
 }
}
 public sealed class Actor {
  public Route16 route;
  public readonly Transform root,hip,head,chest;
  public readonly Transform[] arm=new Transform[2],elbow=new Transform[2],hand=new Transform[2],knee=new Transform[2],foot=new Transform[2],leg=new Transform[2];
  public bool Valid=>chest&&head&&hand[0]&&hand[1]&&arm[0]&&arm[1]&&elbow[0]&&elbow[1];
  public static string N(string s){int i=s.LastIndexOf(':');return (i<0?s:s.Substring(i+1)).ToLowerInvariant();}
  public static bool IsHip(string n){string a=N(n);return a=="pelvis"||a=="hips";}
  public float size=1;
  public int selfHits,worldHits;
  public Vector3 previous;public bool init;
  public Actor(Transform t,Transform p){
    root=t;hip=p;route=new Route16(this);var dict=new Dictionary<string,Transform>();
    foreach(var v in p.GetComponentsInChildren<Transform>(true))dict[N(v.name)]=v;
    Transform Find(params string[] names){foreach(var n in names)if(dict.TryGetValue(n,out var v))return v;return null;}
    chest=Find("spine_03","spine2","chest","spine_02","spine1","spine");head=Find("head");
    for(int i=0;i<2;i++){
       var s=i==0?"_l":"_r";var f=i==0?"left":"right";
       arm[i]=Find("upperarm"+s,f+"arm",f+"upperarm");elbow[i]=Find("lowerarm"+s,f+"forearm",f+"lowerarm");hand[i]=Find("hand"+s,f+"hand");
       leg[i]=Find("thigh"+s,f+"upleg",f+"upperleg");knee[i]=Find("calf"+s,f+"leg",f+"lowerleg");foot[i]=Find("foot"+s,f+"foot");
    }
    if(Valid)size=Mathf.Clamp(Vector3.Distance(arm[0].position,elbow[0].position)/.285f,.5f,1.48f);
  }
  public bool Near(Piece p){
    var v=p.frame.TransformPoint(p.all.center);
    float span=Vector3.Scale(p.frame.lossyScale,p.all.extents).magnitude+4.3f*size;
    return (v-hip.position).sqrMagnitude<=span*span || (init&&Distance(v,previous,root.position).sqrMagnitude<=span*span);
  }
  static Vector3 Distance(Vector3 x,Vector3 a,Vector3 b){
    var d=b-a;return x-a-d*Mathf.Clamp01(Vector3.Dot(x-a,d)/Mathf.Max(1e-8f,d.sqrMagnitude));
  }
  public static Vector3 Against(Vector3 x,float r,Piece p){
    var t=p.frame;var pos=t.InverseTransformPoint(x);var scale=t.lossyScale;
    scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
    if(Mathf.Min(scale.x,scale.y,scale.z)<1e-6f)return Vector3.zero;
    if(Vector3.Scale(pos-p.all.ClosestPoint(pos),scale).sqrMagnitude>=r*r)return Vector3.zero;
    Vector3 best=Vector3.zero;
    foreach(var b in p.boxes){
       var y=Vector3.Scale(pos-b.center,scale);var e=Vector3.Scale(b.extents,scale);
       Vector3 d=Vector3.Scale(pos-b.ClosestPoint(pos),scale);float h=d.magnitude;
       if(h>=r)continue;
       if(h<1e-6f){
          var m=e-new Vector3(Mathf.Abs(y.x),Mathf.Abs(y.y),Mathf.Abs(y.z));
          int a=m.x<m.z?0:2;if(m.y<m[a])a=1;d=Vector3.zero;d[a]=(r+m[a]+.0005f)*Mathf.Sign(y[a]);
       }else d*=((r-h+.0005f)/h);
       if(d.sqrMagnitude>best.sqrMagnitude)best=d;
    }
    return t.TransformVector(new Vector3(best.x/scale.x,best.y/scale.y,best.z/scale.z));
  }
  static void Max(ref Vector3 cur,Vector3 n){if(n.sqrMagnitude>cur.sqrMagnitude)cur=n;}
  Vector3 Push(Vector3 x,float r,List<Piece> all){
    Vector3 d=Vector3.zero;foreach(var p in all)Max(ref d,Against(x,r*size,p));return d;
  }
  Vector3 Separate(Vector3 d,float gap,Vector3 fallback){
    var m=d.magnitude;return m>=gap*size?Vector3.zero:(gap*size-m+.0004f)*(m<1e-5f?fallback.normalized:d/m);
  }
  static void Turn(Transform pivot,Vector3 point,Vector3 push){
    Vector3 v=point-pivot.position;
    if(v.sqrMagnitude<1e-8f)return;
    var aim=v+push;
    if(Vector3.Cross(v,aim).sqrMagnitude<1e-12f)aim+=Vector3.up*.001f;
    var q=Quaternion.FromToRotation(v,aim);
    pivot.rotation=Quaternion.RotateTowards(Quaternion.identity,q,15)*pivot.rotation;
  }
  void Arms(List<Piece> scene){
    var right=(arm[1].position-arm[0].position).normalized;
    for(int pass=0;pass<12;pass++){
       bool changed=false;
       for(int i=0;i<2;i++){
          Vector3 side=i==0?-right:right;
          for(int j=0;j<=4;j++){
             var x=Vector3.Lerp(elbow[i].position,hand[i].position,j*.25f);
             var d=Separate(Distance(x,hip.position,chest.position),.156f,side);
             Max(ref d,Separate(x-head.position,.143f,side));
             Max(ref d,Separate(Distance(x,elbow[1-i].position,hand[1-i].position),.073f,side));
             for(int k=0;k<2;k++)if(knee[k]&&leg[k])Max(ref d,Separate(Distance(x,leg[k].position,knee[k].position),.11f,side));
             if(d.sqrMagnitude>1e-8f)selfHits++;
             var f=Push(x,j==4?.041f:.055f,scene);
             if(f.sqrMagnitude>1e-8f)worldHits++;
             Max(ref d,f);if(d.sqrMagnitude<1e-8f)continue;
             changed=true;Turn(j>=3&&pass%2==0?elbow[i]:arm[i],x,d);
          }
       }
       if(!changed)break;
    }
    for(int i=0;i<2;i++)if(knee[i]&&knee[1-i]&&leg[i]&&foot[i]&&foot[1-i]){
       var x=knee[i].position;var d=Separate(x-knee[1-i].position,.111f,i==0?-right:right);
       if(d.sqrMagnitude>1e-8f){Turn(leg[i],x,d);selfHits++;}
       x=foot[i].position;d=Separate(x-foot[1-i].position,.092f,i==0?-right:right);
       if(d.sqrMagnitude>1e-8f){Turn(knee[i],x,d);selfHits++;}
    }
  }
  public float MaxIntrusion(List<Piece> all){return Solid(all).magnitude;}
  Vector3 Solid(List<Piece> all){
    Vector3 best=Vector3.zero;
    for(int k=0;k<=5;k++)Max(ref best,Push(Vector3.Lerp(hip.position,chest.position,k*.2f),k==0?.129f:.145f,all));
    Max(ref best,Push(head.position,.115f,all));
    for(int i=0;i<2;i++){
       Max(ref best,Push(arm[i].position,.069f,all));
       Max(ref best,Push(Vector3.Lerp(arm[i].position,elbow[i].position,.5f),.061f,all));
       if(leg[i]&&knee[i]&&foot[i])for(int j=0;j<=5;j++){
          Max(ref best,Push(Vector3.Lerp(leg[i].position,knee[i].position,j*.2f),.074f,all));
          Max(ref best,Push(Vector3.Lerp(knee[i].position,foot[i].position,j*.2f),.057f,all));
       }
    }
    return best;
  }
  // A spawn may be wedged between two rails. Search for the nearest free standing position.
  void FreeSpawn(List<Piece> all,Vector3 center){
    Vector3 best=root.position;
    float err=Solid(all).sqrMagnitude;
    if(err<=1e-7f)return;
    for(int k=1;k<=24;k++){
       for(int j=0;j<12;j++){
         float a=j*Mathf.PI/6f;
         var ray=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
         root.position=center+ray*(.035f*size*k);
         float d=Solid(all).sqrMagnitude;
         if(d<err){best=root.position;err=d;}
         if(d<=1e-7f){
           float lo=(k-1)*.035f*size,hi=k*.035f*size;
           for(int i=0;i<6;i++){float m=(lo+hi)*.5f;root.position=center+ray*m;if(Solid(all).sqrMagnitude<=1e-9f)hi=m;else lo=m;}
           root.position=center+ray*hi;return;
         }
       }
    }
    root.position=best;
  }
  public void Step(List<Piece> all){
    selfHits=worldHits=0;
    Vector3 target=root.position,start=init?previous:target;
    var span=target-start;
    if(all.Count!=0){
       int steps=Mathf.Clamp(Mathf.CeilToInt(span.magnitude/(.045f*size)),1,100);
       root.position=start;
       for(int k=0;k<steps;k++){
          var safe=root.position;
          root.position+=span/steps;
          for(int iter=0;iter<10;iter++){
             var d=Solid(all);
             if(d.sqrMagnitude<1e-9f)break;
             worldHits++;root.position+=d;
             if(iter==9&&Solid(all).sqrMagnitude>1e-7f&&init){root.position=safe;break;}
          }
       }
    }
    if(!init&&all.Count>0)FreeSpawn(all,target);
    Arms(all);if(all.Count>0&&Solid(all).sqrMagnitude>1e-7f)FreeSpawn(all,root.position);previous=root.position;init=true;
  }
 }
}

