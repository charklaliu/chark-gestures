using W=System.Windows;using C=System.Windows.Controls;
using System;using System.IO;using System.Text;using System.Text.RegularExpressions;using System.Collections.Generic;using System.Diagnostics;using System.Net.Http;using System.Security.Cryptography;using System.Threading.Tasks;

partial class Gestures {
 const string DefaultGitHubRepo="charklaliu/chark-gestures";
 sealed class UpdatePrefs {
  public string Source{get;set;} public string GitHubRepo{get;set;} public string DomesticUrl{get;set;}
  public UpdatePrefs(){Source="github";GitHubRepo=DefaultGitHubRepo;DomesticUrl="";}
 }
 sealed class GitHubAsset {public string name{get;set;} public string browser_download_url{get;set;} public int size{get;set;}}
 sealed class GitHubRelease {public string tag_name{get;set;} public string body{get;set;} public bool draft{get;set;} public bool prerelease{get;set;} public GitHubAsset[] assets{get;set;}}
 static string UpdatePrefsPath(){return Path.Combine(Path.GetDirectoryName(config),"update-source.dat");}
 static System.Web.Script.Serialization.JavaScriptSerializer UpdateJson(){return new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=1024*1024,RecursionLimit=16};}
 static string ValidateRepo(string value){
  string r=(value??"").Trim();
  if(!Regex.IsMatch(r,@"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_.-]{1,100}$")||r.EndsWith("/.")||r.EndsWith("/.."))throw new FormatException("请填写 GitHub 仓库 owner/repo。");
  return r;
 }
 static void ValidateUpdatePrefs(UpdatePrefs p){
  if(p==null||(p.Source!="github"&&p.Source!="domestic"))throw new FormatException("请选择更新源。");
  p.GitHubRepo=ValidateRepo(p.GitHubRepo);if(p.GitHubRepo.Equals("charklaliu/CharkGestures",StringComparison.OrdinalIgnoreCase))p.GitHubRepo=DefaultGitHubRepo;p.DomesticUrl=(p.DomesticUrl??"").Trim();
  if(p.DomesticUrl!=""||p.Source=="domestic"){
   try{var u=DownloadUrl(p.DomesticUrl);if(u.Fragment!="")throw new FormatException();}catch(FormatException){throw new FormatException("国内更新地址必须是有效 HTTPS 接口。");}
  }
 }
 static UpdatePrefs LoadUpdatePrefs(){
  try{var path=UpdatePrefsPath();if(!File.Exists(path))return new UpdatePrefs();
   var p=UpdateJson().Deserialize<UpdatePrefs>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)));ValidateUpdatePrefs(p);return p;
  }catch{return new UpdatePrefs();}
 }
 static void SaveUpdatePrefs(UpdatePrefs p){
  ValidateUpdatePrefs(p);var path=UpdatePrefsPath();Directory.CreateDirectory(Path.GetDirectoryName(path));
  var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(UpdateJson().Serialize(p)),null,DataProtectionScope.CurrentUser);
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{File.WriteAllBytes(tmp,data);if(File.Exists(path))File.Replace(tmp,path,path+".bak",true);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static string RepoPage(string repo){return "https://github.com/"+ValidateRepo(repo)+"/releases";}
 static void OpenGitHubPage(string repo){Process.Start(new ProcessStartInfo(RepoPage(repo)){UseShellExecute=true});}
 static bool SourceEditor(W.Window owner){
  var p=LoadUpdatePrefs();
  var d=new W.Window{Title="更新源",Owner=owner,WindowStartupLocation=W.WindowStartupLocation.CenterOwner,Width=530,SizeToContent=W.SizeToContent.Height,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,ShowInTaskbar=false,ResizeMode=W.ResizeMode.NoResize,FontFamily=owner.FontFamily,FontSize=14};
  var root=new C.StackPanel();d.Content=new C.Border{CornerRadius=new W.CornerRadius(18),Background=W.Media.Brushes.White,Padding=new W.Thickness(25),Margin=new W.Thickness(14),Child=root,Effect=new W.Media.Effects.DropShadowEffect{BlurRadius=18,ShadowDepth=3,Opacity=.2}};
  Action<string,int> label=(s,m)=>root.Children.Add(new C.TextBlock{Text=s,Foreground=Ink("#485D79"),Margin=new W.Thickness(0,m,0,7),TextWrapping=W.TextWrapping.Wrap});
  root.Children.Add(new C.TextBlock{Text="更新源",FontSize=23,FontWeight=W.FontWeights.SemiBold,Foreground=Ink("#182743")});
  label("选择下载新版本的渠道。GitHub 为默认；国内镜像使用独立 HTTPS 更新接口。",12);
  var choice=new C.ComboBox{MinHeight=34,ItemsSource=new[]{"GitHub · 默认","国内更新 · 自定义 HTTPS"},SelectedIndex=p.Source=="domestic"?1:0};root.Children.Add(choice);
  label("GitHub 仓库（owner/repo）",16);
  var repo=new C.TextBox{Text=p.GitHubRepo,MinHeight=34,Padding=new W.Thickness(8,5,8,5)};root.Children.Add(repo);
  label("国内更新接口（含查询参数，可留空）",16);
  var domestic=new C.PasswordBox{Password=p.DomesticUrl,MinHeight=34,Padding=new W.Thickness(8,5,8,5)};root.Children.Add(domestic);
  label("更新源和国内地址仅保存在本机。自动安装必须通过发布签名校验；未签名版本不自动执行。",12);
  var status=new C.TextBlock{Foreground=Ink("#A24B3F"),TextWrapping=W.TextWrapping.Wrap,Margin=new W.Thickness(0,4,0,12)};root.Children.Add(status);
  var bar=new C.StackPanel{Orientation=C.Orientation.Horizontal,HorizontalAlignment=W.HorizontalAlignment.Right};root.Children.Add(bar);var style=(W.Style)owner.FindResource(typeof(C.Button));
  var cancel=new C.Button{Content="取消",IsCancel=true,Style=style,Margin=new W.Thickness(0,0,10,0)};
  var save=new C.Button{Content="保存",Style=style,Background=Ink("#3068ED"),Foreground=W.Media.Brushes.White};
  cancel.Click+=delegate{d.Close();};save.Click+=delegate{try{SaveUpdatePrefs(new UpdatePrefs{Source=choice.SelectedIndex==1?"domestic":"github",GitHubRepo=repo.Text,DomesticUrl=domestic.Password});d.DialogResult=true;}catch(FormatException ex){status.Text=ex.Message;}catch{status.Text="更新源未保存，请检查本机配置权限。";}};bar.Children.Add(cancel);bar.Children.Add(save);
  return d.ShowDialog()==true;
 }
 static bool GitHubAssetUrl(Uri url,string repo,string tag,string name){
  string expected="/"+ValidateRepo(repo)+"/releases/download/"+tag+"/"+name;
  return url.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase)&&url.IsDefaultPort&&url.Query==""&&url.Fragment==""&&url.AbsolutePath.Equals(expected,StringComparison.OrdinalIgnoreCase);
 }
 static bool TrustedGitHubRedirect(Uri u){
  return u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&(u.Host=="release-assets.githubusercontent.com"||u.Host=="objects.githubusercontent.com"||u.Host=="github-releases.githubusercontent.com");
 }
 static async Task<byte[]> GitHubGet(Uri uri,int limit,bool asset){
  using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
  using(var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(asset?60:12),MaxResponseContentBufferSize=limit}){
   client.DefaultRequestHeaders.UserAgent.ParseAdd("CharkGestures/"+Release.ToString(3));
   for(int hops=0;hops<4;hops++){
    using(var response=await client.GetAsync(uri)){
     int code=(int)response.StatusCode;
     if(asset&&(code==301||code==302||code==303||code==307||code==308)){
      var loc=response.Headers.Location;if(loc==null)throw new InvalidDataException("GitHub 下载跳转缺少地址。");
      var next=loc.IsAbsoluteUri?loc:new Uri(uri,loc);
      if(!TrustedGitHubRedirect(next))throw new InvalidDataException("GitHub 下载跳转未经允许，已阻止。");uri=next;continue;
     }
     if(code==404&&!asset)throw new InvalidDataException("GitHub 暂无正式版本，或仓库尚未公开。可在更新源中切换国内渠道。");
     if(!response.IsSuccessStatusCode)throw new InvalidDataException("GitHub 返回 HTTP "+code+"，请检查网络或稍后重试。");
     var bytes=await response.Content.ReadAsByteArrayAsync();if(bytes.Length>limit)throw new InvalidDataException("更新内容过大。");return bytes;
    }
   }
  }
  throw new InvalidDataException("GitHub 下载跳转次数超限。");
 }
 static GitHubAsset FindAsset(GitHubRelease r,string repo,string name){
  if(r.assets==null)return null;GitHubAsset match=null;
  foreach(var a in r.assets){if(a==null||a.name!=name)continue;if(match!=null)throw new InvalidDataException("GitHub 发布资产重名。");
   if(a.size<1||a.size>MaxPackage||!GitHubAssetUrl(DownloadUrl(a.browser_download_url),repo,r.tag_name,name))throw new InvalidDataException("GitHub 发布资产地址不合法。");match=a;
  }return match;
 }
 static async Task CheckGitHubUpdate(W.Window f,C.Button button,UpdatePrefs p){
  string repo=ValidateRepo(p.GitHubRepo);
  var raw=await GitHubGet(new Uri("https://api.github.com/repos/"+repo+"/releases/latest"),1024*1024,false);
  if(!f.IsVisible)return;
  var r=UpdateJson().Deserialize<GitHubRelease>(Encoding.UTF8.GetString(raw));
  if(r==null||r.draft||r.prerelease||!Regex.IsMatch(r.tag_name??"",@"^v\d+\.\d+\.\d+$"))throw new InvalidDataException("GitHub 正式版本元数据无效。");
  Version v=ParseRelease(r.tag_name);if(v<=Release){Notice(f,"当前版本 v"+Release.ToString(3)+" · GitHub","已是最新版本");return;}
  string name="CharkGestures-"+v.ToString(3)+".exe";
  var a=FindAsset(r,repo,name);var sig=FindAsset(r,repo,name+".sig");
  if(a==null||sig==null||sig.size>4096){
   if(Dialog(f,"发现 GitHub 新版本","v"+v.ToString(3)+" 尚无可验证的发布签名。不会自动安装，可前往项目 Releases 查看下载。",true,"打开发布页").ShowDialog()==true)OpenGitHubPage(repo);
   return;
  }
  string note=(r.body??"").Trim();if(note.Length>1600)note=note.Substring(0,1600)+"…";
  if(Dialog(f,"发现 GitHub 新版本","v"+Release.ToString(3)+" → v"+v.ToString(3)+"\n\n"+note+"\n\n更新必须通过发布签名校验。",true).ShowDialog()!=true)return;
  f.IsEnabled=false;
  try{
   button.Content="下载中…";string signature=Encoding.UTF8.GetString(await GitHubGet(DownloadUrl(sig.browser_download_url),4096,true)).Trim().TrimStart('\uFEFF');
   if(!HasSignature(signature))throw new InvalidDataException("GitHub 发布签名格式无效。");
   byte[] bytes=await GitHubGet(DownloadUrl(a.browser_download_url),MaxPackage,true);
   if(!f.IsVisible)return;
   if(bytes.Length!=a.size)throw new InvalidDataException("GitHub 发布资产大小不符。");
   StageDownloaded(f,bytes,name,v,signature);
  }finally{if(f.IsVisible)f.IsEnabled=true;}
 }
 static int UpdateSourceTest(){
  string original=config;string folder=Path.Combine(Path.GetTempPath(),"CG-update-test-"+Guid.NewGuid().ToString("N"));
  try{
   config=Path.Combine(folder,"settings.txt");var p=LoadUpdatePrefs();if(p.Source!="github"||p.GitHubRepo!=DefaultGitHubRepo)return 171;
   p.GitHubRepo="charklaliu/CharkGestures";p.DomesticUrl="https://example.test/feed?appKey=fixture-not-secret";p.Source="domestic";SaveUpdatePrefs(p);
   if(Encoding.UTF8.GetString(File.ReadAllBytes(UpdatePrefsPath())).Contains("fixture-not-secret"))return 172;
   p=LoadUpdatePrefs();if(p.Source!="domestic"||p.GitHubRepo!=DefaultGitHubRepo||!p.DomesticUrl.EndsWith("fixture-not-secret"))return 173;
   p.Source="github";SaveUpdatePrefs(p);if(LoadUpdatePrefs().Source!="github"||!File.Exists(UpdatePrefsPath()+".bak"))return 174;
   try{ValidateRepo("x/../evil");return 175;}catch(FormatException){}
   string repo=DefaultGitHubRepo,tag="v1.0.0",name="CharkGestures-1.0.0.exe";
   if(!GitHubAssetUrl(new Uri("https://github.com/"+repo+"/releases/download/"+tag+"/"+name),repo,tag,name))return 176;
   if(GitHubAssetUrl(new Uri("https://evil.test/"+repo+"/releases/download/"+tag+"/"+name),repo,tag,name)||TrustedGitHubRedirect(new Uri("https://evil.test/asset"))||!TrustedGitHubRedirect(new Uri("https://release-assets.githubusercontent.com/object?token=test")))return 177;
   try{ValidateUpdatePrefs(new UpdatePrefs{Source="domestic",DomesticUrl="http://example.test"});return 178;}catch(FormatException){}
   return 0;
  }finally{config=original;try{if(Directory.Exists(folder)){foreach(var file in Directory.GetFiles(folder))File.Delete(file);Directory.Delete(folder);}}catch{}}
 }
}
