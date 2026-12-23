using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static partial class Probe
    {
        // Project tab reorder: driven only by window messages on the tab strip and its menu (private desktop).
        static async Task TabOrderSmoke()
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,860);
            string folder=Path.Combine(root,"A");
            form.RenameProject("가상 도로 설계",Color.SeaGreen.ToArgb());await Add(folder);
            form.CreateProject("가상 하천 정비",folder,Color.SteelBlue.ToArgb());await ReadyPane(0);
            form.CreateProject("가상 공원 계획",folder,Color.MediumPurple.ToArgb());await ReadyPane(0);
            form.CreateProject("가상 단지 조성",folder,Color.Peru.ToArgb());await ReadyPane(0);
            var strip=Descendants(form).OfType<ProjectIndex>().First();
            var ids=form.ProjectIds;string road=ids[0],river=ids[1],park=ids[2],town=ids[3];

            // A press with a small wobble is still a click: it switches and keeps the order.
            Point at=TabPoint(strip,1);TabMessage(strip,0x201,at,1);TabMessage(strip,0x200,new Point(at.X+2,at.Y),1);TabMessage(strip,0x202,new Point(at.X+2,at.Y),0);await Task.Delay(150);
            Check("taborder_click_switches_without_moving",form.CurrentProjectId==river&&form.ProjectIds.SequenceEqual(ids),TabNames());
            form.SwitchProject(road);await ReadyPane(0);

            foreach(string theme in new[]{"light","dark"})
            {
                form.SetAppTheme(theme);await Task.Delay(250);TabShot(strip,theme+"_1_끌기전");
                Point from=TabPoint(strip,2),to=new Point(TabPoint(strip,0).X-20,from.Y);
                TabMessage(strip,0x201,from,1);TabMessage(strip,0x200,new Point(from.X-30,from.Y),1);TabMessage(strip,0x200,to,1);await Task.Delay(200);TabShot(strip,theme+"_2_끌는중");
                Check("taborder_order_unchanged_until_release_"+theme,form.ProjectIds.SequenceEqual(ids),TabNames());
                TabMessage(strip,0x202,to,0);await Task.Delay(250);TabShot(strip,theme+"_3_끌기후");
                Check("taborder_drag_to_front_"+theme,form.ProjectIds.SequenceEqual(new[]{park,road,river,town})&&form.CurrentProjectId==park,TabNames());
                Check("taborder_accessible_order_follows_"+theme,Enumerable.Range(0,4).Select(i=>strip.AccessibilityObject.GetChild(i).Name).SequenceEqual(form.ProjectStates.Select(s=>s.Name)),TabNames());
                Check("taborder_saved_after_drag_"+theme,SavedOrder().SequenceEqual(form.ProjectIds),SavedOrder());

                // Menu on the first tab: only "right" is possible, and a right click does not switch projects.
                form.SwitchProject(road);await ReadyPane(0);
                var menu=await TabMenu(strip,0);
                bool shape=menu!=null&&menu.Items.Count==2&&menu.Items[0].Text=="왼쪽으로 옮기기"&&!menu.Items[0].Enabled&&menu.Items[1].Text=="오른쪽으로 옮기기"&&menu.Items[1].Enabled&&form.CurrentProjectId==road;
                Check("taborder_menu_first_tab_"+theme,shape,menu==null?"no menu":menu.Items.Count.ToString());
                if(menu!=null){UiShot(menu.Handle,menu.Width,menu.Height,"탭순서_"+theme+"_4_우클릭메뉴");await MenuClick(menu,menu.Items[1]);await Task.Delay(200);}
                Check("taborder_menu_move_right_"+theme,form.ProjectIds.SequenceEqual(new[]{road,park,river,town})&&form.CurrentProjectId==road,TabNames());
                menu=await TabMenu(strip,3);
                Check("taborder_menu_last_tab_"+theme,menu!=null&&menu.Items[0].Enabled&&!menu.Items[1].Enabled,menu==null?"no menu":"ok");
                if(menu!=null){await MenuClick(menu,menu.Items[0]);await Task.Delay(200);}
                Check("taborder_menu_move_left_"+theme,form.ProjectIds.SequenceEqual(new[]{road,park,town,river})&&SavedOrder().SequenceEqual(form.ProjectIds),TabNames());

                // Restore the starting order for the next theme.
                for(int i=0;i<4;i++)
                {
                    int now=Array.IndexOf(form.ProjectIds,ids[i]);if(now==i)continue;
                    Point a=TabPoint(strip,now),b=new Point(TabPoint(strip,i).X-20,a.Y);TabMessage(strip,0x201,a,1);TabMessage(strip,0x200,b,1);TabMessage(strip,0x202,b,0);await Task.Delay(200);
                }
                Check("taborder_drag_back_"+theme,form.ProjectIds.SequenceEqual(ids),TabNames());
                form.SwitchProject(road);await ReadyPane(0);
            }

            // Unequal widths: a long active name widens its tab, and the drop slot follows the real tab centres.
            var longNames=new[]{"가상 도로 확장 기본 및 실시설계 용역 1차","가상 하천","가상 공원 조성계획 변경 및 경관 검토 용역","가상 단지"};
            for(int i=0;i<4;i++){form.SwitchProject(ids[i]);form.RenameProject(longNames[i],Color.SeaGreen.ToArgb());}
            form.SwitchProject(ids[0]);await ReadyPane(0);await Task.Delay(250);
            var rects=Enumerable.Range(0,4).Select(i=>TabRect(strip,i)).ToArray();
            Check("taborder_unequal_widths_fixture",rects.Select(r=>r.Width).Distinct().Count()>1,rects.Select(r=>r.Width).ToArray());
            // Pressing another tab switches to it, but the layout holds until release so a small drag cannot jump a neighbour.
            Point press=new Point(rects[1].Right-30,rects[1].Top+rects[1].Height/2),nudge=new Point(press.X+10,press.Y);
            TabMessage(strip,0x201,press,1);await Task.Delay(100);
            Check("taborder_press_keeps_layout",form.CurrentProjectId==ids[1]&&Enumerable.Range(0,4).All(i=>TabRect(strip,i)==rects[i]),Enumerable.Range(0,4).Select(i=>TabRect(strip,i).ToString()).ToArray());
            TabMessage(strip,0x200,nudge,1);TabMessage(strip,0x202,nudge,0);await Task.Delay(150);
            Check("taborder_small_drag_after_switch_stays",form.ProjectIds.SequenceEqual(ids),TabNames());
            foreach(int side in new[]{-8,8})
            {
                form.SwitchProject(ids[3]);await ReadyPane(0);await Task.Delay(200);
                var wide=TabRect(strip,2);var origin=TabPoint(strip,3);var drop=new Point(wide.Left+(wide.Width-12)/2+side,origin.Y);
                TabMessage(strip,0x201,origin,1);TabMessage(strip,0x200,drop,1);await Task.Delay(150);if(side<0)TabShot(strip,"dark_6_폭다름_끌는중");TabMessage(strip,0x202,drop,0);await Task.Delay(200);
                var want=side<0?new[]{ids[0],ids[1],ids[3],ids[2]}:ids;
                Check("taborder_wide_tab_centre_"+(side<0?"left":"right"),form.ProjectIds.SequenceEqual(want),TabNames());
                if(side<0)form.MoveProject(ids[3],3);
            }
            form.SwitchProject(road);await ReadyPane(0);

            Point start=TabPoint(strip,0),end=new Point(TabPoint(strip,3).X+90,start.Y);
            TabMessage(strip,0x201,start,1);TabMessage(strip,0x200,end,1);Native.SendMessage(strip.Handle,0x100,new IntPtr((int)Keys.Escape),new IntPtr(1));TabMessage(strip,0x202,end,0);await Task.Delay(150);
            Check("taborder_escape_cancels",form.ProjectIds.SequenceEqual(ids),TabNames());
            TabMessage(strip,0x201,start,1);TabMessage(strip,0x200,end,1);TabMessage(strip,0x200,new Point(end.X,strip.Height*6),1);TabMessage(strip,0x202,new Point(end.X,strip.Height*6),0);await Task.Delay(150);
            Check("taborder_release_far_below_cancels",form.ProjectIds.SequenceEqual(ids),TabNames());
            TabMessage(strip,0x201,start,1);TabMessage(strip,0x200,end,1);TabMessage(strip,0x202,end,0);await Task.Delay(200);
            Check("taborder_drag_to_end",form.ProjectIds.SequenceEqual(new[]{river,park,town,road}),TabNames());

            // Restart: a new window reads the order back from the same settings file, in the unchanged format.
            var expected=form.ProjectIds;
            using(var restored=new ExplorerForm(null,true))Check("taborder_survives_restart",restored.ProjectIds.SequenceEqual(expected)&&restored.CurrentProjectId==form.CurrentProjectId,restored.ProjectStates.Select(s=>s.Name).ToArray());
            Check("taborder_settings_version_unchanged",new JavaScriptSerializer().Deserialize<ProjectSettings>(File.ReadAllText(ExplorerForm.SettingsPath)).Version==3,ExplorerForm.SettingsPath);

            // More tabs than fit: holding the drag at the right edge scrolls to the end.
            for(int i=0;i<6;i++){form.CreateProject("가상 과업 "+(i+5),folder,Color.CadetBlue.ToArgb());}
            form.Size=new Size(900,700);form.SwitchProject(form.ProjectIds[0]);await ReadyPane(0);await Task.Delay(250);
            string first=form.ProjectIds[0];Point grab=TabPoint(strip,0),edge=new Point(strip.Width-20,grab.Y);
            TabMessage(strip,0x201,grab,1);TabMessage(strip,0x200,edge,1);await Task.Delay(3600);TabShot(strip,"dark_5_넘침_끌며스크롤");TabMessage(strip,0x202,edge,0);await Task.Delay(250);
            Check("taborder_edge_scroll_moves_past_visible",form.ProjectIds.Last()==first,Array.IndexOf(form.ProjectIds,first));
            form.Size=new Size(1280,860);
        }
        static Rectangle TabRect(Control strip,int i){return strip.RectangleToClient(strip.AccessibilityObject.GetChild(i).Bounds);}
        static string[] TabNames(){return form.ProjectStates.Select(s=>s.Name).ToArray();}
        static string[] SavedOrder(){return new JavaScriptSerializer().Deserialize<ProjectSettings>(File.ReadAllText(ExplorerForm.SettingsPath)).Projects.Select(p=>p.Id).ToArray();}
        static Point TabPoint(Control strip,int i){Rectangle r=strip.RectangleToClient(strip.AccessibilityObject.GetChild(i).Bounds);return new Point(r.Left+60,r.Top+r.Height/2);}
        static void TabMessage(Control c,int message,Point p,int buttons){Native.SendMessage(c.Handle,(uint)message,new IntPtr(buttons),new IntPtr((p.Y<<16)|(p.X&65535)));}
        static async Task<ContextMenuStrip> TabMenu(Control strip,int i){Point p=TabPoint(strip,i);TabMessage(strip,0x204,p,2);TabMessage(strip,0x205,p,0);await Task.Delay(200);return VisibleMenu();}
        static void TabShot(Control strip,string name){form.Refresh();UiShot(form.Handle,form.Width,form.Height,"탭순서_"+name+"_창");UiShot(strip.Handle,strip.Width,strip.Height,"탭순서_"+name+"_탭줄");}
    }
}
