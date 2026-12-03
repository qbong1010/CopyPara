using System;using System.Collections.Generic;using System.Linq;using System.Text.RegularExpressions;using System.Threading;using System.Threading.Tasks;using System.Web.Script.Serialization;
namespace ProjectExplorer{
internal sealed class SubscriptionModel{
 internal string Id,Name,Source;public override string ToString(){return Name;}
}
internal static class SubscriptionModels{
 internal static readonly string[] Codex={"gpt-6.2-sol","gpt-6.2-astra","gpt-6.1-sol","gpt-6.1-terra","gpt-6-astra","gpt-6-sol","gpt-6-luna","gpt-5.6-sol","gpt-5.6-terra","gpt-5.6-luna"};
 internal static readonly string[] Claude={"claude-sonnet-5-5","claude-opus-5-5","claude-haiku-5-5","sonnet","opus","haiku"};
 internal static bool Valid(string provider,string id){return (provider=="codex"||provider=="claude")&&(id==""||(id!=null&&Regex.IsMatch(id,@"\A[a-z0-9][a-z0-9.-]{0,79}\z")&&(provider=="codex"?Codex:Claude).Contains(id)));}
 internal static SubscriptionModel[] Builtin(string provider){return new[]{new SubscriptionModel{Id="",Name="CLI 기본 구독 모델",Source="계정 기본"}}.Concat((provider=="codex"?Codex:Claude).Select(id=>new SubscriptionModel{Id=id,Name=id,Source="공개 옵션 · 계정 가용 미확인"})).ToArray();}
 internal static async Task<SubscriptionModel[]> Read(string provider,CancellationToken cancel){
  var fallback=Builtin(provider);if(provider!="codex")return fallback;
  try{var response=await SubscriptionCli.Run(SubscriptionCli.Resolve(provider),new[]{"debug","models","--bundled"},"",cancel,10000);if(response.Exit!=0)return fallback;
   var json=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=48}.Deserialize<Dictionary<string,object>>(response.Out);object raw;var list=json.TryGetValue("models",out raw)?raw as System.Collections.IEnumerable:null;if(list==null)return fallback;
   var ids=new HashSet<string>();foreach(object item in list){var row=item as Dictionary<string,object>;object slug,visibility;if(row!=null&&row.TryGetValue("slug",out slug)&&slug is string&&Valid(provider,(string)slug)&&row.TryGetValue("visibility",out visibility)&&Equals(visibility,"list"))ids.Add((string)slug);}
   return fallback.Where(m=>m.Id==""||ids.Contains(m.Id)).Select(m=>new SubscriptionModel{Id=m.Id,Name=m.Name,Source=m.Id==""?m.Source:"CLI 내장 목록 · 계정 가용 미확인"}).ToArray();
  }catch(OperationCanceledException){throw;}catch{return fallback;}
 }
}
}
