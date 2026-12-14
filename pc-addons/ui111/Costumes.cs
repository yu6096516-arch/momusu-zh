using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
public static class Costumes {
 static readonly Dictionary<string,string> D=new();
 static Costumes(){
 using var r=new StreamReader(typeof(Costumes).Assembly.GetManifestResourceStream("skins.tsv"));
 while(r.ReadLine() is string l){var a=l.Split('\t');D[a[0]]=a[1];}
 }
 public static void Translate(ref string __0){
 if(string.IsNullOrEmpty(__0)||__0.Length>300)return;
 if(D.TryGetValue(__0,out var exact)){__0=exact;return;}
 if(__0.Contains("【")&&__0.Contains("】"))__0=Regex.Replace(__0,@"【[^【】]+】",m=>D.TryGetValue(m.Value,out var v)?v:m.Value);
 if(!__0.Contains("コスチューム名")&&!__0.Contains("皮肤名称")&&!__0.Contains("服装名称"))return;
 __0=Regex.Replace(__0.Replace("コスチューム名","皮肤名称"),@"[^<>：:\r\n]+|<[^>]*>",m=>{
 var k=m.Value.Trim();return D.TryGetValue(k,out var v)?m.Value.Replace(k,v):m.Value;});
 }
#if CHECK
 public static void Main(){
 foreach(var s0 in new[]{"加護スキル","召喚スキル","編成中","【戦いの歌】 Lv.5/5","【規律の騎士】 Lv.5/5","【輝くアイドル】 Lv.5/5","【属式増膨の計】 Lv.5/5"}){var s1=s0;Translate(ref s1);if(s1==s0)throw new Exception(s0);Console.WriteLine(s1);}
 int n=0;
 foreach(var k in File.ReadAllLines("cases.txt")){
 string s="コスチューム名： "+k;Translate(ref s);
 if(s!="皮肤名称： "+D[k])throw new Exception(s);
 n++;
 }
 string x="コスチューム名： パジャマ服";Translate(ref x);if(x!="皮肤名称： 睡衣")throw new Exception(x);
 Console.WriteLine(n+" OK "+x);
 }
#else
 public static void Install(HarmonyLib.Harmony h,Action<string> log){
 var pre=new HarmonyLib.HarmonyMethod(typeof(Costumes).GetMethod(nameof(Translate)));
 foreach(var t in new[]{typeof(TMPro.TMP_Text),typeof(TMPro.TextMeshProUGUI),typeof(UnityEngine.UI.Text)})
 foreach(var m in t.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly)){
 var p=m.GetParameters();
 if((m.Name=="set_text"||m.Name=="SetText")&&p.Length>0&&p[0].ParameterType==typeof(string))
 try{h.Patch(m,prefix:pre);}catch(Exception e){log(e.Message);}
 }
 log("Costume lookup: "+D.Count);
 }
#endif
}

