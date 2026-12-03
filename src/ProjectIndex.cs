using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class ProjectIndex:Control
    {
        readonly ExplorerForm owner;
        readonly ToolTip tip=new ToolTip();
        int first,hover=-1;
        int LabelWidth {get{return Math.Max(126,Math.Min(220,(Width-64)/Math.Max(1,Math.Min(4,owner.ProjectCount))));}}
        int Capacity {get{return Math.Max(1,(Width-64)/Math.Max(1,LabelWidth-12));}}
        internal ProjectIndex(ExplorerForm form)
        {
            owner=form;TabStop=true;AccessibleName="프로젝트 인덱스, 좌우 화살표로 전환";AccessibleRole=AccessibleRole.PageTabList;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
        }
        Rectangle Rect(int i){return new Rectangle(2+(i-first)*(LabelWidth-12),4,LabelWidth,Height-4);}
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
            if(active<first)first=Math.Max(0,active);if(active>=first+Capacity)first=active-Capacity+1;
            using(var line=new Pen(Palette.Line))e.Graphics.DrawLine(line,0,Height-1,Width,Height-1);
            for(int i=Math.Min(states.Length,first+Capacity)-1;i>=first;i--)if(i!=active)Draw(e.Graphics,states[i],i,false);
            if(active>=first&&active<first+Capacity)Draw(e.Graphics,states[active],active,true);
            if(states.Length>Capacity){TextRenderer.DrawText(e.Graphics,"‹  ›",Font,new Rectangle(Width-56,0,56,Height),Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);}
        }
        void Draw(Graphics g,ProjectState s,int i,bool active)
        {
            var r=Rect(i);Color c=Color.FromArgb(s.Color);Color baseColor=active?Palette.Surface:Palette.Background;
            Color fill=SystemInformation.HighContrast?baseColor:Color.FromArgb((baseColor.R*9+c.R)/10,(baseColor.G*9+c.G)/10,(baseColor.B*9+c.B)/10);
            if(i==hover&&!active)fill=Palette.Hover;
            using(var path=new GraphicsPath())
            {
                path.StartFigure();path.AddLine(r.Left,r.Bottom,r.Left,r.Top+8);path.AddArc(r.Left,r.Top,16,16,180,90);path.AddLine(r.Left+8,r.Top,r.Right-24,r.Top);path.AddBezier(r.Right-24,r.Top,r.Right-12,r.Top,r.Right-16,r.Bottom-4,r.Right,r.Bottom);path.CloseFigure();
                using(var b=new SolidBrush(fill))g.FillPath(b,path);using(var pen=new Pen(active?Palette.PanelActiveEdge:Palette.Line))g.DrawPath(pen,path);
            }
            if(active){using(var pen=new Pen(Palette.ProjectAccent,2))g.DrawLine(pen,r.Left+1,r.Bottom-2,r.Right-3,r.Bottom-2);}
            Color mark=Palette.AccentFor(c);
            using(var b=new SolidBrush(mark))g.FillEllipse(b,r.Left+12,r.Top+r.Height/2-3,6,6);
            TextRenderer.DrawText(g,(i+1)+"  "+s.Name,Font,new Rectangle(r.Left+24,r.Top,r.Width-(active?72:48),r.Height-1),Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            if(active)TextRenderer.DrawText(g,"ⓘ",Font,InfoRect(i),Palette.ProjectAccent,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
            if(active&&Focused)ControlPaint.DrawFocusRectangle(g,new Rectangle(r.Left+6,r.Top+4,r.Width-24,r.Height-8),Palette.Text,fill);
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int hit=Hit(e.Location);if(hover!=hit){hover=hit;tip.SetToolTip(this,hit<0?"":owner.ProjectStates[hit].Name+"\r\n클릭 / 좌우 화살표로 전환");Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);Focus();
            if(e.X>=Width-56&&owner.ProjectCount>Capacity){first=Math.Max(0,Math.Min(owner.ProjectCount-Capacity,first+(e.X<Width-28?-1:1)));int i=Math.Min(owner.ProjectCount-1,first);owner.SwitchProject(owner.ProjectIds[i]);return;}
            int hit=Hit(e.Location);bool info=hit>=0&&owner.ProjectIds[hit]==owner.CurrentProjectId&&InfoRect(hit).Contains(e.Location);if(hit>=0)owner.SwitchProject(owner.ProjectIds[hit]);
            if(info)owner.OpenManagement();
        }
        internal Rectangle InfoRect(int i){var r=Rect(i);return new Rectangle(r.Right-45,r.Top+3,25,r.Height-6);}
        protected override bool IsInputKey(Keys keyData){return keyData==Keys.Left||keyData==Keys.Right||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){int i=Array.IndexOf(owner.ProjectIds,owner.CurrentProjectId);owner.SwitchProject(owner.ProjectIds[(i+owner.ProjectCount+(e.KeyCode==Keys.Left?-1:1))%owner.ProjectCount]);e.Handled=true;}}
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
        protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
    }
}
