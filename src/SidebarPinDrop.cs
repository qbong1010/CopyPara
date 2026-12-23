using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Dragging a folder onto 바로가기 / 작업 위치 pins it. Nothing here performs a file operation:
    // the only effect ever returned to a drag source is Link, and the folder is only tested for existence.
    public sealed partial class ExplorerForm
    {
        const string PinFormat="ProjectExplorer.PinFolder";
        const int PinFlashMs=1600,PinLimit=64,SidebarLimit=256,SidebarNameLimit=80;
        const string PinFoldersOnly="폴더만 사이드바에 고정할 수 있습니다 · 파일은 그대로 두었습니다";
        string[] pinCandidates;
        Panel pinMarker;
        Control pinDragged;

        static string SidebarName(string path){string name=DisplayName(path);return name.Length>SidebarNameLimit?name.Substring(0,SidebarNameLimit):name;}
        static string SidebarTitle(string section){return SidebarTitles[Array.IndexOf(SidebarSections,section)];}

        // Address segments use a private format, so no file view or other app can accept the drag
        // and create a copy or a shortcut from it.
        internal DataObject CrumbDragData(string path){return new DataObject(PinFormat,sidebarDragToken+":"+path);}
        void EnableCrumbPinDrag(Control crumb,string path)
        {
            Point start=Point.Empty;
            // A cancelled drag must not swallow a later keyboard activation of the same segment.
            crumb.PreviewKeyDown+=delegate{pinDragged=null;};
            crumb.MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left){start=e.Location;pinDragged=null;}};
            crumb.MouseMove+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left&&pinDragged!=crumb&&(Math.Abs(e.X-start.X)>SystemInformation.DragSize.Width/2||Math.Abs(e.Y-start.Y)>SystemInformation.DragSize.Height/2)){pinDragged=crumb;crumb.DoDragDrop(CrumbDragData(path),DragDropEffects.Link);}};
        }

        // Network paths are accepted unchecked here (a slow share must not stall the drag) and verified after the drop.
        string[] PinCandidates(IDataObject data)
        {
            if(data==null)return null;
            string[] paths;
            if(data.GetDataPresent(PinFormat)){string value=data.GetData(PinFormat) as string,prefix=sidebarDragToken+":";if(value==null||!value.StartsWith(prefix,StringComparison.Ordinal))return null;paths=new[]{value.Substring(prefix.Length)};}
            else if(data.GetDataPresent(DataFormats.FileDrop))paths=data.GetData(DataFormats.FileDrop) as string[];
            else return null;
            if(paths==null)return null;
            try{return paths.Take(PinLimit).Where(p=>!string.IsNullOrWhiteSpace(p)&&(FolderParser.Network(p)||Directory.Exists(p))).ToArray();}
            catch(ArgumentException){return null;}
        }
        void PinEnter(DragEventArgs e)
        {
            pinCandidates=PinCandidates(e.Data);
            if(pinCandidates!=null&&pinCandidates.Length==0)ActionNotice(PinFoldersOnly);
            PinOver(e);
        }
        void PinOver(DragEventArgs e)
        {
            string section,before;Rectangle line;
            if(pinCandidates==null||pinCandidates.Length==0||(e.AllowedEffect&DragDropEffects.Link)==0||!PinSlot(new Point(e.X,e.Y),out section,out before,out line)){e.Effect=DragDropEffects.None;HidePinMarker();return;}
            e.Effect=DragDropEffects.Link;ShowPinMarker(line);
        }
        void PinDrop(DragEventArgs e)
        {
            string section,before;Rectangle line;string[] paths=PinCandidates(e.Data);HidePinMarker();pinCandidates=null;
            if(paths==null||paths.Length==0||(e.AllowedEffect&DragDropEffects.Link)==0||!PinSlot(new Point(e.X,e.Y),out section,out before,out line)){e.Effect=DragDropEffects.None;return;}
            e.Effect=DragDropEffects.Link;
            // Return to the drag source first: rendering disposes the control that is handling this drop.
            BeginInvoke((MethodInvoker)delegate{PinFolders(paths,section,before);});
        }

        // The pointer decides the section and the insertion point, so gaps between rows behave like rows.
        bool PinSlot(Point screen,out string section,out string before,out Rectangle line)
        {
            section=before=null;line=Rectangle.Empty;
            Point point=places.PointToClient(screen);if(!places.ClientRectangle.Contains(point))return false;
            SidebarEntry entry;Control anchor=null;
            foreach(Control row in places.Controls)
            {
                if(!row.Visible)continue;
                string owner=sidebarEntryButtons.TryGetValue(row,out entry)?entry.Section:sidebarHeaders.FirstOrDefault(x=>x.Value==row).Key;
                if(anchor!=null&&row.Top>point.Y)break;
                anchor=row;section=owner;
            }
            if(section!="quick"&&section!="work")return false;
            string target=section;var rows=places.Controls.Cast<Control>().Where(c=>c.Visible&&sidebarEntryButtons.TryGetValue(c,out entry)&&entry.Section==target).ToArray();
            Control header=sidebarHeaders[section];
            var next=header.Visible&&point.Y<header.Bottom?null:rows.FirstOrDefault(c=>point.Y<c.Top+c.Height/2);
            if(next!=null)before=sidebarEntryButtons[next].Id;
            Control edge=next??rows.LastOrDefault()??header;
            int height=Math.Max(2,U(Tokens.Space2));
            line=new Rectangle(places.Left+edge.Left,places.Top+Math.Max(0,Math.Min(places.Height-height,next!=null?edge.Top-height:edge.Bottom)),edge.Width,height);
            return true;
        }
        void ShowPinMarker(Rectangle line)
        {
            if(pinMarker==null){pinMarker=new Panel{AccessibleName="바로가기를 놓을 위치"};EnableSidebarDrop(pinMarker,null,null);places.Parent.Controls.Add(pinMarker);}
            pinMarker.BackColor=Palette.Accent;pinMarker.Bounds=line;pinMarker.Visible=true;pinMarker.BringToFront();
        }
        void HidePinMarker(){if(pinMarker!=null)pinMarker.Visible=false;}

        SidebarEntry FindSidebarFolder(string path)
        {
            string wanted=QuickDropWindow.NormalizePath(path);
            return sidebarState.Items.FirstOrDefault(item=>
            {
                try{return string.Equals(QuickDropWindow.NormalizePath(string.IsNullOrEmpty(item.Key)?item.Path:QuickFolders.Resolve(item.Key)),wanted,StringComparison.OrdinalIgnoreCase);}
                catch(Exception ex){if(!(ex is IOException||ex is ArgumentException||ex is NotSupportedException||ex is UnauthorizedAccessException||ex is System.Runtime.InteropServices.COMException))throw;return false;}
            });
        }
        async void PinFolders(string[] paths,string section,string before)
        {
            string[] folders=await Task.Run(()=>paths.Where(Directory.Exists).ToArray());
            if(IsDisposed||Disposing||formResourcesDisposed)return;
            if(folders.Length==0){ActionNotice(PinFoldersOnly);return;}
            int index=sidebarState.Items.FindIndex(x=>x.Id==before&&x.Section==section);
            if(index<0)index=sidebarState.Items.FindLastIndex(x=>x.Section==section)+1;
            var added=new List<SidebarEntry>();SidebarEntry existing=null;bool full=false;
            foreach(string path in folders)
            {
                var same=FindSidebarFolder(path);if(same!=null){existing=existing??same;continue;}
                if(sidebarState.Items.Count>=SidebarLimit){full=true;break;}
                var item=new SidebarEntry{Section=section,Path=path,Name=SidebarName(path)};sidebarState.Items.Insert(index++,item);added.Add(item);
            }
            var shown=added.Count>0?added[0]:existing;
            if(shown==null){if(full)ActionNotice("사이드바 항목이 가득 찼습니다 · 사용하지 않는 바로가기를 제거해 주세요");return;}
            bool expanded=sidebarState.Collapsed.Remove(shown.Section);
            if((added.Count>0||expanded)&&!SaveSidebar())
            {
                foreach(var item in added)sidebarState.Items.Remove(item);if(expanded)sidebarState.Collapsed.Add(shown.Section);RenderSidebar();return;
            }
            RenderSidebar();
            var button=sidebarEntryButtons.FirstOrDefault(x=>x.Value==shown).Key as ChromeButton;
            if(button!=null){places.ScrollControlIntoView(button);if(sidebarScroll!=null)sidebarScroll.Update();if(added.Count==0)Flash(button);}
            ActionNotice(added.Count==0?"이미 '"+SidebarTitle(shown.Section)+"'에 있습니다 · "+shown.Name:"'"+SidebarTitle(section)+"'에 고정했습니다 · "+(added.Count==1?shown.Name:added.Count+"개 폴더")+" · 폴더는 그대로입니다");
        }
        void Flash(ChromeButton button)
        {
            button.Flash=true;button.Invalidate();
            var wait=new Timer{Interval=PinFlashMs};wait.Tick+=delegate{wait.Dispose();if(!button.IsDisposed){button.Flash=false;button.Invalidate();}};wait.Start();
        }
    }
}
