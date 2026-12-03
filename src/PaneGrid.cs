using System;
using System.Drawing;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class PaneGrid:Control
    {
        readonly ExplorerForm owner;readonly ToolTip tip=new ToolTip();int cursor,hover=-1;
        internal PaneGrid(ExplorerForm form){owner=form;TabStop=true;AccessibleRole=AccessibleRole.ToolBar;AccessibleName="탐색 패널 선택, 방향키와 Enter";SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);}
        Rectangle Cell(int i){int col=i%2,row=i/2;if(owner.PaneCount==3){if(i==3)return Rectangle.Empty;if(i==2){col=1;row=1;}}int w=Math.Max(3,(Width-7)/2),h=Math.Max(3,(Height-7)/2);return new Rectangle(2+col*(w+3),2+row*(h+3),w,owner.PaneCount==3&&i==0?2*h+3:h);}
        int Hit(Point p){for(int i=0;i<4;i++)if(Cell(i).Contains(p))return i;return -1;}
        string CellName(int i){return i>=owner.PaneCount?(i+1)+"번 패널 닫힘 · 분할 배치 변경 메뉴에서 열기":(i+1)+"번 패널로 이동/열기 · "+owner.Pane(i).PaneName+", "+(i==owner.ActivePaneIndex?"명령 대상":owner.Pane(i).Opened?"열림":"대기, Enter로 열기");}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            for(int i=0;i<4;i++){Rectangle r=Cell(i);if(r.IsEmpty)continue;bool active=i==owner.ActivePaneIndex,open=i<owner.PaneCount&&owner.Pane(i).Opened;Color fill=active?Palette.ProjectTint:open?Palette.Hover:Palette.Surface;
                using(var path=Palette.Round(r,2)){using(var b=new SolidBrush(active?Palette.ProjectAccent:i==hover&&i<owner.PaneCount?Palette.Hover:fill))e.Graphics.FillPath(b,path);
                using(var pen=new Pen(active?Palette.ProjectAccent:i>=owner.PaneCount?Palette.Line:Palette.Muted,1)){if(!open&&!active)pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dot;e.Graphics.DrawPath(pen,path);}}
                if(open&&!active)using(var b=new SolidBrush(Palette.Muted))e.Graphics.FillEllipse(b,r.Left+r.Width/2-1,r.Top+r.Height/2-1,2,2);
                if(Focused&&i==cursor)ControlPaint.DrawFocusRectangle(e.Graphics,r,Palette.Text,fill);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int i=Hit(e.Location);if(hover!=i){hover=i;tip.SetToolTip(this,i<0?"":CellName(i));Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);int i=Hit(e.Location);if(e.Button==MouseButtons.Left&&i>=0&&i<owner.PaneCount){cursor=i;owner.SetActivePane(i,true);}}
        protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||k==Keys.Up||k==Keys.Down||base.IsInputKey(k);}
        protected override void OnEnter(EventArgs e){cursor=owner.ActivePaneIndex;Invalidate();base.OnEnter(e);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right)cursor=(cursor+(e.KeyCode==Keys.Left?3:1))%4;else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)cursor=(cursor+2)%4;else if((e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space)&&cursor<owner.PaneCount)owner.SetActivePane(cursor,true);else return;e.Handled=true;e.SuppressKeyPress=true;Invalidate();}
        protected override AccessibleObject CreateAccessibilityInstance(){return new GridAccess(this);}
        sealed class GridAccess:ControlAccessibleObject{readonly PaneGrid grid;internal GridAccess(PaneGrid g):base(g){grid=g;}public override int GetChildCount(){return 4;}public override AccessibleObject GetChild(int i){return i<0||i>3?null:new CellAccess(grid,i);}}
        sealed class CellAccess:AccessibleObject{readonly PaneGrid grid;readonly int i;internal CellAccess(PaneGrid g,int index){grid=g;i=index;}public override string Name{get{return grid.CellName(i);}}public override AccessibleRole Role{get{return AccessibleRole.PushButton;}}public override AccessibleObject Parent{get{return grid.AccessibilityObject;}}public override AccessibleStates State{get{return i>=grid.owner.PaneCount?AccessibleStates.Unavailable:AccessibleStates.Focusable|(i==grid.owner.ActivePaneIndex?AccessibleStates.Pressed:0);}}public override Rectangle Bounds{get{return grid.RectangleToScreen(grid.Cell(i));}}public override string DefaultAction{get{return "패널 선택 또는 열기";}}public override void DoDefaultAction(){if(i<grid.owner.PaneCount)grid.owner.SetActivePane(i,true);}}
        protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
    }
}
