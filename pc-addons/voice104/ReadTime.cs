public static class ReadTime {
 public static float Seconds(int length)=>System.Math.Clamp(2f+length/3.5f,8f,16f);
 public static bool Expired(float elapsed,int length)=>elapsed>=Seconds(length);
#if CHECK
 public static void Main(){Thin.Check();
 foreach(var n in new[]{1,18,35,48}){
 float s=Seconds(n);
 if(Expired(.46f,n)||Expired(7.99f,n)||Expired(s-.01f,n)||!Expired(s,n))throw new System.Exception();
 System.Console.WriteLine(n+" chars: "+s+" seconds");
 }
 }
#endif
}

