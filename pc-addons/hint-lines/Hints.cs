using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Linq;
public static class HintMap {
 static readonly Dictionary<string,string> dict=new(StringComparer.Ordinal);
 static readonly Regex split=new(@"(<[^>\r\n]+>|\r\n?|\n)");
 public static int Load(){
 using var r=new StreamReader(typeof(HintMap).Assembly.GetManifestResourceStream("hints.tsv"));
 while(r.ReadLine() is string line){var parts=line.Split('\t');dict[parts[0]]=parts[1];}
 return dict.Count;
 }
 public static string Translate(string src){
 if(string.IsNullOrEmpty(src)||src.Length>64000)return src;
 if(dict.TryGetValue(src,out var exact))return exact;
 if(src.IndexOfAny(new[]{'<','\n','\r'})<0)return src;
 var a=split.Split(src);bool changed=false;
 for(int i=0;i<a.Length;i+=2){
 var k=a[i].Trim();if(k.Length<2||!dict.TryGetValue(k,out var v))continue;
 a[i]=a[i].Replace(k,v);changed=true;
 }
 return changed?string.Concat(a):src;
 }
}
#if CHECK
class Test {
 static void Main(){
 Console.WriteLine(HintMap.Load());
 var p=File.ReadAllText("pages.txt").Split('\f');
 int misses=0;
 foreach(var x in p){
 var y=HintMap.Translate(x);
 if(y==x)misses++;
 if(x.Contains("チョコ雨注意報")||x.Contains("媚薬の影響を受けた")){
 if(Regex.IsMatch(y,@"[ぁ-んァ-ヺ]")||!Regex.Matches(x,@"<[^>]+>|\{.*?\}").Select(m=>m.Value).SequenceEqual(Regex.Matches(y,@"<[^>]+>|\{.*?\}").Select(m=>m.Value)))throw new Exception(y);
 Console.WriteLine(y.Substring(0,Math.Min(190,y.Length)));
 }}
 if(HintMap.Translate("焚火")!="篝火"||HintMap.Translate("普通文本")!="普通文本")throw new Exception();
 Console.WriteLine($"pages={p.Length} unchanged={misses}");
 }
}
#else
[BepInEx.BepInPlugin("local.momusu.hints","Battle Hint Lines","1.0.0")]
public sealed class Hints:BepInEx.Unity.IL2CPP.BasePlugin{
 static Action<string> info;static int hits;
 public override void Load(){
 info=s=>Log.LogInfo(s);
 var h=new HarmonyLib.Harmony("local.momusu.hints");
 var pre=new HarmonyLib.HarmonyMethod(typeof(Hints).GetMethod(nameof(Before))){priority=HarmonyLib.Priority.First};
 int n=HintMap.Load(), hooks=0;
 foreach(var t in new[]{typeof(TMPro.TMP_Text),typeof(TMPro.TextMeshProUGUI),typeof(UnityEngine.UI.Text)})
 foreach(var m in t.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly)){
 if(m.Name!="set_text"&&m.Name!="SetText")continue;
 var p=m.GetParameters();if(p.Length<1||p[0].ParameterType!=typeof(string)||p.Skip(1).Any(z=>z.ParameterType!=typeof(bool)))continue;
 try{h.Patch(m,prefix:pre);hooks++;}catch(Exception e){Log.LogWarning(e.Message);}
 }
 info($"lines={n} hooks={hooks}");
 }
 public static void Before(ref string __0){
 var s=HintMap.Translate(__0);if(s==__0)return;
 __0=s;if(++hits<=8)info("Translated hint: "+s.Substring(0,Math.Min(90,s.Length)));
 }
}
#endif
