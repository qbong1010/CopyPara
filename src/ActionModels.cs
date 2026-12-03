using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ProjectExplorer
{
    public sealed class OutputProfile
    {
        public string Paper="A4", Color="흑백", Sides="단면", Fit="맞춤", Printer="";
        internal OutputProfile Clone(){return (OutputProfile)MemberwiseClone();}
        internal string Summary {get{return Paper+" · "+Color+" · "+Sides+" · "+Fit;}}
        internal bool Valid {get{return new[]{"A3","A4"}.Contains(Paper)&&new[]{"컬러","흑백"}.Contains(Color)&&new[]{"단면","양면 긴쪽","양면 짧은쪽"}.Contains(Sides)&&new[]{"맞춤","실제 크기","축소만"}.Contains(Fit);}}
    }
    public sealed class ActionSettings
    {
        public int Version=1;
        public Dictionary<string,string> QuickFolders=new Dictionary<string,string>();
        public Dictionary<string,OutputProfile> Profiles=new Dictionary<string,OutputProfile>();
        public string PdfEngine="";
    }
    // A separate versioned store never rewrites stage-one workspace settings. Every
    // patch reloads under a cross-process mutex, preserving concurrent extension edits.
    internal static class ActionStore
    {
        internal static string PathName {get{return Path.Combine(Path.GetDirectoryName(ExplorerForm.SettingsPath),"actions.json");}}
        static string MutexName {get{using(var h=SHA256.Create())return "Local\\ProjectExplorerActions_"+BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(PathName).ToUpperInvariant()))).Replace("-","");}}
        static ActionSettings ReadCore()
        {
            if(!File.Exists(PathName))return new ActionSettings();
            var state=new JavaScriptSerializer().Deserialize<ActionSettings>(File.ReadAllText(PathName));
            if(state==null||state.Version!=1||state.QuickFolders==null||state.Profiles==null)throw new InvalidDataException("액션 설정 버전을 읽을 수 없습니다. 기존 파일을 보존했습니다.");
            return state;
        }
        internal static ActionSettings Read(){return ReadCore();}
        internal static void Patch(Action<ActionSettings> change)
        {
            using(var mutex=new Mutex(false,MutexName))
            {
                bool held=false;string temp=null;
                try
                {
                    try{held=mutex.WaitOne(4000);}catch(AbandonedMutexException){held=true;}
                    if(!held)throw new IOException("설정을 다른 창에서 저장 중입니다. 다시 시도하세요.");
                    var state=ReadCore();change(state);Directory.CreateDirectory(Path.GetDirectoryName(PathName));
                    temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
                    File.WriteAllText(temp,new JavaScriptSerializer().Serialize(state),new UTF8Encoding(false));
                    if(File.Exists(PathName))File.Replace(temp,PathName,PathName+".bak");else File.Move(temp,PathName);
                }
                finally{if(temp!=null&&File.Exists(temp))File.Delete(temp);if(held)mutex.ReleaseMutex();}
            }
        }
    }
    internal sealed class FileScope
    {
        internal readonly string ProjectId,ProjectName,ProjectPath,PaneName;
        internal readonly string[] Files;
        internal FileScope(string id,string name,string path,string pane,IEnumerable<string> files)
        {ProjectId=id;ProjectName=name;ProjectPath=path;PaneName=pane;Files=files.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();}
        internal string Summary {get{return ProjectName+" / "+PaneName+" · "+Files.Length+"개 파일";}}
    }
    internal static class DraftWriter
    {
        internal static string Create(FileScope scope,string directory,string kind,string client,string date,string editor,CancellationToken cancel=default(CancellationToken))
        {
            if(kind!="start"&&kind!="mail")throw new ArgumentException("지원하지 않는 초안입니다.");
            if(FolderParser.Network(directory))throw new IOException("초안은 로컬 폴더에 저장하세요.");
            Directory.CreateDirectory(directory);
            string suffix=kind=="start"?"착수계_초안.rtf":"첨부메일_초안.eml";
            string temp=Path.Combine(directory,"."+DateTime.Today.ToString("yyMMdd")+"_draft_"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                {
                    cancel.ThrowIfCancellationRequested();
                    string body="검토용 초안 · 조직 승인 양식 아님\r\n프로젝트: "+scope.ProjectName+"\r\n발주처: "+client+"\r\n착수일: "+date+"\r\n작성자: "+editor+"\r\n\r\n"+(kind=="start"?"착수계\r\n위 과업에 대하여 아래와 같이 착수하고자 합니다.\r\n계약번호: \r\n계약기간: \r\n승인자: \r\n":"받는 사람: \r\n첨부 자료를 검토하여 주시기 바랍니다.\r\n\r\n선택 파일이 이 로컬 EML에 첨부되어 있습니다. 검토 후 메일 앱에서 수신인과 내용을 확인하세요.\r\n")+"\r\n실행 당시 프로젝트 경로: "+scope.ProjectPath+"\r\n선택 파일 목록:\r\n"+string.Join("\r\n",scope.Files);
                    if(kind=="start")writer.Write(Rtf(body));
                    else
                    {
                        long total=0;foreach(string file in scope.Files){long size=new FileInfo(file).Length;if(size>100L*1024*1024)throw new IOException("첨부는 파일당 100MiB까지 지원합니다: "+Path.GetFileName(file));total=checked(total+size);}if(total>200L*1024*1024)throw new IOException("선택 첨부 합계는 200MiB까지 지원합니다.");
                        string boundary="pe_"+Guid.NewGuid().ToString("N");
                        writer.Write("X-Unsent: 1\r\nMIME-Version: 1.0\r\nTo: \r\nSubject: =?UTF-8?B?"+Convert.ToBase64String(Encoding.UTF8.GetBytes("[초안] "+scope.ProjectName+" 자료 검토 요청"))+"?=\r\nContent-Type: multipart/mixed; boundary=\""+boundary+"\"\r\n\r\n--"+boundary+"\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n"+Convert.ToBase64String(Encoding.UTF8.GetBytes(body),Base64FormattingOptions.InsertLineBreaks)+"\r\n");
                        int index=0;long actualTotal=0;
                        foreach(string file in scope.Files)
                        {
                            cancel.ThrowIfCancellationRequested();index++;
                            using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,16384,FileOptions.SequentialScan))
                            {
                                actualTotal=checked(actualTotal+input.Length);if(input.Length>100L*1024*1024||actualTotal>200L*1024*1024)throw new IOException("첨부 파일 크기가 바뀌었거나 용량 제한을 초과했습니다. 다시 선택하세요.");
                                writer.Write("--"+boundary+"\r\nContent-Type: application/octet-stream\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment;\r\n");WriteFileName(writer,Path.GetFileName(file));writer.Write("\r\n");
                                byte[] buffer=new byte[57*256];int count;
                                do{count=0;int read;while(count<buffer.Length&&(read=input.Read(buffer,count,buffer.Length-count))>0)count+=read;cancel.ThrowIfCancellationRequested();if(count>0)writer.Write(Convert.ToBase64String(buffer,0,count,Base64FormattingOptions.InsertLineBreaks)+"\r\n");}while(count==buffer.Length);
                            }
                        }
                        writer.Write("--"+boundary+"--\r\n");
                    }
                }
                cancel.ThrowIfCancellationRequested();
                for(int i=0;i<1000;i++)
                {
                    string file=Path.Combine(directory,DateTime.Today.ToString("yyMMdd")+"_"+(i==0?"":i.ToString("D3")+"_")+suffix);
                    try{File.Move(temp,file);return file;}catch(IOException){if(File.Exists(file))continue;throw;}
                }
                throw new IOException("동일한 초안 이름이 너무 많습니다. 다른 저장 폴더를 선택하세요.");
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static void WriteFileName(StreamWriter writer,string name)
        {
            string encoded=Uri.EscapeDataString(name);var parts=new List<string>();var part=new StringBuilder();
            for(int i=0;i<encoded.Length;){int length=encoded[i]=='%'?3:1;if(part.Length+length>54){parts.Add(part.ToString());part.Length=0;}part.Append(encoded,i,length);i+=length;}parts.Add(part.ToString());
            for(int i=0;i<parts.Count;i++)writer.Write(" filename*"+i+"*="+(i==0?"UTF-8''":"")+parts[i]+(i+1==parts.Count?"\r\n":";\r\n"));
        }
        static string Rtf(string value)
        {
            var b=new StringBuilder("{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Malgun Gothic;}}\\f0\\fs22 ");
            foreach(char c in value){if(c=='\r')continue;if(c=='\n')b.Append("\\par\n");else if(c=='\\'||c=='{'||c=='}')b.Append('\\').Append(c);else if(c>127)b.Append("\\u").Append((short)c).Append('?');else b.Append(c);}return b.Append('}').ToString();
        }
    }
}
