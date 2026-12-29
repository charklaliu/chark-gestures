using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using W=System.Windows;
using C=System.Windows.Controls;
using Json=System.Web.Script.Serialization.JavaScriptSerializer;

partial class Gestures {
 static bool translationEnabled=true;
 static string translationKey="",translationRegion="",translationTarget="auto";
 static W.Window translationPopup;
 
 // Clipboard work runs off the UI/hook thread. Publish a CF_UNICODETEXT handle directly;
 // unlike Clipboard.SetText this does not invoke OLE persistence / delayed rendering.
 [DllImport("user32.dll",SetLastError=true)]static extern bool OpenClipboard(IntPtr owner);
 [DllImport("user32.dll",SetLastError=true)]static extern bool CloseClipboard();
 [DllImport("user32.dll",SetLastError=true)]static extern bool EmptyClipboard();
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetClipboardData(uint format,IntPtr data);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr GlobalAlloc(uint flags,UIntPtr bytes);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr GlobalLock(IntPtr mem);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalUnlock(IntPtr mem);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr GlobalFree(IntPtr mem);
 static bool RetryClipboard(Func<bool> open,Func<bool> stillCurrent,Action wait){
  for(int i=0;i<9;i++){if(!stillCurrent())return false;if(open())return true;if(i<8)wait();}return false;
 }
 static string CopyTranslationText(string text,IntPtr owner,uint sequence){
  if(String.IsNullOrEmpty(text)||owner==IntPtr.Zero)return "没有可复制的译文";
  var bytes=Encoding.Unicode.GetBytes(text+"\0");IntPtr mem=GlobalAlloc(0x0002,(UIntPtr)bytes.Length);if(mem==IntPtr.Zero)return "复制失败，请重试";
  bool opened=false,transferred=false;
  try{
   IntPtr addr=GlobalLock(mem);if(addr==IntPtr.Zero)return "复制失败，请重试";try{Marshal.Copy(bytes,0,addr,bytes.Length);}finally{GlobalUnlock(mem);}
   opened=RetryClipboard(()=>OpenClipboard(owner),()=>GetClipboardSequenceNumber()==sequence,()=>Thread.Sleep(22));
   if(!opened)return GetClipboardSequenceNumber()!=sequence?"剪贴板已更新，请重新复制":"剪贴板正在被其他程序占用，请重试";
   if(GetClipboardSequenceNumber()!=sequence)return "剪贴板已更新，请重新复制";
   if(!EmptyClipboard())return "复制失败，请重试";
   transferred=SetClipboardData(13,mem)!=IntPtr.Zero;
   return transferred?null:"复制失败，请重试";
  }finally{if(opened)CloseClipboard();if(!transferred)GlobalFree(mem);}
 }
 static int translationZoom=100;
 static void LoadTranslationZoom(){try{int v;string p=Path.Combine(Path.GetDirectoryName(config),"translation-ui.zoom");if(File.Exists(p)&&new FileInfo(p).Length<16&&Int32.TryParse(File.ReadAllText(p),out v)&&v>=70&&v<=160&&v%10==0)translationZoom=v;}catch{}}
 static void SaveTranslationZoom(){try{string p=Path.Combine(Path.GetDirectoryName(config),"translation-ui.zoom");Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,translationZoom.ToString(System.Globalization.CultureInfo.InvariantCulture));}catch{}}
 static IntPtr translationPopupHandle;
 static void AddTranslationRow(C.Grid root,W.UIElement element,bool flexible=false){
  int row=root.RowDefinitions.Count;root.RowDefinitions.Add(new C.RowDefinition{Height=flexible?new W.GridLength(1,W.GridUnitType.Star):W.GridLength.Auto});C.Grid.SetRow(element,row);root.Children.Add(element);
 }
 static C.Button TranslationZoomButton(string symbol,string label){
  var b=TranslateButton(symbol);b.Width=29;b.Height=29;b.MinHeight=29;b.Padding=new W.Thickness(0);b.FontSize=16;b.Margin=new W.Thickness(3,0,3,0);b.VerticalAlignment=W.VerticalAlignment.Top;b.ToolTip=label;W.Automation.AutomationProperties.SetName(b,label);return b;
 }
 static int TranslationZoomStep(int current,int delta){return Math.Max(70,Math.Min(160,current+delta));}
 static void SetTranslationZoom(W.Window w,C.Grid root,C.ScrollViewer originalScroll,C.ScrollViewer resultScroll,Point point,int percent){
  double scale=percent/100.0;var h=new W.Interop.WindowInteropHelper(w).Handle;uint dpi=h==IntPtr.Zero?96:GetDpiForWindow(h);if(dpi==0)dpi=96;
  var work=Screen.FromPoint(point).WorkingArea;double width=work.Width*96.0/dpi,height=work.Height*96.0/dpi;
  w.Width=Math.Min(456*scale,Math.Max(280,width-16));w.MaxHeight=Math.Min(650*scale,Math.Max(250,height-16));
  // Reserve the header, labels, card padding and footer first; only text panes absorb the size change.
  double budget=Math.Max(68,(w.MaxHeight-66)/scale-260);
  originalScroll.MaxHeight=Math.Min(112,Math.Max(30,budget*.35));
  resultScroll.MaxHeight=Math.Min(205,Math.Max(38,budget-originalScroll.MaxHeight));
  root.LayoutTransform=new W.Media.ScaleTransform(scale,scale);
 }

 static C.Button TranslationCloseButton(){
  var b=new C.Button{Width=30,Height=30,Padding=new W.Thickness(0),Background=W.Media.Brushes.Transparent,BorderThickness=new W.Thickness(0),Cursor=W.Input.Cursors.Hand,ToolTip="关闭",VerticalAlignment=W.VerticalAlignment.Top};
  W.Automation.AutomationProperties.SetName(b,"关闭翻译");
  var glyph=new W.Shapes.Path{Data=W.Media.Geometry.Parse("M 1,1 L 11,11 M 11,1 L 1,11"),Stroke=Ink("#64748B"),StrokeThickness=1.65,StrokeStartLineCap=W.Media.PenLineCap.Round,StrokeEndLineCap=W.Media.PenLineCap.Round,Width=12,Height=12,Stretch=W.Media.Stretch.Uniform,SnapsToDevicePixels=true};
  b.Content=glyph;
  b.Template=(C.ControlTemplate)W.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='bg' CornerRadius='7' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='Background' Value='#EDF2F7'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='bg' Property='Background' Value='#DEE7F2'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
  return b;
 }
 static void TrackTranslationPopup(W.Window w,bool demo){
  translationPopup=w;
  w.SourceInitialized+=delegate{
   translationPopupHandle=new W.Interop.WindowInteropHelper(w).Handle;
   if(!demo){var source=W.Interop.HwndSource.FromHwnd(translationPopupHandle);if(source!=null)source.AddHook(delegate(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){if(msg==0x21){handled=true;return (IntPtr)3;}return IntPtr.Zero;});}
  };
  w.Closed+=delegate{if(translationPopup==w){translationPopup=null;translationPopupHandle=IntPtr.Zero;}};
  if(demo)w.Deactivated+=delegate{if(w.IsVisible)w.Close();};
 }
 static bool TranslationClickIsOutside(IntPtr popup,IntPtr hit){return popup!=IntPtr.Zero&&popup!=hit;}
 static void DismissTranslationOnOutsideClick(Point at){
  var w=translationPopup;IntPtr h=translationPopupHandle;if(w==null||h==IntPtr.Zero)return;
  IntPtr hit=GetAncestor(WindowFromPoint(at),2);if(!TranslationClickIsOutside(h,hit))return;
  // Do not consume the click or close a WPF window inside the low-level hook.
  w.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Input,new Action(delegate{if(translationPopup==w&&w.IsVisible)w.Close();}));
 }
 static int TranslationInteractionTest(){
  int tries=0,waits=0;
  if(!RetryClipboard(()=>++tries==3,()=>true,()=>waits++)||tries!=3||waits!=2)return 143;
  tries=0;waits=0;if(RetryClipboard(()=>{tries++;return false;},()=>tries<2,()=>waits++)||tries!=2)return 144;
  if(!TranslationClickIsOutside((IntPtr)1,(IntPtr)2)||TranslationClickIsOutside((IntPtr)1,(IntPtr)1)||TranslationClickIsOutside(IntPtr.Zero,(IntPtr)2))return 145;
  var b=TranslationCloseButton();if(b.Width!=30||b.Height!=30||b.Content==null||b.Template==null)return 146;if(TranslationZoomStep(100,10)!=110||TranslationZoomStep(160,10)!=160||TranslationZoomStep(70,-10)!=70)return 149;return 0;
 }

 static string TranslationPath(){return Path.Combine(Path.GetDirectoryName(config),"translation.json");}
 public sealed class TranslationPreferences {
  public bool Enabled{get;set;}public string EncryptedKey{get;set;}public string Region{get;set;}public string Target{get;set;}
 }
 static bool ValidRegion(string region){return String.IsNullOrEmpty(region)||Regex.IsMatch(region,@"^[a-z0-9-]{1,40}$");}
 static bool ValidTarget(string target){return target=="auto"||target=="zh-Hans"||target=="en"||target=="ja";}
 static string TargetLanguage(string text,string target){
  if(target!="auto"&&ValidTarget(target))return target;
  int han=0,latin=0;foreach(char c in text){if((c>=0x3040&&c<=0x30ff)||(c>=0xac00&&c<=0xd7af))return "zh-Hans";if(c>=0x3400&&c<=0x9fff)han++;else if(c>='a'&&c<='z'||c>='A'&&c<='Z')latin++;}
  return han>0&&han>=latin/3.0?"en":"zh-Hans";
 }
 static string LanguageLabel(string lang){return lang=="zh-Hans"?"简体中文":lang=="en"?"English":lang=="ja"?"日本語":lang=="zh-Hant"?"繁體中文":String.IsNullOrEmpty(lang)?"自动识别":lang.ToUpperInvariant();}
 static void LoadTranslationSettings(){LoadTranslationZoom();
  try{
   string p=TranslationPath();if(!File.Exists(p))return;
   if(new FileInfo(p).Length>32768)throw new IOException();
   var pref=new Json().Deserialize<TranslationPreferences>(File.ReadAllText(p,Encoding.UTF8));
   if(pref==null||!ValidRegion(pref.Region)||!ValidTarget(pref.Target))throw new FormatException();
   var key=String.IsNullOrEmpty(pref.EncryptedKey)?"":Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(pref.EncryptedKey),null,DataProtectionScope.CurrentUser));
   translationRegion=pref.Region??"";translationTarget=pref.Target;translationKey=key;translationEnabled=pref.Enabled;
  }catch{translationEnabled=false;translationKey="";translationRegion="";translationTarget="auto";}
 }
 static void SaveTranslationSettings(bool enabled,string key,string region,string target){
  if(!ValidRegion(region)||!ValidTarget(target)||key.Length>512||Regex.IsMatch(key,@"[\r\n]"))throw new FormatException("无效的翻译服务配置");
  string p=TranslationPath();Directory.CreateDirectory(Path.GetDirectoryName(p));
  string crypt=String.IsNullOrEmpty(key)?"":Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key),null,DataProtectionScope.CurrentUser));
  string tmp=p+".tmp";File.WriteAllText(tmp,new Json().Serialize(new TranslationPreferences{Enabled=enabled,EncryptedKey=crypt,Region=region,Target=target}),new UTF8Encoding(false));
  if(File.Exists(p))File.Replace(tmp,p,null);else File.Move(tmp,p);
  translationEnabled=enabled;translationKey=key;translationRegion=region;translationTarget=target;
 }
 // Provider interface: later replace BYOK with a signed-account / metered server endpoint.
 sealed class TranslationResult {public string SourceLanguage;public string Text;}
 interface ITranslationProvider {Task<TranslationResult> TranslateAsync(string source,string target,CancellationToken cancel);}
 public sealed class AzureDetected {public string language{get;set;}}
 public sealed class AzureText {public string text{get;set;}public string to{get;set;}}
 public sealed class AzureItem {public AzureDetected detectedLanguage{get;set;}public AzureText[] translations{get;set;}}
 sealed class AzureTranslatorProvider:ITranslationProvider {
  static readonly Lazy<HttpClient> shared=new Lazy<HttpClient>(delegate{
   var c=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});c.Timeout=TimeSpan.FromSeconds(12);c.MaxResponseContentBufferSize=1024*1024;return c;
  });
  readonly string key,region;readonly HttpClient testClient;
  public AzureTranslatorProvider(string key,string region,HttpClient test=null){this.key=key;this.region=region;testClient=test;}
  public async Task<TranslationResult> TranslateAsync(string source,string target,CancellationToken cancel){
   if(String.IsNullOrWhiteSpace(key)||!ValidRegion(region)||!ValidTarget(target)||target=="auto")throw new InvalidOperationException("请先配置翻译服务。");
   if(source.Length>2048||String.IsNullOrWhiteSpace(source))throw new InvalidOperationException("文本太长或为空（最多 2048 字符）。");
   var uri=new Uri("https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to="+Uri.EscapeDataString(target));
   using(var req=new HttpRequestMessage(HttpMethod.Post,uri)){
    req.Headers.Add("Ocp-Apim-Subscription-Key",key);
    if(!String.IsNullOrWhiteSpace(region))req.Headers.Add("Ocp-Apim-Subscription-Region",region);
    req.Content=new StringContent(new Json().Serialize(new[]{new Dictionary<string,string>{{"Text",source}}}),Encoding.UTF8,"application/json");
    using(var resp=await (testClient??shared.Value).SendAsync(req,cancel).ConfigureAwait(false)){
     if(!resp.IsSuccessStatusCode){
      int status=(int)resp.StatusCode;
      if(status==401||status==403)throw new InvalidOperationException("API 密钥或资源区域无效，请检查配置。");
      if(status==429)throw new InvalidOperationException("翻译额度或频率达到限制，请稍后再试。");
      if(status==400)throw new InvalidOperationException("翻译请求无效，请检查语言或配置。");
      throw new InvalidOperationException("翻译服务暂时不可用（HTTP "+status+"）。");
     }
     string body=await resp.Content.ReadAsStringAsync().ConfigureAwait(false);cancel.ThrowIfCancellationRequested();
     var result=new Json{MaxJsonLength=1024*1024,RecursionLimit=12}.Deserialize<AzureItem[]>(body);
     if(result==null||result.Length!=1||result[0].translations==null||result[0].translations.Length!=1||String.IsNullOrWhiteSpace(result[0].translations[0].text))throw new InvalidOperationException("翻译服务没有返回有效结果。");
     return new TranslationResult{Text=result[0].translations[0].text,SourceLanguage=result[0].detectedLanguage==null?"":result[0].detectedLanguage.language};
    }
   }
  }
 }
 static C.TextBlock TranslateText(string content,double size,string color,bool bold=false){
  return new C.TextBlock{Text=content,FontSize=size,Foreground=Ink(color),FontWeight=bold?W.FontWeights.SemiBold:W.FontWeights.Normal,TextWrapping=W.TextWrapping.Wrap,LineHeight=size*1.48};
 }
 static C.Button TranslateButton(string name,bool primary=false){
  var t=new C.Button{Content=name,FontSize=13.4,FontWeight=W.FontWeights.SemiBold,Padding=new W.Thickness(13,6,13,6),MinHeight=32,Background=Ink(primary?"#087AFF":"#F0F4F9"),Foreground=Ink(primary?"#FFFFFF":"#39516D"),BorderThickness=new W.Thickness(0),Cursor=W.Input.Cursors.Hand};
  t.Template=(C.ControlTemplate)W.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='b' CornerRadius='9' Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' /></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.82'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.68'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
  return t;
 }
 static C.Border TranslationCard(C.Panel panel){return new C.Border{Background=Ink("#FFFFFF"),CornerRadius=new W.CornerRadius(17),Padding=new W.Thickness(21),Margin=new W.Thickness(12),Effect=new W.Media.Effects.DropShadowEffect{BlurRadius=23,ShadowDepth=3,Opacity=.23,Color=W.Media.Color.FromRgb(24,42,68)},Child=panel};}
 static C.Border Badge(string label){return new C.Border{Background=Ink("#EBF3FF"),CornerRadius=new W.CornerRadius(7),Padding=new W.Thickness(8,3,8,3),HorizontalAlignment=W.HorizontalAlignment.Left,Child=TranslateText(label,12,"#2868C3",true)};}
 [DllImport("user32.dll",EntryPoint="SetWindowPos")]static extern bool PlaceTranslation(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
 static void PositionTranslation(W.Window w,Point point){
  try{var h=new W.Interop.WindowInteropHelper(w).Handle;Box b;if(h==IntPtr.Zero||!GetWindowRect(h,out b))return;var area=Screen.FromPoint(point).WorkingArea;int width=b.R-b.L,height=b.B-b.T;int x=Math.Max(area.Left,Math.Min(point.X+14,area.Right-width));int y=Math.Max(area.Top,Math.Min(point.Y+18,area.Bottom-height));PlaceTranslation(h,IntPtr.Zero,x,y,0,0,0x15);}catch{}
 }
 static void TranslateSelection(IntPtr browser,Point start,Point release,long epoch){
  // Configuration and enabled state are checked before any browser selection access.
  string issue=TranslationConfigurationIssue();if(issue!=null){ShowTranslationNotice("请先配置翻译接口",issue+"  点击去配置，填写 URL、POST JSON 和返回值映射。",release,true);return;}
  if(!translationEnabled){ShowTranslationNotice("划词翻译已关闭","请在翻译设置中启用该功能。",release,true);return;}
  Action<string,string> notify=(title,msg)=>Later(delegate{if(GetForegroundWindow()==browser&&Interlocked.Read(ref inputEpoch)==epoch)ShowTranslationNotice(title,msg,release,false);});
  ThreadPool.QueueUserWorkItem(delegate{
   try{
    if(GetForegroundWindow()!=browser||Interlocked.Read(ref inputEpoch)!=epoch)return;
    int pid=BrowserPid(browser);var hit=System.Windows.Automation.AutomationElement.FromPoint(new W.Point(start.X,start.Y));
    if(hit==null||!WithinDocument(hit,pid,true)){notify("未在网页正文中执行","请先选中网页正文，再在正文区域画翻译手势。");return;}
    string source=null;bool supported=false,over=false;
    for(var el=hit;el!=null;el=System.Windows.Automation.TreeWalker.RawViewWalker.GetParent(el)){
     var state=el.Current;if(state.ControlType==System.Windows.Automation.ControlType.Document){
      object pat;if(el.TryGetCurrentPattern(System.Windows.Automation.TextPattern.Pattern,out pat)){
       supported=true;var selected=((System.Windows.Automation.TextPattern)pat).GetSelection();var parts=new List<string>();int length=0;
       foreach(var range in selected){string value=range.GetText(2049);if(!String.IsNullOrWhiteSpace(value)){length+=value.Length+(parts.Count>0?2:0);if(length>2048){over=true;break;}parts.Add(value);}}
       if(!over){var selectedText=String.Join(Environment.NewLine,parts).Trim();source=String.IsNullOrWhiteSpace(selectedText)?null:Regex.Replace(selectedText,@"[\p{C}-[\r\n\t]]","");}
      }break;
     }
    }
    if(!supported){notify("无法读取选区","当前网页或浏览器未提供可读取的文本选区。可以先在普通网页正文中重试。");return;}
    if(over){notify("选区过长","单次最多翻译 2048 个字符，请缩小选区后重试。");return;}
    if(String.IsNullOrWhiteSpace(source)){notify("尚未选中文字","请先选中要翻译的网页文字，再画翻译手势。");return;}
    string confirmed=source;FixtureLog("translation selected length="+confirmed.Length);Later(delegate{if(translationEnabled&&!pause.Checked&&GetForegroundWindow()==browser&&Interlocked.Read(ref inputEpoch)==epoch)ShowTranslation(confirmed,release,false);});
   }catch{notify("无法读取选区","浏览器没有返回可用的选区，请在普通正文中重新选择。");}
  });
 }
 static void ShowTranslation(string source,Point point,bool demo,W.Window owner=null,string demoResult=null,bool backgroundDemo=false){
  if(String.IsNullOrEmpty(source)||source.Length>2048)return;
  if(translationPopup!=null)translationPopup.Close();
  string target=demo?"zh-Hans":TargetLanguage(source,httpTranslationProfile==null?translationTarget:httpTranslationProfile.Target);bool configured=TranslationConfigured();string serviceName=TranslationServiceName();
  var root=new C.Grid();
  var w=new W.Window{Title=demo?"Chark Gestures · 翻译预览 QA":"Chark Gestures · 划词翻译",Width=456,MaxHeight=650,SizeToContent=W.SizeToContent.Height,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=(demo&&owner==null)||fixtureTranslationMode,Topmost=true,ShowActivated=demo&&!backgroundDemo,FontFamily=new W.Media.FontFamily("Microsoft YaHei UI, Segoe UI"),FontSize=14,Content=TranslationCard(root)};
  if(owner!=null)w.Owner=owner;TrackTranslationPopup(w,demo&&!backgroundDemo);
  var head=new C.DockPanel{LastChildFill=true,Margin=new W.Thickness(0,0,0,13)};
  var close=TranslationCloseButton();C.DockPanel.SetDock(close,C.Dock.Right);head.Children.Add(close);close.Click+=delegate{w.Close();};var plus=TranslationZoomButton("+","放大 10%");plus.Name="ZoomPlus";C.DockPanel.SetDock(plus,C.Dock.Right);head.Children.Add(plus);var percent=TranslateText(translationZoom+"%",11,"#64748B");percent.Margin=new W.Thickness(3,6,3,0);percent.VerticalAlignment=W.VerticalAlignment.Top;C.DockPanel.SetDock(percent,C.Dock.Right);head.Children.Add(percent);var minus=TranslationZoomButton("−","缩小 10%");minus.Name="ZoomMinus";C.DockPanel.SetDock(minus,C.Dock.Right);head.Children.Add(minus);
  var hstack=new C.StackPanel();hstack.Children.Add(TranslateText("划词翻译",20,"#182943",true));var subtitle=TranslateText(demo?"界面预览 · 不联网":"自动识别来源语言",11.7,"#75869B");hstack.Children.Add(subtitle);head.Children.Add(hstack);AddTranslationRow(root,head);
  var languages=Badge("自动识别  →  "+LanguageLabel(target));AddTranslationRow(root,languages);
  var originalTitle=TranslateText("原文",12,"#667991",true);originalTitle.Margin=new W.Thickness(0,14,0,5);AddTranslationRow(root,originalTitle);
  var original=TranslateText(source,14,"#425269");var originalScroll=new C.ScrollViewer{Name="OriginalScroll",MaxHeight=112,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=C.ScrollBarVisibility.Disabled,Content=original};AddTranslationRow(root,new C.Border{CornerRadius=new W.CornerRadius(10),Background=Ink("#F5F7FA"),Padding=new W.Thickness(12),Child=originalScroll});
  var resultTitle=TranslateText("译文",12,"#667991",true);resultTitle.Margin=new W.Thickness(0,15,0,5);AddTranslationRow(root,resultTitle);
  var translated=TranslateText(demo?(demoResult??"细节决定成败。出色的设计让一切显得轻松自然。"):!configured?"在线翻译服务尚未配置。请在设置中填写接口地址、请求参数和返回路径，再试一次。":"正在翻译…",17,demo?"#182943":"#536A83",false);
  var resultScroll=new C.ScrollViewer{Name="ResultScroll",MaxHeight=205,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=C.ScrollBarVisibility.Disabled,Content=translated};var resultFrame=new C.Border{CornerRadius=new W.CornerRadius(11),Background=Ink("#F0F6FF"),BorderBrush=Ink("#DCE9FD"),BorderThickness=new W.Thickness(1),Padding=new W.Thickness(14),Child=resultScroll};AddTranslationRow(root,resultFrame,true);
  var bottom=new C.DockPanel{LastChildFill=true,Margin=new W.Thickness(0,16,0,0)};
  bool needsConfig=!demo&&!configured;var copy=TranslateButton(needsConfig?"去配置":"复制译文",true);copy.Name="TranslationCopy";copy.MinWidth=90;copy.Height=34;copy.VerticalAlignment=W.VerticalAlignment.Center;copy.IsEnabled=demo||needsConfig;C.DockPanel.SetDock(copy,C.Dock.Right);bottom.Children.Add(copy);
  var status=TranslateText(demo?"演示文本 · 无网络请求":!configured?"未配置 · 不会发送文本":serviceName+" · 在线翻译",11.2,"#71849B");status.VerticalAlignment=W.VerticalAlignment.Center;status.Margin=new W.Thickness(0,0,7,0);bottom.Children.Add(status);AddTranslationRow(root,bottom);Action applyZoom=delegate{percent.Text=translationZoom+"%";minus.IsEnabled=translationZoom>70;plus.IsEnabled=translationZoom<160;SetTranslationZoom(w,root,originalScroll,resultScroll,point,translationZoom);};plus.Click+=delegate{translationZoom=TranslationZoomStep(translationZoom,10);applyZoom();if(!demo)SaveTranslationZoom();};minus.Click+=delegate{translationZoom=TranslationZoomStep(translationZoom,-10);applyZoom();if(!demo)SaveTranslationZoom();};applyZoom();
  var cts=new CancellationTokenSource();bool closed=false;
  copy.Click+=async delegate{if(needsConfig){w.Close();Settings();if(settings!=null)TranslationSettings(settings);return;}if(!copy.IsEnabled)return;string snapshot=translated.Text;IntPtr clipboardOwner=ui!=null&&!ui.IsDisposed?ui.Handle:new W.Interop.WindowInteropHelper(w).Handle;uint sequence=GetClipboardSequenceNumber();copy.IsEnabled=false;copy.Content="复制中…";string failure;try{failure=await Task.Run(()=>CopyTranslationText(snapshot,clipboardOwner,sequence));}catch{failure="复制失败，请重试";}if(closed)return;copy.IsEnabled=true;copy.Content=failure==null?"已复制":"复制译文";status.Text=failure??(demo?"演示文本 · 无网络请求":serviceName+" · 机器翻译");};
  w.PreviewKeyDown+=(sender,e)=>{if(e.Key==W.Input.Key.Escape)w.Close();};
  w.Closed+=delegate{closed=true;try{cts.Cancel();}catch(ObjectDisposedException){}};
  w.ContentRendered+=delegate{applyZoom();PositionTranslation(w,point);};w.SizeChanged+=delegate{PositionTranslation(w,point);};w.Show();PositionTranslation(w,point);
  if(demo||!configured){cts.Dispose();return;}
  ITranslationProvider provider=CreateTranslationProvider();
  Task.Run(async delegate{
   TranslationResult result=null;string error=null;
   try{result=await provider.TranslateAsync(source,target,cts.Token).ConfigureAwait(false);}
   catch(Exception ex){error=FormatTranslationError(ex);}
   try{w.Dispatcher.BeginInvoke(new Action(delegate{
    if(closed)return;
    if(result!=null){translated.Text=result.Text;translated.Foreground=Ink("#182943");copy.IsEnabled=true;subtitle.Text=LanguageLabel(result.SourceLanguage)+"  →  "+LanguageLabel(target);status.Text=serviceName+" · 机器翻译";}else{translated.Text=error??"翻译失败";translated.Foreground=Ink("#9B4939");status.Text="未生成译文 · 可重新画手势";}
    w.UpdateLayout();PositionTranslation(w,point);
   }));}finally{cts.Dispose();}
  });
 }
 static void LegacyTranslationSettings(W.Window owner){
  var w=new W.Window{Title="划词翻译 · 设置",Owner=owner,Width=500,SizeToContent=W.SizeToContent.Height,ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=false,WindowStartupLocation=W.WindowStartupLocation.CenterOwner,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,FontFamily=owner.FontFamily,FontSize=14};
  w.Resources.MergedDictionaries.Add(owner.Resources);
  var root=new C.StackPanel();w.Content=TranslationCard(root);
  root.Children.Add(TranslateText("划词翻译",23,"#182943",true));
  var desc=TranslateText("选中网页文字后，按住右键画圆圈（5 段，顺逆时针、任意起点）翻译。手势可在主界面自由配置。",13,"#687D95");desc.Margin=new W.Thickness(0,5,0,14);root.Children.Add(desc);
  var enabledBox=new C.CheckBox{Content="启用划词翻译手势",IsChecked=translationEnabled};root.Children.Add(enabledBox);
  var service=Badge("Azure Translator · 自备 API 密钥");service.Margin=new W.Thickness(0,7,0,11);root.Children.Add(service);
  root.Children.Add(TranslateText("API 密钥（仅本机加密保存）",12,"#516780",true));var password=new C.PasswordBox{Password=translationKey,Margin=new W.Thickness(0,5,0,12),Padding=new W.Thickness(9),MinHeight=34,Background=W.Media.Brushes.Transparent,BorderThickness=new W.Thickness(0)};root.Children.Add(new C.Border{CornerRadius=new W.CornerRadius(8),Background=Ink("#F7F9FC"),BorderThickness=new W.Thickness(1),BorderBrush=Ink("#DCE4EF"),Child=password});
  root.Children.Add(TranslateText("资源区域（全球资源可留空）",12,"#516780",true));var region=new C.TextBox{Text=translationRegion,Margin=new W.Thickness(0,5,0,12),Padding=new W.Thickness(9),MinHeight=33,Background=W.Media.Brushes.Transparent,BorderThickness=new W.Thickness(0)};root.Children.Add(new C.Border{CornerRadius=new W.CornerRadius(8),Background=Ink("#F7F9FC"),BorderThickness=new W.Thickness(1),BorderBrush=Ink("#DCE4EF"),Child=region});
  root.Children.Add(TranslateText("目标语言",12,"#516780",true));var lang=new C.ComboBox{Margin=new W.Thickness(0,6,0,13),MinHeight=32,ItemsSource=new[]{"智能判断（中英互译）","简体中文","English","日本語"}};var targets=new[]{"auto","zh-Hans","en","ja"};lang.SelectedIndex=Math.Max(0,Array.IndexOf(targets,translationTarget));root.Children.Add(lang);
  var privacy=TranslateText("只有你主动执行翻译手势并配置服务后，选中的文本才会发送到 Azure。程序不会上传整个网页或后台收集翻译记录；API 按字符计费。",12,"#687D95");root.Children.Add(new C.Border{Background=Ink("#F3F6FA"),CornerRadius=new W.CornerRadius(9),Padding=new W.Thickness(11),Child=privacy});
  var error=TranslateText("",12,"#AD463A");error.Margin=new W.Thickness(0,5,0,0);root.Children.Add(error);
  var bar=new C.DockPanel{LastChildFill=false,Margin=new W.Thickness(0,12,0,0)};
  var preview=TranslateButton("预览界面");preview.Click+=delegate{ShowTranslation("Small details make a big difference. Great design feels effortless.",Cursor.Position,true,w);};C.DockPanel.SetDock(preview,C.Dock.Left);bar.Children.Add(preview);
  var save=TranslateButton("保存设置",true);C.DockPanel.SetDock(save,C.Dock.Right);bar.Children.Add(save);
  var cancel=TranslateButton("取消");cancel.Margin=new W.Thickness(0,0,8,0);C.DockPanel.SetDock(cancel,C.Dock.Right);bar.Children.Add(cancel);cancel.Click+=delegate{w.Close();};
  root.Children.Add(bar);
  save.Click+=delegate{try{SaveTranslationSettings(enabledBox.IsChecked==true,password.Password.Trim(),region.Text.Trim().ToLowerInvariant(),targets[lang.SelectedIndex]);var entry=settings==null?null:settings.FindName("translation") as C.Button;if(entry!=null)entry.Content=!translationEnabled?"翻译 · 已关闭":String.IsNullOrEmpty(translationKey)?"翻译 · 未配置":"翻译 · 已配置";w.Close();}catch{error.Text="配置无效或无法保存，请检查区域与密钥。";}};
  w.PreviewKeyDown+=(sender,e)=>{if(e.Key==W.Input.Key.Escape)w.Close();};w.ShowDialog();
 }
 sealed class TranslationMock:HttpMessageHandler{
  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
   if(req.Method!=HttpMethod.Post||req.RequestUri.Host!="api.cognitive.microsofttranslator.com"||!req.RequestUri.Query.Contains("to=zh-Hans")||!req.Headers.Contains("Ocp-Apim-Subscription-Key")||!req.Headers.Contains("Ocp-Apim-Subscription-Region")||!(await req.Content.ReadAsStringAsync()).Contains("synthetic"))throw new Exception("test request invalid");
   return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("[{\"detectedLanguage\":{\"language\":\"en\"},\"translations\":[{\"text\":\"合成测试\",\"to\":\"zh-Hans\"}]}]",Encoding.UTF8,"application/json")};
  }
 }
 static int TranslationTest(){var button=TranslateButton("test");if(button.Template==null)return 110;
  if(TargetLanguage("这是中文","auto")!="en"||TargetLanguage("English sentence","auto")!="zh-Hans"||TargetLanguage("English","ja")!="ja"||ValidRegion("bad\r\nheader"))return 111;
  var d=new DragCapture{Distance=20,Search=true};if(DragDistanceMatch(d,new Point(-40,0))||!DragDistanceMatch(d,new Point(40,0)))return 112;var stroke=new Stroke(0,0);foreach(char dir in "ULDRU")stroke.Add(stroke.X+(dir=='R'?35:dir=='L'?-35:0),stroke.Y+(dir=='D'?35:dir=='U'?-35:0),20);if(stroke.Directions!="ULDRU"||!defaults.ContainsKey(stroke.Directions)||defaults[stroke.Directions]!="@translate")return 113;
  try{using(var c=new HttpClient(new TranslationMock())){var result=new AzureTranslatorProvider("synthetic-key","eastus",c).TranslateAsync("synthetic","zh-Hans",CancellationToken.None).GetAwaiter().GetResult();if(result.Text!="合成测试"||result.SourceLanguage!="en")return 114;}}catch{return 115;}
  var tmp=Path.Combine(Path.GetTempPath(),"CharkGestures-translation-"+Guid.NewGuid().ToString("N"));config=Path.Combine(tmp,"settings.txt");
  try{SaveTranslationSettings(true,"synthetic-fixture-key","eastus","ja");if(File.ReadAllText(TranslationPath()).Contains("synthetic-fixture-key"))return 116;translationKey="";translationEnabled=false;LoadTranslationSettings();if(!translationEnabled||translationKey!="synthetic-fixture-key"||translationRegion!="eastus"||translationTarget!="ja")return 117;}finally{if(File.Exists(TranslationPath()))File.Delete(TranslationPath());if(Directory.Exists(tmp))Directory.Delete(tmp);}
  return 0;
 }

 static T TranslationVisual<T>(W.DependencyObject parent,string name) where T:W.FrameworkElement{
  var control=parent as T;if(control!=null&&control.Name==name)return control;
  for(int i=0;i<W.Media.VisualTreeHelper.GetChildrenCount(parent);i++){var found=TranslationVisual<T>(W.Media.VisualTreeHelper.GetChild(parent,i),name);if(found!=null)return found;}return null;
 }
 static void CaptureTranslationLayout(W.Window w,string path){
  w.UpdateLayout();var content=(W.FrameworkElement)w.Content;int width=Math.Max(1,(int)Math.Ceiling(w.ActualWidth)),height=Math.Max(1,(int)Math.Ceiling(w.ActualHeight));
  var drawing=new W.Media.DrawingVisual();using(var dc=drawing.RenderOpen()){dc.DrawRectangle(Ink("#EDF1F7"),null,new W.Rect(0,0,width,height));var visual=new W.Media.VisualBrush(content){Stretch=W.Media.Stretch.Fill,ViewboxUnits=W.Media.BrushMappingMode.Absolute,Viewbox=new W.Rect(0,0,content.ActualWidth,content.ActualHeight)};dc.DrawRectangle(visual,null,new W.Rect(content.Margin.Left,content.Margin.Top,content.ActualWidth,content.ActualHeight));}
  var bm=new W.Media.Imaging.RenderTargetBitmap(width,height,96,96,W.Media.PixelFormats.Pbgra32);bm.Render(drawing);var enc=new W.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(W.Media.Imaging.BitmapFrame.Create(bm));using(var f=File.Create(path))enc.Save(f);
 }
 static int TranslationLayoutTest(){W.Media.RenderOptions.ProcessRenderMode=W.Interop.RenderMode.SoftwareOnly;
  string source=String.Concat(System.Linq.Enumerable.Repeat("This is a synthetic long source paragraph for the translation layout test. ",24));
  string result=String.Concat(System.Linq.Enumerable.Repeat("这是用于验证长译文布局的模拟文本。长文本应该在独立的区域中滚动，底部的复制按钮始终完整可见。",80));
  translationZoom=100;ShowTranslation(source,Cursor.Position,true,null,result,true);var w=translationPopup;
  try{
   Func<bool> verify=delegate{
    w.Dispatcher.Invoke(W.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{}));w.UpdateLayout();
    var original=TranslationVisual<C.ScrollViewer>(w,"OriginalScroll");var translated=TranslationVisual<C.ScrollViewer>(w,"ResultScroll");var copy=TranslationVisual<C.Button>(w,"TranslationCopy");
    if(original==null||translated==null||copy==null)return false;
    var pt=copy.TranslatePoint(new W.Point(copy.ActualWidth,copy.ActualHeight),w);
    bool valid=original.ExtentHeight>original.ViewportHeight&&translated.ExtentHeight>translated.ViewportHeight&&original.ComputedVerticalScrollBarVisibility==W.Visibility.Visible&&translated.ComputedVerticalScrollBarVisibility==W.Visibility.Visible&&copy.ActualHeight>=33&&copy.ActualWidth>=89&&pt.Y<=w.ActualHeight+1&&pt.X<=w.ActualWidth+1;
    File.AppendAllText("translation-layout-test.txt","scale="+translationZoom+" window="+w.ActualWidth+"x"+w.ActualHeight+" scroll="+original.ViewportHeight+"/"+original.ExtentHeight+","+translated.ViewportHeight+"/"+translated.ExtentHeight+" copy="+copy.ActualWidth+"x"+copy.ActualHeight+" position="+pt+" valid="+valid+Environment.NewLine);
    return valid;
   };
   if(!verify())return 150;CaptureTranslationLayout(w,"translation-long-100.png");
   var plus=TranslationVisual<C.Button>(w,"ZoomPlus");var minus=TranslationVisual<C.Button>(w,"ZoomMinus");if(plus==null||minus==null)return 151;
   plus.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));if(translationZoom!=110||!verify())return 152;CaptureTranslationLayout(w,"translation-long-110.png");
   minus.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));if(translationZoom!=100||!verify())return 153;
   for(int i=0;i<6;i++)plus.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));if(translationZoom!=160||!verify()||plus.IsEnabled)return 154;
   CaptureTranslationLayout(w,"translation-long-160.png");return 0;
  }finally{if(w!=null&&w.IsVisible)w.Close();translationZoom=100;}
 }
}