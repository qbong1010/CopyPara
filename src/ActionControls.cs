using System;
using System.Drawing;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class ActionDockSurface:Panel
    {
        internal ActionDockSurface(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
        protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);RoundedSurface.ClipChildren(this,Height/2f,1);}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(Width>2&&Height>2){var old=Region;using(var p=Palette.Round(new RectangleF(0,0,Width,Height),Height/2f))Region=new Region(p);if(old!=null)old.Dispose();}}
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Palette.Address);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var p=Palette.Round(new RectangleF(.5f,.5f,Width-1,Height-1),Height/2f))using(var pen=new Pen(Palette.PanelEdge))e.Graphics.DrawPath(pen,p);}
    }
    internal sealed class ActionChoice:ComboBox
    {
        internal ActionChoice()
        {DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;FlatStyle=FlatStyle.Flat;BackColor=Palette.Address;ForeColor=Palette.Text;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        protected override void OnDrawItem(DrawItemEventArgs e)
        {using(var b=new SolidBrush((e.State&DrawItemState.Selected)!=0?Palette.ProjectTint:Palette.Address))e.Graphics.FillRectangle(b,e.Bounds);if(e.Index>=0)TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,e.Bounds,Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}
        protected override void OnPaint(PaintEventArgs e)
        {e.Graphics.Clear(Palette.Address);TextRenderer.DrawText(e.Graphics,SelectedIndex<0?"프린터를 선택하세요":Text,Font,new Rectangle(8,0,Math.Max(1,Width-30),Height),Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);TextRenderer.DrawText(e.Graphics,"▾",Font,new Rectangle(Width-25,0,22,Height),Palette.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);if(Focused)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(3,3,Width-6,Height-6),Palette.Text,Palette.Address);}
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
    }
    internal sealed class ActionOptionCell:DataGridViewComboBoxCell
    {
        protected override void Paint(Graphics g,Rectangle clip,Rectangle bounds,int row,DataGridViewElementStates state,object value,object formatted,string error,DataGridViewCellStyle style,DataGridViewAdvancedBorderStyle border,DataGridViewPaintParts parts)
        {
            using(var b=new SolidBrush((state&DataGridViewElementStates.Selected)!=0?style.SelectionBackColor:style.BackColor))g.FillRectangle(b,bounds);
            base.Paint(g,clip,bounds,row,state,value,formatted,error,style,border,DataGridViewPaintParts.Border);
            Color ink=(state&DataGridViewElementStates.Selected)!=0?style.SelectionForeColor:style.ForeColor;
            bool unavailable=Equals(Tag,"unavailable");TextRenderer.DrawText(g,unavailable?"—":Convert.ToString(formatted),style.Font,new Rectangle(bounds.X+5,bounds.Y,bounds.Width-23,bounds.Height),ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
            if(!unavailable)TextRenderer.DrawText(g,"▾",style.Font,new Rectangle(bounds.Right-20,bounds.Y,18,bounds.Height),Palette.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
        }
    }
    internal sealed class ActionCheckCell:DataGridViewCheckBoxCell
    {
        protected override void Paint(Graphics g,Rectangle clip,Rectangle bounds,int row,DataGridViewElementStates state,object value,object formatted,string error,DataGridViewCellStyle style,DataGridViewAdvancedBorderStyle border,DataGridViewPaintParts parts)
        {
            using(var b=new SolidBrush((state&DataGridViewElementStates.Selected)!=0?style.SelectionBackColor:style.BackColor))g.FillRectangle(b,bounds);base.Paint(g,clip,bounds,row,state,value,formatted,error,style,border,DataGridViewPaintParts.Border);
            var r=new Rectangle(bounds.X+(bounds.Width-13)/2,bounds.Y+(bounds.Height-13)/2,13,13);
            if(Equals(Tag,"unavailable")){TextRenderer.DrawText(g,"—",style.Font,bounds,Palette.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
            using(var p=new Pen(Palette.Muted))g.DrawRectangle(p,r);if(Equals(value,true))using(var p=new Pen(Palette.ProjectAccent,2))g.DrawLines(p,new[]{new Point(r.Left+2,r.Top+6),new Point(r.Left+5,r.Top+10),new Point(r.Left+11,r.Top+3)});
        }
    }
    internal sealed class ActionGridScroll:Control
    {
        readonly ScrollBar original;
        readonly bool vertical;
        bool dragging,hot;
        bool syncing;
        int grab;
        internal ActionGridScroll(ScrollBar bar)
        {
            original=bar;vertical=bar is VScrollBar;TabStop=false;AccessibleRole=AccessibleRole.ScrollBar;AccessibleName=vertical?"인쇄 파일 세로 스크롤":"인쇄 설정 가로 스크롤";
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            bar.Parent.Controls.Add(this);bar.VisibleChanged+=delegate{Sync();};bar.LocationChanged+=delegate{Sync();};bar.SizeChanged+=delegate{Sync();};bar.ValueChanged+=delegate{Invalidate();};bar.Parent.Layout+=delegate{Sync();};Sync();
        }
        void Sync(){if(IsDisposed||syncing)return;syncing=true;try{Visible=original.Visible&&!SystemInformation.HighContrast;if(Visible){Bounds=original.Bounds;if(Parent.Controls.GetChildIndex(this)!=0)BringToFront();Invalidate();}}finally{syncing=false;}}
        int Span {get{return vertical?Height:Width;}}
        int Maximum {get{return Math.Max(original.Minimum,original.Maximum-original.LargeChange+1);}}
        Rectangle Thumb
        {
            get{int length=Math.Max(18,(int)((Span-8)*(double)original.LargeChange/Math.Max(1,original.Maximum-original.Minimum+1)));length=Math.Min(Math.Max(1,Span-8),length);int at=4+(int)((Span-8-length)*(double)(original.Value-original.Minimum)/Math.Max(1,Maximum-original.Minimum));return vertical?new Rectangle((Width-(hot||dragging?7:5))/2,at,hot||dragging?7:5,length):new Rectangle(at,(Height-(hot||dragging?7:5))/2,length,hot||dragging?7:5);}
        }
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Palette.Surface);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var p=Palette.Round(Thumb,Tokens.RadiusThumb))using(var b=new SolidBrush(Palette.Mix(Palette.Surface,Palette.Text,hot||dragging?55:30)))e.Graphics.FillPath(b,p);}
        protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;var r=Thumb;int at=vertical?e.Y:e.X;grab=r.Contains(e.Location)?at-(vertical?r.Top:r.Left):(vertical?r.Height:r.Width)/2;dragging=true;Capture=true;MoveTo(at);}
        protected override void OnMouseMove(MouseEventArgs e){if(dragging)MoveTo(vertical?e.Y:e.X);base.OnMouseMove(e);}
        protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;Invalidate();base.OnMouseUp(e);}
        void MoveTo(int at){var r=Thumb;int length=vertical?r.Height:r.Width;int available=Math.Max(1,Span-8-length);int value=original.Minimum+(int)((Maximum-original.Minimum)*Math.Max(0,Math.Min(available,at-grab-4))/(double)available);original.Value=Math.Max(original.Minimum,Math.Min(Maximum,value));Invalidate();}
    }
}
