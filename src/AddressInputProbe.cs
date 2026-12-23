using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static partial class Probe
    {
        // Address bar input: real Enter key on the address box, on the private desktop only.
        static string AddrCurrent(){return (string)typeof(ExplorerForm).GetMethod("CurrentPath",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);}
        static async Task<bool> AddrEnter(string text,Func<ExplorerHost,bool> done,int timeout)
        {
            var host=form.ActiveHost;int before=host.CompleteCount,failed=host.FailedCount;
            form.GetType().GetMethod("EditAddress",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
            var box=(TextBox)form.GetType().GetField("address",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
            box.Text=text;PostMessage(box.Handle,0x100,(IntPtr)13,IntPtr.Zero);
            return await Until(delegate{var h=form.ActiveHost;return h!=null&&(h.CompleteCount>before||h.FailedCount>failed)&&done(h);},timeout);
        }
        static async Task AddrSmoke()
        {
            form.Location=new Point(30,30);form.Size=new Size(1180,754);
            string top=Path.Combine(root,"addr_top"),meet=Path.Combine(top,"회의 자료"),file=Path.Combine(meet,"b.txt");
            string pct=Path.Combine(top,"%CPADDR2%"),other=Path.Combine(top,"다른 폴더");
            Directory.CreateDirectory(meet);Directory.CreateDirectory(pct);Directory.CreateDirectory(other);File.WriteAllText(file,"x");File.WriteAllText(Path.Combine(meet,"c.txt"),"x");
            Environment.SetEnvironmentVariable("CPADDR",meet);Environment.SetEnvironmentVariable("CPADDR2",other);
            await Add(top);var host=form.ActiveHost;
            string missing=Path.Combine(top,"없는 폴더");
            // label, typed text, expected folder, expected selected file ("" = none), expect open
            var cases=new[]{
                new[]{"plain",meet,meet,"","1"},
                new[]{"trailing space",meet+"  ",meet,"","1"},
                new[]{"leading space","  "+meet,meet,"","1"},
                new[]{"quoted",'"'+meet+'"',meet,"","1"},
                new[]{"env var","%CPADDR%",meet,"","1"},
                new[]{"forward slash",meet.Replace('\\','/'),meet,"","1"},
                new[]{"file path",file,meet,"b.txt","1"},
                new[]{"quoted file path",'"'+file+'"',meet,"b.txt","1"},
                new[]{"percent folder literal",pct,pct,"","1"},
                new[]{"percent folder quoted",'"'+pct+'"',pct,"","1"},
                new[]{"shell desktop","shell:Desktop",null,"","1"},
                new[]{"this pc","::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",null,"","1"},
                new[]{"missing folder",missing,null,"","0"},
            };
            int shot=0;
            foreach(var c in cases)
            {
                await Go(host,top);await Task.Delay(150);var clock=Stopwatch.StartNew();
                bool open=c[4]=="1";string expectFolder=c[2],expectFile=c[3];
                bool landed=await AddrEnter(c[1],delegate(ExplorerHost h){
                    if(!open)return !string.IsNullOrEmpty(h.LoadStatus);
                    if(!string.IsNullOrEmpty(h.LoadStatus))return true;
                    if(expectFolder==null)return h.CanInteract&&!SamePath(h.LocationPath,top);
                    if(!h.CanInteract||!SamePath(h.LocationPath,expectFolder))return false;
                    return expectFile.Length==0||h.SelectedPaths().Any(p=>string.Equals(Path.GetFileName(p),expectFile,StringComparison.OrdinalIgnoreCase));
                },open?7000:5000);
                await Task.Delay(300);
                bool ok;string detail="folder="+host.LocationPath+" load="+(host.LoadStatus??"").Replace("\r\n"," | ");
                if(!open)ok=landed&&!string.IsNullOrEmpty(host.LoadStatus)&&host.LoadStatus.Contains("폴더를 열지 못했습니다")&&host.LoadStatus.Contains("없는 폴더");
                else if(expectFolder==null)ok=landed&&string.IsNullOrEmpty(host.LoadStatus)&&host.CanInteract&&!SamePath(host.LocationPath,top);
                else
                {
                    ok=landed&&string.IsNullOrEmpty(host.LoadStatus)&&host.CanInteract&&SamePath(host.LocationPath,expectFolder);
                    if(ok&&expectFile.Length>0){var sel=host.SelectedPaths();ok=sel.Length==1&&string.Equals(Path.GetFileName(sel[0]),expectFile,StringComparison.OrdinalIgnoreCase);detail+=" selected="+string.Join(";",sel.Select(Path.GetFileName));}
                }
                Check("address_"+c[0].Replace(' ','_'),ok,detail);
                if(c[0]=="quoted"||c[0]=="file path"||c[0]=="percent folder literal"||c[0]=="missing folder"){form.Refresh();UiShot(form.Handle,form.Width,form.Height,"주소입력_"+(++shot)+"_"+c[0].Replace(' ','_'));}
            }
            host=await AddrSelectionCases(host,top,meet,file,other);
            // Missing path: the message keeps the cleaned typed text and Retry (F5 path) retries that same text.
            // UNC: never blocks the UI thread; either opens or reports the UNC text without a freeze.
            string unc="//localhost/C$/Users/Public";
            var gap=Stopwatch.StartNew();await Go(host,top);
            form.GetType().GetMethod("EditAddress",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
            var addr=(TextBox)form.GetType().GetField("address",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
            addr.Text='"'+unc+'"';int beforeUnc=host.CompleteCount,failUnc=host.FailedCount;
            PostMessage(addr.Handle,0x100,(IntPtr)13,IntPtr.Zero);
            var pulse=Stopwatch.StartNew();int ticks=0;while(pulse.ElapsedMilliseconds<1500){await Task.Delay(15);ticks++;}
            Check("address_unc_ui_not_blocked",ticks>40,"ticks="+ticks+" in 1500ms");
            await Until(delegate{return host.CompleteCount>beforeUnc||host.FailedCount>failUnc;},15000);
            bool uncOpened=host.CanInteract&&host.LocationPath.StartsWith("\\\\");
            bool uncReported=!string.IsNullOrEmpty(host.LoadStatus)&&host.LoadStatus.Contains("\\\\localhost\\C$\\Users\\Public");
            Check("address_unc_normalized_and_handled",uncOpened||uncReported,"opened="+uncOpened+" path="+host.LocationPath+" load="+(host.LoadStatus??"").Replace("\r\n"," | "));
            Pending("address_unc_real_share","UNC에 쓰기·열기 가능한 실제 공유가 이 PC에 없어 localhost 관리 공유로만 확인");
            // AddressInput.Resolve itself (absent before the change).
            var type=typeof(Probe).Assembly.GetType("ProjectExplorer.AddressInput");var resolve=type==null?null:type.GetMethod("Resolve",BindingFlags.Static|BindingFlags.NonPublic);
            Func<string,string[]> r=delegate(string t){var o=resolve.Invoke(null,new object[]{t});var ot=o.GetType();return new[]{(string)ot.GetField("Folder",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o),(string)ot.GetField("File",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o),ot.GetField("Unverified",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o).ToString()};};
            if(resolve==null){Check("address_resolve_unc_unverified",false,"AddressInput not present");Check("address_resolve_shell_untouched",false,"AddressInput not present");}
            else
            {
                var u=r("\"//srv/share/dir\"");Check("address_resolve_unc_unverified",u[0]==@"\\srv\share\dir"&&u[1]==""&&u[2]=="True",string.Join("|",u));
                var s1=r(" shell:Downloads ");var s2=r("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
                Check("address_resolve_shell_untouched",s1[0]=="shell:Downloads"&&s2[0]=="::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"&&s1[2]=="False"&&s2[2]=="False",s1[0]+"|"+s2[0]);
            }
            // New project: the first-folder box takes the same cleaning.
            int count=form.ProjectCount;var menu=await ProjectMenu();await MenuClick(menu,menu.Items[0]);await ProjectDialogSave("새 프로젝트","주소 정리 프로젝트",'"'+meet.Replace('\\','/')+'"');
            await Until(delegate{return form.ProjectCount==count+1&&form.ActiveHost!=null&&form.ActiveHost.CanInteract;},9000);
            Check("address_new_project_first_folder_cleaned",form.ProjectCount==count+1&&form.ActiveHost!=null&&form.ActiveHost.CanInteract&&string.IsNullOrEmpty(form.ActiveHost.LoadStatus)&&SamePath(form.ActiveHost.LocationPath,meet),form.ActiveHost==null?"no host":form.ActiveHost.LocationPath+" "+(form.ActiveHost.LoadStatus??""));
            form.Refresh();UiShot(form.Handle,form.Width,form.Height,"주소입력_새프로젝트");
        }

        static void AddrType(string text)
        {
            form.GetType().GetMethod("EditAddress",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
            var box=(TextBox)form.GetType().GetField("address",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
            box.Text=text;PostMessage(box.Handle,0x100,(IntPtr)13,IntPtr.Zero);
        }
        static string[] AddrSelected(ExplorerHost h){try{return h.SelectedPaths().Select(Path.GetFileName).ToArray();}catch(Exception){return new string[0];}}
        static async Task<ExplorerHost> AddrSelectionCases(ExplorerHost host,string top,string meet,string file,string other)
        {
            // 1. The file is already inside the folder that is open: no new completion may be needed.
            await Go(host,meet);await Task.Delay(400);
            for(int i=0;i<host.ItemCount(false);i++)if(host.FullItemName(i)=="c.txt"){host.SelectIndex(i,false);break;}
            AddrType('"'+file+'"');
            bool ok=await Until(delegate{var s=AddrSelected(host);return s.Length==1&&s[0]=="b.txt";},6000);
            Check("address_select_in_open_folder",ok,string.Join(",",AddrSelected(host))+" busy="+host.IsBusy+" load="+(host.LoadStatus??""));
            form.Refresh();UiShot(form.Handle,form.Width,form.Height,"주소입력_5_열린폴더안파일");
            // 2a. A newer typed address replaces the older selection request.
            await Go(host,top);await Task.Delay(300);
            AddrType(file);await Task.Delay(30);AddrType(Path.Combine(meet,"c.txt"));
            await Until(delegate{var s=AddrSelected(host);return s.Contains("c.txt");},6000);await Task.Delay(1800);
            Check("address_select_newer_input_cancels_older",AddrSelected(host).SequenceEqual(new[]{"c.txt"}),string.Join(",",AddrSelected(host)));
            // 2b. Leave and come back while the old request waits: it must not select anything.
            await Go(host,top);await Task.Delay(300);
            AddrType(file);await Task.Delay(30);
            typeof(ExplorerForm).GetMethod("NavigateAddress",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{other});
            typeof(ExplorerForm).GetMethod("NavigateAddress",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{meet});
            await Until(delegate{return SamePath(host.LocationPath,meet)&&host.CanInteract;},6000);await Task.Delay(1800);
            Check("address_select_leave_and_return_cancels",SamePath(host.LocationPath,meet)&&AddrSelected(host).Length==0,host.LocationPath+" sel="+string.Join(",",AddrSelected(host)));
            // 2c. F5 while the file request waits.
            await Go(host,top);await Task.Delay(300);
            AddrType(file);await Task.Delay(30);form.RefreshView();
            await Until(delegate{return SamePath(host.LocationPath,meet)&&host.CanInteract;},6000);await Task.Delay(1800);
            Check("address_select_f5_cancels",AddrSelected(host).Length==0,"sel="+string.Join(",",AddrSelected(host)));
            // 3. A file past the 5,000th row; and a file that is not listed (hidden) gets a status notice.
            string big=Path.Combine(root,"addr_big");Directory.CreateDirectory(big);
            for(int i=0;i<5200;i++)File.WriteAllText(Path.Combine(big,"f"+i.ToString("D4")+".txt"),"x");
            string hidden=Path.Combine(big,"zz_hidden.txt");File.WriteAllText(hidden,"x");File.SetAttributes(hidden,FileAttributes.Hidden);
            await Go(host,top);
            var ui=Stopwatch.StartNew();AddrType(Path.Combine(big,"f5150.txt"));
            ok=await Until(delegate{var s=AddrSelected(host);return s.Length==1&&s[0]=="f5150.txt";},20000);
            Check("address_select_beyond_5000_rows",ok,ui.ElapsedMilliseconds+"ms sel="+string.Join(",",AddrSelected(host))+" items="+host.ItemCount(false));
            form.Refresh();UiShot(form.Handle,form.Width,form.Height,"주소입력_6_5000개이후파일");
            AddrType(hidden);
            var status=(Label)form.GetType().GetField("status",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
            // 목록을 읽은 뒤 6초 가라앉기를 기다려 안내하므로(AddressInput), 읽기 시간이 길면 14초로는 모자란다. 앱 자체 한도(20초)보다 길게 기다린다.
            ok=await Until(delegate{return status.Text.Contains("찾지 못했습니다");},30000);
            Check("address_select_unlisted_file_reports",ok,status.Text);
            form.Refresh();UiShot(form.Handle,form.Width,form.Height,"주소입력_7_못찾음안내");
            // 4. A tab whose view was released: the file is still selected once the folder opens.
            var page=(TabPage)typeof(ExplorerForm).GetMethod("AddDormantTab",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{form.Pane(0),new TabSnapshot{Path=top}});
            form.Pane(0).Tabs.SelectedTab=page;await Task.Delay(100);
            bool dormant=form.ActiveHost==null||page.Tag==null;
            AddrType(file);
            ok=await Until(delegate{var h=form.ActiveHost;if(h==null)return false;var s=AddrSelected(h);return SamePath(h.LocationPath,meet)&&s.Length==1&&s[0]=="b.txt";},15000);
            Check("address_select_in_released_tab",ok,"dormant="+dormant+" host="+(form.ActiveHost==null?"none":form.ActiveHost.LocationPath+" sel="+string.Join(",",AddrSelected(form.ActiveHost))));
            return await Add(top);
        }
    }
}
