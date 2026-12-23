using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class ProjectIndex:Control
    {
        readonly ExplorerForm owner;
        readonly ToolTip tip=new ToolTip();
        int first,hover=-1;
        // Tab reorder: pressId is the left-pressed tab, slot the insertion position (-1: dropping changes nothing).
        string pressId;
        Point pressAt,dragAt;
        bool dragging;
        int slot=-1;
        // Switching on press widens the new active tab; hold the pressed layout so tabs stay under the pointer.
        int[] held;
        readonly Timer edgeScroll=new Timer{Interval=350};
        // Tabs are separate rounded plates with a small gap, like the toolbar buttons; none overlap.
        const int Gap=4,TextLeft=24,TextRight=28,MinTab=84;
        int LabelWidth {get{int n=Math.Max(1,Math.Min(4,owner.ProjectCount));return Math.Max(126,Math.Min(220,(Width-64-Gap*(n-1))/n));}}
        int Capacity {get{return Math.Max(1,(Width-64+Gap)/Math.Max(1,LabelWidth+Gap));}}
        internal ProjectIndex(ExplorerForm form)
        {
            owner=form;TabStop=true;AccessibleName="프로젝트 인덱스, 좌우 화살표로 전환";AccessibleRole=AccessibleRole.PageTabList;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            edgeScroll.Tick+=delegate{first=Math.Max(0,Math.Min(owner.ProjectCount-Capacity,first+(dragAt.X<Width/2?-1:1)));held=null;UpdateDrag(dragAt);Invalidate();};
        }
        void UpdateDrag(Point p)
        {
            dragAt=p;int from=Array.IndexOf(owner.ProjectIds,pressId),count=owner.ProjectCount;
            // A pointer far above or below the strip means "do not move".
            bool inside=p.Y>=-Height&&p.Y<Height*2;
            // Tabs differ in width: the slot is after every visible tab whose centre is left of the pointer.
            int next=inside?first:-1;
            while(next>=0&&next<Math.Min(count,first+Capacity)){var r=Rect(next);if(p.X<r.Left+r.Width/2)break;next++;}
            if(next==from||next==from+1)next=-1;
            Cursor=inside?Cursors.SizeWE:Cursors.No;
            edgeScroll.Enabled=inside&&count>Capacity&&(p.X<24||p.X>=Width-56);
            if(next!=slot){slot=next;Invalidate();}
        }
        void EndDrag()
        {
            bool was=dragging,relayout=held!=null;pressId=null;held=null;dragging=false;slot=-1;edgeScroll.Stop();
            if(was)Cursor=Cursors.Default;if(was||relayout)Invalidate();
        }
        void ShowTabMenu(int i,Point at)
        {
            string id=owner.ProjectIds[i];var menu=new ContextMenuStrip{Renderer=new DarkMenuRenderer()};
            menu.Items.Add("왼쪽으로 옮기기",null,delegate{owner.MoveProject(id,Array.IndexOf(owner.ProjectIds,id)-1);}).Enabled=i>0;
            menu.Items.Add("오른쪽으로 옮기기",null,delegate{owner.MoveProject(id,Array.IndexOf(owner.ProjectIds,id)+1);}).Enabled=i<owner.ProjectCount-1;
            menu.Closed+=delegate{BeginInvoke((MethodInvoker)delegate{menu.Dispose();});};menu.Show(this,at);
        }
        const TextFormatFlags LabelFlags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
        static string Prefix(int i){return (i+1)+"  ";}
        // Rect and Fit run many times per paint and hover, so each string is measured once per font.
        readonly Dictionary<string,int> textWidths=new Dictionary<string,int>();
        int TextWidth(string text,bool bold=false){int width;string key=(bold?"b":"n")+text;if(!textWidths.TryGetValue(key,out width)){if(textWidths.Count>=512)textWidths.Clear();textWidths[key]=width=TextRenderer.MeasureText(text,bold?BoldFont:Font,new Size(int.MaxValue,int.MaxValue),LabelFlags).Width;}return width;}
        // The active tab's name is semibold-looking bold; measured with the same font it is drawn with.
        Font boldFont;
        Font BoldFont{get{if(boldFont==null)boldFont=new Font(Font,FontStyle.Bold);return boldFont;}}
        protected override void OnFontChanged(EventArgs e){textWidths.Clear();if(boldFont!=null){boldFont.Dispose();boldFont=null;}base.OnFontChanged(e);}
        // Visible tabs start at LabelWidth; spare strip width goes to the active tab first, then to the other cut-off names.
        int[] Widths()
        {
            var states=owner.ProjectStates;int count=Math.Max(0,Math.Min(states.Length-first,Capacity)),share=LabelWidth,active=Array.IndexOf(owner.ProjectIds,owner.CurrentProjectId)-first;
            if(held!=null&&held.Length==count)return held;
            // A tab fits its own name (never wider than an equal share, never a stub); the room that short names leave goes to cut-off ones.
            var want=new int[count];var widths=new int[count];
            for(int n=0;n<count;n++){want[n]=TextWidth(Prefix(first+n)+states[first+n].Name,n==active)+TextLeft+TextRight;widths[n]=Math.Max(MinTab,Math.Min(share,want[n]));}
            int spare=Width-(states.Length>Capacity?64:4)-(widths.Sum()+Gap*Math.Max(0,count-1));
            var need=new int[count];for(int n=0;n<count;n++)need[n]=Math.Max(0,want[n]-widths[n]);
            if(active>=0&&active<count){int add=Math.Max(0,Math.Min(spare,need[active]));widths[active]+=add;spare-=add;need[active]=0;}
            var rest=Enumerable.Range(0,count).Where(n=>need[n]>0).OrderBy(n=>need[n]).ToArray();
            for(int k=0;k<rest.Length;k++){int add=Math.Max(0,Math.Min(need[rest[k]],spare/(rest.Length-k)));widths[rest[k]]+=add;spare-=add;}
            return widths;
        }
        Rectangle Rect(int i)
        {
            var widths=Widths();int n=i-first,x=0;
            for(int k=0;k<n&&k<widths.Length;k++)x+=widths[k]+Gap;
            // Same vertical centre as the "프로젝트 ▾" button beside the strip.
            return new Rectangle(x,4,n>=0&&n<widths.Length?widths[n]:LabelWidth,Math.Max(1,Height-8));
        }
        // Names that differ only at the end ("… A", "… 2차") must stay apart, so cut the middle and keep both ends.
        string Fit(string prefix,string name,int width,bool bold)
        {
            if(TextWidth(prefix+name,bold)<=width)return prefix+name;
            var parts=new List<string>();var e=StringInfo.GetTextElementEnumerator(name);while(e.MoveNext())parts.Add(e.GetTextElement());
            // A short last word ("2차", "A") is the part that tells names apart: keep it whole before the head grows.
            int last=0;while(last<parts.Count&&" _-".IndexOf(parts[parts.Count-1-last][0])<0)last++;if(last>6)last=0;
            int low=1,high=parts.Count-1;string best=prefix+"…"+parts[parts.Count-1];
            while(low<=high)
            {
                int keep=(low+high)/2,tail=Math.Max((keep+1)/2,Math.Min(keep,last));
                string text=string.Concat(parts.Take(keep-tail)).TrimEnd()+"…"+string.Concat(parts.Skip(parts.Count-tail)).TrimStart();
                if(TextWidth(prefix+text,bold)<=width){best=prefix+text;low=keep+1;}else high=keep-1;
            }
            return best;
        }
        internal string Label(int i){var r=Rect(i);return Fit(Prefix(i),owner.ProjectStates[i].Name,LabelBounds(i,r).Width,owner.ProjectIds[i]==owner.CurrentProjectId);}
        Rectangle LabelBounds(int i,Rectangle r){return new Rectangle(r.Left+TextLeft,r.Top,r.Width-TextLeft-TextRight,r.Height);}
        int Hit(Point p)
        {
            var states=owner.ProjectStates;int active=Array.IndexOf(owner.ProjectIds,owner.CurrentProjectId);
            if(active>=first&&active<first+Capacity&&Rect(active).Contains(p))return active;
            for(int i=first;i<Math.Min(states.Length,first+Capacity);i++)if(Rect(i).Contains(p))return i;
            return -1;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Background);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            var states=owner.ProjectStates;int active=Array.IndexOf(owner.ProjectIds,owner.CurrentProjectId);
            if(!dragging){if(active<first)first=Math.Max(0,active);if(active>=first+Capacity)first=active-Capacity+1;}
            for(int i=Math.Min(states.Length,first+Capacity)-1;i>=first;i--)if(i!=active)Draw(e.Graphics,states[i],i,false);
            if(active>=first&&active<first+Capacity)Draw(e.Graphics,states[active],active,true);
            if(states.Length>Capacity){TextRenderer.DrawText(e.Graphics,"‹  ›",Font,new Rectangle(Width-56,0,56,Height),Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);}
            if(slot>=0)
            {
                // Centre of the gap between the two neighbouring tabs.
                int x=Math.Max(2,Rect(slot).Left-(slot>first?Gap/2:0));
                using(var b=new SolidBrush(Palette.ProjectAccent)){e.Graphics.FillRectangle(b,x-1,4,3,Height-8);e.Graphics.FillPolygon(b,new[]{new Point(x-4,0),new Point(x+5,0),new Point(x,6)});}
            }
        }
        // Active: soft plate (the toolbar's selected-button colour) and full-strength bold name. Others: bare, muted; hover adds the faint plate.
        bool InfoShown(int i){return i==hover||owner.ProjectIds[i]==owner.CurrentProjectId;}
        void Draw(Graphics g,ProjectState s,int i,bool active)
        {
            var r=Rect(i);Color c=Color.FromArgb(s.Color);bool hot=i==hover&&!dragging;bool hc=SystemInformation.HighContrast;
            Color fill=active?Palette.Selected:hot?Palette.Hover:Color.Empty;
            if(fill!=Color.Empty)using(var path=Palette.Round(r,Tokens.RadiusControl))using(var b=new SolidBrush(fill))g.FillPath(b,path);
            // The dot is the colour the user chose for the project, so every tab keeps it.
            using(var b=new SolidBrush(Palette.AccentFor(c)))g.FillEllipse(b,r.Left+11,r.Top+r.Height/2-3,6,6);
            Color ink=hc&&active?SystemColors.HighlightText:active||hot?Palette.Text:Palette.Muted;
            TextRenderer.DrawText(g,Label(i),active?BoldFont:Font,LabelBounds(i,r),ink,LabelFlags);
            if(InfoShown(i)&&!dragging)TextRenderer.DrawText(g,"ⓘ",Font,InfoRect(i),hc&&active?SystemColors.HighlightText:active?Palette.ProjectAccent:Palette.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
            if(active&&Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(r,-3,-3),ink,fill);
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(pressId!=null){if(!dragging&&Math.Abs(e.X-pressAt.X)>Math.Max(4,SystemInformation.DragSize.Width)){dragging=true;hover=-1;tip.SetToolTip(this,"");Invalidate();}if(dragging){UpdateDrag(e.Location);return;}}int hit=Hit(e.Location);if(hover!=hit){hover=hit;tip.SetToolTip(this,hit<0?"":owner.ProjectStates[hit].Name+"\r\n클릭 / 좌우 화살표로 전환 · 끌어서 순서 변경");Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);Focus();EndDrag();
            if(e.Button==MouseButtons.Right)return; // the tab menu opens on release and does not switch projects
            if(e.X>=Width-56&&owner.ProjectCount>Capacity){first=Math.Max(0,Math.Min(owner.ProjectCount-Capacity,first+(e.X<Width-28?-1:1)));int i=Math.Min(owner.ProjectCount-1,first);owner.SwitchProject(owner.ProjectIds[i]);return;}
            int hit=Hit(e.Location);bool info=hit>=0&&(owner.ProjectIds[hit]==owner.CurrentProjectId||hit==hover)&&InfoRect(hit).Contains(e.Location);
            // Remember the press before switching: switching may pump the release.
            if(hit>=0&&!info&&e.Button==MouseButtons.Left){held=Widths();pressId=owner.ProjectIds[hit];pressAt=e.Location;}
            if(hit>=0)owner.SwitchProject(owner.ProjectIds[hit]);
            if(info)owner.OpenManagement();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Right){int hit=Hit(e.Location);if(hit>=0)ShowTabMenu(hit,e.Location);return;}
            if(e.Button!=MouseButtons.Left)return;
            if(dragging)UpdateDrag(e.Location);
            string id=dragging?pressId:null;int to=slot;EndDrag();
            if(id!=null&&to>=0)owner.MoveProject(id,to>Array.IndexOf(owner.ProjectIds,id)?to-1:to);
        }
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)EndDrag();}
        internal Rectangle InfoRect(int i){var r=Rect(i);return new Rectangle(r.Right-TextRight,r.Top+2,24,r.Height-4);}
        protected override bool IsInputKey(Keys keyData){return keyData==Keys.Left||keyData==Keys.Right||keyData==Keys.Escape&&pressId!=null||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(pressId!=null&&(dragging||e.KeyCode==Keys.Escape)){if(e.KeyCode==Keys.Escape)EndDrag();e.Handled=true;return;}if(e.KeyCode==Keys.Apps||e.KeyData==(Keys.Shift|Keys.F10)){int at=Array.IndexOf(owner.ProjectIds,owner.CurrentProjectId);ShowTabMenu(at,new Point(Rect(at).Left+24,Height));e.Handled=true;return;}if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){int i=Array.IndexOf(owner.ProjectIds,owner.CurrentProjectId);owner.SwitchProject(owner.ProjectIds[(i+owner.ProjectCount+(e.KeyCode==Keys.Left?-1:1))%owner.ProjectCount]);e.Handled=true;}}
        protected override AccessibleObject CreateAccessibilityInstance(){return new IndexAccess(this);}
        sealed class IndexAccess:ControlAccessibleObject
        {
            readonly ProjectIndex control;public IndexAccess(ProjectIndex c):base(c){control=c;}
            public override int GetChildCount(){return control.owner.ProjectCount+1;}
            public override AccessibleObject GetChild(int index){return index<0||index>=GetChildCount()?null:index==control.owner.ProjectCount?(AccessibleObject)new InfoAccess(control):new LabelAccess(control,index);}
        }
        sealed class InfoAccess:AccessibleObject
        {
            readonly ProjectIndex control;internal InfoAccess(ProjectIndex c){control=c;}
            public override string Name{get{return "현재 프로젝트 관리 열기, Alt+I";}}
            public override AccessibleRole Role{get{return AccessibleRole.PushButton;}}
            public override AccessibleObject Parent{get{return control.AccessibilityObject;}}
            public override Rectangle Bounds{get{return control.RectangleToScreen(control.InfoRect(Array.IndexOf(control.owner.ProjectIds,control.owner.CurrentProjectId)));}}
            public override string DefaultAction{get{return "프로젝트 관리 열기";}}
            public override void DoDefaultAction(){control.owner.OpenManagement();}
        }
        sealed class LabelAccess:AccessibleObject
        {
            readonly ProjectIndex control;readonly int index;public LabelAccess(ProjectIndex c,int i){control=c;index=i;}
            public override string Name {get{return control.owner.ProjectStates[index].Name;}}
            public override AccessibleRole Role {get{return AccessibleRole.PageTab;}}
            public override AccessibleObject Parent {get{return control.AccessibilityObject;}}
            public override AccessibleStates State {get{return AccessibleStates.Selectable|AccessibleStates.Focusable|(control.owner.ProjectIds[index]==control.owner.CurrentProjectId?AccessibleStates.Selected:0);}}
            public override string DefaultAction {get{return "프로젝트 전환";}}
            public override Rectangle Bounds {get{return index<control.first||index>=control.first+control.Capacity?Rectangle.Empty:control.RectangleToScreen(control.Rect(index));}}
            public override void DoDefaultAction(){control.owner.SwitchProject(control.owner.ProjectIds[index]);}
        }
        protected override void Dispose(bool disposing){if(disposing){tip.Dispose();edgeScroll.Dispose();if(boldFont!=null)boldFont.Dispose();}base.Dispose(disposing);}
    }
}
