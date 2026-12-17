using UnityEngine;
using UnityEngine.Events;
namespace Dsc.Stage {
public class WeddingOpera17 : MonoBehaviour{
 public GameObject[] scenes;
 public GameObject decor;
 public AudioSource voice;
 public AudioClip[] songs=new AudioClip[4];
 public UnityEvent<int> onSelection=new UnityEvent<int>();
 public int Current{get;private set;}
 public void Wedding()=>Select(0);
 public void Tree()=>Select(1);
 public void Loom()=>Select(2);
 public void Reunion()=>Select(3);
 public void Select(int id){
 if(id<0||id>3||scenes==null||scenes.Length!=4)return;
 if(voice)voice.Stop();
 for(int i=0;i<4;i++)scenes[i].SetActive(i==id);
 Current=id;
 if(voice&&songs!=null&&id<songs.Length&&songs[id]&&id>0&&isActiveAndEnabled){voice.clip=songs[id];voice.Play();}
 onSelection.Invoke(id);}
 void OnDisable(){if(Current!=0)Wedding();}
 [ContextMenu("空场")]void Zero()=>Wedding();
 [ContextMenu("甲 槐荫为媒")]void One()=>Tree();
 [ContextMenu("乙 七姐织锦")]void Two()=>Loom();
 [ContextMenu("丙 天姬送子")]void Three()=>Reunion();
}}
