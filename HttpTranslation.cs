using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using W=System.Windows;
using C=System.Windows.Controls;
using Json=System.Web.Script.Serialization.JavaScriptSerializer;

partial class Gestures {
 public sealed class HttpTranslationProfile {
  public bool Enabled{get;set;} public string Name{get;set;} public string Url{get;set;}
  public string Headers{get;set;} public string Body{get;set;} public string ResultPath{get;set;}
  public string SourcePath{get;set;} public string ApiKey{get;set;} public string Target{get;set;}
  public bool AllowPlainHttp{get;set;} public bool RawText{get;set;}
 }
 static HttpTranslationProfile httpTranslationProfile;
 static bool httpProfileUnreadable;
 static string HttpProfilePath(){return Path.Combine(Path.GetDirectoryName(config),"translation-http.dat");}
 static Json HttpJson(){return new Json{MaxJsonLength=1024*1024,RecursionLimit=32};}
 static HttpTranslationProfile Preset(int i){
  if(i==0)return new HttpTranslationProfile{Enabled=true,Name="Azure Translator",Url="https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to={{target}}",Headers="{\r\n  \"Ocp-Apim-Subscription-Key\": \"{{api_key}}\"\r\n}",Body="[\r\n  {\"Text\": \"{{text}}\"}\r\n]",ResultPath="[0].translations[0].text",SourcePath="[0].detectedLanguage.language",ApiKey="",Target="auto"};
  if(i==1)return new HttpTranslationProfile{Enabled=true,Name="阿里云百炼 Qwen-MT",Url="https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions",Headers="{\r\n  \"Authorization\": \"Bearer {{api_key}}\"\r\n}",Body="{\r\n  \"model\": \"qwen-mt-flash\",\r\n  \"messages\": [{\"role\": \"user\", \"content\": \"{{text}}\"}],\r\n  \"translation_options\": {\r\n    \"source_lang\": \"auto\",\r\n    \"target_lang\": \"{{target_lang}}\"\r\n  },\r\n  \"stream\": false\r\n}",ResultPath="choices[0].message.content",SourcePath="",ApiKey="",Target="auto"};
  if(i==2)return new HttpTranslationProfile{Enabled=true,Name="魔搭 / OpenAI 兼容",Url="https://api-inference.modelscope.cn/v1/chat/completions",Headers="{\r\n  \"Authorization\": \"Bearer {{api_key}}\"\r\n}",Body="{\r\n  \"model\": \"请填写模型 ID\",\r\n  \"messages\": [\r\n    {\"role\": \"system\", \"content\": \"Translate into {{target_lang}}. Return only translated text.\"},\r\n    {\"role\": \"user\", \"content\": \"{{text}}\"}\r\n  ],\r\n  \"stream\": false\r\n}",ResultPath="choices[0].message.content",SourcePath="",ApiKey="",Target="auto"};
  if(i==4)return new HttpTranslationProfile{Enabled=true,Name="自定义纯文本 API",Url="",Headers="{}",Body="{{text}}",ResultPath="translation",SourcePath="",ApiKey="",Target="auto",RawText=true};
  return new HttpTranslationProfile{Enabled=true,Name="自定义翻译 API",Url="",Headers="{}",Body="{\r\n  \"text\": \"{{text}}\",\r\n  \"target\": \"{{target}}\"\r\n}",ResultPath="data.msg.str",SourcePath="",ApiKey="",Target="auto"};
 }
 static HttpTranslationProfile EditableProfile(){
  if(httpTranslationProfile!=null)return HttpJson().Deserialize<HttpTranslationProfile>(HttpJson().Serialize(httpTranslationProfile));
  var p=Preset(0);p.Enabled=translationEnabled;p.Target=translationTarget;p.ApiKey=translationKey;
  if(!String.IsNullOrEmpty(translationRegion))p.Headers="{\r\n  \"Ocp-Apim-Subscription-Key\": \"{{api_key}}\",\r\n  \"Ocp-Apim-Subscription-Region\": "+HttpJson().Serialize(translationRegion)+"\r\n}";
  if(String.IsNullOrEmpty(translationKey)||httpProfileUnreadable){p=Preset(3);p.Enabled=translationEnabled;p.Target=translationTarget;}
  return p;
 }
 static void LoadHttpTranslationProfile(){
  try{string path=HttpProfilePath();if(!File.Exists(path))return;if(new FileInfo(path).Length>262144)throw new FormatException();
   var p=HttpJson().Deserialize<HttpTranslationProfile>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)));
   ValidateStoredProfile(p);httpTranslationProfile=p;translationEnabled=p.Enabled;translationTarget=p.Target;httpProfileUnreadable=false;
  }catch{httpTranslationProfile=null;httpProfileUnreadable=true;translationEnabled=false;}
 }
 static void SaveHttpTranslationProfile(HttpTranslationProfile p){
  ValidateStoredProfile(p);var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(HttpJson().Serialize(p)),null,DataProtectionScope.CurrentUser);
  var path=HttpProfilePath();Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=path+".tmp";File.WriteAllBytes(tmp,bytes);
  if(File.Exists(path))File.Replace(tmp,path,path+".bak",true);else File.Move(tmp,path);
  httpTranslationProfile=p;translationEnabled=p.Enabled;translationTarget=p.Target;httpProfileUnreadable=false;
 }
 static string TranslationConfigurationIssue(){if(httpProfileUnreadable)return "无法读取已保存配置，请重新填写。";if(httpTranslationProfile==null)return String.IsNullOrWhiteSpace(translationKey)?"尚未配置翻译服务。":null;try{ValidateProfile(httpTranslationProfile,false);return null;}catch(Exception ex){return FormatTranslationError(ex);}}
 static bool TranslationConfigured(){return TranslationConfigurationIssue()==null;}
 static string TranslationServiceName(){return httpTranslationProfile==null?"Azure Translator":httpTranslationProfile.Name;}
 static ITranslationProvider CreateTranslationProvider(){return httpTranslationProfile==null?(ITranslationProvider)new AzureTranslatorProvider(translationKey,translationRegion):new DynamicTranslationProvider(httpTranslationProfile);}
 static string TargetEnglish(string code){return code=="zh-Hans"?"Chinese":code=="ja"?"Japanese":"English";}
 static readonly Regex variablePattern=new Regex(@"\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}",RegexOptions.Compiled);
 static Dictionary<string,string> Variables(HttpTranslationProfile p,string text,string target){return new Dictionary<string,string>{{"text",text},{"target",target},{"target_lang",TargetEnglish(target)},{"source_lang","auto"},{"api_key",p.ApiKey??""}};}
 static string Expand(string s,Dictionary<string,string> vars,bool url=false,bool permitText=true){
  return variablePattern.Replace(s??"",delegate(Match m){string name=m.Groups[1].Value,v;if(!vars.TryGetValue(name,out v))throw new InvalidOperationException("未知模板变量："+name);
   if((url&&(name=="text"||name=="api_key"))||(!permitText&&name=="text"))throw new InvalidOperationException("原文仅允许放在请求体；密钥请放在请求头或请求体。");
   return url?Uri.EscapeDataString(v):v;});
 }
 static object ExpandJson(object obj,Dictionary<string,string> vars,ref bool hasText){
  if(obj is string){string v=(string)obj;foreach(Match m in variablePattern.Matches(v))if(m.Groups[1].Value=="text")hasText=true;return Expand(v,vars);}
  var dict=obj as IDictionary<string,object>;if(dict!=null){var copy=new Dictionary<string,object>();foreach(var kv in dict){if(variablePattern.IsMatch(kv.Key))throw new InvalidOperationException("JSON 键名不支持变量。");copy[kv.Key]=ExpandJson(kv.Value,vars,ref hasText);}return copy;}
  var list=obj as IList;if(list!=null){var a=new List<object>();foreach(var item in list)a.Add(ExpandJson(item,vars,ref hasText));return a;}return obj;
 }
 static object ParseJson(string json,string field){try{return HttpJson().DeserializeObject(json);}catch{throw new InvalidOperationException(field+" 必须是合法 JSON。检查引号、逗号和括号。");}}
 sealed class PathToken {public string Key;public int Index=-1;}
 static List<PathToken> ParseResponsePath(string path){
  path=(path??"").Trim();if(path.Length==0||path.Length>512)throw new InvalidOperationException("请填写返回路径，如 data.msg.str 或 choices[0].message.content。");
  if(path=="$")return new List<PathToken>();if(path.StartsWith("$."))path=path.Substring(2);else if(path.StartsWith("$["))path=path.Substring(1);
  var output=new List<PathToken>();int i=0;bool first=true;
  while(i<path.Length){
   if(path[i]=='['){int end=path.IndexOf(']',i+1),n;if(end<0||!Int32.TryParse(path.Substring(i+1,end-i-1),NumberStyles.None,CultureInfo.InvariantCulture,out n)||n<0)throw new InvalidOperationException("数组下标应为非负整数，如 [0]。");output.Add(new PathToken{Index=n});i=end+1;}
   else{if(!first){if(path[i]!='.')throw new InvalidOperationException("返回路径格式错误。使用点号和 [下标]。");i++;}
    int start=i;while(i<path.Length&&path[i]!='.'&&path[i]!='['&&path[i]!=']'&&!Char.IsWhiteSpace(path[i]))i++;if(i==start)throw new InvalidOperationException("返回路径包含空键或无效字符。");output.Add(new PathToken{Key=path.Substring(start,i-start)});}
   first=false;if(output.Count>32)throw new InvalidOperationException("返回路径层级过多。");
  }
  if(output.Count==0)throw new InvalidOperationException("返回路径不能为空。");return output;
 }
 static string ExtractResponse(object obj,string path){
  foreach(var token in ParseResponsePath(path)){
   if(token.Index>=0){var list=obj as IList;if(list==null||token.Index>=list.Count)throw new InvalidOperationException("返回值映射失败：数组下标 ["+token.Index+"] 不存在。");obj=list[token.Index];}
   else{var dict=obj as IDictionary<string,object>;object val;if(dict==null||!dict.TryGetValue(token.Key,out val))throw new InvalidOperationException("返回值映射失败：找不到键 "+token.Key+"。");obj=val;}
  }
  if(obj is string&&!String.IsNullOrWhiteSpace((string)obj))return (string)obj;
  if(obj is bool||obj is int||obj is long||obj is decimal||obj is double)return Convert.ToString(obj,CultureInfo.InvariantCulture);
  throw new InvalidOperationException("返回值映射失败：目标为空或不是文本/标量，请选择最终译文字段。");
 }
 static Uri EndpointOf(HttpTranslationProfile p,Dictionary<string,string> vars){
  Uri uri;string expanded=Expand(p.Url,vars,true,false);
  if(!Uri.TryCreate(expanded,UriKind.Absolute,out uri)||(uri.Scheme!="http"&&uri.Scheme!="https")||String.IsNullOrEmpty(uri.Host)||uri.UserInfo!=""||uri.Fragment!=""||variablePattern.IsMatch(expanded))throw new InvalidOperationException("接口地址必须是完整的 HTTP / HTTPS URL，不含内嵌用户名密码或片段。");
  if(uri.Scheme=="http"&&!uri.IsLoopback&&!p.AllowPlainHttp)throw new InvalidOperationException("HTTP 非本机地址会明文传输，请勾选允许 HTTP，或改为 HTTPS。");return uri;
 }
 static bool NeedsKey(HttpTranslationProfile p){return Regex.IsMatch((p.Headers??"")+"\n"+(p.Body??""),@"\{\{\s*api_key\s*\}\}");}
 static HttpRequestMessage BuildTranslationRequest(HttpTranslationProfile p,string text,string target,bool allowMissingKey=false){
  if(p==null)throw new InvalidOperationException("尚未配置翻译服务。");
  if(String.IsNullOrWhiteSpace(p.Url))throw new InvalidOperationException("请填写请求 URL。");
  if(p.Url.Length>2048)throw new InvalidOperationException("请求 URL 过长（最多 2048 字符）。");
  if(String.IsNullOrWhiteSpace(p.Name)||p.Name.Length>60)throw new InvalidOperationException("服务名称不能为空，最多 60 字符。");
  if(!ValidTarget(p.Target))throw new InvalidOperationException("目标语言配置不正确。");
  if(String.IsNullOrWhiteSpace(p.Body)||p.Body.Length>65536)throw new InvalidOperationException("POST 请求体为空或过长。");
  if((p.Headers??"").Length>16384)throw new InvalidOperationException("Header JSON 过长。");
  if((p.ApiKey??"").Length>4096||Regex.IsMatch(p.ApiKey??"",@"[\r\n]"))throw new InvalidOperationException("API 密钥过长或含换行。");
  if(!allowMissingKey&&p.Body.Contains("请填写模型 ID"))throw new InvalidOperationException("请将 model 替换为服务支持的具体模型 ID。");
  if(String.IsNullOrWhiteSpace(text)||text.Length>2048)throw new InvalidOperationException("原文为空或超过 2048 字符。");
  if(!allowMissingKey&&NeedsKey(p)&&String.IsNullOrWhiteSpace(p.ApiKey))throw new InvalidOperationException("请求使用了 {{api_key}}，请填写 API 密钥。");
  ParseResponsePath(p.ResultPath);if(!String.IsNullOrWhiteSpace(p.SourcePath))ParseResponsePath(p.SourcePath);
  var vars=Variables(p,text,target);if(allowMissingKey&&String.IsNullOrEmpty(vars["api_key"]))vars["api_key"]="placeholder";Uri uri=EndpointOf(p,vars);
  bool hasText=false;string payload;
  if(p.RawText){foreach(Match m in variablePattern.Matches(p.Body))if(m.Groups[1].Value=="text")hasText=true;payload=Expand(p.Body,vars);}
  else{var doc=ParseJson(p.Body,"POST 请求体");if(!(doc is IDictionary<string,object>)&&!(doc is IList))throw new InvalidOperationException("POST 请求体应为 JSON 对象或数组。");var body=ExpandJson(doc,vars,ref hasText);payload=HttpJson().Serialize(body);}
  if(!hasText)throw new InvalidOperationException("请求体需要包含变量 {{text}}，用于传入选中的原文。");
  if(Encoding.UTF8.GetByteCount(payload)>131072)throw new InvalidOperationException("展开后的请求体过大。");
  var req=new HttpRequestMessage(HttpMethod.Post,uri);
  try{req.Content=new StringContent(payload,Encoding.UTF8,p.RawText?"text/plain":"application/json");string raw=(p.Headers??"").Trim();if(raw=="")return req;
   var headers=ParseJson(raw,"Header") as IDictionary<string,object>;if(headers==null)throw new InvalidOperationException("Header 需要 JSON 对象或留空。");
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var kv in headers){string name=kv.Key;
    if(!seen.Add(name)||!Regex.IsMatch(name,@"^[!#$%&'*+.^_~0-9A-Za-z|-]+$")||Regex.IsMatch(name,@"^(Host|Content-Length|Transfer-Encoding|Connection|Proxy-Authorization|Proxy-Connection|Expect|Upgrade|TE|Trailer)$",RegexOptions.IgnoreCase))throw new InvalidOperationException("不支持的 Header 名称："+name);
    if(!(kv.Value is string))throw new InvalidOperationException("Header "+name+" 的值必须是字符串。");
    string value=Expand((string)kv.Value,vars,false,false);if(Regex.IsMatch(value,@"[\r\n]"))throw new InvalidOperationException("Header "+name+" 包含换行，已拒绝。");
    if(name.Equals("Content-Type",StringComparison.OrdinalIgnoreCase)){MediaTypeHeaderValue mt;if(!MediaTypeHeaderValue.TryParse(value,out mt))throw new InvalidOperationException("Content-Type 格式不正确。");if(p.RawText?!mt.MediaType.Equals("text/plain",StringComparison.OrdinalIgnoreCase):!(mt.MediaType.Equals("application/json",StringComparison.OrdinalIgnoreCase)||mt.MediaType.EndsWith("+json",StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException(p.RawText?"纯文本模式 Content-Type 应为 text/plain。":"JSON 模式 Content-Type 应为 application/json。");if(!String.IsNullOrWhiteSpace(mt.CharSet)&&!mt.CharSet.Trim((char)34).Equals("utf-8",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("请求体编码为 UTF-8，请将 charset 设置为 utf-8 或省略。");mt.CharSet="utf-8";req.Content.Headers.ContentType=mt;}
    else if(!req.Headers.TryAddWithoutValidation(name,value)&&!req.Content.Headers.TryAddWithoutValidation(name,value))throw new InvalidOperationException("无法设置 Header："+name);
   }return req;
  }catch{req.Dispose();throw;}
 }
 static void ValidateStoredProfile(HttpTranslationProfile p){if(p!=null&&!p.Enabled&&String.IsNullOrWhiteSpace(p.Url)){if(!ValidTarget(p.Target)||String.IsNullOrWhiteSpace(p.Name)||(p.Name??"").Length>60||(p.Body??"").Length>65536||(p.Headers??"").Length>16384||(p.ApiKey??"").Length>4096)throw new InvalidOperationException("关闭状态的草稿格式无效。");return;}ValidateProfile(p,true);}
 static void ValidateProfile(HttpTranslationProfile p,bool allowMissingKey){using(var req=BuildTranslationRequest(p,"Hello, how are you?","zh-Hans",allowMissingKey)){}}
 sealed class RawTranslationResponse {public int Code;public string Body;public long Elapsed;}
 sealed class DynamicTranslationProvider:ITranslationProvider{
  static HttpClient NewClient(bool direct){var h=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,UseProxy=!direct};var c=new HttpClient(h);c.Timeout=TimeSpan.FromSeconds(15);c.MaxResponseContentBufferSize=1024*1024;return c;}
  static readonly Lazy<HttpClient> shared=new Lazy<HttpClient>(delegate{return NewClient(false);});
  static readonly Lazy<HttpClient> local=new Lazy<HttpClient>(delegate{return NewClient(true);});
  readonly HttpTranslationProfile p;readonly HttpClient injected;
  public DynamicTranslationProvider(HttpTranslationProfile profile,HttpClient test=null){p=profile;injected=test;}
  public async Task<RawTranslationResponse> SendRawAsync(string source,string target,CancellationToken cancel){
   using(var req=BuildTranslationRequest(p,source,target)){var sw=Stopwatch.StartNew();
    using(var resp=await (injected??(req.RequestUri.IsLoopback?local.Value:shared.Value)).SendAsync(req,cancel).ConfigureAwait(false)){string body=await resp.Content.ReadAsStringAsync().ConfigureAwait(false);cancel.ThrowIfCancellationRequested();return new RawTranslationResponse{Code=(int)resp.StatusCode,Body=body,Elapsed=sw.ElapsedMilliseconds};}
   }
  }
  public TranslationResult Map(RawTranslationResponse response){
   int code=response.Code;if(code<200||code>=300){if(code==401||code==403)throw new InvalidOperationException("接口拒绝访问（HTTP "+code+"）：请检查 Token、Header 或接口权限。");if(code==429)throw new InvalidOperationException("接口限流或额度不足（HTTP 429）。");if(code==400||code==422)throw new InvalidOperationException("POST 参数不符合接口要求（HTTP "+code+"）。");if(code==415)throw new InvalidOperationException("接口不接受当前 Content-Type（HTTP 415），请检查 JSON / 纯文本模式。");if(code==404||code==405)throw new InvalidOperationException("接口地址或 POST 方法不匹配（HTTP "+code+"）。");if(code==502||code==503||code==504)throw new InvalidOperationException("网关或上游服务异常（HTTP "+code+"），请检查反向代理、目标地址及后端服务。");if(code>=300&&code<400)throw new InvalidOperationException("接口返回重定向（HTTP "+code+"），为保护密钥请填写最终 URL。");throw new InvalidOperationException("接口请求失败（HTTP "+code+"）。");}
   object root=ParseJson(response.Body,"接口响应");string result=ExtractResponse(root,p.ResultPath),language="";
   if(!String.IsNullOrWhiteSpace(p.SourcePath))try{language=ExtractResponse(root,p.SourcePath);}catch{}
   if(result.Length>32000)throw new InvalidOperationException("映射后的返回值过长，请检查返回路径。");return new TranslationResult{Text=result,SourceLanguage=language};
  }
  public async Task<TranslationResult> TranslateAsync(string source,string target,CancellationToken cancel){return Map(await SendRawAsync(source,target,cancel).ConfigureAwait(false));}
 }
 static string FormatTranslationError(Exception ex){
  if(ex is OperationCanceledException)return "请求超时或已取消，请检查网络和接口响应速度。";
  if(ex is InvalidOperationException)return ex.Message;
  if(ex is HttpRequestException)return "连接接口失败，请检查 URL、网络、代理和 HTTPS 证书。";
  return "请求处理失败，请核对接口参数与返回格式。";
 }
 static void ShowTranslationNotice(string title,string message,Point point,bool configure){
  if(translationPopup!=null)translationPopup.Close();
  var root=new C.StackPanel();var w=new W.Window{Title="Chark Gestures · "+title,Width=430,SizeToContent=W.SizeToContent.Height,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=fixtureTranslationMode,ShowActivated=false,Topmost=true,FontFamily=new W.Media.FontFamily("Microsoft YaHei UI, Segoe UI"),Content=TranslationCard(root)};TrackTranslationPopup(w,false);
  var head=new C.DockPanel{LastChildFill=true};var close=TranslationCloseButton();C.DockPanel.SetDock(close,C.Dock.Right);head.Children.Add(close);close.Click+=delegate{w.Close();};head.Children.Add(TranslateText(title,20,"#182943",true));root.Children.Add(head);
  var msg=TranslateText(message,14,"#536B84");msg.Margin=new W.Thickness(0,14,0,16);root.Children.Add(msg);
  if(configure){var action=TranslateButton("去配置",true);action.HorizontalAlignment=W.HorizontalAlignment.Right;root.Children.Add(action);action.Click+=delegate{w.Close();Settings();if(settings!=null)TranslationSettings(settings);};}
  w.PreviewKeyDown+=(sender,e)=>{if(e.Key==W.Input.Key.Escape)w.Close();};w.ContentRendered+=delegate{PositionTranslation(w,point);};w.Show();PositionTranslation(w,point);
 }
 static string PrettyResponse(string raw){
  try{var builder=new StringBuilder();PrettyValue(HttpJson().DeserializeObject(raw),builder,0);return builder.ToString();}catch{return raw;}
 }
 static void PrettyValue(object obj,StringBuilder b,int depth){
  string prefix=new string(' ',depth*2),next=prefix+"  ";var dict=obj as IDictionary<string,object>;var list=obj as IList;
  if(dict!=null){b.Append("{");bool first=true;foreach(var kv in dict){if(!first)b.Append(",");first=false;b.AppendLine().Append(next).Append(HttpJson().Serialize(kv.Key)).Append(": ");PrettyValue(kv.Value,b,depth+1);}if(!first)b.AppendLine().Append(prefix);b.Append("}");}
  else if(list!=null){b.Append("[");bool first=true;foreach(var val in list){if(!first)b.Append(",");first=false;b.AppendLine().Append(next);PrettyValue(val,b,depth+1);}if(!first)b.AppendLine().Append(prefix);b.Append("]");}
  else b.Append(HttpJson().Serialize(obj));
 }
 static C.Border ApiCard(C.Panel p){return new C.Border{Background=Ink("#FFFFFF"),CornerRadius=new W.CornerRadius(14),Padding=new W.Thickness(18),Child=p};}
 static C.TextBlock ApiLabel(string title){var t=TranslateText(title,12.5,"#425A75",true);t.Margin=new W.Thickness(0,0,0,6);return t;}
 static C.TextBox ApiInput(string text,double height=34,bool multi=false){return new C.TextBox{Text=text??"",Height=height,AcceptsReturn=multi,AcceptsTab=multi,TextWrapping=multi?W.TextWrapping.Wrap:W.TextWrapping.NoWrap,VerticalScrollBarVisibility=multi?C.ScrollBarVisibility.Auto:C.ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=multi?C.ScrollBarVisibility.Auto:C.ScrollBarVisibility.Hidden,Padding=new W.Thickness(10,7,10,7),Background=W.Media.Brushes.Transparent,BorderThickness=new W.Thickness(0),FontSize=multi?13:14,FontFamily=new W.Media.FontFamily(multi?"Consolas, Microsoft YaHei UI":"Microsoft YaHei UI, Segoe UI")};}
 static C.Border ApiField(W.UIElement c,double bottom=13){return new C.Border{Background=Ink("#F6F8FB"),BorderBrush=Ink("#DCE5EF"),BorderThickness=new W.Thickness(1),CornerRadius=new W.CornerRadius(9),Child=c,Margin=new W.Thickness(0,0,0,bottom)};}
 static void AddApiField(C.Panel stack,string label,W.UIElement field,double bottom=13){stack.Children.Add(ApiLabel(label));stack.Children.Add(ApiField(field,bottom));}
 static void TranslationSettings(W.Window owner){
  var current=EditableProfile();
  var w=new W.Window{Title="Chark Gestures · 翻译接口配置",Owner=owner,Width=Math.Min(970,W.SystemParameters.WorkArea.Width-26),Height=Math.Min(860,W.SystemParameters.WorkArea.Height-26),WindowStartupLocation=W.WindowStartupLocation.CenterOwner,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,ResizeMode=W.ResizeMode.NoResize,ShowInTaskbar=false,FontFamily=owner.FontFamily,FontSize=14};
  w.Resources.MergedDictionaries.Add(owner.Resources);
  var layout=new C.Grid();layout.RowDefinitions.Add(new C.RowDefinition{Height=W.GridLength.Auto});layout.RowDefinitions.Add(new C.RowDefinition{Height=new W.GridLength(1,W.GridUnitType.Star)});layout.RowDefinitions.Add(new C.RowDefinition{Height=W.GridLength.Auto});
  w.Content=new C.Border{CornerRadius=new W.CornerRadius(20),Background=Ink("#DFE5EE"),Padding=new W.Thickness(21),Margin=new W.Thickness(10),Effect=new W.Media.Effects.DropShadowEffect{BlurRadius=18,ShadowDepth=3,Opacity=.20},Child=layout};
  var header=new C.DockPanel{LastChildFill=true,Margin=new W.Thickness(1,0,1,18)};var close=TranslateButton("×");close.FontSize=20;C.DockPanel.SetDock(close,C.Dock.Right);header.Children.Add(close);close.Click+=delegate{w.Close();};
  var titles=new C.StackPanel();titles.Children.Add(TranslateText("翻译接口配置",25,"#182943",true));titles.Children.Add(TranslateText("通用 HTTP  /  JSON 与纯文本 POST  /  自定义响应映射",13,"#647A94"));header.Children.Add(titles);layout.Children.Add(header);
  var content=new C.Grid();content.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(266)});content.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(17)});content.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(1,W.GridUnitType.Star)});
  var scroll=new C.ScrollViewer{VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=C.ScrollBarVisibility.Disabled,Content=content};C.Grid.SetRow(scroll,1);layout.Children.Add(scroll);
  var left=new C.StackPanel();content.Children.Add(ApiCard(left));
  var right=new C.StackPanel();var rightCard=ApiCard(right);C.Grid.SetColumn(rightCard,2);content.Children.Add(rightCard);
  left.Children.Add(TranslateText("服务与鉴权",17,"#182943",true));left.Children.Add(TranslateText("选一个模板，或完全自定义。",12,"#8290A1"));
  var template=new C.ComboBox{ItemsSource=new[]{"Azure Translator","阿里云百炼 Qwen-MT","魔搭 / OpenAI 兼容","自定义 JSON POST","自定义纯文本 POST"},SelectedIndex=current.RawText?4:3,MinHeight=32,Margin=new W.Thickness(0,9,0,7)};left.Children.Add(template);
  var apply=TranslateButton("载入模板");apply.HorizontalAlignment=W.HorizontalAlignment.Stretch;apply.Margin=new W.Thickness(0,0,0,17);left.Children.Add(apply);
  var name=ApiInput(current.Name);AddApiField(left,"服务名称",name);
  var key=new C.PasswordBox{Password=current.ApiKey??"",Height=36,BorderThickness=new W.Thickness(0),Background=W.Media.Brushes.Transparent,Padding=new W.Thickness(10,8,10,8)};AddApiField(left,"API 密钥 · 可选",key);
  var targets=new[]{"auto","zh-Hans","en","ja"};var lang=new C.ComboBox{ItemsSource=new[]{"智能判断 / 中英互译","简体中文","English","日本語"},SelectedIndex=Math.Max(0,Array.IndexOf(targets,current.Target)),MinHeight=32,Margin=new W.Thickness(0,0,0,14)};left.Children.Add(ApiLabel("默认目标语言"));left.Children.Add(lang);
  var enabledBox=new C.CheckBox{Content="启用划词翻译",IsChecked=current.Enabled,Margin=new W.Thickness(0,3,0,7)};left.Children.Add(enabledBox);
  var plain=new C.CheckBox{Content="允许非本机 HTTP 明文传输",IsChecked=current.AllowPlainHttp,Margin=new W.Thickness(0,3,0,15),FontSize=12.3};left.Children.Add(plain);
  var hint=new C.StackPanel();hint.Children.Add(TranslateText("可用变量",13,"#245DA5",true));hint.Children.Add(TranslateText("{{text}}  原文（必须在请求体）\n{{target}}  目标语种代码\n{{target_lang}}  目标语种英文名\n{{source_lang}}  auto\n{{api_key}}  上方密钥",12,"#4B6380"));left.Children.Add(new C.Border{CornerRadius=new W.CornerRadius(10),Background=Ink("#EFF5FF"),Padding=new W.Thickness(12),Child=hint});
  var privacy=TranslateText("仅主动手势或点击测试时发送文本。配置整体加密保存在本机，不记录翻译历史。外部 HTTP 请求可能明文暴露数据。",11.8,"#728398");privacy.Margin=new W.Thickness(0,13,0,0);left.Children.Add(privacy);
  right.Children.Add(TranslateText("请求与响应",17,"#182943",true));var reqHint=TranslateText("填写最终接口地址。Header 留空即不添加额外请求头。",12,"#8290A1");reqHint.Margin=new W.Thickness(0,2,0,12);right.Children.Add(reqHint);
  var url=ApiInput(current.Url);AddApiField(right,"请求 URL  ·  HTTP / HTTPS",url);
  var headers=ApiInput(current.Headers,64,true);AddApiField(right,"Header  ·  JSON 对象，可选",headers);
  var modeRow=new C.DockPanel{LastChildFill=true,Margin=new W.Thickness(0,0,0,6)};var bodyMode=new C.ComboBox{ItemsSource=new[]{"JSON","纯文本 / Raw"},SelectedIndex=current.RawText?1:0,MinWidth=116,MinHeight=26};C.DockPanel.SetDock(bodyMode,C.Dock.Right);modeRow.Children.Add(bodyMode);var bodyLabel=ApiLabel(current.RawText?"POST 请求体 · 原始文本":"POST 请求体 · JSON 对象或数组");bodyLabel.VerticalAlignment=W.VerticalAlignment.Center;modeRow.Children.Add(bodyLabel);right.Children.Add(modeRow);
  var body=ApiInput(current.Body,106,true);right.Children.Add(ApiField(body));bodyMode.SelectionChanged+=delegate{bodyLabel.Text=bodyMode.SelectedIndex==1?"POST 请求体 · 原始文本":"POST 请求体 · JSON 对象或数组";};
  var paths=new C.Grid();paths.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(1,W.GridUnitType.Star)});paths.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(12)});paths.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new W.GridLength(1,W.GridUnitType.Star)});
  var p1=new C.StackPanel();var resultPath=ApiInput(current.ResultPath,34);AddApiField(p1,"返回值映射 · 必填",resultPath,10);paths.Children.Add(p1);var p2=new C.StackPanel();var sourcePath=ApiInput(current.SourcePath,34);AddApiField(p2,"来源语种映射 · 可选",sourcePath,10);C.Grid.SetColumn(p2,2);paths.Children.Add(p2);right.Children.Add(paths);
  var pathHint=TranslateText("示例：data.msg.str  或  choices[0].message.content",12,"#8290A1");pathHint.Margin=new W.Thickness(0,0,0,12);right.Children.Add(pathHint);
  var sample=ApiInput("The meeting starts at 3 PM tomorrow.",48,true);sample.FontFamily=new W.Media.FontFamily("Microsoft YaHei UI, Segoe UI");sample.FontSize=13;sample.ToolTip="测试时替换请求体中的 {{text}}，不会保存或读取网页选区。";
  var result=TranslateText("尚未测试。测试文本仅用于本次请求。",12,"#6A819B");
  var test=TranslateButton("测试接口",true);var raw=TranslateButton("原始响应");raw.IsEnabled=false;var testBtns=new C.StackPanel{Orientation=C.Orientation.Horizontal,Margin=new W.Thickness(0,8,0,0)};testBtns.Children.Add(test);raw.Margin=new W.Thickness(8,0,0,0);testBtns.Children.Add(raw);
  var resultBox=new C.StackPanel();resultBox.Children.Add(ApiLabel("测试原文 · 可编辑"));resultBox.Children.Add(ApiField(sample,8));resultBox.Children.Add(new C.ScrollViewer{MaxHeight=72,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto,Content=result});resultBox.Children.Add(testBtns);right.Children.Add(new C.Border{CornerRadius=new W.CornerRadius(10),Background=Ink("#F0F6FF"),Padding=new W.Thickness(11),Child=resultBox});
  var footer=new C.DockPanel{LastChildFill=true,Margin=new W.Thickness(1,16,1,0)};C.Grid.SetRow(footer,2);layout.Children.Add(footer);
  var save=TranslateButton("保存配置",true);C.DockPanel.SetDock(save,C.Dock.Right);footer.Children.Add(save);
  var cancel=TranslateButton("取消");cancel.Margin=new W.Thickness(0,0,8,0);C.DockPanel.SetDock(cancel,C.Dock.Right);footer.Children.Add(cancel);cancel.Click+=delegate{w.Close();};
  var preview=TranslateButton("预览翻译浮窗");preview.Margin=new W.Thickness(0,0,10,0);C.DockPanel.SetDock(preview,C.Dock.Left);footer.Children.Add(preview);preview.Click+=delegate{ShowTranslation("Small details make a big difference. Great design feels effortless.",Cursor.Position,true,w);};
  var status=TranslateText(httpProfileUnreadable?"旧的自定义配置无法读取，请重新配置。":"配置不随模板自动保存。",12,"#526D8A");status.VerticalAlignment=W.VerticalAlignment.Center;footer.Children.Add(status);
  Func<HttpTranslationProfile> read=delegate{return new HttpTranslationProfile{Enabled=enabledBox.IsChecked==true,Name=name.Text.Trim(),Url=url.Text.Trim(),Headers=headers.Text,Body=body.Text,ResultPath=resultPath.Text.Trim(),SourcePath=sourcePath.Text.Trim(),ApiKey=key.Password,Target=targets[Math.Max(0,lang.SelectedIndex)],AllowPlainHttp=plain.IsChecked==true,RawText=bodyMode.SelectedIndex==1};};
  Action<HttpTranslationProfile> load=p=>{name.Text=p.Name;url.Text=p.Url;headers.Text=p.Headers;bodyMode.SelectedIndex=p.RawText?1:0;body.Text=p.Body;resultPath.Text=p.ResultPath;sourcePath.Text=p.SourcePath??"";key.Password=p.ApiKey??"";plain.IsChecked=p.AllowPlainHttp;enabledBox.IsChecked=p.Enabled;lang.SelectedIndex=Math.Max(0,Array.IndexOf(targets,p.Target));};
  string lastRaw=null;CancellationTokenSource running=null;bool closed=false;
  apply.Click+=delegate{if(running!=null)return;load(Preset(Math.Max(0,template.SelectedIndex)));status.Text="模板已载入（未保存）。请确认 URL 和密钥。";status.Foreground=Ink("#526D8A");lastRaw=null;raw.IsEnabled=false;result.Text="尚未测试。";};
  save.Click+=delegate{try{var p=read();SaveHttpTranslationProfile(p);var entry=settings==null?null:settings.FindName("translation") as C.Button;if(entry!=null)entry.Content=!translationEnabled?"翻译 · 已关闭":!TranslationConfigured()?"翻译 · 未配置":"翻译 · 已配置";w.Close();}catch(Exception ex){status.Text=ex is IOException||ex is UnauthorizedAccessException?"无法写入本机配置文件，请检查目录权限。":ex is CryptographicException?"本机加密失败，未保存配置。":FormatTranslationError(ex);status.Foreground=Ink("#A24B3F");}};
  test.Click+=async delegate{
   if(running!=null)return;lastRaw=null;raw.IsEnabled=false;HttpTranslationProfile p=read();
   string testSource=sample.Text;try{ValidateProfile(p,false);if(String.IsNullOrWhiteSpace(testSource))throw new InvalidOperationException("请输入测试原文。");if(testSource.Length>2048)throw new InvalidOperationException("测试原文超过 2048 字符，请缩短后重试。");}catch(Exception ex){result.Text=FormatTranslationError(ex);result.Foreground=Ink("#A24B3F");return;}
   running=new CancellationTokenSource();test.IsEnabled=save.IsEnabled=apply.IsEnabled=false;result.Text="正在请求…";result.Foreground=Ink("#526D8A");
   try{var provider=new DynamicTranslationProvider(p);var response=await provider.SendRawAsync(testSource,TargetLanguage(testSource,p.Target),running.Token);if(closed)return;
    lastRaw=response.Body;if(!String.IsNullOrEmpty(p.ApiKey))lastRaw=lastRaw.Replace(p.ApiKey,"[密钥已隐藏]");raw.IsEnabled=true;
    var mapped=provider.Map(response);result.Text="HTTP "+response.Code+"  ·  "+response.Elapsed+" ms\n"+mapped.Text;result.Foreground=Ink("#245A45");
   }catch(Exception ex){if(!closed){result.Text=FormatTranslationError(ex);result.Foreground=Ink("#A24B3F");}}
   finally{running.Dispose();running=null;if(!closed)test.IsEnabled=save.IsEnabled=apply.IsEnabled=true;}
  };
  raw.Click+=delegate{if(lastRaw==null)return;
   var rw=new W.Window{Title="接口原始响应",Owner=w,Width=Math.Min(680,W.SystemParameters.WorkArea.Width-24),Height=Math.Min(520,W.SystemParameters.WorkArea.Height-24),WindowStartupLocation=W.WindowStartupLocation.CenterOwner,WindowStyle=W.WindowStyle.None,AllowsTransparency=true,Background=W.Media.Brushes.Transparent,FontFamily=owner.FontFamily,ShowInTaskbar=false,ResizeMode=W.ResizeMode.NoResize};
   var panel=new C.Grid();panel.RowDefinitions.Add(new C.RowDefinition{Height=W.GridLength.Auto});panel.RowDefinitions.Add(new C.RowDefinition{Height=new W.GridLength(1,W.GridUnitType.Star)});panel.RowDefinitions.Add(new C.RowDefinition{Height=W.GridLength.Auto});
   var top=new C.DockPanel{LastChildFill=true,Margin=new W.Thickness(0,0,0,13)};var x=TranslateButton("×");C.DockPanel.SetDock(x,C.Dock.Right);top.Children.Add(x);x.Click+=delegate{rw.Close();};var label=new C.StackPanel();label.Children.Add(TranslateText("接口原始响应",21,"#182943",true));label.Children.Add(TranslateText("本次接口测试 · 仅本机显示",12,"#6A819B"));top.Children.Add(label);panel.Children.Add(top);
   string pretty=PrettyResponse(lastRaw);if(pretty.Length>16000)pretty=pretty.Substring(0,16000)+"\n…（显示已截断）";
   var field=ApiInput(pretty,100,true);field.Height=Double.NaN;field.IsReadOnly=true;var box=ApiField(field,10);C.Grid.SetRow(box,1);panel.Children.Add(box);
   var done=TranslateButton("关闭",true);done.HorizontalAlignment=W.HorizontalAlignment.Right;done.Click+=delegate{rw.Close();};C.Grid.SetRow(done,2);panel.Children.Add(done);rw.Content=TranslationCard(panel);rw.PreviewKeyDown+=(sender,e)=>{if(e.Key==W.Input.Key.Escape)rw.Close();};rw.ShowDialog();
  };
  w.Closed+=delegate{closed=true;if(running!=null)running.Cancel();};w.PreviewKeyDown+=(sender,e)=>{if(e.Key==W.Input.Key.Escape)w.Close();};w.ShowDialog();
 }
 static int CustomTranslationTest(){
  const string src="Hello \"world\"!\n{{api_key}} \u4e2d\u6587";
  var p=Preset(3);p.Url="http://127.0.0.1:12345/translate";p.Headers="{\"Authorization\":\"Bearer {{api_key}}\",\"X-Test\":\"abc\"}";p.ApiKey="synthetic-token";p.ResultPath="data.msg.str";
  try{
   using(var req=BuildTranslationRequest(p,src,"zh-Hans")){var doc=ParseJson(req.Content.ReadAsStringAsync().GetAwaiter().GetResult(),"test") as IDictionary<string,object>;if((string)doc["text"]!=src||(string)doc["target"]!="zh-Hans"||req.Headers.Authorization.ToString()!="Bearer synthetic-token")return 131;}
   var rawProfile=Preset(4);rawProfile.Url="http://127.0.0.1:12345/translate";rawProfile.Headers="{\"Content-Type\":\"text/plain; charset=utf-8\"}";
   using(var req=BuildTranslationRequest(rawProfile,src,"zh-Hans")){if(req.Content.ReadAsStringAsync().GetAwaiter().GetResult()!=src||req.Content.Headers.ContentType.MediaType!="text/plain"||req.Content.Headers.ContentType.CharSet!="utf-8")return 141;}
   if(!HttpJson().Deserialize<HttpTranslationProfile>(HttpJson().Serialize(rawProfile)).RawText)return 142;
   if(ExtractResponse(ParseJson("{\"data\":{\"msg\":{\"str\":\"你好\"}}}","test"),"data.msg.str")!="你好"||ExtractResponse(ParseJson("{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}","test"),"choices[0].message.content")!="OK"||ExtractResponse(ParseJson("[{\"translations\":[{\"text\":\"ok\"}]}]","test"),"$[0].translations[0].text")!="ok")return 132;
   foreach(string wrong in new[]{"data.missing","data.msg","data..msg","choices[99]"}){try{ExtractResponse(ParseJson("{\"data\":{\"msg\":{\"str\":\"x\"}}}","test"),wrong);return 133;}catch(InvalidOperationException){}}
   p.Url="http://192.168.1.10/translate";try{ValidateProfile(p,false);return 134;}catch(InvalidOperationException){}p.AllowPlainHttp=true;ValidateProfile(p,false);p.AllowPlainHttp=false;
   p.Url="https://example.test/translate";p.Headers="";p.ApiKey="";ValidateProfile(p,false);
   foreach(string bad in new[]{"{bad}","{\"x\":\"{{unknown}}\"}","{\"x\":\"no text\"}"}){string before=p.Body;p.Body=bad;try{ValidateProfile(p,false);return 135;}catch(InvalidOperationException){}p.Body=before;}
   var tmp=Path.Combine(Path.GetTempPath(),"CharkGestures-http-test-"+Guid.NewGuid().ToString("N"));config=Path.Combine(tmp,"settings.txt");
   try{p.ApiKey="fixture-secret-not-plaintext";SaveHttpTranslationProfile(p);if(Encoding.UTF8.GetString(File.ReadAllBytes(HttpProfilePath())).Contains(p.ApiKey))return 136;httpTranslationProfile=null;LoadHttpTranslationProfile();if(httpTranslationProfile==null||httpTranslationProfile.ApiKey!=p.ApiKey||httpTranslationProfile.ResultPath!=p.ResultPath)return 137;}
   finally{if(File.Exists(HttpProfilePath()))File.Delete(HttpProfilePath());if(Directory.Exists(tmp))Directory.Delete(tmp);}
   // Real JSON and text POST over ephemeral loopback, no outside network.
   foreach(bool plainMode in new[]{false,true}){
   var listener=new TcpListener(IPAddress.Loopback,0);
   try{listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;p.Url="http://127.0.0.1:"+port+"/translate";p.ApiKey="";p.Headers="{}";p.RawText=plainMode;p.Body=plainMode?"{{text}}":Preset(3).Body;
    var server=Task.Run(delegate{using(var tcp=listener.AcceptTcpClient())using(var stream=tcp.GetStream()){
      stream.ReadTimeout=5000;var head=new List<byte>();while(head.Count<16384){int b=stream.ReadByte();if(b<0)throw new IOException();head.Add((byte)b);int n=head.Count;if(n>=4&&head[n-4]==13&&head[n-3]==10&&head[n-2]==13&&head[n-1]==10)break;}
      string header=Encoding.ASCII.GetString(head.ToArray());var match=Regex.Match(header,@"Content-Length:\s*(\d+)",RegexOptions.IgnoreCase);int len=Int32.Parse(match.Groups[1].Value);var bytes=new byte[len];int pos=0;while(pos<len){int n=stream.Read(bytes,pos,len-pos);if(n==0)throw new IOException();pos+=n;}
      if(!header.StartsWith("POST /translate")||!header.Contains(plainMode?"text/plain":"application/json"))throw new IOException();string received=Encoding.UTF8.GetString(bytes);if(plainMode?received!="synthetic":(string)((IDictionary<string,object>)ParseJson(received,"test"))["text"]!="synthetic")throw new IOException();
      byte[] content=Encoding.UTF8.GetBytes("{\"data\":{\"msg\":{\"str\":\"本地回环测试成功\"}}}");byte[] prefix=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: "+content.Length+"\r\nConnection: close\r\n\r\n");stream.Write(prefix,0,prefix.Length);stream.Write(content,0,content.Length);
    }});
    var mapped=new DynamicTranslationProvider(p).TranslateAsync("synthetic","zh-Hans",CancellationToken.None).GetAwaiter().GetResult();server.GetAwaiter().GetResult();if(mapped.Text!="本地回环测试成功")return 138;
   }finally{listener.Stop();}}
   foreach(int i in new[]{0,1,2})ValidateProfile(Preset(i),true);
   // Verify status differentiation and no successful mapping on failed HTTP.
   var provider=new DynamicTranslationProvider(p);foreach(int code in new[]{400,401,403,404,405,415,429,302,500,502,503,504}){try{provider.Map(new RawTranslationResponse{Code=code,Body="{\"data\":{\"msg\":{\"str\":\"x\"}}}"});return 140;}catch(InvalidOperationException){}}
   return 0;
  }catch(Exception ex){try{File.WriteAllText("custom-translation-test-error.txt",ex.GetType().Name+": "+ex.Message);}catch{}return 139;}
 }
}
