using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal static partial class Probe
    {
        static async Task ProjectTabsSmoke()
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,700);
            string demo=Program.CreateDemo();await Add(demo);
            await ProjectTabLabels(demo);
        }
        // Mean cost of one full tab strip paint plus one hover hit test, for before/after comparison.
        static void ProjectTabCost(ProjectIndex index,string kind)
        {
            using(var bitmap=new Bitmap(index.Width,index.Height))
            {
                index.DrawToBitmap(bitmap,index.ClientRectangle);var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<400;i++){index.DrawToBitmap(bitmap,index.ClientRectangle);Native.SendMessage(index.Handle,0x200,IntPtr.Zero,new IntPtr((20<<16)|(i%2==0?20:index.Width-80)));}
                result.Performance.Add(new Dictionary<string,object>{{"kind",kind},{"meanMs",watch.Elapsed.TotalMilliseconds/400},{"samples",400},{"tabs",form.ProjectCount},{"strip",index.Width}});
            }
        }
        // Project tabs whose names differ only in the last character must stay distinguishable, clickable and inside the strip.
        static async Task ProjectTabLabels(string folder)
        {
            const string stem="한강유역 하천정비 기본 및 실시설계 검토 ";
            var suffix=new[]{"A","B","C"};var ids=new string[3];
            form.RenameProject(stem+suffix[0],Color.SeaGreen.ToArgb());ids[0]=form.CurrentProjectId;
            ids[1]=form.CreateProject(stem+suffix[1],folder,Color.SteelBlue.ToArgb());await ReadyPane(0);
            ids[2]=form.CreateProject(stem+suffix[2],folder,Color.MediumPurple.ToArgb());await ReadyPane(0);
            var index=Descendants(form).OfType<ProjectIndex>().First();
            Func<int,Rectangle> tab=i=>index.RectangleToClient(index.AccessibilityObject.GetChild(i).Bounds);
            var tip=(ToolTip)typeof(ProjectIndex).GetField("tip",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(index);
            foreach(int width in new[]{900,1280,1600})
            {
                form.Size=new Size(width,700);
                foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);await Task.Delay(300);CaptureWindow("프로젝트탭_"+theme+"_"+width);}
                var labels=Enumerable.Range(0,3).Select(index.Label).ToArray();var rects=Enumerable.Range(0,3).Select(tab).ToArray();
                Check("project_tab_end_kept_"+width,Enumerable.Range(0,3).All(i=>labels[i].EndsWith(suffix[i])&&labels[i].StartsWith((i+1)+"  ")),new{labels=labels,form=form.Width,strip=index.Width,tabs=rects.Select(r=>r.Width).ToArray()});
                Check("project_tab_inside_strip_"+width,rects[2].Right<=index.Width&&rects[2].Width>=rects[0].Width&&rects[1].Left==rects[0].Right+4&&rects[2].Left==rects[1].Right+4,rects.Select(r=>r.ToString()).ToArray());
                if(width==1600)Check("project_tab_full_name_when_room",Enumerable.Range(0,3).All(i=>labels[i]==(i+1)+"  "+stem+suffix[i]),labels);
                for(int i=0;i<3;i++)
                {
                    var r=tab(i);var point=new Point(r.Left+30,r.Top+r.Height/2);await Mouse(index,point);await ReadyPane(0);
                    Check("project_tab_click_"+width+"_"+i,form.CurrentProjectId==ids[i]&&tip.GetToolTip(index).StartsWith(stem+suffix[i]),new{point=point.ToString(),tip=tip.GetToolTip(index),name=form.ProjectName});
                }
                var info=index.InfoRect(2);await Mouse(index,new Point(info.Left+info.Width/2,info.Top+info.Height/2));
                Check("project_tab_info_click_"+width,form.ProductOverlay is ManagementDrawer&&tab(2).Contains(info),info.ToString());form.CloseProductOverlay(false);
            }
            form.Size=new Size(1280,700);await Task.Delay(300);ProjectTabCost(index,"project_tab_paint_3tabs_1280");
            for(int i=0;i<2;i++){form.CreateProject(stem+(i+2)+"차",folder,Color.SeaGreen.ToArgb());await ReadyPane(0);}
            form.Size=new Size(900,700);await Task.Delay(300);CaptureWindow("프로젝트탭_넘침_900");
            int last=form.ProjectCount-1;var shown=tab(last);Check("project_tab_overflow_inside_strip",!shown.IsEmpty&&shown.Right<=index.Width-42&&index.Label(last).EndsWith("2차")==false&&index.Label(last).EndsWith("3차"),new{label=index.Label(last),rect=shown.ToString(),strip=index.Width});
            form.Size=new Size(1280,860);form.SwitchProject(ids[0]);await ReadyPane(0);
        }
    }
}
