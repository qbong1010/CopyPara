using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal static class SubscriptionProbe
    {
        internal static int Diagnostics(string path)
        {
            var client=new SubscriptionCli();var data=new[]{client.Diagnose("codex",CancellationToken.None).GetAwaiter().GetResult(),client.Diagnose("claude",CancellationToken.None).GetAwaiter().GetResult()};
            using(var f=new FileStream(Path.GetFullPath(path),FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var writer=new StreamWriter(f,new UTF8Encoding(false)))writer.Write(new JavaScriptSerializer().Serialize(data));return 0;
        }
        internal static int Fake(string[] args)
        {
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});Console.SetError(new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true});Console.SetIn(new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false)));
            int i=Array.IndexOf(args,"--cli-fake");string provider=args[i+1],fault=args[i+2];
            if(args.Contains("--version")){Console.WriteLine(provider=="codex"?"codex-cli 0.172.0":"2.1.332 (Claude Code)");return 0;}
            if(args.Contains("status"))
            {
                if(provider=="codex"){Console.WriteLine(fault=="api"?"Logged in using an API key":"Logged in using ChatGPT");return 0;}
                Console.WriteLine(new JavaScriptSerializer().Serialize(new{loggedIn=true,authMethod=fault=="api"?"api_key":"claude.ai",apiProvider="firstParty",subscriptionType="max",loginExpiresAt=fault=="expired"?"2000-01-01T00:00:00Z":"2099-01-01T00:00:00Z"}));return 0;
            }
            if(args.Contains("models")&&args.Contains("--bundled")){Console.WriteLine(new JavaScriptSerializer().Serialize(new{models=SubscriptionModels.Codex.Select(id=>new{slug=id,visibility="list"}).ToArray()}));return 0;}
            string input=Console.In.ReadToEnd();
            if(fault=="child")
            {
                using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--cli-fake codex slow"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden}))Console.WriteLine(new JavaScriptSerializer().Serialize(new{childPid=child.Id}));return 0;
            }
            if(fault=="slow"){Thread.Sleep(30000);return 0;}
            if(fault=="large"){Console.Write(new string('x',2200000));return 0;}
            if(fault=="stderr"){Console.Error.Write(new string('x',70000));return 1;}
            if(fault=="quota"){Console.Error.WriteLine("usage_limit_reached");return 7;}
            if(fault=="unsupported"){Console.Error.WriteLine("model_not_found");return 7;}
            if(fault=="model_mismatch"){Console.WriteLine("{\"type\":\"result\",\"result\":\"synthetic\",\"is_error\":false,\"modelUsage\":{\"claude-opus-5-5\":{}}}");return 0;}
            if(fault=="invalid"){Console.WriteLine("{malformed");return 0;}
            if(fault=="empty"){Console.WriteLine(provider=="codex"?"{\"type\":\"turn.completed\"}":"{\"result\":\"\",\"is_error\":false}");return 0;}
            string hash;using(var h=SHA256.Create())hash=BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(input))).Replace("-","");
            string text="합성 CLI 계약 응답 · 입력 해시 "+hash;
            if(provider=="codex")
            {
                if(fault=="tool")Console.WriteLine("{\"type\":\"item.completed\",\"item\":{\"type\":\"command_execution\"}}");
                Console.WriteLine(new JavaScriptSerializer().Serialize(new{type="item.completed",item=new{type="agent_message",text=text}}));Console.WriteLine("{\"type\":\"turn.completed\"}");
            }
            else Console.WriteLine(new JavaScriptSerializer().Serialize(new{type="result",result=text,is_error=false}));
            return 0;
        }
    }
    internal static partial class Probe
    {
        static async Task SubscriptionSmoke(bool live)
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,860);string fixture=Path.Combine(root,"합성_구독CLI");Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"synthetic.txt"),"Synthetic fixture only.",new UTF8Encoding(true));
            await Add(fixture);form.Management.Roots=new[]{fixture};form.SavePaneSettings();
            string fault="",exe=Application.ExecutablePath;
            if(!live)SubscriptionCli.ProbeLauncher=p=>new CliLaunch{Executable=exe,Prefix=new[]{"--cli-fake",p,fault}};
            var cli=new SubscriptionCli();
            try
            {
                if(!live)
                {
                    var env=SubscriptionCli.SafeEnvironment();Check("cli_env_no_keys_profiles_proxies",!env.Keys.Any(k=>k.Contains("API_KEY")||k.Contains("AUTH_TOKEN")||k=="CODEX_HOME"||k=="CLAUDE_CONFIG_DIR"||k.EndsWith("PROXY")),"whitelisted child environment only; no values logged");
                    string special="합성 한글 \"quoted\" & | %PATH% $() ` \\ trailing\\\r\nsecond line";string[] audit=null;string cwd=null;SubscriptionCli.ProbeInvocation=(a,d)=>{audit=a;cwd=d;};
                    foreach(string provider in new[]{"codex","claude"})
                    {
                        var auth=await cli.Diagnose(provider,CancellationToken.None);Check("cli_fake_auth_"+provider,auth.Subscription&&auth.State=="ready",auth.State);
                        string text=await cli.Generate(provider,special,CancellationToken.None,5000),expected;using(var h=SHA256.Create())expected=BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(LocalModelClient.SystemRule+"\n\n"+special))).Replace("-","");
                        Check("cli_stdin_utf8_metacharacters_"+provider,text.Contains(expected)&&!audit.Any(a=>a.Contains(special))&&!Directory.Exists(cwd),"stdin bytes/hash match; prompt absent from argv; private working directory removed");
                        fault="api";auth=await cli.Diagnose(provider,CancellationToken.None);Check("cli_refuses_api_login_"+provider,!auth.Subscription,"API/PAYG blocked without changing login");fault="";
                        fault="slow";using(var stop=new CancellationTokenSource()){stop.CancelAfter(180);bool canceled=false;try{await SubscriptionCli.Run(SubscriptionCli.Resolve(provider),SubscriptionCli.GenerateArgs(provider),"synthetic",stop.Token,3000);}catch(OperationCanceledException){canceled=true;}Check("cli_real_process_cancel_"+provider,canceled,"per-request job terminated");}
                        bool timeout=false;try{await SubscriptionCli.Run(SubscriptionCli.Resolve(provider),SubscriptionCli.GenerateArgs(provider),"synthetic",CancellationToken.None,180);}catch(TimeoutException){timeout=true;}Check("cli_real_process_timeout_"+provider,timeout,"no retry/fallback");fault="";
                        foreach(string bad in new[]{"quota","invalid","empty","large","stderr"})
                        {
                            fault=bad;bool rejected=false;try{await cli.Generate(provider,"synthetic",CancellationToken.None,5000);}catch{rejected=true;}Check("cli_failure_"+provider+"_"+bad,rejected,"raw stdout/stderr and prompt not persisted");
                        }
                        fault="";
                    }
                    fault="expired";var expired=await cli.Diagnose("claude",CancellationToken.None);Check("cli_expired_status",!expired.Subscription&&expired.State=="expired",expired.State);fault="tool";bool denied=false;try{await cli.Generate("codex","synthetic",CancellationToken.None,5000);}catch(IOException){denied=true;}Check("cli_tool_event_rejected",denied,"forbidden tool output rejected");fault="";
                    fault="child";var childResult=await SubscriptionCli.Run(SubscriptionCli.Resolve("codex"),new string[0],"synthetic",CancellationToken.None,5000);int childPid=Convert.ToInt32(new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(childResult.Out)["childPid"]);bool gone=false;try{using(var child=Process.GetProcessById(childPid))gone=child.WaitForExit(1500);}catch(ArgumentException){gone=true;}Check("cli_job_descendant_cleanup",gone,"child from exact owned process tree terminated after parent exit");fault="";
                    var codexArgs=SubscriptionCli.GenerateArgs("codex");var claudeArgs=SubscriptionCli.GenerateArgs("claude");Check("cli_hardening_flags",codexArgs.Contains("--ignore-user-config")&&codexArgs.Contains("read-only")&&codexArgs.Contains("shell_tool")&&codexArgs.Contains("mcp_servers={}")&&claudeArgs.Contains("--safe-mode")&&claudeArgs.Contains("--restricted")&&claudeArgs.Contains("mcp__*")&&claudeArgs.Contains(""),"official flags; no bypass/shell/remote profile/API fallback");
                }
                foreach(string provider in new[]{"codex","claude"})
                {
                    form.Management.AiProvider="ollama";form.OpenAssistant();var ai=(AssistantOverlay)form.ProductOverlay;ai.ProviderBox.SelectedIndex=provider=="codex"?1:2;
                    await ai.Connect();Check((live?"live_":"fake_")+"app_connection_"+provider,ai.ModelsBox.Items.Count>=4,ai.State.Text);
                    if(live){ai.Body.AutoScrollPosition=Point.Empty;await Task.Delay(100);CaptureWindow("구독CLI_실제연결_"+provider);}
                    if(ai.ModelsBox.Items.Count==0){Pending("subscription_live_unavailable_"+provider,"No verified subscription; no request, login or API fallback attempted.");form.CloseProductOverlay(false);continue;}
                    if(live){string choice=provider=="codex"?"gpt-6-luna":"claude-haiku-5-5";ai.ModelsBox.SelectedIndex=ai.ModelsBox.Items.Cast<SubscriptionModel>().ToList().FindIndex(m=>m.Id==choice);Check("live_explicit_model_"+provider,ai.ModelsBox.SelectedIndex>=0,choice);if(ai.ModelsBox.SelectedIndex<0){form.CloseProductOverlay(false);continue;}}
                    ai.ModeBox.SelectedIndex=2;ai.ScopeBox.SelectedIndex=1;ai.Prompt.Text=live?"이 합성 시험 자료에 대해 한 문장으로 준비 완료라고 답하세요. 도구를 사용하지 마세요.":"합성 자료의 항목 수를 답하세요.";await ai.Inspect();
                    await ai.Execute();Check("cli_requires_cloud_consent_"+provider,ai.Result.Text==""&&ai.State.Text.Contains("동의"),"no model request before explicit checkbox and execute");
                    ai.Confirm.Checked=true;await ai.Execute();Check((live?"live_":"fake_")+"app_response_"+provider,ai.Result.Text.Length>0&&ai.Result.Text.Contains(provider+" 구독 · 클라우드 처리"),new{resultCharacters=ai.Result.Text.Length,state=ai.State.Text});
                    if(live){ai.Body.ScrollControlIntoView(ai.Result);await Task.Delay(100);CaptureWindow("구독CLI_실제구독_최소응답_"+provider);}
                    if(!live)
                    {
                        foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);ai.Body.ScrollControlIntoView(ai.Result);await Task.Delay(120);CaptureWindow("구독CLI_"+provider+"_"+theme+"_결과");ai.Body.AutoScrollPosition=Point.Empty;CaptureWindow("구독CLI_"+provider+"_"+theme+"_연결");}
                        form.Size=new Size(790,620);ai.Body.ScrollControlIntoView(ai.Result);await Task.Delay(100);CaptureWindow("구독CLI_"+provider+"_좁은폭");Check("cli_narrow_overlay_"+provider,form.ClientRectangle.Contains(ai.Bounds),ai.Bounds.ToString());form.Size=new Size(1280,860);
                        ai.Confirm.Checked=true;fault="slow";var pending=ai.Execute();await Task.Delay(300);ai.Cancel();await pending;Check("cli_ui_cancel_"+provider,ai.Result.Text==""&&ai.State.Text.Contains("취소"),ai.State.Text);fault="";
                        fault="quota";ai.Confirm.Checked=true;await ai.Execute();Check("cli_ui_quota_"+provider,ai.Result.Text==""&&ai.State.Text.Contains("쿼터"),"no fallback; empty result remains themed");ai.Body.ScrollControlIntoView(ai.Result);await Task.Delay(180);CaptureWindow("구독CLI_"+provider+"_쿼터_빈결과_다크");fault="";
                        ai.ProviderBox.SelectedIndex=0;Check("cli_switch_clears_approval_result_"+provider,!ai.Confirm.Checked&&ai.Result.Text==""&&ai.ModelsBox.Items.Count==0,"Ollama retained as a separate loopback backend");
                    }
                    form.CloseProductOverlay(false);
                }
                if(!live)
                {
                    form.OpenAssistant();var ai=(AssistantOverlay)form.ProductOverlay;ai.ProviderBox.SelectedIndex=1;await ai.Connect();ai.ModeBox.SelectedIndex=2;await ai.Inspect();ai.Confirm.Checked=true;fault="slow";var pending=ai.Execute();await Task.Delay(250);form.CreateProject("합성_다른프로젝트",fixture,Color.Blue.ToArgb());await pending;Check("cli_project_switch_stale_safe",form.ProductOverlay==null,"previous CLI job canceled; no result applied to new project");fault="";
                }
            }
            finally{SubscriptionCli.ProbeLauncher=null;SubscriptionCli.ProbeInvocation=null;form.CloseProductOverlay(false);}
        }
    }
}
