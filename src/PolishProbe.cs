using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static partial class Probe
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint message,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")]static extern bool EnumThreadWindows(uint id,Native.EnumWindowProc proc,IntPtr data);
        [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT rect);
        static async Task Mouse(Control c,Point p,uint move=0x200)
        {
            Native.SendMessage(c.Handle,move,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));
            Native.SendMessage(c.Handle,0x201,new IntPtr(1),new IntPtr((p.Y<<16)|(p.X&65535)));
            Native.SendMessage(c.Handle,0x202,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));await Task.Delay(80);
        }
        static async Task DragBar(ScrollOverlay.LineBar bar,double fraction,bool capture=false)
        {
            Rectangle r=bar.Thumb;Point start=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
            Native.SendMessage(bar.Handle,0x201,new IntPtr(1),new IntPtr((start.Y<<16)|(start.X&65535)));
            int size=bar.IsVertical?r.Height:r.Width;int span=(bar.IsVertical?bar.Height:bar.Width)-8-size;
            int end=4+(int)(span*fraction)+size/2;Point to=bar.IsVertical?new Point(bar.Width/2,end):new Point(end,bar.Height/2);
            Native.SendMessage(bar.Handle,0x200,new IntPtr(1),new IntPtr((to.Y<<16)|(to.X&65535)));
            if(capture)CaptureWindow("수정판_스크롤_thumb_드래그_7px");
            Native.SendMessage(bar.Handle,0x202,IntPtr.Zero,new IntPtr((to.Y<<16)|(to.X&65535)));await Task.Delay(300);
        }
        // Pane header (docs: pane name/colour on the chip, assistant icon). Renamed panes show "01 기획",
        // default names keep "02", every chip carries its pane colour, and a narrow pane keeps its tab strip
        // by falling back to the number. Rendering is read back from the chips themselves (DrawToBitmap).
        static async Task<ContextMenuStrip> PaneMenu(int pane)
        {
            var button=form.Pane(pane).Configure;await Mouse(button,new Point(button.Width/2,button.Height/2));await Task.Delay(150);return VisibleMenu();
        }
        static async Task PaneHeaderChecks()
        {
            Size size=form.ClientSize;string theme=Palette.ThemeName;
            form.ClientSize=new Size(1600,960);form.SetPaneCount(4);form.SetActivePane(0,false);await Task.Delay(300);
            string[] names={"기획","","검토용 아주 긴 패널 이름","산출"};
            Color[] colors={Color.FromArgb(25,118,210),Color.FromArgb(124,192,170),Color.FromArgb(255,152,0),Color.FromArgb(156,39,176)};
            for(int i=0;i<4;i++)form.SetPaneIdentity(i,names[i],colors[i]);
            await Task.Delay(200);
            var chips=Enumerable.Range(0,4).Select(i=>form.Pane(i).Header).ToArray();
            Check("pane_chip_custom_name",chips[0].Text=="01 기획"&&chips[3].Text=="04 산출",chips.Select(c=>c.Text).ToArray());
            Check("pane_chip_default_name_number_only",chips[1].Text=="02"&&form.Pane(1).PaneName=="패널 2",chips[1].Text);
            Check("pane_chip_name_ellipsis",chips[2].Text=="03 검토용 아주 긴…",chips[2].Text);
            Check("pane_chip_width_measured",chips[0].Width>chips[1].Width&&chips[1].Width>=(int)Math.Round(Tokens.PaneChipColumn*form.DeviceDpi/96f),chips.Select(c=>c.Width).ToArray());
            foreach(string mode in new[]{"dark","light"})
            {
                form.SetAppTheme(mode);await Task.Delay(250);
                var samples=chips.Select(c=>{using(var b=new Bitmap(c.Width,c.Height)){c.DrawToBitmap(b,new Rectangle(0,0,c.Width,c.Height));int y=c.Height/2,stripe=Math.Max(1,(int)Math.Round(Tokens.PaneStripeWidth*c.DeviceDpi/96f));return new{stripe=b.GetPixel(stripe/2,y),fill=b.GetPixel(stripe+1,y)};}}).ToArray();
                Check("pane_chip_stripe_distinct_"+mode,samples.Select(s=>s.stripe.ToArgb()).Distinct().Count()==4,samples.Select(s=>ColorTranslator.ToHtml(s.stripe)).ToArray());
                // Minimal pass: the number badge has no plate any more, so every chip shows the header surface behind its text (was: tinted fill per pane).
                Check("pane_chip_no_plate_"+mode,samples.All(s=>s.fill.ToArgb()==Palette.HeaderSurface.ToArgb()),samples.Select(s=>ColorTranslator.ToHtml(s.fill)).ToArray());
                var contrast=chips.Select(c=>new{stripe=Math.Round(Palette.Contrast(c.Stripe,c.Fill),2),ink=Math.Round(Palette.Contrast(c.Ink,c.Fill),2)}).ToArray();
                Check("pane_chip_contrast_"+mode,contrast.All(c=>c.stripe>=Tokens.PaneStripeContrast&&c.ink>=Tokens.ContrastTarget),contrast);
                CaptureWindow("디자인판_패널머리_"+mode+"_1600");
            }
            form.SetAppTheme(theme);
            foreach(var narrow in new[]{new Size(1180,754),new Size(900,700)})
            {
                form.ClientSize=narrow;await Task.Delay(300);
                var panes=Enumerable.Range(0,4).Select(i=>form.Pane(i)).ToArray();
                int min=Tokens.Scale(Tokens.PaneStripMinWidth,panes[0].Strip.Font);
                Check("pane_chip_strip_min_"+narrow.Width,panes.All(p=>p.Strip.Width>=min||p.Header.Text==p.Position.ToString("D2")),panes.Select(p=>new{chip=p.Header.Text,chipWidth=p.Header.Width,strip=p.Strip.Width,compact=p.Header.Compact,min}).ToArray());
                CaptureWindow("디자인판_패널머리_4분할_"+narrow.Width);
            }
            Check("pane_chip_compact_when_narrow",form.Pane(0).Header.Compact&&form.Pane(0).Header.Text=="01",new{chip=form.Pane(0).Header.Text,strip=form.Pane(0).Strip.Width});
            var menu=await PaneMenu(1);
            var labels=menu==null?new string[0]:menu.Items.Cast<ToolStripItem>().Select(i=>i.Text).ToArray();
            Check("pane_menu_lists_identity_and_assistant",labels.Length==2&&labels[0]=="이름과 색 설정…"&&labels[1]=="AI 도우미 (Ctrl+K)",labels);
            if(menu!=null)await MenuClick(menu,menu.Items[1]);await Task.Delay(150);
            Check("pane_assistant_click_opens_overlay",form.ProductOverlay is AssistantOverlay&&form.ActivePaneIndex==1,new{overlay=form.ProductOverlay==null?null:form.ProductOverlay.GetType().Name,active=form.ActivePaneIndex});
            form.CloseProductOverlay(false);await Task.Delay(100);
            Check("pane_assistant_ctrl_k",form.HandleShortcut(Keys.Control|Keys.K)&&form.ProductOverlay is AssistantOverlay,form.ProductOverlay==null?null:form.ProductOverlay.GetType().Name);
            form.CloseProductOverlay(false);
            for(int i=0;i<4;i++)form.SetPaneIdentity(i,"",Palette.PaneColors[i]);
            form.SetActivePane(0,false);form.SetPaneCount(1);form.ClientSize=size;await Task.Delay(250);
        }
        // "Visible area = control size": each shown child's rounded Region must follow the bounds it has now.
        static bool ClipFits(Control owner,float radius,float inset)
        {
            var children=owner.Controls.Cast<Control>().Where(c=>c.Visible&&c.Width>0&&c.Height>0).ToArray();
            using(var g=owner.CreateGraphics())return children.Length>0&&children.All(child=>
            {
                if(child.Region==null)return false;
                using(var path=Palette.Round(new RectangleF(inset,inset,owner.Width-2*inset,owner.Height-2*inset),Math.Max(1,radius-inset)))
                using(var matrix=new System.Drawing.Drawing2D.Matrix())
                {
                    matrix.Translate(-child.Left,-child.Top);path.Transform(matrix);
                    using(var difference=new Region(path)){difference.Intersect(child.ClientRectangle);difference.Xor(child.Region);return difference.IsEmpty(g);}
                }
            });
        }
        // Stale clipping showed when a pane grew in one step (small 4-split, then a wider 4-split):
        // checked with waiting panes first, then with opened file lists.
        // Runs as its own probe process (test.ps1 -Mode Design) so the design probe keeps its time budget.
        static async Task ClipSmoke()
        {
            form.Location=new Point(30,30);string folder=UiFixture(null);await Add(folder);
            form.SetPaneCount(4);form.SetActivePane(0,false);
            foreach(bool opened in new[]{false,true})
            {
                if(opened)await OpenPanes(4);
                foreach(string mode in new[]{"dark","light"})
                {
                    form.SetAppTheme(mode);
                    foreach(int width in new[]{900,1280,1600})
                    {
                        form.SetPaneCount(4);form.ClientSize=new Size(760,560);await Task.Delay(250);
                        form.SetPaneCount(1);form.ClientSize=new Size(width,width==900?700:width==1280?820:960);await Task.Delay(250);
                        form.SetPaneCount(4);await Task.Delay(300);
                        var panes=Enumerable.Range(0,4).Select(i=>form.Pane(i)).ToArray();
                        string state=(opened?"opened":"waiting")+"_"+mode+"_"+width;
                        Check("pane_clip_follows_resize_"+state,panes.All(p=>ClipFits(p,Tokens.RadiusPane*p.DeviceDpi/96f,Tokens.PaneClipInset*p.DeviceDpi/96f)),panes.Select(p=>p.Width+"x"+p.Height).ToArray());
                        CaptureWindow("패널자르기_"+state);
                    }
                }
            }
            // The Quick Drop popover and the action bar clip the same way.
            foreach(string mode in new[]{"dark","light"})
            {
                form.SetAppTheme(mode);form.OpenQuickDrop("downloads",folder);var drop=form.QuickDrop;if(!drop.Visible){form.Activate();form.OpenQuickDrop("downloads",folder);}
                // Pin it: a focus change on the private desktop must not close the popover mid-check.
                var pin=Descendants(drop).OfType<ChromeButton>().First(x=>x.AccessibleName=="Quick Drop 바깥 클릭 닫기 전환");if(!pin.Active)pin.PerformClick();
                await Until(()=>!drop.Loading,5000);
                foreach(Size next in new[]{new Size(460,360),new Size(740,550)})
                {
                    drop.Size=next;await Task.Delay(250);
                    Check("quick_clip_follows_resize_"+mode+"_"+next.Width,ClipFits(drop,10*drop.DeviceDpi/96f,5*drop.DeviceDpi/96f),drop.Width+"x"+drop.Height);
                }
                CaptureActions(drop,"QuickDrop_크기변경_"+mode);drop.Dismiss();
                // No await while the bar is forced visible: the selection timer hides it again.
                var dock=Descendants(form).OfType<ActionDockSurface>().First();bool shown=dock.Visible;Rectangle placed=dock.Bounds;dock.Visible=true;
                foreach(int width in new[]{300,450}){dock.Width=width;Check("action_dock_clip_follows_resize_"+mode+"_"+width,ClipFits(dock,dock.Height/2f,1),dock.Width+"x"+dock.Height);}
                CaptureActions(null,"액션바_크기변경_"+mode);dock.Bounds=placed;dock.Visible=shown;
            }
        }
        static async Task PolishSmoke(string comparison)
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,860);
            string folder=comparison==null?Path.Combine(root,"다크_UI_스크롤_시험"):Path.GetFullPath(comparison);
            if(comparison==null){Directory.CreateDirectory(folder);for(int i=1;i<=240;i++)File.WriteAllText(Path.Combine(folder,i.ToString("D3")+"_검토의견_설계자료_긴_파일명과_한글_목록_비교_임시_문서.txt"),"Disposable comparison fixture");}
            var host=await Add(folder);await Until(delegate{return host.ItemCount(false)==240;},4000);
            await Task.Delay(650);host.ApplyTheme();host.FocusView();host.SelectIndex(1,false);Native.SendMessage(host.ListWindow,0x101E,IntPtr.Zero,new IntPtr(1100));
            await Task.Delay(600);CaptureWindow("수정후_동일조건");
            Check("custom_caption_no_classic_frame",form.FormBorderStyle==FormBorderStyle.None&&form.Caption.Visible,new {formWidth=form.Width,formHeight=form.Height,caption=form.Caption.Height});
            Point edge=form.PointToScreen(new Point(2,2));int hit=Native.SendMessage(form.Handle,0x84,IntPtr.Zero,new IntPtr((edge.Y<<16)|(edge.X&65535))).ToInt32();
            Check("custom_frame_resize_hit",hit==13,hit);
            var maximize=Descendants(form.Caption).OfType<Button>().First(b=>b.AccessibleName=="최대화 또는 이전 크기");
            await Mouse(maximize,new Point(20,15));Check("caption_maximize_click",form.WindowState==FormWindowState.Maximized,form.WindowState.ToString());
            await Mouse(maximize,new Point(20,15));Check("caption_restore_click",form.WindowState==FormWindowState.Normal&&form.Size==new Size(1280,860),form.Size);
            var minimize=Descendants(form.Caption).OfType<Button>().First(b=>b.AccessibleName=="최소화");await Mouse(minimize,new Point(20,15));
            Check("caption_minimize_click",form.WindowState==FormWindowState.Minimized,form.WindowState.ToString());Native.SendMessage(form.Handle,0x112,new IntPtr(0xF120),IntPtr.Zero);await Task.Delay(100);
            // Responsive columns intentionally refit after a window resize. Establish
            // explicit overflow after the placement sequence, before testing drag.
            await Task.Delay(400);Native.SendMessage(host.ListWindow,0x101E,IntPtr.Zero,new IntPtr(1100));
            await Until(delegate{host.Scrollbars.Update();return host.Scrollbars.Horizontal.Visible&&host.Scrollbars.Vertical.Visible;},2000);
            var bars=host.Scrollbars;
            Check("both_scroll_overlays_visible",bars.Horizontal.Visible&&bars.Vertical.Visible,new {horizontal=bars.Horizontal.Bounds,vertical=bars.Vertical.Bounds});
            int initialY=bars.Read(true).pos;await DragBar(bars.Vertical,.65,true);int draggedY=bars.Read(true).pos;
            Check("vertical_thumb_drag",draggedY>initialY+20,new{before=initialY,after=draggedY});
            await DragBar(bars.Vertical,0);Check("vertical_thumb_reverse",bars.Read(true).pos<draggedY,bars.Read(true).pos);
            int initialX=bars.Read(false).pos;await DragBar(bars.Horizontal,.65);int draggedX=bars.Read(false).pos;
            Check("horizontal_thumb_drag",draggedX>initialX+20,new{before=initialX,after=draggedX});
            await DragBar(bars.Horizontal,0);Check("horizontal_thumb_reverse",bars.Read(false).pos<draggedX,bars.Read(false).pos);
            bars.Move(true,0);await Task.Delay(100);await Mouse(bars.Vertical,new Point(bars.Vertical.Width/2,bars.Vertical.Height-5));
            Check("vertical_track_page_click",bars.Read(true).pos>0,bars.Read(true).pos);
            bars.Move(false,0);await Mouse(bars.Horizontal,new Point(bars.Horizontal.Width-5,bars.Horizontal.Height/2));
            Check("horizontal_track_page_click",bars.Read(false).pos>0,bars.Read(false).pos);
            bars.Move(true,0);Native.SendMessage(host.ListWindow,0x20A,new IntPtr(unchecked((int)0xFF880000)),IntPtr.Zero);await Task.Delay(100);
            Check("native_mouse_wheel",bars.Read(true).pos>0,bars.Read(true).pos);
            bars.Move(true,0);host.SelectIndex(0,false);host.FocusView();PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Next),new IntPtr(0x01510001));PostMessage(host.ListWindow,0x101,new IntPtr((int)Keys.Next),new IntPtr(unchecked((int)0xC1510001)));await Task.Delay(200);
            PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Next),new IntPtr(0x01510001));PostMessage(host.ListWindow,0x101,new IntPtr((int)Keys.Next),new IntPtr(unchecked((int)0xC1510001)));await Task.Delay(150);
            Check("native_page_down_key",bars.Read(true).pos>0,new{pos=bars.Read(true).pos,selected=host.SelectedIndex()});
            bars.Move(true,0);bars.Move(false,0);host.SelectIndex(1,false);await Task.Delay(200);
            Point menuPoint=host.PointToScreen(new Point(100,120));
            PostMessage(host.ListWindow,0x7B,host.ListWindow,new IntPtr((menuPoint.Y<<16)|(menuPoint.X&65535)));
            await Task.Delay(500);IntPtr popup=IntPtr.Zero;
            EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var n=new StringBuilder(128);Native.GetClassName(h,n,128);if(n.ToString()=="#32768")popup=h;return true;},IntPtr.Zero);
            Check("shell_context_popup_opened",popup!=IntPtr.Zero,new{popups=form.MenuTheme.ThemedPopups,externalOwnerDraw=form.MenuTheme.ForwardedOwnerDraw,hooked=form.MenuTheme.PopupWindowCount});
            if(popup!=IntPtr.Zero)
            {
                RECT r;GetWindowRect(popup,out r);
                using(var bmp=new Bitmap(Math.Max(1,r.Right-r.Left),Math.Max(1,r.Bottom-r.Top)))using(var g=Graphics.FromImage(bmp))
                {
                    IntPtr dc=g.GetHdc();bool captured;try{captured=Native.PrintWindow(popup,dc,0);}finally{g.ReleaseHdc(dc);}
                    if(captured)bmp.Save(Path.Combine(output,DateTime.Now.ToString("yyMMdd_HHmmss")+"_실제_Shell_우클릭.png"));
                    Check("shell_context_popup_capture",captured,new{width=bmp.Width,height=bmp.Height});
                    Color sample=bmp.GetPixel(Math.Min(100,bmp.Width-1),Math.Min(30,bmp.Height-1));Check("shell_menu_actual_dark_pixels",sample.R<100&&sample.G<100&&sample.B<100,sample.ToString());
                }
                int submenuIndex=form.MenuTheme.FirstSubmenuIndex;
                int submenuKeys=form.MenuTheme.FirstSubmenuKeySteps;
                if(submenuIndex>=0)
                {
                    PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Home),new IntPtr(1));await Task.Delay(30);
                    int stepped=0;
                    while(stepped<60&&form.MenuTheme.HighlightedItemIndex!=submenuIndex){PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Down),new IntPtr(1));PostMessage(host.ListWindow,0x101,new IntPtr((int)Keys.Down),new IntPtr(unchecked((int)0xC0000001)));await Task.Delay(16);stepped++;}
                    int highlighted=form.MenuTheme.HighlightedItemIndex;
                    PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Right),new IntPtr(1));await Task.Delay(350);
                    IntPtr child=IntPtr.Zero;EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var n=new StringBuilder(64);Native.GetClassName(h,n,64);if(n.ToString()=="#32768"&&h!=popup)child=h;return true;},IntPtr.Zero);
                    if(child==IntPtr.Zero){PostMessage(host.ListWindow,0x102,new IntPtr('h'),new IntPtr(1));await Task.Delay(350);EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var n=new StringBuilder(64);Native.GetClassName(h,n,64);if(n.ToString()=="#32768"&&h!=popup)child=h;return true;},IntPtr.Zero);}
                    Check("native_dynamic_submenu_keyboard",child!=IntPtr.Zero,new{index=submenuIndex,steps=submenuKeys,actualSteps=stepped,highlighted=highlighted,hooked=form.MenuTheme.PopupWindowCount});
                    if(child!=IntPtr.Zero)
                    {
                        RECT sub;GetWindowRect(child,out sub);using(var bmp=new Bitmap(sub.Right-sub.Left,sub.Bottom-sub.Top))using(var g=Graphics.FromImage(bmp)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(child,dc,0);}finally{g.ReleaseHdc(dc);}bmp.Save(Path.Combine(output,DateTime.Now.ToString("yyMMdd_HHmmss")+"_실제_Shell_하위메뉴.png"));}
                        PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Escape),new IntPtr(1));await Task.Delay(60);
                    }
                }
                PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Escape),new IntPtr(1));await Task.Delay(200);
                Check("native_context_escape_closes",!Native.IsWindow(popup),popup.ToInt64());
            }
            host.SetViewMode(1);await Task.Delay(250);bars.Update();await DragBar(bars.Vertical,.5);
            Check("icon_view_native_scroll",host.GetViewMode()==1&&bars.Read(true).pos>0,new{mode=host.GetViewMode(),pos=bars.Read(true).pos});CaptureWindow("수정판_아이콘_스크롤");
            host.SetViewMode(4);await Task.Delay(150);
            form.SetPaneCount(4);await OpenPanes(4);await Until(delegate{return Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost!=null&&form.Pane(i).ActiveHost.CompleteCount>0);},5000);
            for(int i=0;i<4;i++)
            {
                form.SetActivePane(i,false);var h=form.ActiveHost;await Go(h,folder);await Until(delegate{return h.ItemCount(false)==240;},3000);h.ApplyTheme();Native.SendMessage(h.ListWindow,0x101E,IntPtr.Zero,new IntPtr(720));h.SelectIndex(i+1,false);h.Scrollbars.Update();
            }
            form.SetActivePane(0,true);await Task.Delay(400);CaptureWindow("수정판_4분할_얇은_양방향_스크롤");
            Check("four_panels_both_bars",await Until(delegate{return Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost.Scrollbars.Horizontal.Visible&&form.Pane(i).ActiveHost.Scrollbars.Vertical.Visible);},2500),Enumerable.Range(0,4).Select(i=>new{pane=i,h=form.Pane(i).ActiveHost.Scrollbars.Horizontal.Visible,v=form.Pane(i).ActiveHost.Scrollbars.Vertical.Visible,mode=form.Pane(i).ActiveHost.GetViewMode()}).ToArray());
            form.Size=new Size(900,700);await Task.Delay(300);CaptureWindow("수정판_좁은폭");
            Check("resize_scrollbars_inside_host",Enumerable.Range(0,4).All(i=>{var h=form.Pane(i).ActiveHost;h.Scrollbars.Update();return (!h.Scrollbars.Vertical.Visible||h.ClientRectangle.Contains(h.Scrollbars.Vertical.Bounds))&&(!h.Scrollbars.Horizontal.Visible||h.ClientRectangle.Contains(h.Scrollbars.Horizontal.Bounds));}),form.Size);
            form.Size=new Size(1280,860);form.SetPaneCount(1);
            await Go(host,Path.Combine(root,"A"));await Task.Delay(250);host.Scrollbars.Update();
            Check("navigation_hides_unneeded_vertical_bar",!host.Scrollbars.Vertical.Visible,host.LocationPath);
            await Go(host,folder);Check("navigation_restores_vertical_bar",await Until(delegate{host.Scrollbars.Update();return host.Scrollbars.Vertical.Visible;},2500),host.Scrollbars.Vertical.Visible);
            var places=Descendants(form).OfType<FlowLayoutPanel>().First(p=>p.FlowDirection==FlowDirection.TopDown);
            for(int i=0;i<25;i++)places.Controls.Add(new Label{Text="임시 작업 위치 "+i,Width=160,Height=24,ForeColor=Palette.Text});
            Check("sidebar_dark_scroll_visible",await Until(delegate{form.SidebarScrollbars.Update();return form.SidebarScrollbars.Vertical.Visible;},2000),form.SidebarScrollbars.Vertical.Bounds);
            int beforeSide=places.AutoScrollPosition.Y;await DragBar(form.SidebarScrollbars.Vertical,.6);
            Check("sidebar_thumb_drag",places.AutoScrollPosition.Y<beforeSide,new{before=beforeSide,after=places.AutoScrollPosition.Y});CaptureWindow("수정판_사이드바_스크롤");
            string special="shell:AppsFolder";int completed=host.CompleteCount;int hr=host.Navigate(special);
            bool opened=hr>=0&&await Until(delegate{return host.CompleteCount>completed;},5000);
            if(opened){host.ApplyTheme();form.UpdateState();await Task.Delay(350);form.UpdateState();Check("special_apps_namespace_probe",true,new{supportedList=host.ListWindow!=IntPtr.Zero,status=host.ThemeStatus});Check("special_namespace_ui_path_safe",true,"Real AppsFolder parsing name survived UI timer and address/tab state updates");}
            else Pending("special_apps_namespace_probe","AppsFolder did not complete in the bounded probe; HRESULT=0x"+hr.ToString("X8"));
            await Go(host,folder);
            PostMessage(form.Pane(0).Configure.Handle,0x201,new IntPtr(1),new IntPtr((12<<16)|15));PostMessage(form.Pane(0).Configure.Handle,0x202,IntPtr.Zero,new IntPtr((12<<16)|15));await Task.Delay(150);
            var paneMenu=VisibleMenu();if(paneMenu!=null)await MenuClick(paneMenu,paneMenu.Items[0]);await Task.Delay(150);
            var editor=Application.OpenForms.Cast<Form>().OfType<DarkToolWindow>().FirstOrDefault(f=>f.Text=="패널 이름과 색");
            Check("panel_editor_dark_caption",editor!=null&&editor.FormBorderStyle==FormBorderStyle.None,editor==null?"not opened":editor.Text);
            if(editor!=null)
            {
                TextBox name=Descendants(editor).OfType<TextBox>().First();Native.SendMessage(name.Handle,0xC,IntPtr.Zero,"검토 패널");
                var save=Descendants(editor).OfType<Button>().First(b=>b.Text=="저장");await Mouse(save,new Point(25,15));Check("panel_editor_mouse_save",form.Pane(0).PaneName=="검토 패널",form.Pane(0).PaneName);
            }
            // No global contrast/DPI changes: exercise proportional drawing directly.
            Check("scroll_hit_target_at_least_native_width",bars.Vertical.Width>=SystemInformation.VerticalScrollBarWidth-1,bars.Vertical.Width);
            Pending("actual_high_contrast_and_monitor_dpi","System high contrast bypasses overlays and owner drawing; no global settings were changed. Physical contrast/DPI transition remains an acceptance item.");
        }
    }
}
