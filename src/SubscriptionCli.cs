using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace ProjectExplorer
{
    internal sealed class CliLaunch
    {
        internal string Executable;
        internal string[] Prefix=new string[0];
    }
    internal sealed class CliConnection
    {
        public string Provider,Version="",State="unavailable",Message="",Target="",Plan="";
        public bool Subscription;
    }
    internal sealed class CliProcessResult
    {
        internal string Out,Error;
        internal int Exit;
    }
    internal sealed class SubscriptionCli
    {
        internal string ReportedModel="";
        internal static Func<string,CliLaunch> ProbeLauncher;
        internal static Action<string[],string> ProbeInvocation;
        static bool PrivateProbe {get{return IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_",StringComparison.Ordinal);}}
        internal static CliLaunch Resolve(string provider)
        {
            if(ProbeLauncher!=null&&PrivateProbe)return ProbeLauncher(provider);
            if(provider!="codex"&&provider!="claude")throw new InvalidDataException("지원하지 않는 구독 공급자입니다.");
            foreach(string folder in (Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(x=>x.Trim().Trim('"')).Where(x=>x.Length>0))
            {
                string exe=Path.Combine(folder,provider+".exe");if(File.Exists(exe))return new CliLaunch{Executable=Path.GetFullPath(exe)};
                if(!File.Exists(Path.Combine(folder,provider+".ps1"))&&!File.Exists(Path.Combine(folder,provider+".cmd")))continue;
                string package=Path.Combine(folder,"node_modules",provider=="codex"?"@openai":"@anthropic-ai",provider=="codex"?"codex":"claude-code");
                string native=Path.Combine(package,"bin","claude.exe");if(provider=="claude"&&File.Exists(native))return new CliLaunch{Executable=native};
                string entry=provider=="codex"?Path.Combine(package,"bin","codex.js"):Path.Combine(package,"cli.js");
                string node=FindExe("node");if(File.Exists(Path.Combine(folder,"node.exe")))node=Path.Combine(folder,"node.exe");
                if(node!=null&&File.Exists(entry))return new CliLaunch{Executable=node,Prefix=new[]{entry}};
            }
            throw new FileNotFoundException((provider=="codex"?"Codex":"Claude Code")+" 실행 파일이 없습니다. 공식 CLI 설치 후 터미널에서 먼저 구독 로그인하세요.");
        }
        static string FindExe(string name)
        {
            foreach(string folder in (Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(x=>x.Trim().Trim('"')).Where(x=>x.Length>0)){string p=Path.Combine(folder,name+".exe");if(File.Exists(p))return Path.GetFullPath(p);}return null;
        }
        static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=48};}
        internal static Dictionary<string,string> SafeEnvironment()
        {
            var env=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string key in new[]{"SystemRoot","WINDIR","PATH","PATHEXT","COMSPEC","USERPROFILE","APPDATA","LOCALAPPDATA","TEMP","TMP","PROGRAMFILES","PROGRAMFILES(X86)","PROGRAMDATA","HOMEDRIVE","HOMEPATH"})
            {string value=Environment.GetEnvironmentVariable(key);if(value!=null)env[key]=value;}
            // Never inherit API keys, base URLs, proxies, runtime profiles or Orca's account home.
            env["NO_COLOR"]="1";env["RUST_LOG"]="off";env["DISABLE_TELEMETRY"]="1";env["DISABLE_ERROR_REPORTING"]="1";env["DISABLE_AUTOUPDATER"]="1";env["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"]="1";
            return env;
        }
        internal static string[] GenerateArgs(string provider)
        {return GenerateArgs(provider,"");}
        internal static string[] GenerateArgs(string provider,string model)
        {
            if(!SubscriptionModels.Valid(provider,model))throw new InvalidDataException("지원 목록의 모델 ID만 선택할 수 있습니다. 기본 모델로 자동 전환하지 않습니다.");
            if(provider=="claude"){var options=new Dictionary<string,object>{{"disableAllHooks",true},{"switchModelsOnFlag",false},{"fallbackModel",new string[0]},{"ultracode",false}};if(model.StartsWith("claude-",StringComparison.Ordinal))options["availableModels"]=new[]{model};var claude=new List<string>{"--print","--output-format","json","--safe-mode","--restricted","--tools","","--disallowedTools","mcp__*","--strict-mcp-config","--mcp-config","{\"mcpServers\":{}}","--setting-sources","","--no-session-persistence","--permission-mode","dontAsk","--disable-slash-commands","--settings",Json().Serialize(options)};if(model.Length>0){claude.Add("--model");claude.Add(model);}return claude.ToArray();}
            var a=new List<string>{"-a","never","exec","--ignore-user-config","--ignore-rules","--ephemeral","--skip-git-repo-check","--sandbox","read-only","--color","never","--json"};
            foreach(string feature in new[]{"shell_tool","apply_patch_freeform","multi_agent","multi_agent_v2","plugins","remote_plugin","apps","computer_use","in_app_browser","in_app_local_automation","hooks","skill_search","skill_mcp_dependency_install","view_image"}){a.Add("--disable");a.Add(feature);}
            foreach(string value in new[]{"forced_login_method=\"chatgpt\"","model_provider=\"openai\"","web_search=\"disabled\"","mcp_servers={}","apps._default.enabled=false","project_doc_max_bytes=0","skills.include_instructions=false","skills.bundled.enabled=false","features.skip_host_skill_discovery=true","history.persistence=\"none\"","analytics.enabled=false","feedback.enabled=false","otel.log_user_prompt=false"}){a.Add("-c");a.Add(value);}
            if(model.Length>0){a.Add("--model");a.Add(model);}a.Add("-");return a.ToArray();
        }
        static string[] AuthArgs(string provider)
        {return provider=="codex"?new[]{"login","status"}:new[]{"--safe-mode","--restricted","--setting-sources","","auth","status","--json"};}
        internal async Task<CliConnection> Diagnose(string provider,CancellationToken cancel)
        {
            var state=new CliConnection{Provider=provider};
            try
            {
                var launch=Resolve(provider);state.Target=launch.Executable+(launch.Prefix.Length>0?" · "+launch.Prefix[0]:"");
                var v=await Run(launch,new[]{"--version"},"",cancel,10000);var match=Regex.Match(v.Out+v.Error,@"\b\d+\.\d+\.\d+\b");
                if(v.Exit!=0||!match.Success)throw new IOException("CLI 버전을 확인할 수 없습니다.");state.Version=match.Value;
                Version version=Version.Parse(state.Version);if(provider=="codex"&&version<new Version(0,172,0)||provider=="claude"&&version<new Version(2,1,332)){state.State="unsupported";state.Message="이 앱의 격리 플래그는 Codex 0.172.0 / Claude Code 2.1.332 이상이 필요합니다. 공식 CLI 업데이트 후 확인하세요.";return state;}
                var auth=await Run(launch,AuthArgs(provider),"",cancel,10000);return ParseAuth(provider,state,auth);
            }
            catch(OperationCanceledException){throw;}
            catch(Exception ex){state.State="unavailable";state.Message=ex is FileNotFoundException?ex.Message:"CLI 진단 실패 · 실행 파일, 설치 버전 또는 응답 시간을 확인하세요.";return state;}
        }
        internal static CliConnection ParseAuth(string provider,CliConnection state,CliProcessResult auth)
        {
            state.Subscription=false;state.State="login_required";
            if(provider=="codex")
            {
                string text=auth.Out+auth.Error;state.Subscription=auth.Exit==0&&Regex.IsMatch(text,@"Logged in using ChatGPT",RegexOptions.IgnoreCase)&&!Regex.IsMatch(text,@"API\s*key",RegexOptions.IgnoreCase);
                state.Plan=state.Subscription?"ChatGPT 구독":"";
            }
            else
            {
                try
                {
                    var data=Json().Deserialize<Dictionary<string,object>>(auth.Out);object logged,method,plan,api,expires;
                    string p=data.TryGetValue("subscriptionType",out plan)?Convert.ToString(plan):"";
                    state.Subscription=auth.Exit==0&&data.TryGetValue("loggedIn",out logged)&&Equals(logged,true)&&data.TryGetValue("authMethod",out method)&&Equals(method,"claude.ai")&&data.TryGetValue("apiProvider",out api)&&Equals(api,"firstParty")&&new[]{"pro","max","team","enterprise"}.Contains(p);
                    DateTimeOffset date;if(data.TryGetValue("loginExpiresAt",out expires)&&expires is string&&DateTimeOffset.TryParse((string)expires,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out date)&&date<=DateTimeOffset.UtcNow){state.Subscription=false;state.State="expired";}
                    state.Plan=state.Subscription?p:"";
                }
                catch{state.State="unknown_auth";}
            }
            if(state.Subscription){state.State="ready";state.Message=(provider=="codex"?"Codex":"Claude Code")+" "+state.Version+" · 기본 사용자 CLI 구독 로그인 확인 · 클라우드 처리 · 모델별 가용은 별도 확인";}
            else state.Message="구독 로그인 확인 불가/만료 또는 API/PAYG 로그인입니다. 기본 사용자 터미널에서 "+(provider=="codex"?"codex login":"claude auth login")+" 후 다시 확인하세요. 앱은 로그인·계정 변경·API 결제 폴백을 하지 않습니다.";
            return state;
        }
        internal async Task<string> Generate(string provider,string prompt,CancellationToken cancel,int timeout)
        {return await Generate(provider,"",prompt,cancel,timeout);}
        internal async Task<string> Generate(string provider,string model,string prompt,CancellationToken cancel,int timeout)
        {
            ReportedModel="";
            var arguments=GenerateArgs(provider,model);
            if(Encoding.UTF8.GetByteCount(prompt)>1048576)throw new InvalidDataException("CLI 입력 1 MiB 한도를 넘었습니다.");
            var status=await Diagnose(provider,cancel);if(!status.Subscription)throw new InvalidOperationException(status.Message);
            var answer=await Run(Resolve(provider),arguments,LocalModelClient.SystemRule+"\n\n"+prompt,cancel,timeout);
            if(answer.Exit!=0)throw new IOException(Failure(answer.Error+answer.Out));
            if(provider=="claude"){
                try{var json=Json().Deserialize<Dictionary<string,object>>(answer.Out);object raw;var usage=json.TryGetValue("modelUsage",out raw)?raw as Dictionary<string,object>:null;if(usage!=null){var ids=usage.Keys.Where(id=>Regex.IsMatch(id,@"\Aclaude-[a-z0-9.-]{1,80}\z")).ToArray();ReportedModel=string.Join(", ",ids);if(model.Length>0&&ids.Any(id=>model.StartsWith("claude-",StringComparison.Ordinal)?id!=model&&!id.StartsWith(model+"-",StringComparison.Ordinal):!id.StartsWith("claude-"+model+"-",StringComparison.Ordinal)))throw new IOException("CLI가 요청한 모델과 다른 처리 모델을 보고했습니다. 결과를 사용하지 않으며 자동 재시도하지 않습니다.");}}catch(InvalidOperationException){}catch(ArgumentException){}
            }
            return ParseOutput(provider,answer.Out);
        }
        static string Failure(string text)
        {if(Regex.IsMatch(text,"model.{0,60}(not.available|not.supported|not.found|unavailable)|model_not_found|invalid.model|unknown.model",RegexOptions.IgnoreCase))return "선택한 모델을 사용할 수 없습니다. 계정 지원·모델 ID·조직 정책을 확인하고 직접 다시 선택하세요. 기본 모델이나 다른 공급자로 자동 전환하지 않습니다.";return Regex.IsMatch(text,"quota|rate.limit|usage.limit|limit.reached",RegexOptions.IgnoreCase)?"구독 사용 한도/쿼터에 도달했습니다. 다른 공급자나 API로 자동 전환하지 않습니다.":"구독 CLI 실행 실패 · 로그인 만료, 사용 한도, 연결 또는 관리 정책을 확인하세요. 입력/원시 오류는 로그에 보관하지 않습니다.";}
        internal static string ParseOutput(string provider,string output)
        {
            string answer="";
            try
            {
                if(provider=="claude")
                {
                    var value=Json().Deserialize<Dictionary<string,object>>(output);object text,error;
                    if(value.TryGetValue("is_error",out error)&&Equals(error,true))throw new IOException(Failure(output));
                    if(value.TryGetValue("result",out text)&&text is string)answer=(string)text;
                }
                else
                {
                    bool completed=false;foreach(string line in output.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
                    {
                        var value=Json().Deserialize<Dictionary<string,object>>(line);object raw;string type=value.TryGetValue("type",out raw)?Convert.ToString(raw):"";
                        if(type=="turn.failed"||type=="error")throw new IOException(Failure(output));
                        if(type=="turn.completed")completed=true;
                        if(type=="item.completed"&&value.TryGetValue("item",out raw))
                        {
                            var item=raw as Dictionary<string,object>;object kind,text;if(item==null||!item.TryGetValue("type",out kind))continue;
                            if(Equals(kind,"agent_message")&&item.TryGetValue("text",out text)&&text is string)answer+=(string)text+"\r\n";
                            else if(new[]{"command_execution","file_change","mcp_tool_call","web_search"}.Contains(Convert.ToString(kind)))throw new IOException("CLI에서 금지된 도구 실행 이벤트를 받았습니다. 결과를 사용하지 않습니다.");
                        }
                    }
                    if(!completed)throw new InvalidDataException("CLI 완료 이벤트가 없습니다.");
                }
            }
            catch(IOException){throw;}
            catch{throw new InvalidDataException("CLI JSON 응답을 읽을 수 없습니다. 호환 버전을 확인하세요.");}
            if(string.IsNullOrWhiteSpace(answer))throw new InvalidDataException("구독 CLI 결과가 비어 있습니다.");
            return answer.Length>64000?answer.Substring(0,64000)+"\r\n[결과 문자 한도]":answer.Trim();
        }
        internal static async Task<CliProcessResult> Run(CliLaunch launch,string[] args,string input,CancellationToken cancel,int timeout)
        {
            string folder=Path.Combine(Path.GetTempPath(),"ProjectExplorerCli",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            try
            {
                string[] actual=launch.Prefix.Concat(args).ToArray();if(PrivateProbe&&ProbeInvocation!=null)ProbeInvocation(actual,folder);
                return await RestrictedCliProcess.Run(launch.Executable,actual,folder,input,SafeEnvironment(),cancel,timeout);
            }
            finally
            {
                string boundary=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"ProjectExplorerCli"))+Path.DirectorySeparatorChar;
                try{if(Path.GetFullPath(folder).StartsWith(boundary,StringComparison.OrdinalIgnoreCase)&&(File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0)Directory.Delete(folder,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    // Starts suspended, assigns a per-invocation kill-on-close job, then resumes.
    // Only the three redirected pipe handles are inherited. No shell is involved.
    internal static class RestrictedCliProcess
    {
        [StructLayout(LayoutKind.Sequential)]struct Security{public int Length;public IntPtr Descriptor;[MarshalAs(UnmanagedType.Bool)]public bool Inherit;}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Startup{public int Size;public string Reserved,Desktop,Title;public int X,Y,W,H,CX,CY,Fill,Flags;public short Show,ReservedSize;public IntPtr ReservedData,In,Out,Error;}
        [StructLayout(LayoutKind.Sequential)]struct StartupEx{public Startup Start;public IntPtr Attributes;}
        [StructLayout(LayoutKind.Sequential)]struct ProcessInfo{public IntPtr Process,Thread;public int Pid,Tid;}
        [StructLayout(LayoutKind.Sequential)]struct Basic{public long ProcessTime,JobTime;public uint Flags;public UIntPtr MinWorking,MaxWorking;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
        [StructLayout(LayoutKind.Sequential)]struct Io{public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;}
        [StructLayout(LayoutKind.Sequential)]struct Extended{public Basic Basic;public Io Io;public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;}
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool CreatePipe(out IntPtr read,out IntPtr write,ref Security security,int size);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetHandleInformation(IntPtr h,uint mask,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,StringBuilder command,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr environment,string cwd,ref StartupEx startup,out ProcessInfo process);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr bytes);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool UpdateProcThreadAttribute(IntPtr list,uint flags,IntPtr attribute,IntPtr value,IntPtr bytes,IntPtr previous,IntPtr returned);
        [DllImport("kernel32.dll")]static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll")]static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr h,uint ms);
        [DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr h,out uint code);
        [DllImport("kernel32.dll")]static extern bool TerminateProcess(IntPtr h,uint code);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr security,string name);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int kind,ref Extended data,uint bytes);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
        internal static string Quote(string text)
        {var b=new StringBuilder("\"");int slashes=0;foreach(char c in text){if(c=='\\'){slashes++;continue;}if(c=='"'){b.Append('\\',slashes*2+1);b.Append(c);slashes=0;continue;}b.Append('\\',slashes);slashes=0;b.Append(c);}b.Append('\\',slashes*2);return b.Append('"').ToString();}
        static void Check(bool ok){if(!ok)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}
        static void Close(ref IntPtr h){if(h!=IntPtr.Zero){CloseHandle(h);h=IntPtr.Zero;}}
        static string ReadBounded(Stream stream,int limit,CancellationTokenSource abort)
        {
            try{using(stream)using(var memory=new MemoryStream()){var b=new byte[4096];int n;while((n=stream.Read(b,0,b.Length))>0){if(memory.Length+n>limit)throw new InvalidDataException("CLI 출력 크기 한도를 넘었습니다.");memory.Write(b,0,n);}return new UTF8Encoding(false,true).GetString(memory.ToArray());}}
            catch{abort.Cancel();throw;}
        }
        internal static async Task<CliProcessResult> Run(string executable,string[] args,string cwd,string input,Dictionary<string,string> environment,CancellationToken cancel,int timeout)
        {
            IntPtr stdinRead=IntPtr.Zero,stdinWrite=IntPtr.Zero,stdoutRead=IntPtr.Zero,stdoutWrite=IntPtr.Zero,stderrRead=IntPtr.Zero,stderrWrite=IntPtr.Zero,job=IntPtr.Zero,attributes=IntPtr.Zero,handleList=IntPtr.Zero,env=IntPtr.Zero;var process=new ProcessInfo();bool initialized=false;
            using(var abort=CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                Task<string> outTask=null,errTask=null;Task writeTask=null;bool timed=false;
                try
                {
                    var security=new Security{Length=Marshal.SizeOf(typeof(Security)),Inherit=true};Check(CreatePipe(out stdinRead,out stdinWrite,ref security,0));Check(CreatePipe(out stdoutRead,out stdoutWrite,ref security,0));Check(CreatePipe(out stderrRead,out stderrWrite,ref security,0));
                    Check(SetHandleInformation(stdinWrite,1,0));Check(SetHandleInformation(stdoutRead,1,0));Check(SetHandleInformation(stderrRead,1,0));
                    job=CreateJobObject(IntPtr.Zero,null);Check(job!=IntPtr.Zero);var limits=new Extended{Basic=new Basic{Flags=0x2000}};Check(SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(Extended))));
                    IntPtr bytes=IntPtr.Zero;InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref bytes);attributes=Marshal.AllocHGlobal(bytes);Check(InitializeProcThreadAttributeList(attributes,1,0,ref bytes));initialized=true;
                    handleList=Marshal.AllocHGlobal(IntPtr.Size*3);Marshal.WriteIntPtr(handleList,0,stdinRead);Marshal.WriteIntPtr(handleList,IntPtr.Size,stdoutWrite);Marshal.WriteIntPtr(handleList,IntPtr.Size*2,stderrWrite);Check(UpdateProcThreadAttribute(attributes,0,new IntPtr(0x20002),handleList,new IntPtr(IntPtr.Size*3),IntPtr.Zero,IntPtr.Zero));
                    env=Marshal.StringToHGlobalUni(string.Join("\0",environment.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>x.Key+"="+x.Value))+"\0\0");
                    var startup=new StartupEx{Start=new Startup{Size=Marshal.SizeOf(typeof(StartupEx)),Flags=0x100,In=stdinRead,Out=stdoutWrite,Error=stderrWrite},Attributes=attributes};
                    string command=Quote(executable)+" "+string.Join(" ",args.Select(Quote));Check(CreateProcess(executable,new StringBuilder(command),IntPtr.Zero,IntPtr.Zero,true,0x08000000|0x80000|0x400|0x4,env,cwd,ref startup,out process));
                    if(!AssignProcessToJobObject(job,process.Process)){TerminateProcess(process.Process,125);Check(false);}
                    Close(ref stdinRead);Close(ref stdoutWrite);Close(ref stderrWrite);
                    var output=new FileStream(new SafeFileHandle(stdoutRead,true),FileAccess.Read);stdoutRead=IntPtr.Zero;var error=new FileStream(new SafeFileHandle(stderrRead,true),FileAccess.Read);stderrRead=IntPtr.Zero;
                    var inputStream=new FileStream(new SafeFileHandle(stdinWrite,true),FileAccess.Write);stdinWrite=IntPtr.Zero;
                    outTask=Task.Run(()=>ReadBounded(output,2097152,abort));errTask=Task.Run(()=>ReadBounded(error,65536,abort));
                    Check(ResumeThread(process.Thread)!=uint.MaxValue);Close(ref process.Thread);
                    writeTask=Task.Run(()=>{using(inputStream){byte[] content=new UTF8Encoding(false).GetBytes(input);inputStream.Write(content,0,content.Length);inputStream.Flush();}});
                    var watch=Stopwatch.StartNew();while(WaitForSingleObject(process.Process,0)==258)
                    {if(abort.IsCancellationRequested||watch.ElapsedMilliseconds>timeout)break;await Task.Delay(25);}
                    timed=watch.ElapsedMilliseconds>timeout;bool canceled=cancel.IsCancellationRequested;bool overflow=abort.IsCancellationRequested&&!canceled;
                    if(canceled||timed||overflow){Close(ref job);WaitForSingleObject(process.Process,2000);}
                    uint code;GetExitCodeProcess(process.Process,out code);Close(ref job);
                    await Task.WhenAll(outTask,errTask,writeTask);
                    if(canceled)throw new OperationCanceledException(cancel);if(timed)throw new TimeoutException("구독 CLI 응답 시간이 초과됐습니다.");if(overflow)throw new InvalidDataException("CLI 출력 한도를 넘었습니다.");
                    return new CliProcessResult{Out=outTask.Result,Error=errTask.Result,Exit=(int)code};
                }
                catch(Exception)
                {
                    Close(ref job);if(process.Process!=IntPtr.Zero)WaitForSingleObject(process.Process,2000);
                    if(outTask!=null)Observe(outTask);if(errTask!=null)Observe(errTask);if(writeTask!=null)Observe(writeTask);
                    if(cancel.IsCancellationRequested)throw new OperationCanceledException(cancel);if(timed)throw new TimeoutException("구독 CLI 응답 시간이 초과됐습니다.");throw;
                }
                finally
                {
                    Close(ref job);Close(ref process.Thread);Close(ref process.Process);Close(ref stdinRead);Close(ref stdinWrite);Close(ref stdoutRead);Close(ref stdoutWrite);Close(ref stderrRead);Close(ref stderrWrite);
                    if(initialized)DeleteProcThreadAttributeList(attributes);if(attributes!=IntPtr.Zero)Marshal.FreeHGlobal(attributes);if(handleList!=IntPtr.Zero)Marshal.FreeHGlobal(handleList);if(env!=IntPtr.Zero)Marshal.FreeHGlobal(env);
                }
            }
        }
        static void Observe(Task task){task.ContinueWith(t=>{var observed=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);}
    }
}
