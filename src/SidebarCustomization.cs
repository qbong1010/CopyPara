using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    public sealed class SidebarEntry
    {
        public string Id=Guid.NewGuid().ToString("N"),Name="",Path="",Key="",Glyph="folder",Section="work";
    }
    public sealed class SidebarSettings
    {
        public int Version=1;
        public List<SidebarEntry> Items=new List<SidebarEntry>();
        public List<string> Collapsed=new List<string>();
    }
    public sealed partial class ExplorerForm
    {
        SidebarSettings sidebarState;
        bool sidebarWritable=true;
        readonly string sidebarDragToken=Guid.NewGuid().ToString("N");
        readonly Dictionary<string,Control> sidebarHeaders=new Dictionary<string,Control>();
        readonly Dictionary<Control,SidebarEntry> sidebarEntryButtons=new Dictionary<Control,SidebarEntry>();
        static readonly string[] SidebarSections={"quick","work","drives"};
        static readonly string[] SidebarTitles={"바로가기","작업 위치","이 PC · 드라이브"};
        internal static string SidebarPath {get{return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(SettingsPath),"sidebar.json");}}
        internal SidebarSettings SidebarState {get{return sidebarState;}}
        void InitializeSidebarPlaces(string initial)
        {
            sidebarState=SidebarDefaults(initial);
            try
            {
                if(File.Exists(SidebarPath))
                {
                    var saved=new JavaScriptSerializer().Deserialize<SidebarSettings>(File.ReadAllText(SidebarPath));
                    if(saved==null||saved.Version!=1||saved.Items==null||saved.Collapsed==null||saved.Items.Count>256||saved.Items.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Id)||string.IsNullOrWhiteSpace(x.Name)||!SidebarSections.Contains(x.Section)||x.Name.Length>80||!new[]{"","desktop","documents","downloads","kakao"}.Contains(x.Key??"")||string.IsNullOrWhiteSpace(x.Path)&&string.IsNullOrWhiteSpace(x.Key))||saved.Items.Select(x=>x.Id).Distinct().Count()!=saved.Items.Count)throw new InvalidDataException("바로가기 설정 형식을 확인하세요.");
                    sidebarState=saved;
                }
            }
            catch(Exception ex){sidebarWritable=false;notice="바로가기 설정 원본을 보존했습니다 · "+ex.Message;}
            RenderSidebar();EnableSidebarDrop(places,null,null);
        }
        static SidebarSettings SidebarDefaults(string initial)
        {
            var state=new SidebarSettings();string[] keys={"desktop","documents","downloads","kakao"};string[] names={"바탕 화면","문서","다운로드","카카오톡 받은 파일"};string[] glyphs={"desktop_windows","description","download","chat"};
            for(int i=0;i<keys.Length;i++)state.Items.Add(new SidebarEntry{Id="quick:"+keys[i],Key=keys[i],Name=names[i],Glyph=glyphs[i],Section="quick"});
            state.Items.Add(new SidebarEntry{Id="initial",Name=string.IsNullOrEmpty(initial)?"임시 데모 열기":IsDemo(initial)?"임시 데모 프로젝트":ShortName(initial),Path=string.IsNullOrEmpty(initial)?"demo:":initial,Section="work"});
            foreach(string drive in Directory.GetLogicalDrives()){uint kind=Native.GetDriveType(drive);if(kind>=2&&kind<=5)state.Items.Add(new SidebarEntry{Id="drive:"+drive,Name=drive.TrimEnd('\\')+(kind==4?"  네트워크":kind==2?"  이동식":kind==5?"  광학":"  로컬 디스크"),Path=drive,Glyph=kind==4?"lan":"storage",Section="drives"});}
            return state;
        }
        bool SaveSidebar()
        {
            if(!sidebarWritable){ActionNotice("손상되었거나 지원하지 않는 sidebar.json을 보존 중입니다. 파일을 별도로 복구한 뒤 다시 실행하세요.");return false;}
            string temp=SidebarPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SidebarPath));File.WriteAllText(temp,new JavaScriptSerializer().Serialize(sidebarState),new System.Text.UTF8Encoding(false));if(File.Exists(SidebarPath))File.Replace(temp,SidebarPath,SidebarPath+".bak");else File.Move(temp,SidebarPath);return true;}
            catch(Exception ex){ActionNotice("바로가기 저장 실패 · "+ex.Message);return false;}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        void RenderSidebar(string focusId=null)
        {
            places.SuspendLayout();try{
                foreach(Control c in places.Controls.Cast<Control>().ToArray()){tips.SetToolTip(c,null);c.Dispose();}places.Controls.Clear();locationButtons.Clear();sidebarHeaders.Clear();sidebarEntryButtons.Clear();
                for(int i=0;i<SidebarSections.Length;i++)
                {
                    string section=SidebarSections[i];bool collapsed=sidebarState.Collapsed.Contains(section);
                    var header=new Panel{Width=Tokens.PlaceWidth,Height=Tokens.SectionHeight,Margin=Tokens.SectionMargin,AccessibleName=SidebarTitles[i]+" 섹션"};
                    var fold=new ChromeButton(SidebarTitles[i],collapsed?"chevron_right":"expand_more"){Dock=DockStyle.Fill,SectionTitle=true,AccessibleName=SidebarTitles[i]+(collapsed?" 펼치기":" 접기")};fold.Click+=delegate{ToggleSidebarSection(section);};
                    var add=new ChromeButton("+",null){Dock=DockStyle.Right,Width=Tokens.SectionAddWidth,AccessibleName=SidebarTitles[i]+" 추가",RevealOnHover=true,ForeColor=Palette.Muted};add.Click+=delegate{ShowSidebarAdd(section,add);};
                    // "+" appears only while the pointer is over the section header (or the button has keyboard focus).
                    foreach(Control hot in new Control[]{header,fold,add}){hot.MouseEnter+=delegate{if(!add.Revealed){add.Revealed=true;add.Invalidate();}};hot.MouseLeave+=delegate{if(add.Revealed&&!header.RectangleToScreen(header.ClientRectangle).Contains(Cursor.Position)){add.Revealed=false;add.Invalidate();}};}
                    header.Controls.Add(fold);header.Controls.Add(add);EnableSidebarDrop(add,null,null);places.Controls.Add(header);sidebarHeaders.Add(section,header);EnableSidebarDrop(header,section,null);EnableSidebarDrop(fold,section,null);
                    foreach(var entry in sidebarState.Items.Where(x=>x.Section==section))
                    {
                        var item=entry;bool suppressClick=false;var b=MakeButton(item.Name,item.Glyph,delegate{if(!sidebarDragging&&!suppressClick)OpenSidebarEntry(item);});b.Dock=DockStyle.None;b.Width=Tokens.PlaceWidth;b.Height=Tokens.PlaceHeight;b.SidebarItem=true;b.BackColor=Palette.Background;b.Tag=string.IsNullOrEmpty(item.Key)?item.Path:"quick:"+item.Key;b.AccessibleName=item.Name+(string.IsNullOrEmpty(item.Key)?" · 바로가기":" Quick Drop");b.AccessibleDescription="Enter 열기 · F2 이름 수정 · Delete 제거 · Alt+↑/↓ 순서 변경 · 우클릭 관리";b.Visible=!collapsed;
                        tips.SetToolTip(b,item.Name+"\r\n"+(string.IsNullOrEmpty(item.Key)?item.Path:"Windows 알려진 폴더 / 지정 경로")+"\r\n"+b.AccessibleDescription);locationButtons.Add(b);places.Controls.Add(b);sidebarEntryButtons.Add(b,item);
                        b.MouseUp+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Right)ShowSidebarItemMenu(item,b,e.Location);};
                        b.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.F2){RenameSidebar(item);e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Delete){RemoveSidebar(item);e.SuppressKeyPress=true;}else if(e.Alt&&(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)){MoveSidebarRelative(item,e.KeyCode==Keys.Up?-1:1);e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Apps||e.Shift&&e.KeyCode==Keys.F10){ShowSidebarItemMenu(item,b,new Point(10,b.Height));e.SuppressKeyPress=true;}};
                        Point start=Point.Empty;b.MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left){start=e.Location;suppressClick=false;}};
                        b.MouseMove+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left&&!sidebarDragging&&(Math.Abs(e.X-start.X)>SystemInformation.DragSize.Width/2||Math.Abs(e.Y-start.Y)>SystemInformation.DragSize.Height/2)){suppressClick=true;sidebarDragging=true;try{b.DoDragDrop(new DataObject("ProjectExplorer.Sidebar",sidebarDragToken+":"+item.Id),DragDropEffects.Move);}finally{sidebarDragging=false;BeginInvoke((MethodInvoker)delegate{if(!IsDisposed)RenderSidebar(item.Id);});}}};
                        EnableSidebarDrop(b,section,item.Id);if(item.Id==focusId)BeginInvoke((MethodInvoker)delegate{if(!b.IsDisposed)b.Focus();});
                    }
                }
            }finally{places.ResumeLayout();}ApplySidebar();ApplyDriveUsage();if(sidebarScroll!=null)sidebarScroll.Update();
        }
        bool sidebarDragging;
        bool SidebarShortcut(Control target,Keys keys){SidebarEntry item;if(target==null||!sidebarEntryButtons.TryGetValue(target,out item))return false;if(keys==(Keys.Alt|Keys.Up)||keys==(Keys.Alt|Keys.Down)){MoveSidebarRelative(item,keys==(Keys.Alt|Keys.Up)?-1:1);return true;}if(keys==Keys.F2){RenameSidebar(item);return true;}if(keys==Keys.Delete){RemoveSidebar(item);return true;}if(keys==Keys.Apps||keys==(Keys.Shift|Keys.F10)){ShowSidebarItemMenu(item,target,new Point(10,target.Height));return true;}return false;}
        void EnableSidebarDrop(Control control,string section,string before)
        {
            // Our own reorder drag moves a sidebar entry; anything else can only pin a folder (SidebarPinDrop.cs).
            control.AllowDrop=true;
            control.DragEnter+=delegate(object s,DragEventArgs e){if(SidebarDropId(e.Data)==null)PinEnter(e);else e.Effect=section==null?DragDropEffects.None:DragDropEffects.Move;};
            control.DragOver+=delegate(object s,DragEventArgs e){if(SidebarDropId(e.Data)==null)PinOver(e);else e.Effect=section==null?DragDropEffects.None:DragDropEffects.Move;};
            control.DragLeave+=delegate{HidePinMarker();};
            control.DragDrop+=delegate(object s,DragEventArgs e){string id=SidebarDropId(e.Data);if(id==null){PinDrop(e);return;}if(section!=null){MoveSidebar(id,section,before);e.Effect=DragDropEffects.Move;}};
        }
        string SidebarDropId(IDataObject data){if(data==null||!data.GetDataPresent("ProjectExplorer.Sidebar"))return null;string value=data.GetData("ProjectExplorer.Sidebar") as string;string prefix=sidebarDragToken+":";return value!=null&&value.StartsWith(prefix,StringComparison.Ordinal)&&sidebarState.Items.Any(x=>x.Id==value.Substring(prefix.Length))?value.Substring(prefix.Length):null;}
        internal bool MoveSidebar(string id,string section,string before)
        {
            var item=sidebarState.Items.FirstOrDefault(x=>x.Id==id);var target=sidebarState.Items.FirstOrDefault(x=>x.Id==before);
            if(item==null||!SidebarSections.Contains(section)||before==id||before!=null&&(target==null||target.Section!=section))return false;
            var old=sidebarState.Items.ToList();string oldSection=item.Section;sidebarState.Items.Remove(item);item.Section=section;
            int index=target==null?sidebarState.Items.FindLastIndex(x=>x.Section==section)+1:sidebarState.Items.IndexOf(target);sidebarState.Items.Insert(Math.Max(0,index),item);
            if(!SaveSidebar()){item.Section=oldSection;sidebarState.Items=old;return false;}if(!sidebarDragging)RenderSidebar(id);return true;
        }
        void MoveSidebarRelative(SidebarEntry item,int offset){var group=sidebarState.Items.Where(x=>x.Section==item.Section).ToArray();int from=Array.IndexOf(group,item),to=from+offset;if(to<0||to>=group.Length)return;string before=offset<0?group[to].Id:to+1<group.Length?group[to+1].Id:null;MoveSidebar(item.Id,item.Section,before);}
        internal void ToggleSidebarSection(string section){if(!SidebarSections.Contains(section))return;bool old=sidebarState.Collapsed.Contains(section);if(old)sidebarState.Collapsed.Remove(section);else sidebarState.Collapsed.Add(section);if(!SaveSidebar()){if(old)sidebarState.Collapsed.Add(section);else sidebarState.Collapsed.Remove(section);}RenderSidebar();}
        void OpenSidebarEntry(SidebarEntry item){if(!string.IsNullOrEmpty(item.Key))OpenQuickDrop(item.Key);else OpenPlace(item.Path);}
        void ShowSidebarAdd(string section,Control anchor)
        {
            var menu=new ContextMenuStrip{Renderer=new DarkMenuRenderer()};menu.Items.Add("폴더 추가…",null,delegate{BeginInvoke((MethodInvoker)delegate{ChooseSidebarFolder(section,null);});});menu.Items.Add("현재 위치 추가",null,delegate{BeginInvoke((MethodInvoker)delegate{AddSidebarFolder(section,CurrentPath(),null);});});
            if(section=="quick")menu.Items.Add("기본 바로가기 복원",null,delegate{BeginInvoke((MethodInvoker)delegate{var added=new List<SidebarEntry>();foreach(var item in SidebarDefaults(null).Items.Where(x=>x.Section=="quick"))if(!sidebarState.Items.Any(x=>x.Id==item.Id)){sidebarState.Items.Add(item);added.Add(item);}if(!SaveSidebar())foreach(var item in added)sidebarState.Items.Remove(item);RenderSidebar();});});
            CloseSidebarMenu(menu);menu.Show(anchor,new Point(0,anchor.Height));
        }
        void ShowSidebarItemMenu(SidebarEntry item,Control anchor,Point point)
        {
            var menu=new ContextMenuStrip{Renderer=new DarkMenuRenderer()};
            menu.Items.Add("활성 패널에서 열기",null,delegate{BeginInvoke((MethodInvoker)delegate{NavigateSidebarEntry(item);});});
            menu.Items.Add("Quick Drop으로 열기",null,delegate{BeginInvoke((MethodInvoker)delegate{if(!string.IsNullOrEmpty(item.Key))OpenQuickDrop(item.Key);else OpenCustomQuickDrop(item,anchor);});});
            menu.Items.Add("이름 수정… (F2)",null,delegate{BeginInvoke((MethodInvoker)delegate{RenameSidebar(item);});});menu.Items.Add("경로 지정 / 수정…",null,delegate{BeginInvoke((MethodInvoker)delegate{ChooseSidebarFolder(item.Section,item);});});
            menu.Items.Add("위로 이동 (Alt+↑)",null,delegate{BeginInvoke((MethodInvoker)delegate{MoveSidebarRelative(item,-1);});});menu.Items.Add("아래로 이동 (Alt+↓)",null,delegate{BeginInvoke((MethodInvoker)delegate{MoveSidebarRelative(item,1);});});menu.Items.Add("바로가기 제거 (파일 유지)",null,delegate{BeginInvoke((MethodInvoker)delegate{RemoveSidebar(item);});});CloseSidebarMenu(menu);menu.Show(anchor,point);
        }
        void CloseSidebarMenu(ContextMenuStrip menu){menu.Closed+=delegate{if(IsHandleCreated&&!IsDisposed)BeginInvoke((MethodInvoker)delegate{menu.Dispose();});else menu.Dispose();};}
        internal async void NavigateSidebarEntry(SidebarEntry item)
        {
            try{string path=await System.Threading.Tasks.Task.Run(()=>string.IsNullOrEmpty(item.Key)?item.Path:QuickFolders.Resolve(item.Key));NavigateAddress(path);}catch(Exception ex){ActionNotice("바로가기 경로 오류 · 우클릭 → 경로 지정 / 수정: "+ex.Message);}
        }
        void OpenCustomQuickDrop(SidebarEntry item,Control anchor){if(quickDrop==null||quickDrop.IsDisposed)quickDrop=new QuickDropWindow(this);quickKey=item.Id;quickDrop.Open("custom:"+item.Id,item.Name,anchor,item.Path);}
        internal void UpdateCustomSidebarPath(string id,string path){var item=sidebarState.Items.FirstOrDefault(x=>x.Id==id);if(item==null)return;string old=item.Path;item.Path=path;if(!SaveSidebar())item.Path=old;RenderSidebar(id);}
        void RenameSidebar(SidebarEntry item){string name=PromptSidebarText("바로가기 이름 수정",item.Name);if(string.IsNullOrWhiteSpace(name))return;string old=item.Name;item.Name=name.Trim();if(!SaveSidebar())item.Name=old;RenderSidebar(item.Id);}
        void RemoveSidebar(SidebarEntry item){int index=sidebarState.Items.IndexOf(item);sidebarState.Items.Remove(item);if(!SaveSidebar())sidebarState.Items.Insert(index,item);RenderSidebar();}
        void ChooseSidebarFolder(string section,SidebarEntry item){using(var chooser=new FolderBrowserDialog{Description="바로가기의 실제 폴더를 선택하세요.",ShowNewFolderButton=false})if(chooser.ShowDialog(this)==DialogResult.OK){if(item==null)AddSidebarFolder(section,chooser.SelectedPath,null);else if(!string.IsNullOrEmpty(item.Key)){try{ActionStore.Patch(s=>s.QuickFolders[item.Key]=chooser.SelectedPath);ActionNotice(item.Name+" 경로를 수정했습니다.");}catch(Exception ex){ActionNotice("경로 저장 실패 · "+ex.Message);}}else{string old=item.Path;item.Path=chooser.SelectedPath;if(!SaveSidebar())item.Path=old;RenderSidebar(item.Id);}}}
        internal void AddSidebarFolder(string section,string path,string name){if(!SidebarSections.Contains(section)||string.IsNullOrWhiteSpace(path))return;var item=new SidebarEntry{Section=section,Path=path,Name=string.IsNullOrWhiteSpace(name)?SidebarName(path):name};sidebarState.Items.Add(item);if(!SaveSidebar())sidebarState.Items.Remove(item);else RenderSidebar(item.Id);}
        internal string PromptSidebarText(string title,string value)
        {
            using(var dialog=new DarkToolWindow{Text=title,ClientSize=new Size(520,144),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false})
            {
                var input=new TextBox{Text=value,Dock=DockStyle.Top,MaxLength=title.Contains("이름")?80:32767,AccessibleName=title,BackColor=Palette.Address,ForeColor=Palette.Text,BorderStyle=BorderStyle.FixedSingle};
                var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=38,FlowDirection=FlowDirection.RightToLeft};var ok=new ChromeButton("저장",null){DialogResult=DialogResult.OK,Width=80};var cancel=new ChromeButton("취소",null){DialogResult=DialogResult.Cancel,Width=80};buttons.Controls.Add(ok);buttons.Controls.Add(cancel);dialog.Content.Padding=new Padding(14);dialog.Content.Controls.Add(input);dialog.Content.Controls.Add(buttons);dialog.AcceptButton=ok;dialog.CancelButton=cancel;dialog.Shown+=delegate{input.Focus();input.SelectAll();};return dialog.ShowDialog(this)==DialogResult.OK?input.Text:null;
            }
        }
    }
}
