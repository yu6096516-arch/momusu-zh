using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

public sealed class Pacer:IDisposable {
 [DllImport("kernel32.dll")]static extern IntPtr CreateWaitableTimerExW(IntPtr attr,IntPtr name,uint flags,uint access);
 [DllImport("kernel32.dll")]static extern bool SetWaitableTimer(IntPtr h,ref long due,int repeat,IntPtr cb,IntPtr arg,bool resume);
 [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr h,uint timeout);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
 IntPtr timer=CreateWaitableTimerExW(IntPtr.Zero,IntPtr.Zero,2,0x100002);
 public void Dispose(){if(timer!=IntPtr.Zero){CloseHandle(timer);timer=IntPtr.Zero;}}
 public static readonly double F=Stopwatch.Frequency;
 static readonly double period=F/60;
 double next;
 public void Reset()=>next=0;
 public long Step(){
 if(timer==IntPtr.Zero)throw new InvalidOperationException("Timer unavailable");
 long now=Stopwatch.GetTimestamp();
 double left=next-now;
 if(left>0){
 long due=-(long)(left*10000000/F);
 if(due<0&&(!SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false)||WaitForSingleObject(timer,25)!=0))
 throw new InvalidOperationException("Timer wait failed");
 now=Stopwatch.GetTimestamp();
 }
 // No burst of catch-up frames after loading or a long stall.
 next=Math.Max(next,now-F*.0006)+period;
 return now;
 }
#if CHECK
 public static void Main(){
 using var p=new Pacer();
 for(int i=0;i<2;i++){
 p.Reset();long start=p.Step(),prev=start;
 double[] ms=new double[180];
 for(int n=0;n<ms.Length;n++){
 if(i>0)System.Threading.Thread.Sleep(2+n%6);
 long stamp=p.Step();ms[n]=(stamp-prev)*1000/F;prev=stamp;
 }
 Array.Sort(ms);
 double rate=ms.Length*F/(prev-start);
 Console.WriteLine($"load={i} FPS={rate:F2} p95={ms[170]:F2}ms max={ms[179]:F2}ms");
 if(rate<58||rate>61)throw new Exception("timing");
 }
 }
#endif
}
#if !CHECK
[BepInPlugin("local.momusu.fps60","MMS 60 FPS","1.1.0")]
public sealed class Mms60:BasePlugin{
 internal static Action<string> Info;
 public override void Load(){Info=s=>Log.LogInfo(s);AddComponent<FrameMonitor>();}
}
public sealed class FrameMonitor:MonoBehaviour{
 public FrameMonitor(IntPtr ptr):base(ptr){}
 Pacer clock;
 long start,prev;
 int frames,slow,checks;
 double worst;
 bool active,failed;
 void Restore(){
 if(active){Application.targetFrameRate=60;active=false;}
 clock?.Dispose();clock=null;start=0;
 }
 public void OnDisable()=>Restore();
 public void Update(){
 try{
 if(!Application.isFocused){if(active)Restore();return;}
 if(!active||++checks>=60){
 checks=0;
 if(QualitySettings.vSyncCount!=0)QualitySettings.vSyncCount=0;
 // Secondary safety ceiling; the timer sets the actual 60 Hz cadence.
 int cap=failed?60:120;
 if(Application.targetFrameRate!=cap)Application.targetFrameRate=cap;
 active=true;
 }
 if(clock==null&&!failed)clock=new Pacer();
 long now=failed?Stopwatch.GetTimestamp():clock.Step();
 if(start==0){start=prev=now;frames=slow=0;worst=0;return;}
 double dt=(now-prev)*1000/Pacer.F;prev=now;
 frames++;if(dt>20)slow++;worst=Math.Max(dt,worst);
 if(now-start>=10*Pacer.F){
 Mms60.Info($"foreground average {frames*Pacer.F/(now-start):F2} FPS; >20ms={slow}/{frames}; max={worst:F1}ms; precise={!failed}");
 start=now;frames=slow=0;worst=0;
 }
 }catch(Exception e){
 Mms60.Info("Fallback: "+e.Message);
 if(failed)enabled=false;
 failed=true;Restore();Application.targetFrameRate=60;
 }
 }
}
#endif
