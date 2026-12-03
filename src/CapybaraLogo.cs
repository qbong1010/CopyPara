using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal sealed class CapybaraLogo:Control
    {
        internal CapybaraLogo(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);AccessibleRole=AccessibleRole.Graphic;}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Background);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            float side=System.Math.Min(Width-8,Height-8);if(side<1)return;
            e.Graphics.TranslateTransform((Width-side)/2,(Height-side)/2);e.Graphics.ScaleTransform(side/28f,side/28f);
            using(var path=new GraphicsPath())
            {
                path.AddBezier(3,25,2,19,2,13,6,9);path.AddBezier(6,9,4,2,10,1,12,7);
                path.AddBezier(12,7,17,6,20,8,22,11);path.AddBezier(22,11,27,12,28,16,27,20);
                path.AddBezier(27,20,25,24,18,23,16,23);path.AddLine(16,23,15,27);path.AddLine(15,27,3,27);path.CloseFigure();
                using(var fill=new SolidBrush(Palette.Text))e.Graphics.FillPath(fill,path);
            }
            using(var cut=new SolidBrush(Palette.Background)){e.Graphics.FillEllipse(cut,16,12,2,2);e.Graphics.FillEllipse(cut,24,17,1.5f,1.5f);}
        }
    }
}
