using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Clip child HWNDs to the *inner* curve. Clipping only the parent window
    // leaves square child corners over the parent's antialiased border.
    internal static class RoundedSurface
    {
        sealed class ClipState
        {
            internal Size OwnerSize;
            internal Rectangle Bounds;
            internal float Radius,Inset;
            internal Region Shape;
            internal bool Busy;
        }
        static readonly ConditionalWeakTable<Control,ClipState> states=new ConditionalWeakTable<Control,ClipState>();
        internal static long Calls,Assignments;
        internal static void ClipChildren(Control owner,float radius,float inset)
        {
            Calls++;
            if(owner.IsDisposed||owner.Disposing||owner.Width<=2*inset||owner.Height<=2*inset)return;
            foreach(Control child in owner.Controls)
            {
                if(child.IsDisposed||child.Disposing||child.Width<1||child.Height<1)continue;
                var state=states.GetValue(child,delegate(Control control){var created=new ClipState();control.Disposed+=delegate{if(created.Shape!=null){created.Shape.Dispose();created.Shape=null;}};return created;});
                if(state.Busy||state.OwnerSize==owner.ClientSize&&state.Bounds==child.Bounds&&state.Radius==radius&&state.Inset==inset&&ReferenceEquals(state.Shape,child.Region))continue;
                using(var path=Palette.Round(new RectangleF(inset,inset,owner.Width-2*inset,owner.Height-2*inset),Math.Max(1,radius-inset)))
                using(var matrix=new Matrix())
                {
                    matrix.Translate(-child.Left,-child.Top);path.Transform(matrix);
                    var region=new Region(path);region.Intersect(child.ClientRectangle);
                    var old=child.Region;state.Busy=true;
                    try{child.Region=region;state.OwnerSize=owner.ClientSize;state.Bounds=child.Bounds;state.Radius=radius;state.Inset=inset;state.Shape=region;Assignments++;if(old!=null)old.Dispose();}
                    catch{region.Dispose();state.Shape=null;throw;}
                    finally{state.Busy=false;}
                }
            }
        }
    }
}
