#if !CHECK
using System;
using System.IO;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Il2CppInterop.Runtime;
[BepInPlugin("local.momusu.voicebox","Gallery VoiceBox","1.0.4")]
public sealed class VoiceBox:BasePlugin{
 internal static Dictionary<int,string> lines=new();
 internal static Action<string> note;
 static StoryPageStateDetail page;
 static GameObject panel;
 static TMPro.TextMeshProUGUI label;
 static float start;
 static int chars; static bool checkedMesh,watchTab;
 public override void Load(){
 note=s=>Log.LogInfo(s);
 using var sr=new StreamReader(typeof(VoiceBox).Assembly.GetManifestResourceStream("lines.tsv"));
 while(sr.ReadLine() is string s){var p=s.Split('\t');var k=p[0].Split(':');lines.Add(int.Parse(k[0])*100+int.Parse(k[1]),p[1]);}
 AddComponent<VoiceTick>();
 var h=new Harmony("local.momusu.voicebox");
 foreach(var n in new[]{"OnSelectSkin","OnShiftButton","OnTabSelect","PlayVoice"}){
 var m=AccessTools.Method(typeof(StoryPageStateDetail),n);
 if(m!=null)h.Patch(m,postfix:new HarmonyMethod(typeof(VoiceBox),n=="PlayVoice"?nameof(Show):nameof(Hide)));
 }
 note("Ready: "+lines.Count);
 }
 static RectTransform Rect(string name,Transform parent,float x,float y,float w,float h){
 var g=new GameObject(name,Il2CppType.Of<RectTransform>());
 var r=g.GetComponent<RectTransform>();r.SetParent(parent,false);
 r.anchorMin=new Vector2(x,y);r.anchorMax=new Vector2(x+w,y+h);r.offsetMin=r.offsetMax=Vector2.zero;return r;
 }
 static void Box(RectTransform r,Color c){var i=r.gameObject.AddComponent<Image>();i.color=c;i.raycastTarget=false;}
 static RawImage thin; static Texture2D tex;
 static bool Paint(string s){
 try{
 var pixels=Thin.Render(s);
 if(thin==null||thin.transform.parent!=panel.transform){
 thin=Rect("ThinCaption",panel.transform,.036f,.145f,.928f,.454f).gameObject.AddComponent<RawImage>();thin.raycastTarget=false;}
 if(tex==null)tex=new Texture2D(Thin.W,Thin.H,TextureFormat.RGBA32,false);
 tex.LoadRawTextureData(pixels);tex.Apply(false,false);thin.texture=tex;thin.enabled=true;
 note("Font: "+Thin.Face);return true;
 }catch(Exception ex){if(thin!=null)thin.enabled=false;note(ex.ToString());return false;}
 }
 static Material own;
 static void Lighten(){
 try{
 if(label==null||label.fontSharedMaterial==null)return;
 if(own==null)own=new Material(label.fontSharedMaterial);
 if(own.HasProperty("_OutlineWidth"))own.SetFloat("_OutlineWidth",0f);
 if(own.HasProperty("_FaceDilate"))own.SetFloat("_FaceDilate",-.14f);
 if(own.HasProperty("_OutlineSoftness"))own.SetFloat("_OutlineSoftness",0f);
 if(own.HasProperty("_WeightNormal"))own.SetFloat("_WeightNormal",0f);
 own.DisableKeyword("UNDERLAY_ON");own.DisableKeyword("GLOW_ON");
 label.fontSharedMaterial=own;label.fontStyle=TMPro.FontStyles.Normal;
 }catch(Exception ex){note(ex.Message);}
 }
 static void Create(Transform root,TMPro.TMP_FontAsset font){
 var frame=Rect("GalleryCaption",root,.072f,.267f,.346f,.269f);panel=frame.gameObject;

 try{
 using var input=typeof(VoiceBox).Assembly.GetManifestResourceStream("Dialogue.png");
 using var buffer=new MemoryStream();input.CopyTo(buffer);
 var art=new Texture2D(2,2,TextureFormat.RGBA32,false);
 if(!ImageConversion.LoadImage(art,buffer.ToArray(),true))throw new Exception("dialog texture");
 var bg=frame.gameObject.AddComponent<RawImage>();bg.raycastTarget=false;bg.texture=art;
 note("Home dialogue "+art.width+"x"+art.height);
 }catch(Exception ex){note(ex.Message);Box(Rect("Paper",frame,0,0,1,.74f),new Color(1,.963f,.884f,.94f));}
 label=Rect("Line",frame,.036f,.145f,.928f,.454f).gameObject.AddComponent<TMPro.TextMeshProUGUI>();
 label.raycastTarget=false;label.font=font;
 label.richText=false;label.color=new Color(.26f,.22f,.21f,1);label.fontStyle=TMPro.FontStyles.Normal;
 label.alignment=TMPro.TextAlignmentOptions.MidlineLeft;label.enableAutoSizing=true;label.fontSizeMin=14;label.fontSizeMax=27; label.characterSpacing=2f; label.lineSpacing=5f;
 }
 public static void Hide(){page=null;if(panel!=null)panel.SetActive(false);}
 public static void Show(StoryPageStateDetail __instance,eVoiceType __0){
 try{
 Hide();var p=__instance;var u=p.m_data.PlayerData;int id=u.OverrideVoiceResourceId;
 if(id<=0){id=u.ResourceId;try{var sk=p.m_data.Skins[p.m_index];if(sk.IsSkin&&sk.ResourceId>0)id=sk.ResourceId;}catch{}}
 int type=(int)__0;if(type<1||type>29)return;
 if(!lines.TryGetValue(id*100+type,out var line)&&!lines.TryGetValue(u.ResourceId*100+type,out line)&&!lines.TryGetValue(u.OriginResourceId*100+type,out line)){note("Missing "+id+":"+type);return;}
 var root=p.m_voiceTabObject.GetComponentInParent<Canvas>().rootCanvas.transform;
 if(panel==null||label==null||panel.transform.parent!=root){if(panel!=null)UnityEngine.Object.Destroy(panel);var sample=p.m_profileText!=null?p.m_profileText:p.m_profileNameText; if(sample==null||sample.font==null)sample=p.m_voiceTabObject.GetComponentInChildren<TMPro.TextMeshProUGUI>(true); Create(root,sample.font);}
 panel.transform.SetAsLastSibling();panel.SetActive(true);label.enabled=!Paint(line);label.maxVisibleCharacters=9999;label.maxVisibleLines=100;label.text=line;Lighten();label.SetAllDirty();checkedMesh=!label.enabled;watchTab=p.m_voiceTabObject.activeInHierarchy;
 page=p;start=Time.unscaledTime;chars=line.Length;note("Caption "+id+":"+type);
 }catch(Exception e){Hide();note(e.ToString());}
 }
 internal static void Tick(){
 if(ReferenceEquals(page,null))return;
 try{

 if(panel==null||page==null||ReadTime.Expired(Time.unscaledTime-start,chars)){Hide();return;}
 if(watchTab && !page.m_voiceTabObject.activeInHierarchy){Hide();return;}
 if(!checkedMesh && Time.unscaledTime-start>.25f){
 checkedMesh=true;Lighten();
 try{var count=label.textInfo.characterCount;
 if(count==0){label.ForceMeshUpdate();count=label.textInfo.characterCount;}
 note("Rendered characters="+count+" expected="+chars+" font="+label.font.name);
 }catch(Exception ex){note("Mesh check: "+ex.Message);}
 }
 }catch(Exception e){note(e.ToString());Hide();}
 }
}
public sealed class VoiceTick:MonoBehaviour{
 public VoiceTick(IntPtr p):base(p){}
 public void Update()=>VoiceBox.Tick();
}

#endif




