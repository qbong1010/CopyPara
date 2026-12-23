using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using ComData=System.Runtime.InteropServices.ComTypes.IDataObject;

namespace ProjectExplorer
{
    internal static partial class Probe
    {
        const BindingFlags PinPrivate=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static T PinField<T>(string name){return (T)typeof(ExplorerForm).GetField(name,PinPrivate).GetValue(form);}

        // The OLE drop target WinForms really registered on the control, called through its COM vtable:
        // the same entry point Explorer and the Shell file view reach. No cursor movement or input injection.
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int PinOleData(IntPtr self,IntPtr data,uint keys,long point,ref uint effect);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int PinOleOver(IntPtr self,uint keys,long point,ref uint effect);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int PinOleLeave(IntPtr self);
        static T PinSlotOf<T>(IntPtr target,int index)where T:class
        {return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(target),index*IntPtr.Size),typeof(T)) as T;}
        static long PinPoint(Control control,Point local){Point p=control.PointToScreen(local);return ((long)p.Y<<32)|(uint)p.X;}
        static uint PinCall(Control control,Point local,object data,uint allowed,bool release)
        {
            IntPtr target=GetProp(control.Handle,"OleDropTargetInterface");if(target==IntPtr.Zero)return 0;
            long point=PinPoint(control,local);uint effect=allowed;IntPtr pointer=Marshal.GetComInterfaceForObject(data,typeof(ComData));
            try
            {
                if(release){Native.Check(PinSlotOf<PinOleData>(target,6)(target,pointer,0,point,ref effect));return effect;}
                Native.Check(PinSlotOf<PinOleData>(target,3)(target,pointer,1,point,ref effect));uint over=allowed;Native.Check(PinSlotOf<PinOleOver>(target,4)(target,1,point,ref over));return over;
            }
            finally{Marshal.Release(pointer);}
        }
        static uint PinHover(Control control,Point local,object data,uint allowed){return PinCall(control,local,data,allowed,false);}
        static async Task<uint> PinRelease(Control control,Point local,object data,uint allowed){uint effect=PinCall(control,local,data,allowed,true);await Task.Delay(350);return effect;}
        static async Task PinLeave(Control control){IntPtr target=GetProp(control.Handle,"OleDropTargetInterface");if(target!=IntPtr.Zero)PinSlotOf<PinOleLeave>(target,5)(target);await Task.Delay(60);}

        // The data object the Shell file view itself would put on a drag of the selected item.
        static object PinSelection(ExplorerHost host,string path)
        {
            for(int i=0;i<host.ItemCount(false);i++)
            {
                host.SelectIndex(i,false);if(!host.SelectedPaths().Any(p=>SamePath(p,path)))continue;
                object view=null,data;try{view=host.View(typeof(IShellView).GUID);Guid iid=typeof(ComData).GUID;Native.Check(((IShellView)view).GetItemObject(1,ref iid,out data));return data;}finally{Native.Release(view);}
            }
            throw new InvalidOperationException("Fixture item not listed: "+path);
        }
        static string PinTree(string folder)
        {
            return string.Join("\n",Directory.GetFileSystemEntries(folder,"*",SearchOption.AllDirectories).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase)
                .Select(p=>p.Substring(folder.Length)+(File.Exists(p)?"|"+new FileInfo(p).Length+"|"+File.GetLastWriteTimeUtc(p).Ticks:"|dir")).ToArray());
        }
        static SidebarEntry[] PinEntries(string section){return form.SidebarState.Items.Where(x=>x.Section==section).ToArray();}
        static Control PinButton(SidebarEntry entry){var map=PinField<IDictionary>("sidebarEntryButtons");return map.Keys.Cast<Control>().First(k=>ReferenceEquals(map[k],entry));}
        static Control PinHeader(string section){return (Control)PinField<IDictionary>("sidebarHeaders")[section];}
        static Control PinFold(string section){return PinHeader(section).Controls.OfType<ChromeButton>().First(b=>b.Dock==DockStyle.Fill);}
        static int PinCount(){return form.SidebarState.Items.Count;}

        static async Task SidebarPinSmoke()
        {
            form.Location=new Point(30,30);form.ClientSize=new Size(1180,754);
            string demo=Path.Combine(root,"핀_합성데모");
            string review=Path.Combine(demo,"01_검토 자료"),drawing=Path.Combine(demo,"02_설계 도면"),reference=Path.Combine(demo,"03_참고 자료"),archive=Path.Combine(demo,"90_지난 자료 보관");
            string longName=Path.Combine(demo,"99_"+new string('긴',90)),file=Path.Combine(demo,"검토 체크리스트.txt");
            foreach(string path in new[]{review,drawing,reference,archive,longName})Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(review,"검토 의견.txt"),"Disposable pin fixture.");File.WriteAllText(file,"Disposable pin fixture file.");
            string tree=PinTree(demo);
            form.CloseAllTabs();ExplorerHost host=await Add(demo);await Until(()=>host.CanInteract&&host.ItemCount(false)==6,6000);
            var baseline=form.SidebarState.Items.ToList();var collapsed=form.SidebarState.Collapsed.ToList();
            const uint Any=7,CopyMove=3,Link=4,Move=2;
            foreach(string theme in new[]{"dark","light"})
            {
                form.SetAppTheme(theme);
                form.SidebarState.Items.Clear();form.SidebarState.Items.AddRange(baseline);form.SidebarState.Collapsed.Clear();
                form.AddSidebarFolder("work",archive,null);await Task.Delay(300);form.UpdateState();
                var kept=PinEntries("work").Last();int count=PinCount();
                object folder=PinSelection(host,review);
                CaptureWindow("핀_"+theme+"_0_기본");
                Control over=PinButton(kept);var top=new Point(over.Width/2,4);
                uint hover=PinHover(over,top,folder,Any);await Task.Delay(120);
                var marker=Descendants(form).FirstOrDefault(c=>c.AccessibleName=="바로가기를 놓을 위치");bool marked=marker!=null&&marker.Visible;
                CaptureWindow("핀_"+theme+"_1_끄는중");
                Check("pin_hover_link_only_"+theme,hover==Link&&marked,new{effect=hover,marker=marked});
                uint dropped=await PinRelease(over,top,folder,Any);var work=PinEntries("work");
                int at=Array.FindIndex(work,x=>SamePath(x.Path,review));
                Check("pin_shell_folder_added_"+theme,dropped==Link&&PinCount()==count+1&&at>=0&&at+1<work.Length&&work[at+1]==kept&&(marker==null||!marker.Visible),new{effect=dropped,count=PinCount(),index=at,names=work.Select(x=>x.Name).ToArray()});
                Check("pin_source_untouched_"+theme,PinTree(demo)==tree,"Source folders and files unchanged; no copy, move or shortcut anywhere in the fixture.");
                form.UpdateState();CaptureWindow("핀_"+theme+"_2_놓은후");

                count=PinCount();Control again=PinFold("quick");
                PinHover(again,new Point(20,10),folder,Any);dropped=await PinRelease(again,new Point(20,10),folder,Any);
                var existing=PinEntries("work").FirstOrDefault(x=>SamePath(x.Path,review));
                var flashField=typeof(ChromeButton).GetField("Flash",PinPrivate);
                bool flashed=existing!=null&&flashField!=null&&(bool)flashField.GetValue(PinButton(existing));
                form.UpdateState();CaptureWindow("핀_"+theme+"_3_중복_강조");
                Check("pin_duplicate_highlights_existing_"+theme,dropped==Link&&PinCount()==count&&flashed,new{effect=dropped,count=PinCount(),flashed=flashed});
                Native.Release(folder);

                count=PinCount();object plain=PinSelection(host,file);Control work0=PinFold("work");
                uint fileEffect=PinHover(work0,new Point(20,10),plain,Any);await PinRelease(work0,new Point(20,10),plain,Any);await PinLeave(work0);
                Check("pin_file_ignored_"+theme,fileEffect==0&&PinCount()==count&&PinTree(demo)==tree,new{effect=fileEffect});
                Native.Release(plain);
            }
            // Behaviour checks that do not depend on the theme.
            int total=PinCount();var external=new DataObject(DataFormats.FileDrop,new[]{drawing});
            Control quick=PinFold("quick"),drives=PinFold("drives"),workHeader=PinFold("work");var here=new Point(20,10);
            uint noLink=PinHover(quick,here,external,CopyMove);await PinRelease(quick,here,external,CopyMove);await PinLeave(quick);
            Check("pin_source_without_link_refused",noLink==0&&PinCount()==total,new{effect=noLink});
            uint onDrives=PinHover(drives,here,external,Any);await PinRelease(drives,here,external,Any);await PinLeave(drives);
            Check("pin_drives_section_refused",onDrives==0&&PinCount()==total,new{effect=onDrives});
            PinHover(quick,here,external,Any);uint toQuick=await PinRelease(quick,here,external,Any);
            Check("pin_external_filedrop_quick_end",toQuick==Link&&PinCount()==total+1&&SamePath(PinEntries("quick").Last().Path,drawing),new{effect=toQuick});

            form.ToggleSidebarSection("work");await Task.Delay(100);total=PinCount();
            var mixed=new DataObject(DataFormats.FileDrop,new[]{file,reference});workHeader=PinFold("work");
            PinHover(workHeader,here,mixed,Any);await PinRelease(workHeader,here,mixed,Any);
            Check("pin_mixed_selection_folders_only_expands_section",PinCount()==total+1&&SamePath(PinEntries("work").Last().Path,reference)&&!form.SidebarState.Collapsed.Contains("work"),PinEntries("work").Select(x=>x.Name).ToArray());

            var crumbData=typeof(ExplorerForm).GetMethod("CrumbDragData",PinPrivate);total=PinCount();
            if(crumbData==null)Check("pin_address_segment",false,"Address segments cannot be dragged.");
            else
            {
                var segment=(DataObject)crumbData.Invoke(form,new object[]{demo});workHeader=PinFold("work");
                uint crumbEffect=PinHover(workHeader,here,segment,Link);await PinRelease(workHeader,here,segment,Link);
                Check("pin_address_segment",crumbEffect==Link&&!segment.GetDataPresent(DataFormats.FileDrop)&&PinCount()==total+1&&SamePath(PinEntries("work").Last().Path,demo),new{effect=crumbEffect});
            }

            total=PinCount();var deep=new DataObject(DataFormats.FileDrop,new[]{longName});workHeader=PinFold("work");
            PinHover(workHeader,here,deep,Any);await PinRelease(workHeader,here,deep,Any);
            Check("pin_long_name_stays_loadable",PinCount()==total+1&&PinEntries("work").Last().Name.Length<=80,PinEntries("work").Last().Name.Length);

            var moved=PinEntries("work").Last();var first=PinEntries("work").First();
            var reorder=new DataObject("ProjectExplorer.Sidebar",PinField<string>("sidebarDragToken")+":"+moved.Id);Control onto=PinButton(first);
            uint reorderEffect=PinHover(onto,here,reorder,Move);await PinRelease(onto,here,reorder,Move);
            Check("pin_sidebar_reorder_unchanged",reorderEffect==Move&&PinEntries("work").First()==moved,new{effect=reorderEffect});

            Check("pin_persisted",File.ReadAllText(ExplorerForm.SidebarPath).Contains("90_"),ExplorerForm.SidebarPath);
            Check("pin_no_file_operations_after_all_drops",PinTree(demo)==tree&&Directory.Exists(review)&&Directory.Exists(drawing)&&host.ItemCount(false)==6,new{items=host.ItemCount(false)});
            Pending("pin_pointer_acceptance","The registered OLE drop targets received real Shell and CF_HDROP data objects; a physical mouse drag from the file list, the address bar or Windows Explorer is not injected because cursor movement is prohibited.");
            form.SidebarState.Items.Clear();form.SidebarState.Items.AddRange(baseline);form.SidebarState.Collapsed.Clear();form.SidebarState.Collapsed.AddRange(collapsed);
            form.SetAppTheme("dark");
        }
    }
}
