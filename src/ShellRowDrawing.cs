using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed partial class ShellDarkView
    {
        readonly Font numberFont=new Font("Consolas",9F);
        readonly Font badgeFont=new Font("Segoe UI",7F,FontStyle.Regular);
        readonly Dictionary<string,int> badgeWidths=new Dictionary<string,int>();
        readonly ShellFileIcons shellIcons=new ShellFileIcons();
        internal int OverlayRowsPainted;
        Bitmap documentIcon,folderIcon;int iconColor;float iconScale;
        void PrepareLineIcons(float scale)
        {
            if(documentIcon!=null&&iconScale==scale&&iconColor==Palette.Muted.ToArgb())return;
            ReleaseLineIcons();iconScale=scale;iconColor=Palette.Muted.ToArgb();int side=(int)Math.Ceiling(20*scale);
            documentIcon=new Bitmap(side,side);folderIcon=new Bitmap(side,side);
            foreach(bool folder in new[]{false,true})using(var g=Graphics.FromImage(folder?folderIcon:documentIcon)){g.SmoothingMode=SmoothingMode.AntiAlias;LineIcon(g,new RectangleF(2*scale,2*scale,16*scale,16*scale),folder,Palette.Muted);}
        }
        void ReleaseLineIcons(){if(documentIcon!=null)documentIcon.Dispose();if(folderIcon!=null)folderIcon.Dispose();documentIcon=folderIcon=null;}
        // Shell never shows these extensions (NeverShowExt), whatever the folder option says.
        static bool HiddenExtension(string name){string ext=Extension(name);return ext==".lnk"||ext==".url"||ext==".pif"||ext==".appref-ms"||ext==".website";}
        static string Extension(string name){try{return Path.GetExtension(name).ToLowerInvariant();}catch(ArgumentException){return "";}}
        static string DateLabel(string value,bool compact){if(compact)return CompactDate(value);DateTime parsed;string clean=(value??"").Replace("\u200e","").Replace("\u200f","");if(DateTime.TryParse(clean,out parsed)||DateTime.TryParse(clean,CultureInfo.GetCultureInfo("ko-KR"),DateTimeStyles.AllowWhiteSpaces,out parsed))return parsed.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);return value;}
        void LineIcon(Graphics g,RectangleF r,bool folder,Color ink)
        {
            using(var p=new Pen(ink,1.5f*Scale)){p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
                float x=r.Left,y=r.Top,w=r.Width,h=r.Height;
                if(folder){g.DrawLines(p,new[]{new PointF(x,y+h*.22f),new PointF(x+w*.38f,y+h*.22f),new PointF(x+w*.52f,y+h*.38f),new PointF(x+w,y+h*.38f),new PointF(x+w,y+h),new PointF(x,y+h),new PointF(x,y+h*.22f)});}
                else{g.DrawLines(p,new[]{new PointF(x+w*.65f,y),new PointF(x,y),new PointF(x,y+h),new PointF(x+w,y+h),new PointF(x+w,y+h*.3f),new PointF(x+w*.65f,y),new PointF(x+w*.65f,y+h*.3f),new PointF(x+w,y+h*.3f)});g.DrawLine(p,x+w*.25f,y+h*.55f,x+w*.75f,y+h*.55f);g.DrawLine(p,x+w*.25f,y+h*.76f,x+w*.62f,y+h*.76f);}
            }
        }
        void PaintDetailsTail(Graphics g,RECT client,int headerBottom)
        {
            // Native editing/state-image rows still need the same empty backdrop.
            // Never cover uncached rows or an enabled Shell group view.
            int tail=knownItemCount==0?headerBottom:knownItemCount>0&&items.ContainsKey(knownItemCount-1)?RectMessage(ListWindow,0x100E,knownItemCount-1,0).Bottom:client.Bottom;
            if(tail>=headerBottom&&tail<client.Bottom)using(var b=new SolidBrush(Palette.Surface))g.FillRectangle(b,0,tail,client.Right,client.Bottom-tail);
        }
        void PaintDetailsRows(IntPtr dc)
        {
            RECT client;GetClientRect(ListWindow,out client);IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);RECT head;GetClientRect(header,out head);
            int count=Native.SendMessage(header,0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32();if(count<1)return;
            var columns=new RECT[count];for(int c=0;c<count;c++)columns[c]=ColumnRect(c);
            float s=Scale;PrepareLineIcons(s);int pad=(int)Math.Round(13*s),painted=0,overlays=0;bool focused=GetFocus()==ListWindow;
            using(var g=Graphics.FromHdc(dc))
            {
                g.SetClip(new Rectangle(0,head.Bottom,client.Right,Math.Max(0,client.Bottom-head.Bottom)));g.SmoothingMode=SmoothingMode.None;
                foreach(var entry in items)
                {
                    RECT row=RectMessage(ListWindow,0x100E,entry.Key,0);if(row.Bottom<=head.Bottom||row.Top>=client.Bottom)continue;
                    bool selected=(Native.SendMessage(ListWindow,0x102C,new IntPtr(entry.Key),new IntPtr(2)).ToInt32()&2)!=0;
                    var whole=Rectangle.FromLTRB(columns[0].Left,row.Top,Math.Max(columns[count-1].Right,columns[0].Right),row.Bottom);
                    using(var b=new SolidBrush(Palette.Surface))g.FillRectangle(b,whole);
                    if(selected||entry.Key==hoverRow){g.SmoothingMode=SmoothingMode.AntiAlias;var fill=RectangleF.FromLTRB(whole.Left+4*s,whole.Top+2*s,whole.Right-4*s,whole.Bottom-2*s);using(var path=Palette.Round(fill,6*s))using(var b=new SolidBrush(selected?(PaneActive?Palette.SelectionActive:Palette.SelectionInactive):Palette.RowHover))g.FillPath(b,path);g.SmoothingMode=SmoothingMode.None;}
                    if(selected&&focused){using(var b=new SolidBrush(PaneActive?Palette.ProjectAccent:Palette.Muted))g.FillRectangle(b,whole.Left+6*s,whole.Top+whole.Height/2-3*s,2*s,6*s);}
                    if(focused&&(Native.SendMessage(ListWindow,0x102C,new IntPtr(entry.Key),new IntPtr(1)).ToInt32()&1)!=0){var focusRect=whole;focusRect.Inflate(-(int)(4*s),-(int)(2*s));using(var p=new Pen(Palette.SelectionEdge,1)){p.DashStyle=DashStyle.Dot;g.DrawRectangle(p,focusRect);}}
                    var item=entry.Value;var name=Rectangle.FromLTRB(columns[0].Left,row.Top,columns[0].Right,row.Bottom);string ext=Extension(item.Text);
                    int icon=(int)Math.Round(18*s);var imageBounds=new Rectangle(name.Left+pad-(int)(2*s),name.Top+(name.Height-icon)/2,icon,icon);
                    // Image, overlay (shortcut arrow, sync state) and cut state are read live: the Shell fills a
                    // shortcut's target icon and its overlay asynchronously, after the cached text.
                    var live=new ITEM{mask=2|8,index=entry.Key,stateMask=0xF04,image=item.Image};GetItem(ListWindow,0x104B,IntPtr.Zero,ref live);uint state=live.state&0xF04;
                    if(!shellIcons.Draw(g,Native.SendMessage(ListWindow,0x1002,new IntPtr(1),IntPtr.Zero),live.image,imageBounds,item.IsFolder?"":ext,state))g.DrawImage(item.IsFolder?folderIcon:documentIcon,imageBounds);
                    if((state&0xF00)!=0)overlays++;
                    int badgeWidth=0;bool badge=!item.IsFolder&&(ext==".dwg"||ext==".xls"||ext==".ppt"||ext==".doc"||ext==".xlsx"||ext==".hwpx"||ext==".pdf"||ext==".docx"||ext==".hwp"||ext==".pptx")&&name.Width>210*s;
                    string text=item.Text;
                    if(badge){int measured;if(!badgeWidths.TryGetValue(ext,out measured)){measured=TextRenderer.MeasureText(ext.Substring(1).ToUpperInvariant(),badgeFont,Size.Empty,TextFormatFlags.NoPadding).Width;badgeWidths[ext]=measured;}badgeWidth=Math.Max((int)(37*s),measured+(int)(12*s));text=text.Substring(0,text.Length-ext.Length);var r=new Rectangle(name.Right-pad-badgeWidth,name.Top+(name.Height-(int)(18*s))/2,badgeWidth,(int)(18*s));Color hue=ext==".dwg"?Color.FromArgb(126,147,164):ext==".xlsx"?Color.FromArgb(121,157,135):ext==".pdf"?Color.FromArgb(168,132,131):Color.FromArgb(144,140,165);using(var path=Palette.Round(r,4*s))using(var b=new SolidBrush(Palette.Mix(Palette.Surface,hue,Palette.IsDark?23:14)))g.FillPath(b,path);TextRenderer.DrawText(g,ext.Substring(1).ToUpperInvariant(),badgeFont,r,Palette.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.PreserveGraphicsClipping);}
                    var label=new Rectangle(name.Left+pad+icon+(int)(10*s),name.Top,Math.Max(0,name.Width-2*pad-icon-(int)(10*s)-(badge?badgeWidth+(int)(8*s):0)),name.Height);
                    if(item.FittedWidth!=label.Width){item.Fitted=MiddleName(text,itemFont,label.Width);item.FittedWidth=label.Width;}
                    TextRenderer.DrawText(g,item.Fitted,itemFont,label,PaneActive?Palette.Text:Palette.InactiveText,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsClipping);
                    for(int c=1;c<count;c++)
                    {
                        var cell=Rectangle.FromLTRB(columns[c].Left,row.Top,columns[c].Right,row.Bottom);if(cell.Width<1||cell.Right<=0||cell.Left>=client.Right)continue;
                        cell.Inflate(-pad,0);
                        string value=c==1?(density==1?item.ShortDate:item.WideDate):item.Columns!=null&&c<item.Columns.Length?item.Columns[c]:"";
                        TextRenderer.DrawText(g,value,c==1?numberFont:itemFont,cell,Palette.Muted,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsClipping|(c==1||c==3?TextFormatFlags.Right:0));
                    }
                    painted++;
                }
                // Shell can retain a white sorted-column tail below a short list.
                // Cover only proven empty space, never pending or uncached rows.
                PaintDetailsTail(g,client,head.Bottom);
            }
            PaintedNameRows=painted;OverlayRowsPainted=overlays;if(painted>0&&NamesPainted!=null)NamesPainted();
        }
    }
}
