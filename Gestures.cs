using System.IO;using System.IO.Compression;
using W=System.Windows;using C=System.Windows.Controls;
using System;
using System.Windows.Forms;
using System.Windows.Automation;using System.Windows.Automation.Text;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:System.Reflection.AssemblyCompany("chark")]
[assembly:System.Reflection.AssemblyProduct("Chark Gestures")]
[assembly:System.Reflection.AssemblyTitle("Chark Gestures")]
[assembly:System.Reflection.AssemblyCopyright("© chark")]
[assembly:System.Reflection.AssemblyVersion("0.4.21.0")]
partial class Gestures {
 static readonly Version Release=typeof(Gestures).Assembly.GetName().Version;
sealed class UpdateInfo {
  public string version{get;set;} public string url{get;set;}
  public string signature{get;set;} public string note{get;set;}
 }
 static Version ParseRelease(string input){
  string s=(input??"").Trim();
  if(!Regex.IsMatch(s,@"^[vV]?\d+(\.\d+){1,3}$"))throw new FormatException();
  Version v=Version.Parse(s.TrimStart('v','V'));
  return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));
 }
 static UpdateInfo Decode(string body){
  var r=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=8}.Deserialize<UpdateInfo>(body);
  if(r==null)throw new FormatException();
  ParseRelease(r.version);
  return r;
 }
 static Uri DownloadUrl(string raw){
  Uri u;
  if(string.IsNullOrWhiteSpace(raw)||Regex.IsMatch(raw,@"[\s\\\p{C}]")||!Uri.TryCreate(raw,UriKind.Absolute,out u)||u.Scheme!="https"||u.Host==""||u.UserInfo!="")throw new FormatException();
  return u;
 }
 static string NetworkFailure(Exception error){
  for(Exception ex=error;ex!=null;ex=ex.InnerException){
   var web=ex as System.Net.WebException;
   if(web==null)continue;
   string cause;
   switch(web.Status){
    case System.Net.WebExceptionStatus.SecureChannelFailure:cause="TLS 握手失败，请检查系统协议设置。";break;
    case System.Net.WebExceptionStatus.TrustFailure:cause="服务器证书验证失败，请检查证书和系统时间。";break;
    case System.Net.WebExceptionStatus.ProxyNameResolutionFailure:cause="代理服务器域名解析失败。";break;
    case System.Net.WebExceptionStatus.NameResolutionFailure:cause="更新服务器域名解析失败。";break;
    case System.Net.WebExceptionStatus.ConnectFailure:cause="无法建立连接，请检查服务器端口和系统代理。";break;
    default:cause="更新服务连接中断。";break;
   }
   return cause+" ("+web.Status+")";
  }
  return "请求失败 ("+error.GetBaseException().GetType().Name+")";
 }
 static W.Window Dialog(W.Window owner,string title,string detail,bool ask,string actionLabel=null){
  var dialog=new W.Window{Title=title,Owner=owner,WindowStartupLocation=W.WindowStartupLocation.CenterOwner,Width=420,SizeToContent=W.SizeToContent.Height,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=false,FontFamily=owner.FontFamily,FontSize=14.2};
  var root=new C.StackPanel();
  var frame=new C.Border{CornerRadius=new W.CornerRadius(18),Background=W.Media.Brushes.White,Padding=new W.Thickness(25),Margin=new W.Thickness(14),Child=root,Effect=new W.Media.Effects.DropShadowEffect{BlurRadius=18,ShadowDepth=3,Opacity=.2}};
  dialog.Content=frame;
  var row=new C.StackPanel{Orientation=C.Orientation.Horizontal};
  row.Children.Add(new C.Border{Width=40,Height=40,Background=Ink("#EBF2FF"),CornerRadius=new W.CornerRadius(12),Child=new C.TextBlock{Text=ask?(actionLabel==null?"↓":"↺"):title=="已是最新版本"?"✓":"i",FontSize=24,Foreground=Ink("#3068ED"),HorizontalAlignment=W.HorizontalAlignment.Center,VerticalAlignment=W.VerticalAlignment.Center}});
  row.Children.Add(new C.TextBlock{Text=title,FontSize=20,FontWeight=W.FontWeights.SemiBold,Foreground=Ink("#182743"),VerticalAlignment=W.VerticalAlignment.Center,Margin=new W.Thickness(13,0,0,0)});
  root.Children.Add(row);
  root.Children.Add(new C.ScrollViewer{MaxHeight=225,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto,Margin=new W.Thickness(0,20,0,22),Content=new C.TextBlock{Text=detail,TextWrapping=W.TextWrapping.Wrap,LineHeight=24,Foreground=Ink("#485D79")}});
  var bar=new C.StackPanel{Orientation=C.Orientation.Horizontal,HorizontalAlignment=W.HorizontalAlignment.Right};
  var style=(W.Style)owner.FindResource(typeof(C.Button));
  if(ask){
   var later=new C.Button{Content=actionLabel==null?"稍后":"取消",Style=style,IsCancel=true,Background=Ink("#EFF3FA"),Foreground=Ink("#475B78"),Margin=new W.Thickness(0,0,10,0)};
   bar.Children.Add(later);
  }
  var ok=new C.Button{Content=ask?(actionLabel??"更新并重启"):"知道了",Style=style,Background=Ink("#3068ED"),Foreground=W.Media.Brushes.White};
  ok.Click+=delegate{dialog.DialogResult=true;};bar.Children.Add(ok);root.Children.Add(bar);
  dialog.PreviewKeyDown+=(sender,e)=>{if(e.Key==W.Input.Key.Escape)dialog.Close();};
  return dialog;
 }
 static void Notice(W.Window f,string text,string title){if(f.IsVisible)Dialog(f,title,text,false).ShowDialog();}
 const int MaxPackage=32*1024*1024;
 static int parentId;
 static bool updating;
 static string MainPath(){return Application.ExecutablePath;}
 static bool PackageName(string name){return Regex.IsMatch(name,@"^CharkGestures(?:-v?[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?)?\.exe\z",RegexOptions.IgnoreCase);}
 static string PublisherKey(){
  using(var r=new StreamReader(typeof(Gestures).Assembly.GetManifestResourceStream("update-public-key")))return r.ReadToEnd().Trim();
 }
 static bool ValidSignature(byte[] data,string signature,string publicKey){
  try{
   byte[] pk=Convert.FromBase64String(publicKey),sig=Convert.FromBase64String(signature??"");
   if(pk.Length!=32||sig.Length!=64)return false;
   var verifier=new Org.BouncyCastle.Crypto.Signers.Ed25519Signer();
   verifier.Init(false,new Org.BouncyCastle.Crypto.Parameters.Ed25519PublicKeyParameters(pk,0));
   verifier.BlockUpdate(data,0,data.Length);return verifier.VerifySignature(sig);
  }catch{return false;}
 }
 static void RequireSignature(byte[] data,string signature){
  if(data==null||data.Length<4||data.Length>MaxPackage||!ValidSignature(data,signature,PublisherKey()))throw new InvalidDataException("更新包发布签名无效，已保留当前版本。如未配置签名，请从可信渠道手动升级。");
 }
 static bool HasSignature(string signature){
  try{return Convert.FromBase64String(signature??"").Length==64;}catch(FormatException){return false;}
 }
 static void CheckPackageFormat(byte[] data,string name){
  if(data==null||data.Length<4||data.Length>MaxPackage)throw new InvalidDataException("更新包大小异常。");
  string detected=data[0]==77&&data[1]==90?".exe":data[0]==80&&data[1]==75?".zip":"";
  if(detected=="")throw new InvalidDataException("下载内容不是 Windows EXE 或 ZIP。");
  string ext="";try{ext=Path.GetExtension(name??"").ToLowerInvariant();}catch{}
  if((ext==".exe"||ext==".zip"||ext==".dmg"||ext==".pkg"||ext==".app")&&ext!=detected)throw new InvalidDataException("文件名与更新包格式不一致。");
 }
 static System.Reflection.Assembly ResolveCrypto(object sender,ResolveEventArgs args){
  if(new System.Reflection.AssemblyName(args.Name).Name!="BouncyCastle.Cryptography")return null;
  using(var r=typeof(Gestures).Assembly.GetManifestResourceStream("crypto-gzip"))
  using(var z=new GZipStream(r,CompressionMode.Decompress))
  using(var buffer=new MemoryStream()){z.CopyTo(buffer);return System.Reflection.Assembly.Load(buffer.ToArray());}
 }
 static byte[] Hex(string s){var bytes=new byte[s.Length/2];for(int i=0;i<bytes.Length;i++)bytes[i]=Convert.ToByte(s.Substring(i*2,2),16);return bytes;}
 static int TestSignatures(){
  string pk=Convert.ToBase64String(Hex("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a"));
  byte[] empty=new byte[0];
  string sig=Convert.ToBase64String(Hex("e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e06522490155"+"5fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b"));
  if(!ValidSignature(empty,sig,pk)||ValidSignature(new byte[]{1},sig,pk)||ValidSignature(empty,"",pk)||ValidSignature(empty,sig,Convert.ToBase64String(new byte[32])))return 81;
  byte[] package=File.ReadAllBytes(Application.ExecutablePath);
  var signer=new Org.BouncyCastle.Crypto.Signers.Ed25519Signer();var priv=new Org.BouncyCastle.Crypto.Parameters.Ed25519PrivateKeyParameters(new Org.BouncyCastle.Security.SecureRandom());signer.Init(true,priv);signer.BlockUpdate(package,0,package.Length);
  string publicTest=Convert.ToBase64String(priv.GeneratePublicKey().GetEncoded()),signed=Convert.ToBase64String(signer.GenerateSignature());
  if(!ValidSignature(package,signed,publicTest))return 82;package[0]^=1;if(ValidSignature(package,signed,publicTest))return 83;
  try{CheckPackageFormat(new byte[]{77,90,0,0},"download.zip");return 84;}catch(InvalidDataException){}
  CheckPackageFormat(new byte[]{77,90,0,0},"opaque");CheckPackageFormat(new byte[]{80,75,0,0},"update.zip");return 0;
 }
 static void Extract(byte[] data,string dest,Version expected){
  if(data.Length<4||data.Length>MaxPackage)throw new InvalidDataException("更新包大小异常。");
  if(data[0]==77&&data[1]==90)File.WriteAllBytes(dest,data);
  else if(data[0]==80&&data[1]==75){
   using(var z=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
    ZipArchiveEntry exe=null;
    foreach(var e in z.Entries)if(PackageName(e.Name)){
     if(exe!=null||e.Length<1||e.Length>MaxPackage)throw new InvalidDataException("压缩包内的程序不符合要求。");exe=e;
    }
    if(exe==null)throw new InvalidDataException("ZIP 内没有 CharkGestures.exe。");
    using(var input=exe.Open())using(var output=File.Create(dest)){
     var buf=new byte[8192];int n;while((n=input.Read(buf,0,buf.Length))>0){if(output.Length+n>MaxPackage)throw new InvalidDataException("程序过大。");output.Write(buf,0,n);}
    }
   }
  }else throw new InvalidDataException("下载内容不是 EXE 或 ZIP，请检查发布文件。");
  var name=System.Reflection.AssemblyName.GetAssemblyName(dest);
  if(name.Name!="CharkGestures"||name.Version!=expected)throw new InvalidDataException("平台版本为 "+expected.ToString(3)+"，文件为 "+name.Name+" "+name.Version.ToString(3)+"。已保留原版本，请检查发布文件。");
 }
 static async System.Threading.Tasks.Task Stage(W.Window f,C.Button button,Uri url,Version expected,string signature,string endpoint){
  if(url.GetLeftPart(UriPartial.Authority)!=new Uri(endpoint).GetLeftPart(UriPartial.Authority))throw new InvalidDataException("下载域名或端口与发布平台不一致。");
  if(!PackageName(Path.GetFileName(MainPath()))||parentId<=0)throw new InvalidDataException("请保留 CharkGestures 原始发布文件名。");
  button.Content="下载中…";
  byte[] data;string name=null;
  using(var client=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){MaxResponseContentBufferSize=MaxPackage,Timeout=TimeSpan.FromSeconds(60)})
   using(var response=await client.GetAsync(url)){response.EnsureSuccessStatusCode();var cd=response.Content.Headers.ContentDisposition;if(cd!=null)name=cd.FileNameStar??cd.FileName;if(!string.IsNullOrEmpty(name))name=name.Trim((char)34);data=await response.Content.ReadAsByteArrayAsync();}
  if(!f.IsVisible)return;
  StageDownloaded(f,data,string.IsNullOrEmpty(name)?url.AbsolutePath:name,expected,signature);
 }
 static void StageDownloaded(W.Window f,byte[] data,string name,Version expected,string signature){
  if(!PackageName(Path.GetFileName(MainPath()))||parentId<=0)throw new InvalidDataException("请保留 CharkGestures 原始发布文件名。");
  CheckPackageFormat(data,name);RequireSignature(data,signature);string id=Guid.NewGuid().ToString("N");
  string folder=Path.Combine(Path.GetDirectoryName(MainPath()),".update-"+id);
  Directory.CreateDirectory(folder);
  string next=Path.Combine(folder,"next.bin"),helper=Path.Combine(folder,"apply.exe");
  try{
   File.WriteAllBytes(Path.Combine(folder,"package.bin"),data);File.WriteAllText(Path.Combine(folder,"signature.txt"),signature);Extract(data,next,expected);
   File.Copy(MainPath(),helper);
   Process.Start(new ProcessStartInfo(helper,"--apply "+parentId+" "+Process.GetCurrentProcess().Id+" "+id+" "+expected+" "+Path.GetFileName(MainPath())){UseShellExecute=false,WorkingDirectory=folder});
   updating=true;if(settingsFlush!=null)settingsFlush();if(inlineSettings)ExitMain();else f.Close();
  }catch{try{File.Delete(next);File.Delete(helper);File.Delete(Path.Combine(folder,"package.bin"));File.Delete(Path.Combine(folder,"signature.txt"));Directory.Delete(folder);}catch{}throw;}
 }
 static void WaitGone(int pid){
  try{using(var p=Process.GetProcessById(pid)){if(!p.WaitForExit(12000))throw new IOException("旧程序仍在运行。");}}catch(ArgumentException){}
 }
 static int ApplyUpdate(string[] args){
  string dir=Path.GetDirectoryName(Application.ExecutablePath);
  if(args.Length!=6||!PackageName(args[5])||!Regex.IsMatch(args[3],"^[0-9a-f]{32}$")||Path.GetFileName(dir)!=".update-"+args[3])return 41;
  string target=Path.Combine(Directory.GetParent(dir).FullName,args[5]),backup=Path.Combine(dir,"previous.exe"),next=Path.Combine(dir,"next.bin");
  string installed=target;bool replaced=false;Process launched=null;
  try{
   WaitGone(int.Parse(args[2]));WaitGone(int.Parse(args[1]));
   var signedPackage=File.ReadAllBytes(Path.Combine(dir,"package.bin"));RequireSignature(signedPackage,File.ReadAllText(Path.Combine(dir,"signature.txt")));Extract(signedPackage,next,Version.Parse(args[4]));var candidate=System.Reflection.AssemblyName.GetAssemblyName(next);
   if(candidate.Name!="CharkGestures"||candidate.Version!=Version.Parse(args[4])||candidate.Version<=Release||System.Reflection.AssemblyName.GetAssemblyName(target).Version!=Release)throw new InvalidDataException();
   using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\CGReady"+args[3])){
    File.Replace(next,target,backup);replaced=true;
    if(!args[5].Equals("CharkGestures.exe",StringComparison.OrdinalIgnoreCase)){
     string renamed=Path.Combine(Path.GetDirectoryName(target),"CharkGestures-"+candidate.Version.ToString(3)+".exe");
     if(!File.Exists(renamed)){File.Move(target,renamed);installed=renamed;}
    }
    launched=Process.Start(new ProcessStartInfo(installed,"--updated "+args[3]){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)});
    for(int i=0;i<150&&!launched.HasExited;i++)if(ready.WaitOne(100))return 0;
    throw new IOException("新版未完成启动。");
   }
  }catch(Exception ex){
   try{
    if(replaced){
     if(launched!=null&&!launched.HasExited){launched.Kill();launched.WaitForExit(4000);}
     if(installed!=target)File.Move(installed,target);File.Replace(backup,target,null);
    }
    Process.Start(new ProcessStartInfo(target,"--settings"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)});
    MessageBox.Show("已尝试重新打开原版。"+ex.Message,"更新未完成");
   }catch{MessageBox.Show("请检查原程序和备份目录："+dir,"恢复失败");}
   return 44;
  }
 }

 static async void CheckUpdate(W.Window f,C.Button button){
  button.IsEnabled=false;button.Content="正在检查…";
  try{
   var p=LoadUpdatePrefs();if(p.Source=="github"){await CheckGitHubUpdate(f,button,p);return;}
   string json;
   using(var handler=new System.Net.Http.HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
   using(var client=new System.Net.Http.HttpClient(handler){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=65536}){
    client.DefaultRequestHeaders.UserAgent.ParseAdd("CharkGestures/"+Release.ToString(3));
    client.DefaultRequestHeaders.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
    using(var response=await client.GetAsync(p.DomesticUrl)){
     if(!f.IsVisible)return;
     if(!response.IsSuccessStatusCode){Notice(f,"更新服务返回 HTTP "+(int)response.StatusCode+"，请稍后重试。","检查更新");return;}
     json=Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).TrimStart('\uFEFF');
    }
   }
   if(!f.IsVisible)return;
   UpdateInfo r=Decode(json);
   if(ParseRelease(r.version)<=Release){Notice(f,"当前版本 v"+Release.ToString(3)+"","已是最新版本");return;}
   if(!HasSignature(r.signature)){Notice(f,"新版缺少有效发布签名，请联系发布者。已保留当前版本。","更新未完成");return;}Uri url=DownloadUrl(r.url);
   string note=string.IsNullOrWhiteSpace(r.note)?"":"\n\n"+r.note.Trim();
   string text="v"+Release.ToString(3)+"   →   v"+ParseRelease(r.version).ToString(3)+note+"\n\n更新后将自动重启，请先保存设置。";
   if(Dialog(f,"发现新版本",text,true).ShowDialog()==true){
    f.IsEnabled=false;
    try{await Stage(f,button,url,ParseRelease(r.version),r.signature,p.DomesticUrl);}finally{if(f.IsVisible)f.IsEnabled=true;}
   }
  }catch(InvalidDataException ex){Notice(f,ex.Message,"更新未完成");}
   catch(UnauthorizedAccessException){Notice(f,"程序目录不可写，请将程序放在可写的本地目录。","更新未完成");}
   catch(IOException){Notice(f,"无法写入更新文件，请检查目录权限和磁盘空间。","更新未完成");}
   catch(BadImageFormatException){Notice(f,"下载文件不是有效的手势程序。","更新未完成");}
   catch(System.Threading.Tasks.TaskCanceledException){Notice(f,"连接超时，请稍后重试。","检查更新");}
   catch(System.Net.Http.HttpRequestException ex){Notice(f,NetworkFailure(ex),"更新未完成");}
   catch(Exception){Notice(f,"请检查平台更新信息及下载地址。","更新未完成");}
   finally{button.Content="检查更新";button.IsEnabled=true;}
 }
 static int TestUpdates(){
  var info=Decode(@"{""version"":""1.0.1"",""url"":""https://example.org/a.zip?token=abc%2B123&b=2"",""signature"":""sample"",""note"":""更新说明""}");
  if(!PackageName("CharkGestures-0.4.8.exe")||PackageName("../bad.exe"))return 26;
  if(ParseRelease(info.version)<=Release||info.note!="更新说明"||DownloadUrl(info.url).AbsoluteUri!=info.url)return 21;
  if(ParseRelease("v"+Release.ToString(3))!=Release||ParseRelease(Release.Major+"."+Release.Minor+"."+(Release.Build+1))<=Release||ParseRelease("0.4.3")>=Release)return 22;
  foreach(string s in new[]{"file:///C:/bad.exe","javascript:alert(1)","http://example.org","https://example.org@evil.test",""}){
   try{DownloadUrl(s);return 23;}catch(FormatException){}
  }
  try{Decode("{}");return 24;}catch(FormatException){}
  return 0;
 }

 // One premultiplied-alpha overlay, matching the original AppKit drawing coordinates.
 sealed class Trail:Form {
  readonly List<Point> points=new List<Point>();
  readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=SystemInformation.TerminalServerSession?30:20};
  int painted; string drawnCode="";bool drawnOverflow;
  public static readonly Dictionary<string,string> names=new Dictionary<string,string>{
   {"U","向上翻页"},{"D","向下翻页"},{"L","后退"},{"R","前进"},{"UL","上一标签"},{"UR","下一标签"},
   {"DR","关闭当前标签"},{"RU","新建标签"},{"RD","刷新"},{"LD","停止加载"},
   {"UD","滚到底部"},{"DU","回到顶部"},{"RL","恢复关闭的标签"},{"LR","关闭当前标签"},{"LU","关闭窗口"},{"DL","关闭其他标签"},{"ULDRU","划词翻译"}};
  public static string Arrows(string code){return code.Replace("U","↑").Replace("D","↓").Replace("R","→").Replace("L","←");}
  public static string Caption(string code){
   string name;string cmd;if((active&&overflow)||!TryGestureBinding(keys,code,out cmd)||!names.TryGetValue(cmd,out name))name="未设置";
   return Arrows(code)+"   "+name;
  }
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x080800A0;return c;}}
  public Trail(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;clock.Tick+=delegate{Render();};}
  public void Begin(Point p){painted=0;drawnCode="";points.Clear();points.Add(p);}
  public void Add(Point p){
   if(points.Count==0||points[points.Count-1]==p)return;
   if(points.Count<4096)points.Add(p);else points[4095]=p;
   if(path!=""&&!clock.Enabled){clock.Start();Later(delegate{if(active&&!wheel&&clock.Enabled)Render();});}
  }
  public bool OverlayVisible{get{return IsHandleCreated&&IsWindowVisible(Handle);}}
  public void End(){clock.Stop();points.Clear();if(OverlayVisible)ShowWindow(Handle,0);}
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
  static System.Drawing.Drawing2D.GraphicsPath Rounded(RectangleF r,float radius){
   var gp=new System.Drawing.Drawing2D.GraphicsPath();float a=radius*2;
   gp.AddArc(r.X,r.Y,a,a,180,90);gp.AddArc(r.Right-a,r.Y,a,a,270,90);gp.AddArc(r.Right-a,r.Bottom-a,a,a,0,90);gp.AddArc(r.X,r.Bottom-a,a,a,90,90);gp.CloseFigure();return gp;
  }
  static RectangleF HudBounds(Graphics g,Rectangle viewport,string code,string caption,float scale){
   using(var font=new Font("Microsoft YaHei UI",23*scale,FontStyle.Bold,GraphicsUnit.Pixel)){
    float width=g.MeasureString(caption,font,PointF.Empty,StringFormat.GenericTypographic).Width+(66+20*code.Length)*scale;
    width=Math.Min(width,viewport.Width-8*scale);return new RectangleF(viewport.Left+(viewport.Width-width)/2,viewport.Top+(viewport.Height-62*scale)/2,width,62*scale);
   }
  }
  public static void Draw(Graphics g,Point[] points,Rectangle viewport,string code,string caption,float scale){
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   if(points.Length>1)using(var pen=new Pen(Color.FromArgb(0,125,255),4*scale)){
    pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;g.DrawLines(pen,points);
   }
   if(string.IsNullOrEmpty(code))return;
   RectangleF box=HudBounds(g,viewport,code,caption,scale);
   // A soft shadow that fades outward, like the Mac's 13 point shadow.
   for(int i=13;i>=1;i--){float grow=i*scale;var sh=RectangleF.Inflate(box,grow,grow);sh.Offset(0,3*scale);int alpha=i>9?1:i>5?3:5;
    using(var p=Rounded(sh,17*scale+grow))using(var b=new SolidBrush(Color.FromArgb(alpha,0,0,0)))g.FillPath(b,p);}
   using(var p=Rounded(box,17*scale))using(var b=new SolidBrush(Color.FromArgb(227,9,36,73)))g.FillPath(b,p);
   using(var pen=new Pen(Color.White,2.7f*scale)){
    pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
    for(int i=0;i<code.Length;i++){char d=code[i];float dx=d=='R'?1:d=='L'?-1:0,dy=d=='D'?1:d=='U'?-1:0,cx=box.Left+(35+i*20)*scale,cy=box.Top+box.Height/2;
     Func<float,float,PointF> pt=(a,b)=>new PointF(cx+(a*dx-b*dy)*scale,cy+(a*dy+b*dx)*scale);
     g.DrawLine(pen,pt(-7.2f,0),pt(7.2f,0));g.DrawLines(pen,new[]{pt(1.1f,-6.1f),pt(7.2f,0),pt(1.1f,6.1f)});
    }
   }
   using(var font=new Font("Microsoft YaHei UI",23*scale,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var fmt=new StringFormat(StringFormat.GenericTypographic){Alignment=StringAlignment.Far,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
    float left=box.Left+(41+20*code.Length)*scale;
    g.DrawString(caption,font,Brushes.White,new RectangleF(left,box.Top,Math.Max(1,box.Right-25*scale-left),box.Height),fmt);
   }
  }
  [StructLayout(LayoutKind.Sequential)]struct NativePoint {public int x,y;public NativePoint(int a,int b){x=a;y=b;}}
  [StructLayout(LayoutKind.Sequential)]struct NativeSize {public int cx,cy;public NativeSize(int a,int b){cx=a;cy=b;}}
  [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend {public byte Op,Flags,Alpha,Format;}
  [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
  [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
  [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
  [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
  [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref NativePoint location,ref NativeSize size,IntPtr src,ref NativePoint origin,int key,ref Blend blend,int flags);
  bool Present(Rectangle area,Bitmap bitmap){
   IntPtr screen=IntPtr.Zero,mem=IntPtr.Zero,hbm=IntPtr.Zero,old=IntPtr.Zero;
   try{
    screen=GetDC(IntPtr.Zero);mem=CreateCompatibleDC(screen);hbm=bitmap.GetHbitmap(Color.FromArgb(0));old=SelectObject(mem,hbm);
    var pos=new NativePoint(area.X,area.Y);var size=new NativeSize(area.Width,area.Height);var zero=new NativePoint(0,0);var blend=new Blend{Alpha=255,Format=1};
    return UpdateLayeredWindow(Handle,screen,ref pos,ref size,mem,ref zero,0,ref blend,2);
   }finally{if(old!=IntPtr.Zero)SelectObject(mem,old);if(hbm!=IntPtr.Zero)DeleteObject(hbm);if(mem!=IntPtr.Zero)DeleteDC(mem);if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);}
  }
  public void Render(){
   if(!active||wheel||!visual.Checked||pause.Checked||GetForegroundWindow()!=window){End();return;}
   if(points.Count<2||string.IsNullOrEmpty(path))return;
   if(painted==points.Count&&painted<4096&&drawnCode==path&&drawnOverflow==overflow)return;
   Box b;if(!GetWindowRect(window,out b))return;Rectangle browser=Rectangle.FromLTRB(b.L,b.T,b.R,b.B);
   if(browser.Width<100||browser.Height<100)return;
   float scale=Math.Max(.75f,GetDpiForWindow(window)/96f);
   string code=path;string caption=Caption(code).Substring(code.Length).Trim();Rectangle area;
   using(var measure=new Bitmap(1,1))using(var mg=Graphics.FromImage(measure)){
    var hud=Rectangle.Ceiling(RectangleF.Inflate(HudBounds(mg,browser,code,caption,scale),18*scale,19*scale));
    area=hud;foreach(var p in points)area=Rectangle.Union(area,new Rectangle(p.X-6,p.Y-6,13,13));
    area=Rectangle.Intersect(browser,area);
   }
   if(area.Width<1||area.Height<1)return;
   using(var bm=new Bitmap(area.Width,area.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
    using(var g=Graphics.FromImage(bm)){g.Clear(Color.Transparent);g.TranslateTransform(-area.X,-area.Y);Draw(g,points.ToArray(),browser,code,caption,scale);}
    if(!Present(area,bm)){End();return;}if(!OverlayVisible)SetWindowPos(Handle,(IntPtr)(-1),0,0,0,0,0x0053);
   }
   painted=points.Count;drawnCode=code;drawnOverflow=overflow;
  }
  protected override void Dispose(bool disposing){if(disposing)clock.Dispose();base.Dispose(disposing);}
 }
 static Dictionary<string,string> defaults; static HashSet<string> allowedActions;
 static string config=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CharkGestures","settings.txt");
 
 static int sensitivity=20;
 static void Save(Dictionary<string,string> map){
  var lines=new List<string>();
  lines.Add("#"+sensitivity+","+chrome.Checked+","+edge.Checked+","+tabs.Checked+","+visual.Checked+","+background+","+EncodeBrowsers()+","+pageDrags+","+plusEnabled+","+enabled+",14,"+remoteInput);
  foreach(var pair in map)lines.Add(pair.Key+"="+pair.Value);
  System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(config));
  if(!System.IO.File.Exists(config)){System.IO.File.WriteAllLines(config,lines);return;}
  string tmp=config+".tmp";System.IO.File.WriteAllLines(tmp,lines);
  try{System.IO.File.Replace(tmp,config,null);}catch(System.IO.IOException){System.IO.File.WriteAllLines(config,lines);}catch(UnauthorizedAccessException){System.IO.File.WriteAllLines(config,lines);}
 }
 static void LoadConfig(){
  if(!System.IO.File.Exists(config))return;
  var map=new Dictionary<string,string>();
  var lines=System.IO.File.ReadAllLines(config);
  var opts=lines[0].Substring(1).Split(',');
  for(int i=1;i<lines.Length;i++){
   var p=lines[i].Split('=');
   if(p.Length!=2||!Regex.IsMatch(p[0],"^[UDLR]{1,8}$")||!allowedActions.Contains(p[1]))throw new FormatException();
   map.Add(p[0],p[1]);
  }
  sensitivity=Math.Max(6,Math.Min(48,int.Parse(opts[0])));
  chrome.Checked=bool.Parse(opts[1]);edge.Checked=bool.Parse(opts[2]);
  tabs.Checked=bool.Parse(opts[3]);visual.Checked=bool.Parse(opts[4]);background=opts.Length>5&&bool.Parse(opts[5]);ReadBrowsers(opts);pageDrags=opts.Length<=7||bool.Parse(opts[7]);plusEnabled=opts.Length>8?bool.Parse(opts[8]):tabs.Checked;enabled=opts.Length<=9||bool.Parse(opts[9]);remoteInput=opts.Length>11&&bool.Parse(opts[11]);pause.Checked=!enabled;MigrateTranslationBinding(map,opts);keys=map;
 }
 static void MigrateTranslationBinding(Dictionary<string,string> map,string[] opts){
  // Older configurations have no schema marker. Never overwrite user bindings.
  string existing;if(opts.Length<11&&!TryGestureBinding(map,"ULDRU",out existing)&&!map.ContainsValue("@translate"))map["ULDRU"]="@translate";
 }
 static bool background, pageDrags=true, plusEnabled=true,enabled=true; static bool inlineSettings,shuttingDown; static Action settingsReload,settingsFlush;
 static W.Window settings; static bool settingsWarming,settingsRequested;
 static readonly Dictionary<string,W.Media.Brush> inks=new Dictionary<string,W.Media.Brush>();static W.Media.Brush Ink(string hex){W.Media.Brush brush;if(!inks.TryGetValue(hex,out brush)){brush=(W.Media.Brush)new W.Media.BrushConverter().ConvertFromString(hex);if(brush.CanFreeze)brush.Freeze();inks[hex]=brush;}return brush;}
 static PointF[] Shape(string code,float cx,float cy,float width,float height){
  if(code=="UD"||code=="DU"||code=="LR"||code=="RL"){float a=height*.47f,gap=height*.24f;float sign=(code=="UD"||code=="LR")?1:-1;return code[0]=='U'||code[0]=='D'?new[]{new PointF(cx-gap,cy+sign*a),new PointF(cx-gap,cy-sign*a),new PointF(cx+gap,cy-sign*a),new PointF(cx+gap,cy+sign*a)}:new[]{new PointF(cx+sign*a,cy-gap),new PointF(cx-sign*a,cy-gap),new PointF(cx-sign*a,cy+gap),new PointF(cx+sign*a,cy+gap)};}
  var list=new List<PointF>();float x=0,y=0,l=0,t=0,r=0,b=0;
  list.Add(new PointF());
  foreach(char d in code){
   x+=d=='R'?1:d=='L'?-1:0;y+=d=='D'?1:d=='U'?-1:0;
   l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);list.Add(new PointF(x,y));
  }
  float scale=Math.Min(width/Math.Max(1,r-l),height/Math.Max(1,b-t));
  for(int i=0;i<list.Count;i++)list[i]=new PointF(cx+(list[i].X-(l+r)/2)*scale,cy+(list[i].Y-(b+t)/2)*scale);
  return list.ToArray();
 }
 static void IconPath(C.Canvas canvas,string code,double w,double h){
  canvas.Children.Clear();if(code=="")return;
  var a=Shape(code,(float)w/2,(float)h/2,(float)w*.55f,(float)h*.53f);
  var line=new W.Shapes.Polyline{Stroke=Ink("#316BEE"),StrokeThickness=h>60?4:3,StrokeLineJoin=W.Media.PenLineJoin.Round,StrokeStartLineCap=W.Media.PenLineCap.Round,StrokeEndLineCap=W.Media.PenLineCap.Round};
  foreach(var p in a)line.Points.Add(new W.Point(p.X,p.Y));
  var q=a[a.Length-1];var z=a[a.Length-2];double angle=Math.Atan2(z.Y-q.Y,z.X-q.X);
  foreach(double d in new[]{-.77,.77}){line.Points.Add(new W.Point(q.X+h*.2*Math.Cos(angle+d),q.Y+h*.2*Math.Sin(angle+d)));line.Points.Add(new W.Point(q.X,q.Y));}
  canvas.Children.Add(line);
 }
 static bool fixtureSearchMode,fixtureTranslationMode,fixtureMenuRecoveryMode;
 static bool committed;
 [DllImport("user32")]static extern bool SetForegroundWindow(IntPtr hwnd);
 [DllImport("user32")]static extern bool ShowWindow(IntPtr hwnd,int cmd);
 static void Settings(){
  if(settingsWarming){settingsRequested=true;return;}
  inlineSettings=true;parentId=Process.GetCurrentProcess().Id;
  if(settings==null){EditorWindow();return;}
  if(!settings.IsVisible){if(settingsReload!=null)settingsReload();settings.Show();}
  settings.WindowState=W.WindowState.Normal;settings.Activate();
 }
 static void ExitMain(){
  if(settingsFlush!=null)settingsFlush();if(translationPopup!=null)translationPopup.Close();shuttingDown=true;
  if(settings!=null)settings.Close();Application.Exit();
 } static int EditOnly(){
  visual.Checked=chrome.Checked=edge.Checked=tabs.Checked=true;
  foreach(var pair in defaults)Trail.names[pair.Value]=Trail.names[pair.Key];
  foreach(var pair in defaults)Trail.names.Remove(pair.Key);RegisterActions();
  try{LoadConfig();}catch{MessageBox.Show("设置读取失败，使用默认值");}
  tray=new NotifyIcon{Icon=new Icon(typeof(Gestures).Assembly.GetManifestResourceStream("appicon"),32,32)};
  EditorWindow();settings.Closed+=delegate{Application.ExitThread();};
  Application.Run();tray.Dispose();return updating?43:committed?42:0;
 }
 static void EditGesture(W.Window owner,Dictionary<string,string> map,string id,Action refresh){
  var w=new W.Window{Title=id==""?"添加手势":"编辑手势",Owner=owner,WindowStartupLocation=W.WindowStartupLocation.CenterOwner,Width=390,SizeToContent=W.SizeToContent.Height,ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=false,FontFamily=owner.FontFamily,FontSize=13,Background=Ink("#F9FAFC")};
  w.Resources.MergedDictionaries.Add(owner.Resources);var root=new C.StackPanel{Margin=new W.Thickness(22)};w.Content=root;
  root.Children.Add(new C.TextBlock{Text=w.Title,FontWeight=W.FontWeights.Bold,FontSize=20,Margin=new W.Thickness(0,0,0,10)});
  string draft=id;bool invalid=false;Stroke drawn=null;
  var status=new C.TextBlock{Foreground=Ink("#087BFF"),FontSize=20,FontWeight=W.FontWeights.Bold,TextAlignment=W.TextAlignment.Center,Text=id==""?"请选择方向或绘制手势":Trail.Arrows(id),Margin=new W.Thickness(0,0,0,8)};
  root.Children.Add(status);
  var pad=new C.Canvas{Height=92,Background=Ink("#EAF0F8"),ClipToBounds=true,Cursor=W.Input.Cursors.Pen,Margin=new W.Thickness(0,0,0,10)};root.Children.Add(pad);
  var combo=new C.ComboBox{MinHeight=30,Margin=new W.Thickness(0,10,0,12)};
  var options=new List<string>(Trail.names.Keys);options.Sort(CompareActions);
  var labels=new string[options.Count];for(int j=0;j<options.Count;j++)labels[j]=Trail.names[options[j]];combo.ItemsSource=labels;combo.SelectedIndex=options.IndexOf(id!=""?map[id]:"^r");
  var row=new C.StackPanel{Orientation=C.Orientation.Horizontal,HorizontalAlignment=W.HorizontalAlignment.Center};root.Children.Add(row);
  var style=(W.Style)owner.FindResource(typeof(C.Button));
  var undo=new C.Button{Content="撤销",Style=style,Margin=new W.Thickness(3)};
  Action show=delegate{status.Text=invalid?"超过8段，请重画":draft==""?"请选择方向或绘制手势":CanonicalGesture(draft)=="ULDRU"?"圆圈 · 任意起点 / 顺逆":Trail.Arrows(draft);IconPath(pad,draft,pad.ActualWidth>0?pad.ActualWidth:340,92);};
  foreach(string d in new[]{"L","U","D","R"}){
   var dir=d;var button=new C.Button{Content=ArrowGlyph(dir,Ink("#087AFF"),19),Style=style,FontSize=19,Margin=new W.Thickness(3),Width=43,MinHeight=30};
   button.Click+=delegate{if(draft.Length<8&&!draft.EndsWith(dir)){draft+=dir;invalid=false;show();}};row.Children.Add(button);
  }
  undo.Click+=delegate{if(draft.Length>0)draft=draft.Substring(0,draft.Length-1);invalid=false;show();};row.Children.Add(undo);
  W.Shapes.Polyline line=null;
  pad.MouseLeftButtonDown+=(sender,e)=>{var pt=e.GetPosition(pad);drawn=new Stroke(pt.X,pt.Y);draft="";invalid=false;pad.CaptureMouse();pad.Children.Clear();line=new W.Shapes.Polyline{Stroke=Ink("#087BFF"),StrokeThickness=3,StrokeLineJoin=W.Media.PenLineJoin.Round};line.Points.Add(pt);pad.Children.Add(line);};
  pad.MouseMove+=(sender,e)=>{if(!pad.IsMouseCaptured||drawn==null)return;var pt=e.GetPosition(pad);line.Points.Add(pt);drawn.Add(pt.X,pt.Y,10);draft=drawn.Directions;invalid=drawn.Overflow;status.Text=invalid?"超过8段，请重画":CanonicalGesture(draft)=="ULDRU"?"圆圈 · 任意起点 / 顺逆":Trail.Arrows(draft);};
  pad.MouseLeftButtonUp+=delegate{if(pad.IsMouseCaptured)pad.ReleaseMouseCapture();show();};
  root.Children.Add(new C.TextBlock{Text="执行动作",Foreground=Ink("#60666F")});root.Children.Add(combo);
  var footer=new C.StackPanel{Orientation=C.Orientation.Horizontal,HorizontalAlignment=W.HorizontalAlignment.Right};
  var cancel=new C.Button{Content="取消",Style=style,Margin=new W.Thickness(0,0,9,0),IsCancel=true};var save=new C.Button{Content="保存",Style=style,Background=Ink("#087BFF"),Foreground=W.Media.Brushes.White,BorderBrush=Ink("#087BFF")};
  footer.Children.Add(cancel);footer.Children.Add(save);root.Children.Add(footer);
  save.Click+=delegate{if(invalid||draft==""||combo.SelectedItem==null){status.Text="请输入有效手势";return;}draft=CanonicalGesture(draft);foreach(var prior in map.Keys)if(prior!=id&&CanonicalGesture(prior)==draft){status.Text="该手势已存在（圆圈不区分起点）";return;}if(id!="")map.Remove(id);map[draft]=options[combo.SelectedIndex];w.DialogResult=true;refresh();};
  w.Loaded+=delegate{show();};w.ShowDialog();
 }
 static C.Canvas ArrowGlyph(string code,W.Media.Brush ink,double size) {
  var grid=new C.Canvas{Width=code.Length*size,Height=size,IsHitTestVisible=false};
  if(CanonicalGesture(code)=="ULDRU"){grid.Width=size;var circle=new W.Shapes.Ellipse{Width=size*.78,Height=size*.78,Stroke=ink,StrokeThickness=2.4};C.Canvas.SetLeft(circle,size*.11);C.Canvas.SetTop(circle,size*.11);grid.Children.Add(circle);return grid;}
  for(int i=0;i<code.Length;i++){char d=code[i];double dx=d=='R'?1:d=='L'?-1:0,dy=d=='D'?1:d=='U'?-1:0;double cx=(i+.5)*size,cy=size*.5;
   Func<double,double,W.Point> pt=(x,y)=>new W.Point(cx+(x*dx-y*dy)*size/20,cy+(x*dy+y*dx)*size/20);
   var path=new W.Shapes.Path{Stroke=ink,StrokeThickness=2.7,StrokeStartLineCap=W.Media.PenLineCap.Round,StrokeEndLineCap=W.Media.PenLineCap.Round,StrokeLineJoin=W.Media.PenLineJoin.Round};
   var g=new W.Media.StreamGeometry();using(var c=g.Open()){c.BeginFigure(pt(-6,0),false,false);c.LineTo(pt(6,0),true,false);c.BeginFigure(pt(0,-5),false,false);c.LineTo(pt(6,0),true,false);c.LineTo(pt(0,5),true,false);}g.Freeze();path.Data=g;grid.Children.Add(path);
  }return grid;
 }
 static C.Canvas MinusGlyph(){
  var c=new C.Canvas{Width=16,Height=16,IsHitTestVisible=false};var b=Ink("#868B90");var e=new W.Shapes.Ellipse{Width=12,Height=12,Stroke=b,StrokeThickness=1.2};C.Canvas.SetLeft(e,2);C.Canvas.SetTop(e,2);c.Children.Add(e);c.Children.Add(new W.Shapes.Line{X1=5,X2=11,Y1=8,Y2=8,Stroke=b,StrokeThickness=1.3});return c;
 }
 static int CompareActions(string a,string b){var order=new[]{"上一标签","下一标签","停止加载","关闭其他标签","关闭当前标签","关闭窗口","刷新","前进","后退","向上翻页","向下翻页","回到顶部","强制刷新","恢复关闭的标签","收藏页面","新建标签","查找","滚到底部","禁用","缩放复位","划词翻译"};return Array.IndexOf(order,Trail.names[a]).CompareTo(Array.IndexOf(order,Trail.names[b]));}
 // Circle gestures are cyclic: the first of the four directions can be any direction.
 // Preserve old exact bindings if a pre-existing configuration explicitly distinguishes rotations.
 static string CanonicalGesture(string code){
  if(String.IsNullOrEmpty(code)||code.Length!=5||code[0]!=code[4])return code;
  string ring=code.Substring(0,4);
  if("ULDRULDR".Contains(ring))return "ULDRU";
  if("URDLURDL".Contains(ring))return "ULDRU";
  return code;
 }
 static bool TryGestureBinding(Dictionary<string,string> map,string code,out string action){
  if(map.TryGetValue(code,out action))return true;
  string canonical=CanonicalGesture(code);
  if(map.TryGetValue(canonical,out action))return true;
  if(canonical=="ULDRU"){
   string found=null;foreach(var pair in map)if(CanonicalGesture(pair.Key)==canonical){if(found!=null&&found!=pair.Value){action=null;return false;}found=pair.Value;}
   if(found!=null){action=found;return true;}
  }action=null;return false;
 }
 static Dictionary<string,string> RestoreDefaultBindings(Dictionary<string,string> current){
  var result=new Dictionary<string,string>(current);foreach(var pair in defaults)result[pair.Key]=pair.Value;return result;
 }
 static int DisplayOrder(string a,string b){if(a.Length!=b.Length)return a.Length.CompareTo(b.Length);string order="LURD";for(int i=0;i<a.Length;i++){int k=order.IndexOf(a[i]).CompareTo(order.IndexOf(b[i]));if(k!=0)return k;}return 0;}
 static void EditorWindow(bool initiallyVisible=true){
  if(settings!=null){settings.WindowState=W.WindowState.Normal;settings.Activate();return;}
  var f=settings=(W.Window)W.Markup.XamlReader.Load(typeof(Gestures).Assembly.GetManifestResourceStream("settings"));
  f.Closed+=delegate{settings=null;settingsReload=null;settingsFlush=null;};if(inlineSettings)f.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!shuttingDown&&!updating){e.Cancel=true;if(settingsFlush!=null)settingsFlush();f.Hide();}};
  f.PreviewKeyDown+=delegate(object sender,W.Input.KeyEventArgs e){if(inlineSettings&&(W.Input.Keyboard.Modifiers&W.Input.ModifierKeys.Control)!=0){if(e.Key==W.Input.Key.W){if(settingsFlush!=null)settingsFlush();f.Hide();e.Handled=true;}else if(e.Key==W.Input.Key.Q){ExitMain();e.Handled=true;}}};f.MaxHeight=W.SystemParameters.WorkArea.Height;f.MaxWidth=W.SystemParameters.WorkArea.Width;
  f.Icon=W.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle,W.Int32Rect.Empty,W.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());((C.Image)f.FindName("appIcon")).Source=f.Icon;
  System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(f);
  Func<string,C.CheckBox> check=n=>(C.CheckBox)f.FindName(n);Func<string,C.Button> btn=n=>(C.Button)f.FindName(n);
  var cards=(C.StackPanel)f.FindName("cards");var slider=(C.Slider)f.FindName("distance");var style=(W.Style)f.FindResource(typeof(C.Button));
  check("enabled").IsChecked=enabled;check("bg").IsChecked=background;check("visual").IsChecked=visual.Checked;check("chrome").IsChecked=chrome.Checked;check("edge").IsChecked=edge.Checked;check("tabs").IsChecked=tabs.Checked;check("plus").IsChecked=plusEnabled;check("pageDrags").IsChecked=pageDrags;check("remoteInput").IsChecked=remoteInput;
  var selection=new HashSet<string>(extra,StringComparer.OrdinalIgnoreCase);
  Action count=delegate{btn("browsers").Content="管理浏览器 · "+(selection.Count+(check("chrome").IsChecked==true?1:0)+(check("edge").IsChecked==true?1:0))+" 个启用  ›";};
  btn("browsers").Click+=delegate{BrowserEditor(f,selection,check("chrome"),check("edge"));count();};check("chrome").Checked+=delegate{count();};check("edge").Checked+=delegate{count();};check("chrome").Unchecked+=delegate{count();};check("edge").Unchecked+=delegate{count();};count();
  slider.ValueChanged+=delegate{((C.TextBlock)f.FindName("val")).Text=slider.Value+" px";};slider.Value=sensitivity;((C.TextBlock)f.FindName("val")).Text=sensitivity+" px";
  var map=new Dictionary<string,string>(keys);bool syncing=true;bool dirty=false;Action changed=delegate{};
  Action refresh=null;
  refresh=delegate{
   cards.Children.Clear();var ids=new List<string>(map.Keys);ids.Sort(DisplayOrder);
   var commands=new List<string>(Trail.names.Keys);commands.Sort(CompareActions);var actionLabels=new string[commands.Count];for(int j=0;j<commands.Count;j++)actionLabels[j]=Trail.names[commands[j]];
   foreach(string key in ids){
    string id=key;var row=new C.Grid{MinHeight=35,Margin=new W.Thickness(0,0,0,0)};
    row.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(1,W.GridUnitType.Star)});
    row.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(167)});
    row.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(25)});
    var edit=new C.Button{Content=ArrowGlyph(id,Ink("#087AFF"),17),Style=style,Foreground=Ink("#087AFF"),Background=W.Media.Brushes.Transparent,BorderBrush=W.Media.Brushes.Transparent,FontSize=18,FontWeight=W.FontWeights.Bold,HorizontalAlignment=W.HorizontalAlignment.Left,Padding=new W.Thickness(0,0,5,0),ToolTip=(CanonicalGesture(id)=="ULDRU"?"圆圈（顺逆时针、任意起点）":"点击重画 "+Trail.Arrows(id))};
    edit.Click+=delegate{EditGesture(f,map,id,delegate{refresh();changed();});};row.Children.Add(edit);
    var sel=new C.ComboBox{Margin=new W.Thickness(0,2,0,2),MinHeight=25,VerticalAlignment=W.VerticalAlignment.Center};
    sel.ItemsSource=actionLabels;sel.SelectedIndex=commands.IndexOf(map[id]);
    sel.SelectionChanged+=delegate{int index=sel.SelectedIndex;if(index>=0&&index<commands.Count&&map.ContainsKey(id)){map[id]=commands[index];changed();}};
    C.Grid.SetColumn(sel,1);row.Children.Add(sel);
    var remove=new C.Button{Content=MinusGlyph(),Style=style,Foreground=Ink("#7A8088"),Background=W.Media.Brushes.Transparent,BorderBrush=W.Media.Brushes.Transparent,FontSize=18,MinHeight=26,Padding=new W.Thickness(4,0,4,0),VerticalAlignment=W.VerticalAlignment.Center,ToolTip="删除手势"};
    remove.Click+=delegate{map.Remove(id);refresh();changed();};C.Grid.SetColumn(remove,2);row.Children.Add(remove);cards.Children.Add(row);
    cards.Children.Add(new C.Border{Height=1,Background=Ink("#E5E7EA")});
   }
  };
  ((C.TextBlock)f.FindName("version")).Text="v"+Release.ToString(3)+"   ·   作者 chark";
  btn("update").Click+=delegate{CheckUpdate(f,btn("update"));};btn("updateSource").Click+=delegate{SourceEditor(f);};
  btn("add").Click+=delegate{EditGesture(f,map,"",delegate{refresh();changed();});};Action translationLabel=delegate{btn("translation").Content=!translationEnabled?"翻译 · 已关闭":!TranslationConfigured()?"翻译 · 未配置":"翻译 · 已配置";};translationLabel();btn("translation").Click+=delegate{TranslationSettings(f);translationLabel();};
  btn("reset").Click+=delegate{if(Dialog(f,"恢复默认","仅恢复系统预设的 13 个手势及对应动作。你新增的手势、触发距离、浏览器和其他设置均会保留。",true,"恢复默认").ShowDialog()==true){map=RestoreDefaultBindings(map);refresh();changed();}};
  var saveTimer=new System.Windows.Forms.Timer{Interval=180};
  Action flush=delegate{saveTimer.Stop();if(!dirty)return;try{Save(keys);dirty=false;committed=true;}catch(Exception ex){Tip("设置保存失败："+ex.GetType().Name);}};
  settingsFlush=flush;saveTimer.Tick+=delegate{flush();};
  changed=delegate{
   if(syncing)return;
   background=check("bg").IsChecked==true;visual.Checked=check("visual").IsChecked==true;chrome.Checked=check("chrome").IsChecked==true;edge.Checked=check("edge").IsChecked==true;tabs.Checked=check("tabs").IsChecked==true;pageDrags=check("pageDrags").IsChecked==true;remoteInput=check("remoteInput").IsChecked==true;plusEnabled=check("plus").IsChecked==true;enabled=check("enabled").IsChecked==true;pause.Checked=!enabled;sensitivity=(int)slider.Value;
   keys=new Dictionary<string,string>(map);extra=new HashSet<string>(selection,StringComparer.OrdinalIgnoreCase);
   dirty=true;saveTimer.Stop();saveTimer.Start();
  };
  foreach(string n in new[]{"enabled","bg","visual","chrome","edge","tabs","plus","pageDrags","remoteInput"}){check(n).Checked+=delegate{changed();};check(n).Unchecked+=delegate{changed();};}
  slider.ValueChanged+=delegate{changed();};btn("browsers").Click+=delegate{changed();};
  settingsReload=delegate{
   if(dirty)flush();syncing=true;
   check("enabled").IsChecked=enabled;check("bg").IsChecked=background;check("visual").IsChecked=visual.Checked;check("chrome").IsChecked=chrome.Checked;check("edge").IsChecked=edge.Checked;check("tabs").IsChecked=tabs.Checked;check("plus").IsChecked=plusEnabled;check("pageDrags").IsChecked=pageDrags;check("remoteInput").IsChecked=remoteInput;slider.Value=sensitivity;
   selection.Clear();foreach(string item in extra)selection.Add(item);bool same=map.Count==keys.Count;foreach(var pair in keys){string previous;if(!map.TryGetValue(pair.Key,out previous)||previous!=pair.Value){same=false;break;}}if(!same){map=new Dictionary<string,string>(keys);refresh();}count();syncing=false;
  };
  btn("save").Click+=delegate{flush();if(inlineSettings)f.Hide();else f.Close();};
  btn("cancel").Click+=delegate{flush();if(inlineSettings)ExitMain();else f.Close();};
  f.Closed+=delegate{saveTimer.Dispose();};syncing=false;
  refresh();if(initiallyVisible)f.Show();else{new W.Interop.WindowInteropHelper(f).EnsureHandle();f.ApplyTemplate();f.Measure(new W.Size(f.Width,f.Height));f.Arrange(new W.Rect(0,0,f.Width,f.Height));f.UpdateLayout();try{
    settingsWarming=true;bool taskbar=f.ShowInTaskbar;f.ShowInTaskbar=false;f.ShowActivated=false;f.Opacity=0;f.Show();
    f.Dispatcher.Invoke(W.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{}));Application.DoEvents();f.Hide();f.Opacity=1;f.ShowActivated=true;f.ShowInTaskbar=taskbar;
   }catch{if(f.IsVisible)f.Hide();f.Opacity=1;f.ShowActivated=true;f.ShowInTaskbar=true;}finally{settingsWarming=false;if(settingsRequested){settingsRequested=false;f.Dispatcher.BeginInvoke(new Action(Settings));}}}
 }

 [DllImport("user32")]static extern bool GetWindowRect(IntPtr h,out Box rect);
 [StructLayout(LayoutKind.Sequential)]struct Box {public int L,T,R,B;}
 static Trail trail;
 static MenuItem visual=new MenuItem("显示轨迹和动作提示");

 delegate IntPtr Callback(int n,IntPtr m,IntPtr data);
 [DllImport("user32")] static extern IntPtr SetWindowsHookEx(int id,Callback cb,IntPtr mod,int tid);
 [DllImport("kernel32")] static extern IntPtr GetModuleHandle(string name);
 [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr h);
 [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h,int n,IntPtr m,IntPtr d);
 [DllImport("user32")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32")] static extern IntPtr WindowFromPoint(Point p);
 [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h,int f);
 [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32")] static extern int GetClassName(IntPtr h,StringBuilder b,int len);
 [DllImport("user32")] static extern void mouse_event(int flags,int x,int y,int data,IntPtr extra);
 [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
 [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr w);
 static Callback callback=Hook;
 static IntPtr hook,window;
 static bool active,wheel;
 static Point anchor,rightStart;
 static int step;
 static string path;
 static Form ui;
 static NotifyIcon tray;
 static MenuItem chrome=new MenuItem("Chrome"),edge=new MenuItem("Edge"),pause=new MenuItem("暂停"),tabs=new MenuItem("标签栏右击增强");
 static Dictionary<string,string> keys=new Dictionary<string,string>{
 {"U","{PGUP}"},{"D","{PGDN}"},{"L","%{LEFT}"},{"R","%{RIGHT}"},
 {"UL","^+{TAB}"},{"UR","^{TAB}"},{"DR","^w"},{"RU","^t"},{"RD","^r"},{"LD","{ESC}"},
 {"LU","%{F4}"},{"DL","@closeOthers"},{"ULDRU","@translate"}};
 static void Tip(string s){tray.ShowBalloonTip(1600,"Chark Gestures",s,ToolTipIcon.Info);}
 static readonly Dictionary<string,string> presets=new Dictionary<string,string>{
  {"firefox","Firefox"},{"brave","Brave"},{"vivaldi","Vivaldi"},{"opera","Opera / GX"},
  {"360se","360 安全浏览器"},{"360chrome","360 极速浏览器"},{"360chromex","360 极速浏览器 X"},
  {"qqbrowser","QQ 浏览器"},{"sogouexplorer","搜狗浏览器"},{"waterfox","Waterfox"},{"librewolf","LibreWolf"},{"zen","Zen Browser"}};
 static HashSet<string> extra=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 static bool Family(string cls){return cls.StartsWith("Chrome_WidgetWin_")||cls=="MozillaWindowClass"||cls=="360se6_Frame"||cls=="360chrome_Frame"||cls=="QQBrowser_WidgetWin_1";}
 static bool EnabledBrowser(string name,string cls,string full){
  if(!Family(cls))return false;
  if(name=="chrome")return chrome.Checked;
  if(name=="msedge")return edge.Checked;
  return (presets.ContainsKey(name)&&extra.Contains(name))||(!string.IsNullOrEmpty(full)&&extra.Contains(full));
 }
 static string EncodeBrowsers(){return Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n",extra)));}
 static void ReadBrowsers(string[] opts){
  var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  if(opts.Length>6)foreach(string item in Encoding.UTF8.GetString(Convert.FromBase64String(opts[6])).Split('\n'))
   if(presets.ContainsKey(item)||(Path.IsPathRooted(item)&&item.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)))set.Add(item);
  extra=set;
 }
 static void BrowserEditor(W.Window owner,HashSet<string> selection,C.CheckBox gc,C.CheckBox me){
  var w=new W.Window{Owner=owner,Title="浏览器管理",WindowStartupLocation=W.WindowStartupLocation.CenterOwner,Width=550,Height=610,MaxHeight=W.SystemParameters.WorkArea.Height,Background=Ink("#DFE5EE"),FontFamily=owner.FontFamily,FontSize=14.2,Foreground=Ink("#212326"),ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=false};
  w.Resources.MergedDictionaries.Add(owner.Resources);var root=new C.DockPanel{Margin=new W.Thickness(22)};w.Content=root;
  var title=new C.TextBlock{Text="启用手势的浏览器",FontSize=21,FontWeight=W.FontWeights.SemiBold};C.DockPanel.SetDock(title,C.Dock.Top);root.Children.Add(title);
  var tip=new C.TextBlock{Text="仅在勾选的浏览器前台生效。我们的右键手势优先处理；按 Shift 再右击保留原生菜单。标签栏增强取决于浏览器控件支持。",TextWrapping=W.TextWrapping.Wrap,Foreground=Ink("#586B89"),LineHeight=22,Margin=new W.Thickness(0,9,0,14)};C.DockPanel.SetDock(tip,C.Dock.Top);root.Children.Add(tip);
  var footer=new C.DockPanel{Margin=new W.Thickness(0,14,0,0)};C.DockPanel.SetDock(footer,C.Dock.Bottom);root.Children.Add(footer);
  var style=(W.Style)owner.FindResource(typeof(C.Button));
  var add=new C.Button{Content="＋ 添加浏览器",Style=style};footer.Children.Add(add);
  var done=new C.Button{Content="完成",Style=style,HorizontalAlignment=W.HorizontalAlignment.Right,Background=Ink("#3068ED"),Foreground=W.Media.Brushes.White};footer.Children.Add(done);
  var grid=new C.Primitives.UniformGrid{Columns=2};var scroll=new C.ScrollViewer{Content=grid,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto};root.Children.Add(scroll);
  var items=new Dictionary<string,C.CheckBox>(StringComparer.OrdinalIgnoreCase);
  Action<string,string,bool> row=(id,label,on)=>{
   var box=new C.CheckBox{Style=(W.Style)owner.FindResource(typeof(C.CheckBox)),Content=new C.TextBlock{Text=label,TextTrimming=W.TextTrimming.CharacterEllipsis,MaxWidth=156},IsChecked=on,ToolTip=Path.IsPathRooted(id)?id:id+".exe"};
   grid.Children.Add(new C.Border{Background=W.Media.Brushes.White,Padding=new W.Thickness(10,9,10,9),Margin=new W.Thickness(3),CornerRadius=new W.CornerRadius(9),Child=box});items.Add(id,box);
  };
  row("chrome","Google Chrome",gc.IsChecked==true);row("msedge","Microsoft Edge",me.IsChecked==true);
  foreach(var kv in presets)row(kv.Key,kv.Value,selection.Contains(kv.Key));
  foreach(string id in selection)if(!presets.ContainsKey(id))row(id,Path.GetFileName(id),true);
  add.Click+=delegate{
   var pick=new Microsoft.Win32.OpenFileDialog{Title="选择 Chromium 或 Firefox 系浏览器主程序",Filter="浏览器程序 (*.exe)|*.exe"};
   if(pick.ShowDialog(w)!=true)return;
   string file=pick.FileName,name=Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
   if(items.ContainsKey(name))items[name].IsChecked=true;
   else if(items.ContainsKey(file))items[file].IsChecked=true;
   else{row(file,Path.GetFileName(file),true);scroll.ScrollToEnd();}
  };
  done.Click+=delegate{
   selection.Clear();gc.IsChecked=items["chrome"].IsChecked;me.IsChecked=items["msedge"].IsChecked;
   foreach(var kv in items)if(kv.Key!="chrome"&&kv.Key!="msedge"&&kv.Value.IsChecked==true)selection.Add(kv.Key);
   w.DialogResult=true;
  };
  if(Environment.CommandLine.Contains("--uitest")){
   w.Show();w.UpdateLayout();var bitmap=new W.Media.Imaging.RenderTargetBitmap(550,610,96,96,W.Media.PixelFormats.Pbgra32);bitmap.Render(w);var png=new W.Media.Imaging.PngBitmapEncoder();png.Frames.Add(W.Media.Imaging.BitmapFrame.Create(bitmap));using(var output=File.Create("browsers.png"))png.Save(output);w.Close();
  }else w.ShowDialog();
 }

 static bool fixtureMode;
 static string fixtureLog;
 [DllImport("user32",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int count);
 static bool FixtureWindow(IntPtr w){var t=new StringBuilder(512);GetWindowText(w,t,t.Capacity);return t.ToString().Contains("CharkGestures QA");}
 static void FixtureLog(string line){if(!fixtureMode)return;try{File.AppendAllText(fixtureLog,DateTime.Now.ToString("HH:mm:ss.fff")+" "+line+Environment.NewLine);}catch{}}
 static bool Target(IntPtr h,Point p){return h!=IntPtr.Zero&&GetAncestor(WindowFromPoint(p),2)==h&&IsEnabledBrowserWindow(h);}
 static bool IsEnabledBrowserWindow(IntPtr h){
  if(h==IntPtr.Zero||(fixtureMode&&!FixtureWindow(h)))return false;
  string cls=WindowClass(h);if(!Family(cls))return false;
  string path=BrowserProcessPath(h);if(string.IsNullOrEmpty(path))return false;
  string name=Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
  return EnabledBrowser(name,cls,path);
 }
 sealed class Stroke {
  public double X,Y;
  public string Directions="";
  public bool Overflow;
  public Stroke(double x,double y){X=x;Y=y;}
  public void Add(double px,double py,double threshold){
   if(Overflow)return;
   double x=px-X,y=py-Y,ax=Math.Abs(x),ay=Math.Abs(y);
   char last=Directions.Length==0?'\0':Directions[Directions.Length-1];
   if(last!='\0'){
    bool horizontal=last=='L'||last=='R';
    double along=last=='R'?x:last=='L'?-x:last=='D'?y:-y;
    double across=horizontal?ay:ax;
    if(along>0&&across<along*1.35){X=px;Y=py;return;}
   }
   if(Math.Max(ax,ay)<threshold)return;
   char d=ax>ay?(x>0?'R':'L'):(y>0?'D':'U');
   if(d!=last){if(Directions.Length>=8){Overflow=true;return;}Directions+=d;}
   X=px;Y=py;
  }
 }
 static Stroke gesture;
 static bool overflow;
 static void Move(Point p){
  if(gesture==null)gesture=new Stroke(anchor.X,anchor.Y);
  gesture.Add(p.X,p.Y,step);path=gesture.Directions;overflow=gesture.Overflow;
  anchor=new Point((int)gesture.X,(int)gesture.Y);
 }
 static readonly Dictionary<string,string> advancedActions=new Dictionary<string,string>{
  {"%{F4}","关闭窗口"},{"@closeOthers","关闭其他标签"},{"^f","查找"},{"^+r","强制刷新"},{"^d","收藏页面"},{"^0","缩放复位"},{"^{HOME}","回到顶部"},{"^{END}","滚到底部"},{"^+t","恢复关闭的标签"},{"@disabled","禁用"},{"@translate","划词翻译"}
 };
 static void RegisterActions(){foreach(var a in advancedActions)Trail.names[a.Key]=a.Value;var old=new List<string>();foreach(string k in Trail.names.Keys)if(Regex.IsMatch(k,"^[UDLR]{1,8}$"))old.Add(k);foreach(string k in old)Trail.names.Remove(k);}
 static void CloseOtherTabs(IntPtr w){
  if(!CoreBrowser(w)||GetForegroundWindow()!=w||pause.Checked)return;long requestEpoch=Interlocked.Read(ref inputEpoch);
  ThreadPool.QueueUserWorkItem(delegate{
   try{
    var root=AutomationElement.FromHandle(w);AutomationElement selected=null;
    foreach(AutomationElement t in root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem))){
     var tc=t.Current;if(tc.ProcessId!=BrowserPid(w)||tc.IsOffscreen||(tc.ClassName!="EdgeTab"&&tc.ClassName!="Tab"))continue;
     object p;if(t.TryGetCurrentPattern(SelectionItemPattern.Pattern,out p)&&((SelectionItemPattern)p).Current.IsSelected){selected=t;break;}
    }
    if(selected==null){Later(delegate{Tip("未找到当前标签，已取消关闭其他标签");});return;}
    var target=selected;
    Later(delegate{
     if(GetForegroundWindow()!=w||pause.Checked||Control.ModifierKeys!=Keys.None||requestEpoch!=Interlocked.Read(ref inputEpoch))return;
     try{target.SetFocus();var focused=AutomationElement.FocusedElement;if(focused==null||!target.Equals(focused)){Tip("未能确认当前标签，操作取消");return;}Send(w,"+{F10}");}
     catch{Tip("浏览器未提供标签菜单");return;}
     var timer=new System.Windows.Forms.Timer{Interval=40};var sw=Stopwatch.StartNew();
     timer.Tick+=delegate{
      bool keep=true;try{if(GetForegroundWindow()!=w||pause.Checked||requestEpoch!=Interlocked.Read(ref inputEpoch)){keep=false;return;}if(sw.ElapsedMilliseconds>800){keep=false;Send(w,"{ESC}");Tip("未找到关闭其他标签菜单，操作已取消");return;}
       int bp=BrowserPid(w);var menus=new List<AutomationElement>();
       var mc=new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Menu),new PropertyCondition(AutomationElement.ProcessIdProperty,bp));
       foreach(AutomationElement item in AutomationElement.RootElement.FindAll(TreeScope.Children,mc))menus.Add(item);
       foreach(AutomationElement item in AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants,mc)){bool native=true;for(var node=item;node!=null;node=TreeWalker.RawViewWalker.GetParent(node)){if(node.Current.ControlType==ControlType.Document){native=false;break;}if(node.Current.NativeWindowHandle==w.ToInt32())break;}if(native)menus.Add(item);}
       foreach(AutomationElement item in menus){
        if(item.Current.ProcessId!=bp||item.Current.IsOffscreen)continue;
        foreach(AutomationElement m in item.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem))){
         if(m.Current.ProcessId!=BrowserPid(w)||m.Current.IsOffscreen||!m.Current.IsEnabled||!Regex.IsMatch(m.Current.Name??"",@"^(关闭其他标签页?|关闭其它标签页?|關閉其他分頁|Close other tabs)$",RegexOptions.IgnoreCase))continue;
         object inv;if(m.TryGetCurrentPattern(InvokePattern.Pattern,out inv)){keep=false;((InvokePattern)inv).Invoke();return;}
        }
       }
      }catch{keep=false;}finally{if(!keep){timer.Stop();timer.Dispose();}}
     };timer.Start();
    });
   }catch{Later(delegate{Tip("浏览器不支持关闭其他标签，未执行");});}
  });
 }
 static void Send(IntPtr w,string k){
  if(pause.Checked||GetForegroundWindow()!=w||Control.ModifierKeys!=Keys.None||k=="@disabled"||k=="@translate")return;if(k=="@closeOthers"){CloseOtherTabs(w);return;}SendKeys.SendWait(k);
 }
 static void Later(Action a){ui.BeginInvoke(new Action(delegate{try{a();}catch{Tip("未能完成操作");}}));}
 sealed class DragCapture {
  public IntPtr W;public Point Start;public int Distance;public bool Search;public long Epoch;
  public volatile bool Ready;public string Payload;
 }
 static DragCapture leftDrag;static long inputEpoch,lastHintTick;
 static Form dragHint;
 [DllImport("oleacc.dll")] static extern int AccessibleObjectFromPoint(Point p,[MarshalAs(UnmanagedType.Interface)]out Accessibility.IAccessible obj,[MarshalAs(UnmanagedType.Struct)]out object id);
 [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
 static bool CoreBrowser(IntPtr w){if(!Family(WindowClass(w)))return false;string name=BrowserProcessName(w);return name=="chrome"||name=="msedge";}
 static bool WithinDocument(AutomationElement e,int pid,bool allowLink){
  IntPtr w=GetForegroundWindow();if(w==IntPtr.Zero||BrowserPid(w)!=pid)return false;
  bool document=false;var root=AutomationElement.FromHandle(w);
  for(int i=0;i<40&&e!=null;i++,e=TreeWalker.RawViewWalker.GetParent(e)){
   var n=e.Current;
   if(!document&&(n.ControlType==ControlType.Edit||n.ControlType==ControlType.ComboBox||n.ControlType==ControlType.Tab||n.ControlType==ControlType.TabItem||n.ControlType==ControlType.ToolBar||(!allowLink&&n.ControlType==ControlType.Hyperlink)))return false;
   if(n.ControlType==ControlType.Document)document=true;
   if(e.Equals(root)||n.NativeWindowHandle==w.ToInt32())return document;
  }
  return false;
 }
 sealed class SelectionSnapshot {public IntPtr Window;public Point Point;public string Text;public W.Rect[] Regions;public long Epoch,When;}
 static volatile SelectionSnapshot selectionSnapshot;
 static int selectionBusy;
 static System.Windows.Forms.Timer selectionTimer;
 [DllImport("user32")]static extern short GetAsyncKeyState(int key);
 static void StartSelectionProbe(){
  selectionTimer=new System.Windows.Forms.Timer{Interval=100};
  selectionTimer.Tick+=delegate{
   if(!pageDrags||pause.Checked||active||(Control.ModifierKeys!=Keys.None&&Control.ModifierKeys!=Keys.Control)||(GetAsyncKeyState(1)&0x8000)!=0){selectionSnapshot=null;selectionGate.Reset();return;}
   IntPtr w=GetForegroundWindow();Point at=Cursor.Position;long epoch=Interlocked.Read(ref inputEpoch);
   if(!Family(WindowClass(w))){selectionSnapshot=null;selectionGate.Reset();return;}
   var prior=selectionSnapshot;bool has=prior!=null&&prior.Window==w&&prior.Epoch==epoch;
   if(!selectionGate.ShouldProbe(w,at,ProbeEpoch(epoch),MonotonicMs(),has))return;
   if(!DragBrowser(w)||!Target(w,at)){selectionSnapshot=null;return;}
   if(Interlocked.CompareExchange(ref selectionBusy,1,0)!=0)return;
   ThreadPool.QueueUserWorkItem(delegate{
    try{W.Rect[] regions;string value=SelectedText(at,BrowserPid(w),out regions);if(value!=null&&GetForegroundWindow()==w&&epoch==Interlocked.Read(ref inputEpoch)){FixtureLog("selection preflight valid length="+value.Length);selectionSnapshot=new SelectionSnapshot{Window=w,Point=at,Text=value,Regions=regions,Epoch=epoch,When=Stopwatch.GetTimestamp()};}else selectionSnapshot=null;}
    catch{selectionSnapshot=null;}finally{Interlocked.Exchange(ref selectionBusy,0);}
   });
  };selectionTimer.Start();
 }
 static string SnapshotAt(IntPtr w,Point p,long epoch){
  var c=selectionSnapshot;if(c==null||c.Window!=w||c.Epoch!=epoch-1||Stopwatch.GetTimestamp()-c.When>Stopwatch.Frequency*3/2)return null;
  bool inside=Math.Abs(c.Point.X-p.X)<=8&&Math.Abs(c.Point.Y-p.Y)<=8;
  if(c.Regions!=null)foreach(var rect in c.Regions)if(rect.Contains(new W.Point(p.X,p.Y))){inside=true;break;}
  if(!inside)return null;
  return c.Text;
 }
 static string SelectedText(Point p,int pid){W.Rect[] r;return SelectedText(p,pid,out r);}
 static string SelectedText(Point p,int pid,out W.Rect[] regions){regions=null;
  var hit=AutomationElement.FromPoint(new W.Point(p.X,p.Y));
  if(hit==null||!WithinDocument(hit,pid,false))return null;
  for(var el=hit;el!=null;el=TreeWalker.RawViewWalker.GetParent(el)){
   object pat;if(!el.TryGetCurrentPattern(TextPattern.Pattern,out pat)){if(el.Current.ControlType==ControlType.Document)break;continue;}
   var text=(TextPattern)pat;TextPatternRange pt=null;
   try{pt=text.RangeFromPoint(new W.Point(p.X,p.Y));}catch{}
   foreach(var sel in text.GetSelection()){
    bool within=false;
    if(pt!=null)try{within=sel.CompareEndpoints(TextPatternRangeEndpoint.Start,pt,TextPatternRangeEndpoint.Start)<=0&&sel.CompareEndpoints(TextPatternRangeEndpoint.End,pt,TextPatternRangeEndpoint.Start)>0;}catch{}
    if(!within)try{foreach(var rect in sel.GetBoundingRectangles())if(rect.Contains(new W.Point(p.X,p.Y))){within=true;break;}}catch{}
    if(within){string value=sel.GetText(2049);if(value!=null&&value.Length<=2048){try{regions=sel.GetBoundingRectangles();}catch{}return NormalizeQuery(value);}}
   }
   if(el.Current.ControlType==ControlType.Document)break;
  }
  return null;
 }
 static string LinkAt(Point p,int pid){
  var hit=AutomationElement.FromPoint(new W.Point(p.X,p.Y));
  if(hit==null||!WithinDocument(hit,pid,true))return null;
  for(var el=hit;el!=null;el=TreeWalker.RawViewWalker.GetParent(el)){
   var c=el.Current;if(c.ControlType==ControlType.Document)break;
   if(c.ControlType==ControlType.Hyperlink){
    object raw;if(el.TryGetCurrentPattern(ValuePattern.Pattern,out raw)){var url=((ValuePattern)raw).Current.Value;if(Valid(url??""))return url;}
    break;
   }
  }
  // Chromium may expose the link URL through MSAA on the parent accessible, not the glyph under the pointer.
  Accessibility.IAccessible acc=null;object child;
  if(AccessibleObjectFromPoint(p,out acc,out child)!=0||acc==null)return null;
  try{
   for(int i=0;i<10&&acc!=null;i++){
    var role=acc.get_accRole(child);
    if(role is int&&(int)role==0x1e){string url=acc.get_accValue(child);return Valid(url??"")?url:null;}
    if(role is int&&(int)role==0x0f)return null;
    var parent=acc.accParent as Accessibility.IAccessible;if(parent==null||ReferenceEquals(parent,acc))break;
    var former=acc;acc=parent;child=0;if(Marshal.IsComObject(former))Marshal.ReleaseComObject(former);
   }
  }catch{}finally{if(acc!=null&&Marshal.IsComObject(acc))Marshal.ReleaseComObject(acc);}
  return null;
 }
 static bool DragBrowser(IntPtr w){
  if(w==IntPtr.Zero||!Family(WindowClass(w)))return false;if(CoreBrowser(w))return true;
  if(w==IntPtr.Zero)return false;var c=new StringBuilder(128);GetClassName(w,c,c.Capacity);
  return c.ToString().StartsWith("Chrome_WidgetWin_")||c.ToString()=="360se6_Frame"||c.ToString()=="360chrome_Frame"||c.ToString()=="QQBrowser_WidgetWin_1";
 }
 static bool BrowserBoundsContains(IntPtr w,Point p){Box r;return GetWindowRect(w,out r)&&p.X>=r.L&&p.X<r.R&&p.Y>=r.T&&p.Y<r.B;}
 [StructLayout(LayoutKind.Sequential)]struct KeyInput {public ushort vk,scan;public uint flags,time;public UIntPtr extra;}
 [StructLayout(LayoutKind.Sequential)]struct MouseInput {public int x,y;public uint data,flags,time;public UIntPtr extra;}
 [StructLayout(LayoutKind.Explicit)]struct InputUnion {[FieldOffset(0)]public KeyInput key;[FieldOffset(0)]public MouseInput mouse;}
 [StructLayout(LayoutKind.Sequential)]struct NativeInput {public uint type;public InputUnion union;}
 [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint n,NativeInput[] input,int size);
 static bool TypeUnicode(string value){
  if(string.IsNullOrEmpty(value)||value.Length>8192)return false;
  var a=new NativeInput[value.Length*2];for(int i=0;i<value.Length;i++){a[i*2].type=a[i*2+1].type=1;a[i*2].union.key.scan=a[i*2+1].union.key.scan=value[i];a[i*2].union.key.flags=4;a[i*2+1].union.key.flags=6;}
  return SendInput((uint)a.Length,a,Marshal.SizeOf(typeof(NativeInput)))==(uint)a.Length;
 }
 static string NormalizeQuery(string value){
  if(string.IsNullOrWhiteSpace(value)||value.Length>2048)return null;
  string clean=Regex.Replace(value,@"[\s\p{C}]+"," ").Trim();return clean.Length==0?null:clean;
 }
 static bool DragDistanceMatch(DragCapture c,Point p){
  if(c==null)return false;
  double dx=p.X-c.Start.X,dy=p.Y-c.Start.Y;
  if(dx*dx+dy*dy<(double)c.Distance*c.Distance)return false;
  return !c.Search||dx>=c.Distance&&dx>Math.Abs(dy);
 }
 static bool DragMatch(DragCapture c,Point p){
  return c!=null&&c.Ready&&!string.IsNullOrEmpty(c.Payload)&&DragDistanceMatch(c,p);
 }
 static bool WaitForDragCapture(DragCapture c,int timeoutMs,Func<bool> valid){
  var elapsed=Stopwatch.StartNew();
  while(!c.Ready&&elapsed.ElapsedMilliseconds<timeoutMs&&valid())Thread.Sleep(10);
  return valid()&&c.Ready&&!string.IsNullOrEmpty(c.Payload);
 }
 static void HideDragHint(){if(dragHint!=null&&dragHint.Visible)dragHint.Hide();}
 static void CancelLeft(){leftDrag=null;HideDragHint();}
 sealed class DragHintWindow:Form {
  public DragHintWindow(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;BackColor=Color.FromArgb(10,37,73);ForeColor=Color.White;Opacity=.93;DoubleBuffered=true;Size=new Size(240,42);}
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x080800A0;return c;}}
  protected override void OnPaint(PaintEventArgs e){using(var f=new Font("Microsoft YaHei UI",16*DeviceDpi/96f,FontStyle.Bold,GraphicsUnit.Pixel))TextRenderer.DrawText(e.Graphics,Text,f,ClientRectangle,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}
 }
 static void ShowDragHint(DragCapture c,Point p){
  if(!visual.Checked)return;
  if(dragHint==null)dragHint=new DragHintWindow();
  dragHint.Text=c.Search?"在新标签页搜索":"在新标签页打开链接";
  var area=Screen.FromPoint(p).WorkingArea;
  float scale=Math.Max(1,GetDpiForWindow(c.W)/96f);var hintSize=new Size((int)(210*scale),(int)(42*scale));if(dragHint.Size!=hintSize||dragHint.Region==null){dragHint.Size=hintSize;using(var gp=new System.Drawing.Drawing2D.GraphicsPath()){float r=26*scale,w=dragHint.Width,h=dragHint.Height;gp.AddArc(0,0,r,r,180,90);gp.AddArc(w-r,0,r,r,270,90);gp.AddArc(w-r,h-r,r,r,0,90);gp.AddArc(0,h-r,r,r,90,90);gp.CloseFigure();var old=dragHint.Region;dragHint.Region=new Region(gp);if(old!=null)old.Dispose();}}dragHint.Location=new Point(Math.Max(area.Left,Math.Min(p.X+16,area.Right-dragHint.Width)),Math.Max(area.Top,Math.Min(p.Y-55,area.Bottom-dragHint.Height)));
  if(!dragHint.Visible)dragHint.Show();dragHint.Invalidate();
 }
 static void HandleLeft(int msg,Point p){
  if(msg==513){
   CancelLeft();
   if(!pageDrags||pause.Checked||active)return;
   var flags=Control.ModifierKeys;if(flags!=Keys.None&&flags!=Keys.Control)return;
   IntPtr w=GetForegroundWindow();if(!DragBrowser(w)||!Target(w,p))return;
   var c=new DragCapture{W=w,Start=p,Search=false,Distance=Math.Max(6,(int)GetDpiForWindow(w)*sensitivity/96),Epoch=inputEpoch};
   leftDrag=c;var snap=SnapshotAt(w,p,c.Epoch);if(!string.IsNullOrEmpty(snap)){c.Search=true;c.Payload=snap;c.Ready=true;FixtureLog("pre-existing selection captured, modifier="+flags);return;}
   // Never classify a new ordinary text selection as a search after mouse down.
   c.Search=flags==Keys.Control||fixtureSearchMode;FixtureLog("left down search="+c.Search);ThreadPool.QueueUserWorkItem(delegate{
    try{if(GetForegroundWindow()!=c.W){c.Ready=true;return;}
     int pid=BrowserPid(c.W);c.Payload=c.Search?SelectedText(c.Start,pid):LinkAt(c.Start,pid);
     c.Ready=true;FixtureLog("capture ready valid="+(!string.IsNullOrEmpty(c.Payload))+" length="+(c.Payload??"").Length);
    }catch{c.Ready=true;FixtureLog("capture ready valid="+(!string.IsNullOrEmpty(c.Payload))+" length="+(c.Payload??"").Length);}
   });
   return;
  }
  var current=leftDrag;if(current==null)return;
  if(pause.Checked||GetForegroundWindow()!=current.W||!BrowserBoundsContains(current.W,p)){CancelLeft();return;}
  if(msg==512){long now=Stopwatch.GetTimestamp();if(now-lastHintTick<Stopwatch.Frequency/60)return;lastHintTick=now;Later(delegate{if(leftDrag!=current)return;if(DragMatch(current,p))ShowDragHint(current,p);else HideDragHint();});return;}
  if(msg==514){
   bool moved=DragDistanceMatch(current,p);FixtureLog("left up moved="+moved+" ready="+current.Ready);CancelLeft();if(!moved)return;
   ThreadPool.QueueUserWorkItem(delegate{
    try{Func<bool> live=delegate{return current.Epoch==Interlocked.Read(ref inputEpoch)&&GetForegroundWindow()==current.W;};if(!WaitForDragCapture(current,850,live)){FixtureLog("capture expired, cancelled or invalid");return;}FixtureLog("capture accepted after release");var end=AutomationElement.FromPoint(new W.Point(p.X,p.Y));if(!WithinDocument(end,BrowserPid(current.W),true)){FixtureLog("end outside document");return;}FixtureLog("end in document");
     Later(delegate{if(current.Epoch==Interlocked.Read(ref inputEpoch)&&!pause.Checked&&pageDrags&&GetForegroundWindow()==current.W)OpenDestination(current.W,current.Payload,current.Search?2:1,null);});
    }catch{}
   });
  }
 }
 static bool Omnibox(IntPtr w,AutomationElement f){
  if(f==null)return false;try{var c=f.Current;if(c.ProcessId!=BrowserPid(w)||c.ControlType!=ControlType.Edit)return false;
   if(c.ClassName=="OmniboxViewViews")return true;
   if(!Regex.IsMatch(c.Name,"地址|Address|搜索或输入",RegexOptions.IgnoreCase))return false;
   for(var e=TreeWalker.RawViewWalker.GetParent(f);e!=null;e=TreeWalker.RawViewWalker.GetParent(e)){if(e.Current.ControlType==ControlType.Document)return false;if(e.Current.ControlType==ControlType.ToolBar)return true;if(e.Current.ControlType==ControlType.Window)break;}
  }catch{}return false;
 }
 static AutomationElement SelectedBrowserTab(IntPtr w){
  try{var root=AutomationElement.FromHandle(w);var all=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem));
   foreach(AutomationElement e in all){var c=e.Current;if(c.ProcessId!=BrowserPid(w)||c.ClassName!="Tab"&&c.ClassName!="EdgeTab")continue;object obj;if(e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out obj)&&((SelectionItemPattern)obj).Current.IsSelected)return e;}
  }catch{}return null;
 }
 static void OpenDestination(IntPtr w,string raw,int mode,uint? clipSequence){
  if(mode!=1&&mode!=2||string.IsNullOrEmpty(raw)||(mode==1&&!Valid(raw.Trim())))return;
  string text=mode==1?raw.Trim():NormalizeQuery(raw);
  if(string.IsNullOrEmpty(text))return;
  FixtureLog("OpenDestination begin mode="+mode);var elapsed=Stopwatch.StartNew();long epoch=inputEpoch;int phase=0;AutomationElement field=null;AutomationElement originalTab=SelectedBrowserTab(w);
  var timer=new System.Windows.Forms.Timer{Interval=15};
  timer.Tick+=delegate{
   timer.Stop();bool repeat=false;
   try{
    if(epoch!=inputEpoch||pause.Checked||GetForegroundWindow()!=w||(clipSequence.HasValue&&GetClipboardSequenceNumber()!=clipSequence.Value))return;
    if(elapsed.ElapsedMilliseconds>2500){Tip(phase<=1?"未能确认新标签，已取消导航。":phase==2?"新标签地址栏未就绪，已取消输入。":"新标签输入未确认，未提交导航。");return;}
    if(Control.ModifierKeys!=Keys.None){repeat=true;return;}
    if(phase==0){FixtureLog("create foreground tab before any input");Send(w,"^t");phase=1;repeat=true;return;}
    if(phase==1){var selected=SelectedBrowserTab(w);if(originalTab!=null&&(selected==null||originalTab.Equals(selected))){repeat=true;return;}var focused=AutomationElement.FocusedElement;if(!Omnibox(w,focused)){repeat=true;return;}if(originalTab==null){object current;if(!focused.TryGetCurrentPattern(ValuePattern.Pattern,out current)){repeat=true;return;}var valueNow=((ValuePattern)current).Current.Value;if(!string.IsNullOrWhiteSpace(valueNow)&&!Regex.IsMatch(valueNow,@"^(chrome|edge|about)://?newtab/?$|^about:blank$",RegexOptions.IgnoreCase)){repeat=true;return;}}if(mode==2){Send(w,"^k");phase=2;repeat=true;return;}phase=2;}
    var f=AutomationElement.FocusedElement;if(!Omnibox(w,f)){repeat=true;return;}FixtureLog("omnibox ready phase="+phase);
    object value;if(!f.TryGetCurrentPattern(ValuePattern.Pattern,out value)){Tip("当前浏览器地址栏不支持安全输入");return;}
    var v=(ValuePattern)value;
    if(phase==2){if(v.Current.IsReadOnly)return;field=f;bool set=false;
     if(mode==1){try{v.SetValue(text);set=MatchesClip(v.Current.Value,raw,mode);}catch{}}
     if(!set){if(mode==1)Send(w,"^a");if(!Omnibox(w,AutomationElement.FocusedElement)||!TypeUnicode(text))return;}FixtureLog(set?"atomic value set in new tab":"input into new tab only");phase=3;repeat=true;return;}
    if(field==null||!MatchesClip(v.Current.Value,raw,mode)){FixtureLog("omnibox value not ready length="+(v.Current.Value??"").Length+" sameElement="+(field!=null&&field.Equals(f)));repeat=true;return;}
    var confirmed=AutomationElement.FocusedElement;if(Omnibox(w,confirmed)&&GetForegroundWindow()==w){object actual;if(confirmed.TryGetCurrentPattern(ValuePattern.Pattern,out actual)&&MatchesClip(((ValuePattern)actual).Current.Value,raw,mode)){FixtureLog("submit Enter on new tab");Send(w,"{ENTER}");return;}}repeat=true;
   }catch{Tip("浏览器导航失败，已取消操作；请确认新标签与地址栏状态。");}
   finally{if(repeat)timer.Start();else timer.Dispose();}
  };timer.Start();
 }

 // Browser context menus can be separate owned popup HWNDs; do not lose the
 // real browser just because foreground/hit belongs to that menu.
 [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,uint command);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
 [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint threadId,ref GuiThreadInfo info);
 [StructLayout(LayoutKind.Sequential)]struct GuiThreadInfo{public uint size,flags;public IntPtr active,focus,capture,menuOwner,moveSize,caret;public Box caretRect;}
 delegate bool WindowEnumerator(IntPtr hwnd,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumWindows(WindowEnumerator call,IntPtr data);
 static string WindowClass(IntPtr hwnd){if(hwnd==IntPtr.Zero)return "";var c=new StringBuilder(128);GetClassName(hwnd,c,c.Capacity);return c.ToString();}
 static bool MenuPopupClass(string c){return c=="#32768"||c=="Chrome_WidgetWin_2"||c=="MozillaDropShadowWindowClass";}
 [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetMenuWindowLong(IntPtr h,int index);
 static bool ContextPopupStyle(string cls,long style,long exStyle){return MenuPopupClass(cls)||(cls.StartsWith("Chrome_WidgetWin_")&&(style&0x80000000L)!=0&&(exStyle&0x80L)!=0&&(exStyle&0x08000000L)!=0);}
 static bool ContextPopupWindow(IntPtr h){return h!=IntPtr.Zero&&ContextPopupStyle(WindowClass(h),GetMenuWindowLong(h,-16).ToInt64(),GetMenuWindowLong(h,-20).ToInt64());}
 static bool OwnedBy(IntPtr child,IntPtr owner){
  if(child==IntPtr.Zero||owner==IntPtr.Zero||child==owner)return false;
  for(int i=0;i<12&&child!=IntPtr.Zero;i++){child=GetWindow(child,4);if(child==owner)return true;}
  return false;
 }
 static bool NativeMenuActive(IntPtr browser){
  int pid;uint tid=(uint)GetWindowThreadProcessId(browser,out pid);if(tid==0)return false;var g=new GuiThreadInfo{size=(uint)Marshal.SizeOf(typeof(GuiThreadInfo))};
  return GetGUIThreadInfo(tid,ref g)&&(g.flags&(4u|16u))!=0&&(g.flags&8u)==0&&(g.menuOwner==browser||GetAncestor(g.menuOwner,2)==browser||OwnedBy(g.menuOwner,browser));
 }
 static bool MenuRelated(IntPtr popup,IntPtr browser){return popup!=IntPtr.Zero&&browser!=IntPtr.Zero&&popup!=browser&&IsWindow(popup)&&ContextPopupWindow(popup)&&(OwnedBy(popup,browser)||GetAncestor(popup,3)==browser||(NativeMenuActive(browser)&&WindowClass(popup)=="#32768"&&BrowserPid(popup)==BrowserPid(browser)));}
 static bool SameBrowserForeground(IntPtr w){IntPtr f=GetForegroundWindow();return f==w||MenuRelated(f,w);}
 static IntPtr BrowserFromMenu(IntPtr root){
  if(!ContextPopupWindow(root))return root;if(root!=IntPtr.Zero&&GetWindow(root,4)==IntPtr.Zero&&Family(WindowClass(root)))return root;
  for(int i=0;i<12&&root!=IntPtr.Zero;i++){root=GetWindow(root,4);if(root!=IntPtr.Zero&&Family(WindowClass(root))&&!ContextPopupWindow(root))return root;}
  return IntPtr.Zero;
 }
 static IntPtr FindBrowserMenu(IntPtr browser){
  if(NativeMenuActive(browser))return browser;
  IntPtr found=IntPtr.Zero;int pid=BrowserPid(browser);EnumWindows((h,data)=>{if(h!=browser&&IsWindowVisible(h)&&BrowserPid(h)==pid&&MenuRelated(h,browser)){found=h;return false;}return true;},IntPtr.Zero);return found;
 }
 static bool GestureTarget(Point p,out IntPtr browser,out IntPtr menu){
  browser=IntPtr.Zero;menu=IntPtr.Zero;var fg=GetForegroundWindow();var hit=GetAncestor(WindowFromPoint(p),2);
  var candidate=BrowserFromMenu(hit);if(candidate==IntPtr.Zero&&MenuRelated(hit,fg))candidate=fg;if(candidate==IntPtr.Zero||!SameBrowserForeground(candidate)||!IsEnabledBrowserWindow(candidate))return false;
  if(hit!=candidate&&!MenuRelated(hit,candidate))return false;
  browser=candidate;menu=hit!=candidate?hit:fg!=candidate?fg:FindBrowserMenu(candidate);return true;
 }
 static bool RightMenuStillOpen(IntPtr browser,IntPtr menu){
  return NativeMenuActive(browser)||(menu!=browser&&MenuRelated(menu,browser)&&IsWindowVisible(menu))||FindBrowserMenu(browser)!=IntPtr.Zero;
 }
 static void CloseBrowserContextMenu(IntPtr browser,IntPtr menu){
  if(menu==IntPtr.Zero||!SameBrowserForeground(browser)||!RightMenuStillOpen(browser,menu)||Control.ModifierKeys!=Keys.None)return;
  // Send only Escape to a verified browser/menu foreground; never click menu items.
  var input=new NativeInput[2];input[0].type=input[1].type=1;input[0].union.key.vk=input[1].union.key.vk=0x1B;input[1].union.key.flags=2;
  SendInput(2,input,Marshal.SizeOf(typeof(NativeInput)));
 }
 static readonly IntPtr ReplayMarker=(IntPtr)0x43475247;
 static IntPtr rightMenu;
 static bool rightMenuDismissQueued;
 static void QueueMenuDismiss(IntPtr w){
  if(rightMenu==IntPtr.Zero||rightMenuDismissQueued)return;rightMenuDismissQueued=true;var menu=rightMenu;
  long epoch=Interlocked.Read(ref inputEpoch);Later(delegate{if(epoch==Interlocked.Read(ref inputEpoch)&&SameBrowserForeground(w))CloseBrowserContextMenu(w,menu);});
 }
 static void ReplayMenuRightClick(IntPtr w,Point p,int tolerance,long epoch){
  Later(delegate{Point now=Cursor.Position;IntPtr hit=GetAncestor(WindowFromPoint(now),2);
   if(active||pause.Checked||Interlocked.Read(ref inputEpoch)!=epoch||!SameBrowserForeground(w)||Math.Abs(now.X-p.X)>tolerance||Math.Abs(now.Y-p.Y)>tolerance||(hit!=w&&!MenuRelated(hit,w)))return;
   mouse_event(8,0,0,0,ReplayMarker);mouse_event(16,0,0,0,ReplayMarker);
  });
 }
 static void DispatchRightGesture(IntPtr w,Point start,Point end,long epoch,string action,IntPtr menu){
  Action run=delegate{if(action=="@translate")TranslateSelection(w,start,end,epoch);else Send(w,action);};
  if(menu==IntPtr.Zero){Later(delegate{if(!active&&epoch==Interlocked.Read(ref inputEpoch)&&GetForegroundWindow()==w)run();});return;}
  Later(delegate{
   if(active||pause.Checked||epoch!=Interlocked.Read(ref inputEpoch)||!SameBrowserForeground(w))return;
   CloseBrowserContextMenu(w,menu);
   var timer=new System.Windows.Forms.Timer{Interval=24};var sw=Stopwatch.StartNew();timer.Tick+=delegate{
    bool keep=false;try{
     if(active||pause.Checked||epoch!=Interlocked.Read(ref inputEpoch)||!SameBrowserForeground(w)||Control.ModifierKeys!=Keys.None||sw.ElapsedMilliseconds>=450)return;
     if(GetForegroundWindow()!=w||RightMenuStillOpen(w,menu)){keep=true;return;}
     if(GetAncestor(WindowFromPoint(end),2)==w){FixtureLog("menu recovered, dispatching gesture");run();}
    }finally{if(!keep){timer.Stop();timer.Dispose();}}
   };timer.Start();
  });
 }
 static int GestureMenuTest(){
  if(!MenuPopupClass("#32768")||!MenuPopupClass("Chrome_WidgetWin_2")||MenuPopupClass("Chrome_WidgetWin_1")||MenuPopupClass("Notepad"))return 147;
  if(!ContextPopupStyle("Chrome_WidgetWin_1",0x96000000L,0x08200088L)||ContextPopupStyle("Chrome_WidgetWin_1",0x16CF0000L,0x00200100L)||ContextPopupStyle("Notepad",0x96000000L,0x08200088L))return 155;
  if(BrowserFromMenu(IntPtr.Zero)!=IntPtr.Zero||OwnedBy(IntPtr.Zero,(IntPtr)1)||MenuRelated(IntPtr.Zero,(IntPtr)1))return 148;
  return 0;
 }

 // Fast path is identical to 0.4.16. Only examine native menu ownership when
 // the original foreground + hit test fails, and probe open menus off the hook.
 static bool TryOwnedMenuTarget(Point p,IntPtr fg,out IntPtr browser,out IntPtr menu){
  browser=IntPtr.Zero;menu=IntPtr.Zero;
  try{
   IntPtr hit=GetAncestor(WindowFromPoint(p),2);
   IntPtr candidate=IntPtr.Zero;
   if(hit!=IntPtr.Zero&&hit!=fg&&MenuRelated(hit,fg))candidate=fg;
   else if(hit!=IntPtr.Zero&&hit==fg)candidate=BrowserFromMenu(hit);
   else if(hit!=IntPtr.Zero&&MenuRelated(fg,hit))candidate=hit;
   else if(hit!=IntPtr.Zero)candidate=BrowserFromMenu(hit);
   if(candidate==IntPtr.Zero||!SameBrowserForeground(candidate)||!IsEnabledBrowserWindow(candidate))return false;
   if(hit!=candidate&&!MenuRelated(hit,candidate))return false;
   if(fg!=candidate&&!MenuRelated(fg,candidate))return false;
   menu=hit!=candidate?hit:fg!=candidate?fg:IntPtr.Zero;
   if(menu==IntPtr.Zero)return false;
   browser=candidate;return true;
  }catch{return false;}
 }
 static IntPtr lastNativeRightClickBrowser;
 static bool rightMenuPossible;
 static bool menuProbeQueued;
 static void ProbeAndDismissMenu(IntPtr w,long epoch){
  if(!rightMenuPossible||menuProbeQueued)return;menuProbeQueued=true;IntPtr known=rightMenu;
  Later(delegate{
   if(!active||window!=w||epoch!=Interlocked.Read(ref inputEpoch))return;
   try{
    if(!SameBrowserForeground(w))return;var menu=known!=IntPtr.Zero&&RightMenuStillOpen(w,known)?known:FindBrowserMenu(w);
    if(menu!=IntPtr.Zero){rightMenu=menu;CloseBrowserContextMenu(w,menu);}
   }catch{} // a menu probe must never disable normal gestures
  });
 }
 static bool IsSameBrowserPoint(IntPtr w,Point p,IntPtr menu){
  var hit=GetAncestor(WindowFromPoint(p),2);if(hit==w)return true;
  try{return menu!=IntPtr.Zero&&MenuRelated(hit,w);}catch{return false;}
 }
 static bool SafeForeground(IntPtr w,bool possible){
  if(GetForegroundWindow()==w)return true;
  try{return possible&&SameBrowserForeground(w);}catch{return false;}
 }
 static void DispatchAfterPossibleMenu(IntPtr w,Point start,Point end,long epoch,string action,IntPtr known){
  Later(delegate{
   if(active||pause.Checked||epoch!=Interlocked.Read(ref inputEpoch)||!SafeForeground(w,true))return;
   IntPtr menu=IntPtr.Zero;
   try{menu=known!=IntPtr.Zero&&RightMenuStillOpen(w,known)?known:FindBrowserMenu(w);}catch{}
   if(menu==IntPtr.Zero){
    if(GetForegroundWindow()==w&&GetAncestor(WindowFromPoint(end),2)==w){if(action=="@translate")TranslateSelection(w,start,end,epoch);else Send(w,action);}
    return;
   }
   try{CloseBrowserContextMenu(w,menu);}catch{return;}
   var timer=new System.Windows.Forms.Timer{Interval=24};var sw=Stopwatch.StartNew();
   timer.Tick+=delegate{bool keep=false;try{
    if(active||pause.Checked||epoch!=Interlocked.Read(ref inputEpoch)||!SafeForeground(w,true)||Control.ModifierKeys!=Keys.None||sw.ElapsedMilliseconds>=450)return;
    if(GetForegroundWindow()!=w||RightMenuStillOpen(w,menu)){keep=true;return;}
    if(GetAncestor(WindowFromPoint(end),2)==w){FixtureLog("native menu dismissed; dispatch action");if(action=="@translate")TranslateSelection(w,start,end,epoch);else Send(w,action);}
   }catch{}finally{if(!keep){timer.Stop();timer.Dispose();}}};
   timer.Start();
  });
 }
 static IntPtr Hook(int n,IntPtr m,IntPtr d){
  // Keep the production mouse hook path as small and predictable as v0.4.16.
  try{
   if(n<0)return CallNextHookEx(hook,n,m,d);Interlocked.Increment(ref hookEvents);int msg=m.ToInt32();int flags=Marshal.ReadInt32(d,12);IntPtr extraInfo=(flags&1)!=0?Marshal.ReadIntPtr(d,IntPtr.Size==8?24:20):IntPtr.Zero;bool physical=AcceptMouseInput(flags,extraInfo,remoteInput,fixtureMode);if(!physical&&(msg==513||msg==516)&&extraInfo!=ReplayMarker)Interlocked.Increment(ref ignoredInjected);
   bool replay=(flags&1)!=0&&extraInfo==ReplayMarker;
   if(replay)return CallNextHookEx(hook,n,m,d);
   if(physical&&(msg==513||msg==516||msg==519||msg==523)){
    Interlocked.Increment(ref inputEpoch);if(msg!=516)lastNativeRightClickBrowser=IntPtr.Zero;
    try{DismissTranslationOnOutsideClick(new Point(Marshal.ReadInt32(d),Marshal.ReadInt32(d,4)));}catch{} // optional UI must never interrupt gesture recognition
   }
   if(physical&&(msg==513||msg==514||(msg==512&&leftDrag!=null))){var q=new Point(Marshal.ReadInt32(d),Marshal.ReadInt32(d,4));HandleLeft(msg,q);}
   if(physical&&(active||msg==516)){
    Point p=new Point(Marshal.ReadInt32(d),Marshal.ReadInt32(d,4));
    if(msg==516){
     Interlocked.Increment(ref rightAttempts);CancelLeft();active=false;window=GetForegroundWindow();rightMenu=IntPtr.Zero;rightMenuPossible=false;menuProbeQueued=false;
     if(!pause.Checked&&Control.ModifierKeys==Keys.None){
      bool normal=Target(window,p); // original trusted foreground/root test
      IntPtr candidate=IntPtr.Zero,menu=IntPtr.Zero;
      if(normal||((Family(WindowClass(window))||ContextPopupWindow(window))&&TryOwnedMenuTarget(p,window,out candidate,out menu))){Interlocked.Increment(ref rightAccepted);
       if(!normal){window=candidate;rightMenu=menu;}
       rightMenuPossible=rightMenu!=IntPtr.Zero||lastNativeRightClickBrowser==window;
       FixtureLog("right target: "+(normal?"normal":"owned menu")+" menu="+rightMenu);
       step=Math.Max(6,(int)GetDpiForWindow(window)*sensitivity/96);
       if(visual.Checked)trail.Begin(p);active=true;wheel=false;path="";overflow=false;gesture=new Stroke(p.X,p.Y);anchor=rightStart=p;return (IntPtr)1;
      }
     }
    }else if(active){
     IntPtr w=window;
     if(msg==512){Move(p);if(rightMenuPossible&&(path!=""||overflow))ProbeAndDismissMenu(w,Interlocked.Read(ref inputEpoch));if(!wheel&&visual.Checked)trail.Add(p);}
     if(msg==522){
      wheel=true;string k=Marshal.ReadInt32(d,8)>0?"^+{TAB}":"^{TAB}";
      if(rightMenuPossible)DispatchAfterPossibleMenu(w,rightStart,p,Interlocked.Read(ref inputEpoch),k,rightMenu);else Later(delegate{Send(w,k);});return (IntPtr)1;
     }
     if(msg==517){
      active=false;Move(p);Later(delegate{if(!active)trail.End();});
      IntPtr menu=rightMenu;bool possible=rightMenuPossible;rightMenu=IntPtr.Zero;rightMenuPossible=false;menuProbeQueued=false;
      if(!wheel&&SafeForeground(w,possible)&&IsSameBrowserPoint(w,p,menu)){
       string k;long epoch=Interlocked.Read(ref inputEpoch);Point start=rightStart;
       if(path==""&&fixtureMenuRecoveryMode){var stroke=new Stroke(start.X,start.Y);stroke.Add(start.X+40,start.Y,20);stroke.Add(start.X+40,start.Y-40,20);path=stroke.Directions;FixtureLog("fixture synthetic stroke="+path);if(TryGestureBinding(keys,path,out k)){if(possible)DispatchAfterPossibleMenu(w,start,p,epoch,k,menu);else Later(delegate{Send(w,k);});}}
       else if(path==""&&fixtureTranslationMode){Later(delegate{TranslateSelection(w,start,p,epoch);});}
       else if(path==""){lastNativeRightClickBrowser=w;if(menu!=IntPtr.Zero)ReplayMenuRightClick(w,p,Math.Max(5,step/2),epoch);else Click(w,p,Math.Max(5,step/2));}
       else if(!overflow&&TryGestureBinding(keys,path,out k)){
        lastNativeRightClickBrowser=IntPtr.Zero;
        if(possible)DispatchAfterPossibleMenu(w,start,p,epoch,k,menu);
        else if(k=="@translate"){Later(delegate{TranslateSelection(w,start,p,epoch);});}
        else Later(delegate{Send(w,k);});
       }
      }
      return (IntPtr)1;
     }
    }
   }
  }catch{active=false;rightMenu=IntPtr.Zero;rightMenuPossible=false;menuProbeQueued=false;try{Later(delegate{if(!active)trail.End();});}catch{}}
  return CallNextHookEx(hook,n,m,d);
 }
 // Only accept controls outside the web document, inside this browser window.
 static int BrowserPid(IntPtr w){int pid;GetWindowThreadProcessId(w,out pid);return pid;}
 static AutomationElement NativeTab(Point p,IntPtr w){
  for(var e=AutomationElement.FromPoint(new W.Point(p.X,p.Y));e!=null;e=TreeWalker.RawViewWalker.GetParent(e)){
   var c=e.Current;if(c.ControlType==ControlType.Document||c.ProcessId!=BrowserPid(w))return null;
   if(c.ControlType==ControlType.TabItem&&(c.ClassName=="Tab"||c.ClassName=="EdgeTab")){
    if(c.BoundingRectangle.Contains(new W.Point(p.X,p.Y)))return e;return null;
   }
   if(c.NativeWindowHandle==w.ToInt32())break;
  }
  return null;
 }
 static bool TryNativeClose(IntPtr w,Point p,int tolerance){
  try{
   var tab=NativeTab(p,w);if(tab==null)return false;
   foreach(AutomationElement e in tab.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button))){
    var c=e.Current;if(c.ProcessId!=BrowserPid(w)||c.IsOffscreen||!c.IsEnabled)continue;
    if(c.ClassName!="TabCloseButton"&&c.ClassName!="EdgeTabCloseButton"&&!Regex.IsMatch(c.Name??"",@"^(关闭标签页?|关闭此标签页?|Close tab)(\s*[\(（].*)?$",RegexOptions.IgnoreCase))continue;
    object val;if(!e.TryGetCurrentPattern(InvokePattern.Pattern,out val))continue;
    Point now=Cursor.Position;if(active||pause.Checked||GetForegroundWindow()!=w||Math.Abs(now.X-p.X)>tolerance||Math.Abs(now.Y-p.Y)>tolerance)return true;
    if(!tab.Equals(NativeTab(p,w)))return true;
    try{((InvokePattern)val).Invoke();}catch{} // An ambiguous invocation must never be followed by a second close.
    return true;
   }
  }catch{}
  return false;
 }
 static int Hit(Point p,IntPtr w){
  var el=AutomationElement.FromPoint(new System.Windows.Point(p.X,p.Y));
  int result=0;bool strip=false;
  for(int i=0;i<30&&el!=null;i++,el=TreeWalker.RawViewWalker.GetParent(el)){
   var c=el.Current;var type=c.ControlType;string cls=c.ClassName;
   if(type==ControlType.Button&&(cls=="EdgeNewTabButton"||cls=="NewTabButton")&&c.ProcessId==BrowserPid(w))return 2;
   if(type==ControlType.TabItem&&(cls=="EdgeTab"||cls=="Tab")&&c.ProcessId==BrowserPid(w))return 1;
   if(type==ControlType.Document)return 0;
   if(type==ControlType.Tab||c.ClassName.Contains("TabStrip")||c.ClassName.EndsWith("NewTabButton"))strip=true;
   if(type==ControlType.TabItem&&result!=2)result=1;
   if(type==ControlType.Button&&c.ClassName.EndsWith("NewTabButton"))result=2;
   if(type==ControlType.Button&&Regex.IsMatch(c.Name,@"^(新建标签页?|新标签页|打开新的标签页|New tab|New Tab)(\s*[\(（].*)?$"))result=2;
   if(c.NativeWindowHandle==w.ToInt32())return !strip?0:result;
  }
  return 0;
 }
 static int ClipMode(string s){
  if(string.IsNullOrWhiteSpace(s))return 0;
  return Valid(s.Trim())?1:2;
 }
 static bool MatchesClip(string value,string original,int mode){
  if(string.IsNullOrWhiteSpace(value))return false;
  string a=Regex.Replace(value.Trim(),@"\s+"," "),b=Regex.Replace(original.Trim(),@"\s+"," ");
  return a==b||(mode==2&&a.StartsWith("?")&&a.Substring(1).TrimStart()==b);
 }
 static bool Valid(string s){
  Uri u;return s.Length<8192&&!Regex.IsMatch(s,@"[\s\\\p{C}]")&&
   Regex.IsMatch(s,"^https?://",RegexOptions.IgnoreCase)&&Uri.TryCreate(s,UriKind.Absolute,out u)&&u.Host!=""&&u.UserInfo=="";
 }
 static void Click(IntPtr w,Point p,int tolerance){
  var cls=new StringBuilder(128);GetClassName(WindowFromPoint(p),cls,128);
  if((!tabs.Checked&&!plusEnabled)||cls.ToString().StartsWith("Chrome_RenderWidgetHostHWND")){
   Later(delegate{if(!active&&GetForegroundWindow()==w&&Math.Abs(Cursor.Position.X-p.X)<=tolerance&&Math.Abs(Cursor.Position.Y-p.Y)<=tolerance&&GetAncestor(WindowFromPoint(Cursor.Position),2)==w){mouse_event(8,0,0,0,ReplayMarker);mouse_event(16,0,0,0,ReplayMarker);}});return;
  }
  ThreadPool.QueueUserWorkItem(delegate{
   int result=0;
   try{result=Hit(p,w);if(result==1&&tabs.Checked&&CoreBrowser(w)&&TryNativeClose(w,p,tolerance))return;}catch{}
   Later(delegate{
    Point now=Cursor.Position;
    if(active||GetForegroundWindow()!=w||GetAncestor(WindowFromPoint(now),2)!=w||
       Math.Abs(now.X-p.X)>tolerance||Math.Abs(now.Y-p.Y)>tolerance)return;
    if(result==2&&plusEnabled&&!pause.Checked){
     string s=null;
     try{if(!Clipboard.ContainsFileDropList()&&!Clipboard.ContainsImage()&&Clipboard.ContainsText())s=Clipboard.GetText();}catch(ExternalException){}
     int mode=ClipMode(s);
     if(mode==0){
      if(GetForegroundWindow()==w&&GetAncestor(WindowFromPoint(Cursor.Position),2)==w){
       mouse_event(8,0,0,0,ReplayMarker);mouse_event(16,0,0,0,ReplayMarker);
      }
      return;
     }
     if(DragBrowser(w)&&s.Length<=2048){OpenDestination(w,s,mode,GetClipboardSequenceNumber());return;}Send(w,"^t");
     var timer=new System.Windows.Forms.Timer{Interval=12};
     var elapsed=Stopwatch.StartNew();int phase=0;timer.Tick+=delegate{
      timer.Stop();
      try{
       if(GetForegroundWindow()!=w||pause.Checked||Control.ModifierKeys!=Keys.None||Clipboard.GetText()!=s)return;
       if(elapsed.ElapsedMilliseconds>1100){Tip("请检查新标签页地址栏");return;}
       var f=AutomationElement.FocusedElement;
       if(f==null||f.Current.ControlType!=ControlType.Edit||
          (f.Current.ClassName!="OmniboxViewViews"&&!Regex.IsMatch(f.Current.Name,"地址|Address|搜索或输入",RegexOptions.IgnoreCase))){
         timer.Start();return;
       }
       if(!f.Equals(AutomationElement.FocusedElement))return;
       if(mode==2&&phase==0){phase=1;var kind=new StringBuilder(128);GetClassName(w,kind,128);Send(w,kind.ToString()=="MozillaWindowClass"?"^k":"^e");timer.Start();return;}
       if(phase<2){phase=2;Send(w,"^v");timer.Start();return;}
       object value;
       if(f.TryGetCurrentPattern(ValuePattern.Pattern,out value)&&MatchesClip(((ValuePattern)value).Current.Value,s,mode)){
        if(f.Equals(AutomationElement.FocusedElement))Send(w,"{ENTER}");
       }else timer.Start();
      }catch{Tip("请检查新标签页地址栏");}finally{if(!timer.Enabled)timer.Dispose();}
     };timer.Start();
    }else{
     bool middle=result==1&&tabs.Checked&&!pause.Checked;
     mouse_event(middle?32:8,0,0,0,ReplayMarker);
     mouse_event(middle?64:16,0,0,0,ReplayMarker);
    }
   });
  });
 }
 [STAThread] static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=ResolveCrypto;try{return Run(args);}catch(Exception ex){MessageBox.Show(ex.Message,"Chark Gestures 启动失败");return 10;}
 }
 static bool RestartHook(){
  CancelLeft();active=false;rightMenu=IntPtr.Zero;rightMenuDismissQueued=false;rightMenuPossible=false;menuProbeQueued=false;lastNativeRightClickBrowser=IntPtr.Zero;trail.End();
  if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);
  hook=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
  if(hook==IntPtr.Zero){MessageBox.Show("鼠标监听启动失败，请重新打开程序。");return false;}
  return true;
 }
 static int Run(string[] args){
  SetProcessDpiAwarenessContext((IntPtr)(-4));fixtureSearchMode=args.Length>0&&args[0]=="--drag-selection-fixture";fixtureTranslationMode=args.Length>0&&args[0]=="--translation-browser-fixture";fixtureMenuRecoveryMode=args.Length>0&&args[0]=="--menu-recovery-fixture";fixtureMode=args.Length>0&&(args[0]=="--drag-fixture"||fixtureSearchMode||fixtureTranslationMode||fixtureMenuRecoveryMode);if(fixtureMode){fixtureLog=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"fixture.log");config=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"fixture-settings.txt");pageDrags=true;plusEnabled=true;background=true;if(fixtureMenuRecoveryMode)keys["RU"]="^f";FixtureLog("fixture mode started");}defaults=new Dictionary<string,string>(keys);allowedActions=new HashSet<string>(defaults.Values);foreach(var a in advancedActions)allowedActions.Add(a.Key);
  if(args.Length>0&&args[0]=="--trail-layer-fixture"){
   visual.Checked=true;pause.Checked=false;
   using(var f=new Form{Text="Chark Gestures 0.4.18 · 透明轨迹 QA",Size=new Size(1020,630),StartPosition=FormStartPosition.CenterScreen,BackColor=Color.FromArgb(229,239,245)})
   using(var overlay=new Trail())using(var ticker=new System.Windows.Forms.Timer{Interval=50}){
    trail=overlay;ui=f;
    f.Shown+=delegate{ticker.Start();};ticker.Tick+=delegate{
     if(GetForegroundWindow()!=f.Handle){active=false;overlay.End();return;}
     if(active&&overlay.OverlayVisible)return;
     active=true;window=f.Handle;path="ULRDLRL";overflow=true;Box b;GetWindowRect(window,out b);float k=Math.Min((b.R-b.L)/1012f,(b.B-b.T)/568f);
     var pp=new[]{new Point(202,460),new Point(234,470),new Point(306,469),new Point(368,445),new Point(365,430),new Point(316,390),new Point(234,374),new Point(172,384),new Point(210,402),new Point(294,406),new Point(392,394),new Point(438,368),new Point(484,320),new Point(509,240),new Point(462,220),new Point(348,222),new Point(280,244),new Point(302,251),new Point(395,250),new Point(520,230),new Point(631,199),new Point(724,162),new Point(724,293),new Point(712,350),new Point(712,522)};
     Func<Point,Point> tr=p=>new Point(b.L+(int)(p.X*k),b.T+(int)(p.Y*k));
     overlay.Begin(tr(pp[0]));foreach(var p in pp)overlay.Add(tr(p));overlay.Render();
     File.WriteAllText("layer-fixture-result.txt","visible="+overlay.OverlayVisible+"; focus_retained="+(GetForegroundWindow()==f.Handle)+"; focus_overlay="+(GetForegroundWindow()==overlay.Handle)+"; focus_none="+(GetForegroundWindow()==IntPtr.Zero));
    };
    f.FormClosed+=delegate{ticker.Stop();active=false;overlay.End();};Application.Run(f);return 0;
   }
  }
  if(args.Length>0&&args[0]=="--trail-preview"){
   using(var bm=new Bitmap(1012,568,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))using(var g=Graphics.FromImage(bm)){
    g.Clear(Color.FromArgb(229,239,245));
    Trail.Draw(g,new[]{new Point(202,460),new Point(234,470),new Point(306,469),new Point(368,445),new Point(365,430),new Point(316,390),new Point(234,374),new Point(172,384),new Point(210,402),new Point(294,406),new Point(392,394),new Point(438,368),new Point(484,320),new Point(509,240),new Point(462,220),new Point(348,222),new Point(280,244),new Point(302,251),new Point(395,250),new Point(520,230),new Point(631,199),new Point(724,162),new Point(724,293),new Point(712,350),new Point(712,522)},new Rectangle(0,0,1012,568),"ULRDLRL","未设置",2f);
    bm.Save("trail-preview.png",System.Drawing.Imaging.ImageFormat.Png);
   }return 0;
  }
  if(args.Length>0&&args[0]=="--circle-test"){string val;foreach(string code in new[]{"ULDRU","LDRUL","DRULD","RULDR"})if(CanonicalGesture(code)!="ULDRU"||!TryGestureBinding(defaults,code,out val)||val!="@translate")return 118;foreach(string code in new[]{"URDLU","RDLUR","DLURD","LURDL"})if(CanonicalGesture(code)!="ULDRU"||!TryGestureBinding(defaults,code,out val)||val!="@translate")return 119;if(CanonicalGesture("ULRLU")!="ULRLU")return 120;return 0;}
  if(args.Length>0&&args[0]=="--custom-translation-test")return CustomTranslationTest();
  if(args.Length>0&&args[0]=="--translation-test")return TranslationTest();
  if(args.Length>0&&args[0]=="--translation-interaction-test")return TranslationInteractionTest();
  if(args.Length>0&&args[0]=="--gesture-menu-test")return GestureMenuTest();
  if(args.Length>0&&args[0]=="--translation-layout-test")return TranslationLayoutTest();
  if(args.Length>0&&args[0]=="--translation-preview"){ShowTranslation("Small details make a big difference. Great design feels effortless.",Cursor.Position,true);var demo=translationPopup;demo.ContentRendered+=delegate{try{demo.UpdateLayout();var content=(W.FrameworkElement)demo.Content;var bm=new W.Media.Imaging.RenderTargetBitmap((int)demo.ActualWidth,(int)demo.ActualHeight,96,96,W.Media.PixelFormats.Pbgra32);bm.Render(content);var enc=new W.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(W.Media.Imaging.BitmapFrame.Create(bm));using(var output=File.Create("translation-preview.png"))enc.Save(output);}catch{}};demo.Closed+=delegate{Application.ExitThread();};Application.Run();return 0;}
  if(args.Length>0&&args[0]=="--reset-test"){
   var custom=new Dictionary<string,string>{{"L","^f"},{"UDL","^r"},{"ULDR","^t"},{"URD","@disabled"}};var merged=RestoreDefaultBindings(custom);
   if(merged.Count!=defaults.Count+3||merged["UDL"]!="^r"||merged["ULDR"]!="^t"||merged["URD"]!="@disabled"||custom["L"]!="^f")return 101;
   foreach(var pair in defaults)if(!merged.ContainsKey(pair.Key)||merged[pair.Key]!=pair.Value)return 102;var prior=new Dictionary<string,string>{{"ULDRU","^r"}};MigrateTranslationBinding(prior,new string[10]);if(prior["ULDRU"]!="^r")return 103;prior.Clear();MigrateTranslationBinding(prior,new string[10]);if(prior["ULDRU"]!="@translate")return 104;prior.Clear();MigrateTranslationBinding(prior,new string[11]);if(prior.Count!=0)return 105;return 0;
  }
  if(args.Length>0&&args[0]=="--drag-test"){
   var d=new DragCapture{Start=Point.Empty,Distance=20,Search=true,Payload="hello",Ready=true};
   if(!DragMatch(d,new Point(40,3))||DragMatch(d,new Point(-40,0))||DragMatch(d,new Point(20,40))||DragMatch(d,new Point(4,2)))return 71;
   d.Search=false;if(!DragMatch(d,new Point(-40,0))||DragMatch(d,new Point(4,3)))return 72;
   if(NormalizeQuery(" 中文\n  test ")!="中文 test"||NormalizeQuery(new string('a',2049))!=null||NormalizeQuery("   ")!=null)return 73;
   d.Ready=false;if(DragMatch(d,new Point(40,0))||!DragDistanceMatch(d,new Point(40,0)))return 74;ThreadPool.QueueUserWorkItem(delegate{Thread.Sleep(80);d.Ready=true;});if(!WaitForDragCapture(d,500,delegate{return true;}))return 75;d.Ready=false;if(WaitForDragCapture(d,25,delegate{return true;})||WaitForDragCapture(d,500,delegate{return false;}))return 76;selectionSnapshot=new SelectionSnapshot{Window=(IntPtr)17,Point=new Point(20,20),When=Stopwatch.GetTimestamp(),Epoch=11,Text="synthetic"};if(SnapshotAt((IntPtr)17,new Point(22,22),12)!="synthetic"||SnapshotAt((IntPtr)17,new Point(60,60),12)!=null||SnapshotAt((IntPtr)18,new Point(22,22),12)!=null||SnapshotAt((IntPtr)17,new Point(22,22),13)!=null)return 77;selectionSnapshot=null;return 0;
  }
  if(args.Length>0&&args[0]=="--stroke-test"){
   var a=new Stroke(0,0);a.Add(3,5,20);if(a.Directions!="")return 61;
   a=new Stroke(0,0);a.Add(0,21,20);a.Add(1,39,20);a.Add(23,39,20);if(a.Directions!="DR")return 62;
   a=new Stroke(0,0);foreach(int x in new[]{20,37,14})a.Add(x,0,20);if(a.Directions!="RL")return 63;
   a=new Stroke(0,0);for(int i=1;i<=60;i++)a.Add(i*2,i*2-1,20);if(a.Directions!="R")return 64;
   a=new Stroke(0,0);foreach(char c in "ULRDLRLU")a.Add(a.X+(c=='R'?30:c=='L'?-30:0),a.Y+(c=='D'?30:c=='U'?-30:0),20);
   if(a.Directions!="ULRDLRLU"||a.Overflow)return 65;a.Add(a.X+30,a.Y,20);if(!a.Overflow||a.Directions!="ULRDLRLU")return 66;
   return 0;
  }
  if(args.Length>0&&args[0]=="--browser-test"){
   foreach(var item in presets){if(EnabledBrowser(item.Key,"Chrome_WidgetWin_1",null))return 51;extra.Add(item.Key);}
   extra.Add(@"C:\Tools\Custom.exe");var encoded=EncodeBrowsers();extra.Clear();ReadBrowsers(new[]{"","","","","","",encoded});
   foreach(var item in presets)if(!EnabledBrowser(item.Key,item.Key=="firefox"?"MozillaWindowClass":"Chrome_WidgetWin_1",null))return 52;
   if(!EnabledBrowser("custom","Chrome_WidgetWin_1",@"C:\Tools\Custom.exe")||EnabledBrowser("custom","Chrome_WidgetWin_1",@"C:\Other\Custom.exe")||EnabledBrowser("firefox","Notepad",null)||EnabledBrowser("unknown","Chrome_WidgetWin_1",null))return 53;
   ReadBrowsers(new[]{"","","","","",""});return extra.Count==0?0:54;
  }
  if(args.Length>0&&args[0]=="--settings-speed-test"){
   config=Path.Combine(Path.GetTempPath(),"CharkGestures-speed-"+Guid.NewGuid().ToString("N"),"settings.txt");
   visual.Checked=chrome.Checked=edge.Checked=tabs.Checked=true;enabled=true;pageDrags=true;plusEnabled=true;
   foreach(var pair in defaults)Trail.names[pair.Value]=Trail.names[pair.Key];RegisterActions();
   tray=new NotifyIcon{Icon=new Icon(typeof(Gestures).Assembly.GetManifestResourceStream("appicon"),32,32)};
   inlineSettings=true;var clocks=new List<string>();var sw=Stopwatch.StartNew();EditorWindow(false);Application.DoEvents();clocks.Add("preload_ms="+sw.ElapsedMilliseconds);var retained=settings;sw.Restart();Settings();Application.DoEvents();settings.UpdateLayout();clocks.Add("first_visible_ms="+sw.ElapsedMilliseconds);
   for(int i=0;i<5;i++){settings.Hide();sw.Restart();Settings();Application.DoEvents();settings.UpdateLayout();clocks.Add("warm_"+i+"_ms="+sw.ElapsedMilliseconds);if(settings!=retained||!settings.IsVisible)return 96;}
   using(var proc=Process.GetCurrentProcess()){proc.Refresh();clocks.Add("working_mb="+proc.WorkingSet64/1048576);clocks.Add("private_mb="+proc.PrivateMemorySize64/1048576);}
   File.WriteAllLines("settings-speed.txt",clocks);shuttingDown=true;settings.Close();tray.Dispose();return 0;
  }
  if(args.Length>0&&args[0]=="--settings-fixture"){
   config=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"settings-qa.txt");
   visual.Checked=chrome.Checked=edge.Checked=tabs.Checked=true;enabled=true;pageDrags=true;plusEnabled=true;
   foreach(var pair in defaults)Trail.names[pair.Value]=Trail.names[pair.Key];RegisterActions();
   tray=new NotifyIcon{Icon=new Icon(typeof(Gestures).Assembly.GetManifestResourceStream("appicon"),32,32)};
   inlineSettings=false;EditorWindow();settings.Title="Chark Gestures 0.4.18 · QA";settings.Closed+=delegate{Application.ExitThread();};Application.Run();tray.Dispose();return 0;
  }
  if(args.Length>0&&args[0]=="--preview"){W.Media.RenderOptions.ProcessRenderMode=W.Interop.RenderMode.SoftwareOnly;
   visual.Checked=chrome.Checked=edge.Checked=tabs.Checked=true;enabled=true;pageDrags=true;plusEnabled=true;
   foreach(var pair in defaults)Trail.names[pair.Value]=Trail.names[pair.Key];foreach(var pair in defaults)Trail.names.Remove(pair.Key);RegisterActions();
   tray=new NotifyIcon{Icon=new Icon(typeof(Gestures).Assembly.GetManifestResourceStream("appicon"),32,32)};
   EditorWindow();Application.DoEvents();settings.UpdateLayout();
   var content=(W.FrameworkElement)settings.Content;int width=(int)Math.Ceiling(content.ActualWidth+content.Margin.Left+content.Margin.Right),height=(int)Math.Ceiling(content.ActualHeight+content.Margin.Top+content.Margin.Bottom);var dv=new W.Media.DrawingVisual();using(var dc=dv.RenderOpen()){dc.DrawRectangle(settings.Background,null,new W.Rect(0,0,width,height));var brush=new W.Media.VisualBrush(content){Stretch=W.Media.Stretch.Fill,ViewboxUnits=W.Media.BrushMappingMode.Absolute,Viewbox=new W.Rect(0,0,content.ActualWidth,content.ActualHeight)};dc.DrawRectangle(brush,null,new W.Rect(content.Margin.Left,content.Margin.Top,content.ActualWidth,content.ActualHeight));}var bm=new W.Media.Imaging.RenderTargetBitmap(width,height,96,96,W.Media.PixelFormats.Pbgra32);bm.Render(dv);
   var png=new W.Media.Imaging.PngBitmapEncoder();png.Frames.Add(W.Media.Imaging.BitmapFrame.Create(bm));using(var stream=File.Create("preview.png"))png.Save(stream);
   settings.Close();tray.Dispose();return 0;
  }
  if(args.Length>0&&args[0]=="--isolated-config-test"){
   config=Path.Combine(Path.GetTempPath(),"CharkGestures-test-"+Guid.NewGuid().ToString("N"),"settings.txt");
   try{
    chrome.Checked=edge.Checked=tabs.Checked=visual.Checked=true;
    pageDrags=true;remoteInput=true;sensitivity=17;extra.Add("brave");keys["DR"]="^f";Save(keys);
    pageDrags=false;remoteInput=false;sensitivity=8;extra.Clear();keys.Clear();LoadConfig();
    if(!pageDrags||!remoteInput||sensitivity!=17||!extra.Contains("brave")||keys["DR"]!="^f")return 91;
    File.WriteAllText(config,"#16,True,True,True,True,False,\r\nDR=^w\r\n");LoadConfig();
    if(!pageDrags||remoteInput||keys["DR"]!="^w")return 92;return 0;
   }finally{if(File.Exists(config))File.Delete(config);if(Directory.Exists(Path.GetDirectoryName(config)))Directory.Delete(Path.GetDirectoryName(config));}
  }
  if(args.Length>0&&args[0]=="--xaml-test"){
   var view=(W.Window)W.Markup.XamlReader.Load(typeof(Gestures).Assembly.GetManifestResourceStream("settings"));
   bool valid=view.FindName("pageDrags") is C.CheckBox&&view.FindName("remoteInput") is C.CheckBox&&view.FindName("browsers") is C.Button&&view.FindName("cards") is C.StackPanel;return valid?0:93;
  }
  if(args.Length>0&&args[0]=="--signature-test")return TestSignatures();if(args.Length>0&&args[0]=="--update-test")return TestUpdates();if(args.Length>0&&args[0]=="--update-source-test")return UpdateSourceTest();if(args.Length>0&&args[0]=="--input-health-test")return InputHealthTest();if(args.Length==2&&args[0]=="--window-identity-test"){long hwnd;if(!long.TryParse(args[1],out hwnd))return 188;chrome.Checked=edge.Checked=true;return IsEnabledBrowserWindow((IntPtr)hwnd)?0:189;}
  if(args.Length==3&&args[0]=="--package-test"){
   string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".bin");
   try{Extract(File.ReadAllBytes(args[1]),temp,ParseRelease(args[2]));return 0;}catch(InvalidDataException){return 25;}finally{if(File.Exists(temp))File.Delete(temp);}
  }
  if(args.Length>0&&args[0]=="--check-live")return 32;
  if(args.Length>0&&args[0]=="--test"){
   if(ClipMode(null)!=0||ClipMode("")!=0||ClipMode("  \r\n")!=0||ClipMode(" HTTPS://example.org ")!=1||ClipMode("http://localhost:8080")!=1||ClipMode("纯文本")!=2||ClipMode("example.org")!=2||!MatchesClip("? 你好 世界","你好\n世界",2)||MatchesClip("别的","内容",2))return 12;
   step=16;anchor=Point.Empty;path="";gesture=null;overflow=false;Move(new Point(3,5));if(path!="")return 1;
   Move(new Point(0,40));Move(new Point(50,40));
   foreach(var pair in defaults)Trail.names[pair.Value]=Trail.names[pair.Key];foreach(string k in keys.Keys)if(Trail.Caption(k).Contains("未匹配"))return 5;if(path!="DR"||!Valid("https://localhost:8080/a")||Valid("javascript:alert(1)")||Valid("http://x\nfoo"))return 2;
   return 0;
  }
  if(args.Length>0&&args[0]=="--apply")return ApplyUpdate(args);
  if(args.Length>0&&args[0]=="--editor"){if(args.Length==2)int.TryParse(args[1],out parentId);return EditOnly();}
  bool first;using(var mutex=new Mutex(true,fixtureMode?"Local\\CharkGesturesFixture0418":"Local\\CharkGestures01",out first)){
   bool upgraded=args.Length==2&&args[0]=="--updated"&&Regex.IsMatch(args[1],"^[0-9a-f]{32}$");
   bool normal=args.Length==0||args[0]=="--settings"||upgraded;
   using(var reopen=new EventWaitHandle(false,EventResetMode.AutoReset,fixtureMode?"Local\\CharkGesturesFixtureOpen0418":"Local\\CharkGesturesOpen041")){
   if(!first){
    if(!normal)return 11;
    
    bool known;using(var probe=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\CharkGesturesRunning041",out known)){
     if(known)MessageBox.Show("旧版正在运行，请在托盘中退出旧版，再打开新版。","Chark Gestures");
     else reopen.Set();
    }
    return 0;
   }
   using(var running=new EventWaitHandle(false,EventResetMode.AutoReset,fixtureMode?"Local\\CharkGesturesFixtureRunning0418":"Local\\CharkGesturesRunning041")){
   ui=new Form();var handle=ui.Handle;
   trail=new Trail();visual.Checked=chrome.Checked=edge.Checked=tabs.Checked=true;
   foreach(MenuItem item in new[]{chrome,edge,tabs,visual,pause})item.Click+=delegate(object sender,EventArgs e){var x=(MenuItem)sender;x.Checked=!x.Checked;if(x==pause)enabled=!pause.Checked;try{Save(keys);}catch{Tip("设置未保存");}};
   foreach(var pair in defaults)Trail.names[pair.Value]=Trail.names[pair.Key];
   foreach(var pair in defaults)Trail.names.Remove(pair.Key);RegisterActions();
   if(args.Length>0&&args[0]=="--configtest"){
    try{config=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString(),"test.txt");
    keys["DR"]="^t";keys["URD"]="^r";keys.Remove("LR");sensitivity=11;background=true;extra.Add("brave");Save(keys);Save(keys);keys.Clear();extra.Clear();background=false;sensitivity=20;LoadConfig();
    bool ok=Trail.Caption("DR").Contains("新建")&&Trail.Caption("URD").Contains("刷新")&&!keys.ContainsKey("LR")&&background&&extra.Contains("brave")&&sensitivity==11;
    try{System.IO.File.Delete(config+".tmp");System.IO.File.Delete(config);System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(config));}catch(UnauthorizedAccessException){}return ok?0:8;}catch(Exception ex){Console.WriteLine(ex);return 9;}
   }
   try{if(!fixtureMode){LoadConfig();LoadTranslationSettings();LoadHttpTranslationProfile();}}catch{MessageBox.Show("无法读取设置，使用默认手势");}
   var menu=new ContextMenu(new[]{new MenuItem("手势设置…",delegate{Settings();}),new MenuItem("监听状态",delegate{ShowHookHealth();}),new MenuItem("重新启用手势",delegate{pause.Checked=false;enabled=true;try{Save(keys);}catch{}if(RestartHook())Tip("鼠标监听已重启");}),new MenuItem("-"),chrome,edge,tabs,visual,pause,new MenuItem("退出",delegate{ExitMain();})});
   tray=new NotifyIcon{Text="Chark Gestures "+Release.ToString(3),Icon=new Icon(typeof(Gestures).Assembly.GetManifestResourceStream("appicon"),32,32),ContextMenu=menu,Visible=true};
   tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)Settings();};
   if(args.Length>0&&args[0]=="--uitest"){
    EditorWindow();Application.DoEvents();settings.UpdateLayout();var bitmap=new W.Media.Imaging.RenderTargetBitmap((int)settings.ActualWidth,(int)settings.ActualHeight,96,96,W.Media.PixelFormats.Pbgra32);bitmap.Render(settings);var enc=new W.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(W.Media.Imaging.BitmapFrame.Create(bitmap));using(var file=System.IO.File.Create("preview.png"))enc.Save(file);var demo=Dialog(settings,"发现新版本","v0.4.8   →   v0.4.9\n\n更新后将自动重启，请先保存设置。",true);demo.Show();demo.UpdateLayout();var shot=new W.Media.Imaging.RenderTargetBitmap((int)demo.ActualWidth,(int)demo.ActualHeight,96,96,W.Media.PixelFormats.Pbgra32);shot.Render(demo);var png=new W.Media.Imaging.PngBitmapEncoder();png.Frames.Add(W.Media.Imaging.BitmapFrame.Create(shot));using(var output=File.Create("dialog.png"))png.Save(output);demo.Close();((C.Button)settings.FindName("browsers")).RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));bool ok=settings.IsVisible;settings.Close();tray.Dispose();return ok?0:7;
   }
   if(!RestartHook()){tray.Dispose();return 3;}FixtureLog("hook ready");StartSelectionProbe();if(!fixtureMode)StartHookHealth();
   if(normal){if(!background||(!upgraded&&args.Length>0)){Settings();Application.DoEvents();}else{inlineSettings=true;parentId=Process.GetCurrentProcess().Id;Later(delegate{if(settings==null)EditorWindow(false);});}}
   if(args.Length>0&&args[0]=="--drawtest"){window=GetForegroundWindow();active=true;path="DR";Box b;if(!GetWindowRect(window,out b))return 6;trail.Begin(new Point(b.L+50,b.T+50));trail.Add(new Point(b.L+50,b.T+140));trail.Add(new Point(b.L+180,b.T+140));trail.Render();Application.DoEvents();bool ok=trail.OverlayVisible&&GetForegroundWindow()==window;trail.End();UnhookWindowsHookEx(hook);tray.Dispose();trail.Dispose();return ok?0:6;}
   if(args.Length>0&&args[0]=="--smoke"){UnhookWindowsHookEx(hook);tray.Dispose();return 0;}
   if(background&&normal&&args.Length==0)Tip("单击托盘图标打开设置，Shift + 右键保留原菜单。");
   var watcher=ThreadPool.RegisterWaitForSingleObject(reopen,delegate(object state,bool timeout){Later(Settings);},null,-1,false);
   if(upgraded)Later(delegate{using(var ack=EventWaitHandle.OpenExisting("Local\\CGReady"+args[1]))ack.Set();Tip("已更新至 v"+Release.ToString(3));});
   try{Application.Run();}finally{watcher.Unregister(null);if(selectionTimer!=null)selectionTimer.Dispose();if(hookHealthTimer!=null)hookHealthTimer.Dispose();UnhookWindowsHookEx(hook);trail.Dispose();if(dragHint!=null)dragHint.Dispose();tray.Dispose();ui.Dispose();}}}
  }return 0;
 }
}

























