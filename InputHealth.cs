using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Gestures {
 // Avoid Process.ProcessName/MainModule on the global mouse callback: on .NET
 // Framework these can enumerate processes. Query only the foreground PID.
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
 [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr h,int flags,StringBuilder dst,ref int length);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
 static IntPtr identityWindow;static int identityPid;static long identityAt;static string identityPath="",identityName="";
 static string BrowserProcessPath(IntPtr hwnd){
  if(hwnd==IntPtr.Zero)return "";int pid;GetWindowThreadProcessId(hwnd,out pid);if(pid<=0)return "";
  long now=Stopwatch.GetTimestamp();
  if(identityWindow==hwnd&&identityPid==pid&&now-identityAt<Stopwatch.Frequency*3)return identityPath;
  string path="";IntPtr h=OpenProcess(0x1000,false,pid);
  if(h!=IntPtr.Zero)try{var b=new StringBuilder(1024);int n=b.Capacity;if(QueryFullProcessImageName(h,0,b,ref n))path=b.ToString();}finally{CloseHandle(h);}
  identityWindow=hwnd;identityPid=pid;identityAt=now;identityPath=path;identityName=string.IsNullOrEmpty(path)?"":Path.GetFileNameWithoutExtension(path).ToLowerInvariant();return path;
 }
 static string BrowserProcessName(IntPtr hwnd){return string.IsNullOrEmpty(BrowserProcessPath(hwnd))?"":identityName;}
 // One accessibility probe only after pointer settles, then bounded retries.
 // Time is passed in milliseconds so the behavior can be tested without UI.
 sealed class ProbeGate {
  IntPtr w;Point point;long epoch,changedAt,lastAttempt;bool initialized,attempted;int attempts;
  public void Reset(){initialized=false;attempted=false;attempts=0;}
  public bool ShouldProbe(IntPtr window,Point pos,long e,long now,bool hasSelection){
   if(!initialized||w!=window||e!=epoch||Math.Abs(point.X-pos.X)>6||Math.Abs(point.Y-pos.Y)>6){
    initialized=true;w=window;point=pos;epoch=e;changedAt=now;attempted=false;attempts=0;return false;
   }
   if(now-changedAt<70)return false;
   if(!hasSelection&&attempts>=2)return false;
   if(attempted&&now-lastAttempt<(hasSelection?900:1800))return false;
   attempted=true;lastAttempt=now;attempts++;return true;
  }
 }
 [StructLayout(LayoutKind.Sequential)]struct LastInputInfo {public uint cbSize,dwTime;}
 [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInputInfo input);
 static long ProbeEpoch(long epoch){var i=new LastInputInfo{cbSize=(uint)Marshal.SizeOf(typeof(LastInputInfo))};return GetLastInputInfo(ref i)?epoch^((long)i.dwTime<<32):epoch;}
 static readonly ProbeGate selectionGate=new ProbeGate();
 static long MonotonicMs(){return (long)(Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency));}
 static bool remoteInput;
 static bool AcceptMouseInput(int flags,IntPtr extra,bool allowRemote,bool fixture){
  if((flags&1)==0)return true;
  if(extra==ReplayMarker)return false;
  return fixture||(allowRemote&&(flags&2)==0);
 }
 static long hookEvents,ignoredInjected,rightAttempts,rightAccepted,hookRecoveries;
 static System.Windows.Forms.Timer hookHealthTimer;
 static bool AnyMouseDown(){return (GetAsyncKeyState(1)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0||(GetAsyncKeyState(4)&0x8000)!=0||(GetAsyncKeyState(5)&0x8000)!=0||(GetAsyncKeyState(6)&0x8000)!=0;}
 // Windows can silently remove a timed-out hook; detect pointer motion across
 // two samples without callbacks and reinstall only after all buttons are up.
 sealed class HealthGate {
  bool initialized;Point last;long lastSequence,lastActivity,lastRecovery;int missed;
  public bool Observe(Point pos,long seq,long now,bool down){
   if(!initialized){initialized=true;last=pos;lastSequence=seq;lastActivity=now;lastRecovery=now;return false;}
   if(seq!=lastSequence){missed=0;lastActivity=now;}
   else if(pos!=last)missed++;
   last=pos;lastSequence=seq;
   if(down||missed<2||now-lastActivity<1500||now-lastRecovery<8000)return false;
   missed=0;lastRecovery=now;lastActivity=now;return true;
  }
 }
 static void StartHookHealth(){
  var gate=new HealthGate();hookHealthTimer=new System.Windows.Forms.Timer{Interval=1000};
  hookHealthTimer.Tick+=delegate{
   if(pause.Checked||fixtureMode)return;
   try{
    if(gate.Observe(Cursor.Position,Interlocked.Read(ref hookEvents),MonotonicMs(),AnyMouseDown())){
     active=false;rightMenu=IntPtr.Zero;lastNativeRightClickBrowser=IntPtr.Zero;rightMenuPossible=false;menuProbeQueued=false;CancelLeft();trail.End();
     var next=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
     if(next!=IntPtr.Zero){var old=hook;hook=next;if(old!=IntPtr.Zero)UnhookWindowsHookEx(old);Interlocked.Increment(ref hookRecoveries);}
    }
   }catch{}
  };hookHealthTimer.Start();
 }
 static void ShowHookHealth(){
  Tip("监听事件 "+Interlocked.Read(ref hookEvents)+"；右键 "+Interlocked.Read(ref rightAccepted)+"/"+Interlocked.Read(ref rightAttempts)+"；注入忽略 "+Interlocked.Read(ref ignoredInjected)+"；自动恢复 "+Interlocked.Read(ref hookRecoveries));
 }
 static int InputHealthTest(){
  if(!AcceptMouseInput(0,IntPtr.Zero,false,false)||AcceptMouseInput(1,ReplayMarker,true,true)||AcceptMouseInput(1,IntPtr.Zero,false,false)||!AcceptMouseInput(1,IntPtr.Zero,true,false)||AcceptMouseInput(3,IntPtr.Zero,true,false))return 181;
  var g=new ProbeGate();var w=(IntPtr)1;Point p=new Point(5,5);
  if(g.ShouldProbe(w,p,1,0,false)||g.ShouldProbe(w,p,1,50,false)||!g.ShouldProbe(w,p,1,80,false)||g.ShouldProbe(w,p,1,1000,false)||!g.ShouldProbe(w,p,1,1900,false))return 182;
  if(g.ShouldProbe(w,new Point(20,20),1,1910,false)||!g.ShouldProbe(w,new Point(20,20),1,2000,false))return 183;
  int probes=0;g.Reset();for(int i=0;i<=10000;i+=80)if(g.ShouldProbe(w,p,1,i,false))probes++;if(probes!=2)return 184;
  var h=new HealthGate();if(h.Observe(p,100,0,false)||h.Observe(new Point(6,5),101,1000,false)||h.Observe(new Point(7,5),101,2000,false)||h.Observe(new Point(8,5),101,3000,true)||!h.Observe(new Point(9,5),101,9000,false)||h.Observe(new Point(10,5),101,10000,false))return 185;
  using(var process=Process.GetCurrentProcess()){IntPtr handle=OpenProcess(0x1000,false,process.Id);if(handle==IntPtr.Zero)return 186;try{var b=new StringBuilder(1024);int n=b.Capacity;if(!QueryFullProcessImageName(handle,0,b,ref n)||!Path.GetFileName(b.ToString()).Equals(Path.GetFileName(Application.ExecutablePath),StringComparison.OrdinalIgnoreCase))return 187;}finally{CloseHandle(handle);}}
  return 0;
 }
}
