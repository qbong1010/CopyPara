using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // ── Design tokens ─────────────────────────────────────────────────────
    // Values live in design/tokens.json; build.ps1 generates src/Tokens.g.cs
    // (const fields, no JSON at run time). This half keeps the theme-dependent
    // lookups. Owner-drawn chrome reads only tokens; the Shell file list keeps
    // its own metrics and only consumes the colour tokens.
    internal static partial class Tokens
    {
        // U() base: layout px are written against FontBody, so changing the body
        // size in tokens.json does not rescale the chrome.
        internal static int Scale(int value,Font font){return (int)Math.Round(value*font.SizeInPoints/FontBody);}
    }
    // UI typeface: Segoe UI Variable (Windows 11) → Segoe UI → 맑은 고딕.
    // Hangul is supplied by the system FontLink (Segoe UI* → Malgun Gothic) through
    // GDI TextRenderer, which every UI label and owner-drawn control here uses.
    internal static class UiFonts
    {
        static readonly string text=Resolve("Segoe UI Variable Text","Segoe UI","맑은 고딕");
        static readonly string display=Resolve("Segoe UI Variable Display","Segoe UI","맑은 고딕");
        static string Resolve(params string[] names)
        {
            foreach(string name in names)
                try{using(var probe=new Font(name,9f))if(string.Equals(probe.Name,name,StringComparison.OrdinalIgnoreCase))return name;}catch(ArgumentException){}
            return SystemFonts.MessageBoxFont.Name;
        }
        internal static string Family{get{return text;}}
        internal static string DisplayFamily{get{return display;}}
        internal static Font Create(float points,FontStyle style=FontStyle.Regular){return new Font(text,points,style);}
        internal static Font Title(float points,FontStyle style=FontStyle.Regular){return new Font(display,points,style);}
        // A token size relative to a control's own Font (FontBody basis), cached per size, so it
        // follows DPI and synthetic scaling the same way the control font does.
        internal static Font Relative(ref Font cache,Font basis,float points,FontStyle style)
        {
            float size=basis.SizeInPoints*points/Tokens.FontBody;
            if(cache==null||Math.Abs(cache.SizeInPoints-size)>.01f||cache.Style!=style||cache.FontFamily.Name!=basis.FontFamily.Name){if(cache!=null)cache.Dispose();cache=new Font(basis.FontFamily,size,style);}
            return cache;
        }
    }

    internal static partial class Palette
    {
        internal static bool IsDark=true;internal static int Version;internal static string ThemeName{get{return IsDark?"dark":"light";}}
        internal static void SetTheme(string name){bool dark=!string.Equals(name,"light",StringComparison.OrdinalIgnoreCase);if(dark!=IsDark){IsDark=dark;Version++;}}
        static Color Pick(int dark,int light,Color contrast){return SystemInformation.HighContrast?contrast:Hex(IsDark?dark:light);}
        static int Pct(int dark,int light){return IsDark?dark:light;}
        static Color Hex(int rgb){return Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);}
        //                                          tokens.json colors.dark / colors.light         High contrast
        public static Color Background{get{return Pick(Tokens.Dark.Background,Tokens.Light.Background,SystemColors.Window);}}   // --canvas
        public static Color Surface{get{return Pick(Tokens.Dark.Surface,Tokens.Light.Surface,SystemColors.Window);}}            // --panel
        internal static Color Address{get{return Pick(Tokens.Dark.Address,Tokens.Light.Address,SystemColors.Window);}}         // --address
        public static Color Hover{get{return Pick(Tokens.Dark.Hover,Tokens.Light.Hover,SystemColors.Control);}}                 // --hover
        public static Color Line{get{return Pick(Tokens.Dark.Line,Tokens.Light.Line,SystemColors.WindowFrame);}}                // --line
        public static Color Text{get{return Pick(Tokens.Dark.Text,Tokens.Light.Text,SystemColors.WindowText);}}                 // --text
        public static Color Muted{get{return Pick(Tokens.Dark.Muted,Tokens.Light.Muted,SystemColors.WindowText);}}              // --muted
        public static Color Accent{get{return Pick(Tokens.Dark.Accent,Tokens.Light.Accent,SystemColors.Highlight);}}            // --accent
        // Pressed tool / current place: color-mix(accent 14%, panel).
        public static Color Selected{get{return SystemInformation.HighContrast?SystemColors.Highlight:Mix(Surface,Accent,Pct(Tokens.MixSelectedDark,Tokens.MixSelectedLight));}}
        static Color projectColor=Hex(Tokens.ProjectDefault);
        internal static Color ProjectColor{get{return projectColor;}set{if(projectColor.ToArgb()!=value.ToArgb()){projectColor=value;Version++;}}}
        // Opt-in: follow the Windows accent colour instead of the project colour.
        static bool useSystemAccent;
        internal static bool UseSystemAccent{get{return useSystemAccent;}set{if(useSystemAccent!=value){useSystemAccent=value;Version++;}}}
        internal static Color Mix(Color a,Color b,int percent){return Color.FromArgb((a.R*(100-percent)+b.R*percent)/100,(a.G*(100-percent)+b.G*percent)/100,(a.B*(100-percent)+b.B*percent)/100);}
        static double Linear(byte v){double s=v/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}
        static double Luminance(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
        internal static Color AccentFor(Color color){if(SystemInformation.HighContrast)return SystemColors.Highlight;Color c=color;double background=Luminance(Address);for(int i=0;i<Tokens.ContrastSteps;i++){double y=Luminance(c);if((Math.Max(y,background)+.05)/(Math.Min(y,background)+.05)>=Tokens.ContrastTarget)break;c=Mix(c,IsDark?Color.White:Color.Black,Tokens.ContrastStep);}return c;}
        static int accentVersion=-1;static bool accentContrast;static Color accent;
        internal static Color ProjectAccent{get{if(accentVersion!=Version||accentContrast!=SystemInformation.HighContrast){Color source=ProjectColor;Color system;if(useSystemAccent&&Win11.TryGetSystemAccent(out system))source=system;accent=AccentFor(source);accentVersion=Version;accentContrast=SystemInformation.HighContrast;}return accent;}}
        internal static void SystemAccentChanged(){if(useSystemAccent)Version++;}
        internal static Color ProjectTint{get{return SystemInformation.HighContrast?SystemColors.Control:Mix(Surface,ProjectAccent,Pct(Tokens.MixProjectTintDark,Tokens.MixProjectTintLight));}}
        internal static Color HeaderSurface{get{return Surface;}}
        internal static Color RowHover{get{return Mix(Surface,Text,Pct(Tokens.MixRowHoverDark,Tokens.MixRowHoverLight));}}
        internal static Color InactiveText{get{return Mix(Text,Surface,Tokens.MixInactiveText);}}
        internal static Color SelectionActive{get{return Mix(Surface,ProjectAccent,Pct(Tokens.MixSelectionActiveDark,Tokens.MixSelectionActiveLight));}}
        internal static Color SelectionInactive{get{return Hex(IsDark?Tokens.Dark.SelectionInactive:Tokens.Light.SelectionInactive);}}   // --inactive
        internal static Color SelectionEdge{get{return ProjectAccent;}}
        internal static Color SelectionIdleEdge{get{return Hex(IsDark?Tokens.Dark.SelectionIdleEdge:Tokens.Light.SelectionIdleEdge);}}
        internal static Color SelectionMark{get{return ProjectAccent;}}
        internal static Color PanelEdge{get{return Line;}}
        internal static Color CardLine{get{return Pick(Tokens.Dark.CardLine,Tokens.Light.CardLine,SystemColors.WindowFrame);}}
        internal static Color SidebarSelected{get{return Pick(Tokens.Dark.SidebarSelected,Tokens.Light.SidebarSelected,SystemColors.Highlight);}}
        internal static Color PanelActiveEdge{get{return ProjectAccent;}}
        // Accent chip (pane number, "패널 N"): color-mix(accent 13%, panel).
        internal static Color ChipFill{get{return SystemInformation.HighContrast?SystemColors.Highlight:Mix(Surface,ProjectAccent,Tokens.MixChip);}}
        internal static Color ChipInk{get{return SystemInformation.HighContrast?SystemColors.HighlightText:ProjectAccent;}}
        // Icons sit one step quieter than labels (Onlook: muted icon, text colour label).
        internal static Color QuietIcon(Color ink){return Mix(ink,Muted,Tokens.MixQuietIcon);}
        // Resting colour of secondary pane-header icons: still >= 3:1 on the card, quieter than Muted.
        internal static Color FaintIcon{get{return SystemInformation.HighContrast?SystemColors.ControlText:Mix(Surface,Muted,Tokens.MixFaintIcon);}}
        // Overlay scrollbar thumb ink and its rest/hot alpha.
        internal static Color ScrollInk{get{return Hex(IsDark?Tokens.Dark.ScrollInk:Tokens.Light.ScrollInk);}}
        internal static int ScrollAlpha(bool hot){return hot?Pct(Tokens.ScrollAlphaHotDark,Tokens.ScrollAlphaHotLight):Pct(Tokens.ScrollAlphaRestDark,Tokens.ScrollAlphaRestLight);}
        internal static double Contrast(Color a,Color b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
        // Pane identity on the header chip: an inactive chip is the quiet Address chip tinted toward
        // the pane colour; its label stays Muted unless the tint drops it under the text contrast target.
        internal static Color PaneChipFill(Color pane){return SystemInformation.HighContrast?SystemColors.Control:Mix(Address,pane,Pct(Tokens.MixPaneChipDark,Tokens.MixPaneChipLight));}
        internal static Color PaneChipInk(Color fill){return SystemInformation.HighContrast?SystemColors.ControlText:Contrast(Muted,fill)>=Tokens.ContrastTarget?Muted:Text;}
        // The 3 px stripe at the chip's left edge: the pane colour moved toward white (dark) or black (light)
        // until it separates from the chip fill at the non-text 3:1 target (pastel orange on light needs it).
        internal static Color PaneStripe(Color pane,Color fill){if(SystemInformation.HighContrast)return SystemColors.ControlText;Color c=Color.FromArgb(255,pane);for(int i=0;i<Tokens.ContrastSteps&&Contrast(c,fill)<Tokens.PaneStripeContrast;i++)c=Mix(c,IsDark?Color.White:Color.Black,Tokens.ContrastStep);return c;}
        // Owned-window body that sits between canvas and panel (Quick Drop chrome).
        internal static Color RaisedBackground{get{return Mix(Surface,Background,Tokens.MixRaisedBackground);}}
        // Pane identity colours offered by default and in the colour picker.
        internal static readonly Color[] PaneColors={Hex(Tokens.Pane1),Hex(Tokens.Pane2),Hex(Tokens.Pane3),Hex(Tokens.Pane4)};
        internal static Color NewProjectColor{get{return PaneColors[1];}}
        public static void DrawGlyph(Graphics graphics, string glyph, Rectangle bounds, Color color)
        { UiIcons.Draw(graphics, glyph, bounds, color); }
        internal static GraphicsPath Round(RectangleF r,float radius){var p=new GraphicsPath();float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));if(r.Width<=0||r.Height<=0)return p;if(d<=0){p.AddRectangle(r);return p;}p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}

        internal static void LoadPreference()
        {
            SetTheme("dark");try{if(File.Exists(ExplorerForm.SettingsReadPath)){var s=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(ExplorerForm.SettingsReadPath));object value;if(s!=null&&s.TryGetValue("Theme",out value))SetTheme(value as string);if(s!=null&&s.TryGetValue("SystemAccent",out value)&&value is bool)UseSystemAccent=(bool)value;}}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        }
    }
    public sealed partial class ExplorerForm
    {
        internal string CurrentTheme{get{return Palette.ThemeName;}}
        void InitializeThemeChoice()
        {
            ApplyAppTheme();
        }
        // Theme choices live in the toolbar's "..." menu (ShowMoreMenu).
        void AddThemeItems(ContextMenuStrip menu)
        {
            foreach(string name in new[]{"dark","light"})
            {
                string selected=name;var item=new ToolStripMenuItem(name=="dark"?"다크 테마":"라이트 테마"){Checked=Palette.ThemeName==name};
                item.Click+=delegate{BeginInvoke((MethodInvoker)delegate{if(!IsDisposed)SetAppTheme(selected);});};menu.Items.Add(item);
            }
            // Advanced, off by default: project colour stays the accent unless chosen here.
            var accentItem=new ToolStripMenuItem("Windows 강조색 사용"){AccessibleName="Windows 강조색을 프로젝트 강조색 대신 사용",Checked=Palette.UseSystemAccent,Enabled=Win11.CornersSupported&&!SystemInformation.HighContrast};
            accentItem.Click+=delegate{BeginInvoke((MethodInvoker)delegate{if(!IsDisposed)SetSystemAccent(!Palette.UseSystemAccent);});};menu.Items.Add(accentItem);
        }
        internal bool UsesSystemAccent{get{return Palette.UseSystemAccent;}}
        internal void SetSystemAccent(bool on){Palette.UseSystemAccent=on;ApplyAppTheme();UpdateState();SavePaneSettings();if(IsHandleCreated)Native.RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x585);}
        internal void SetAppTheme(string name){Palette.SetTheme(name);ApplyAppTheme();UpdateState();SavePaneSettings();if(IsHandleCreated)Native.RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x585);}
        void ThemeControl(Control c,bool inSidebar,bool inCaption)
        {
            inSidebar=inSidebar||c==sidebar;inCaption=inCaption||c==Caption;
            if(c is TabControl||c is TabPage){foreach(Control child in c.Controls)ThemeControl(child,inSidebar,inCaption);c.Invalidate();return;}
            if(!(c is PanelDot)&&!(c is ExplorerPane))
            {
                if(c is Label)c.BackColor=Color.Transparent;
                else c.BackColor=c==crumbs||c==address||c==addressBox||c==addressContent||c==addressEdit?Palette.Address:c==searchBox||c==searchText?Palette.Address:(inSidebar||inCaption||c is SplitContainer||c==workspace||OnCanvas(c))?Palette.Background:Palette.Surface;
            }
            c.ForeColor=c==metadata||c==subtitle||c==status||c.AccessibleName=="창 제목"||c is Label&&c.Font.SizeInPoints<=Tokens.FontCaption+.05F?Palette.Muted:Palette.Text;
            foreach(Control child in c.Controls)ThemeControl(child,inSidebar,inCaption);c.Invalidate();
        }
        void ApplyAppTheme()
        {
            if(IsDisposed)return;SuspendLayout();try{ThemeControl(this,false,false);RecolorCrumbs();BackColor=Palette.Background;PaintPaneHeaders();}
            finally{ResumeLayout(false);}
            foreach(var project in projects)foreach(var pane in project.Panes)foreach(TabPage page in pane.Tabs.TabPages){var host=page.Tag as ExplorerHost;if(host!=null&&!host.IsDisposed){page.BackColor=Palette.Surface;host.RefreshPaletteNow();}}
            if(sidebarScroll!=null)sidebarScroll.Update();ApplyDwmTheme();Invalidate(true);
            PlaceActionDock();if(quickDrop!=null&&!quickDrop.IsDisposed)quickDrop.ApplyPalette();
            if(productOverlay!=null)productOverlay.ApplyPalette();
            foreach(Form owned in Application.OpenForms){var tool=owned as DarkToolWindow;if(tool!=null&&tool.Owner==this&&!tool.IsDisposed)tool.ApplyWindowPalette();}
            if(resourceMonitor!=null&&!resourceMonitor.IsDisposed)resourceMonitor.ApplyPalette();
        }
        void ApplyDwmTheme()
        {
            if(!IsHandleCreated)return;
            // High contrast: hand caption colours and corners back to the system.
            if(SystemInformation.HighContrast){try{int reset=unchecked((int)0xFFFFFFFF);Native.DwmSetWindowAttribute(Handle,35,ref reset,4);Native.DwmSetWindowAttribute(Handle,36,ref reset,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}Win11.ApplyFrame(Handle,Win11.CornerRound,null);frameApplied=false;return;}
            try{int value=Palette.IsDark?1:0;Native.DwmSetWindowAttribute(Handle,20,ref value,4);Color c=Palette.Background;value=c.R|c.G<<8|c.B<<16;Native.DwmSetWindowAttribute(Handle,35,ref value,4);c=Palette.Text;value=c.R|c.G<<8|c.B<<16;Native.DwmSetWindowAttribute(Handle,36,ref value,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            // Corner and border do not change with the theme; re-sending them makes DWM rebuild the frame.
            if(!frameApplied){Win11.ApplyFrame(Handle,Win11.CornerRound,null);frameApplied=true;}
        }
        bool frameApplied;
        protected override void OnHandleDestroyed(EventArgs e){frameApplied=false;base.OnHandleDestroyed(e);}
        protected override void OnSystemColorsChanged(EventArgs e){base.OnSystemColorsChanged(e);if(moreButton!=null&&IsHandleCreated&&!IsDisposed)BeginInvoke((MethodInvoker)delegate{if(!IsDisposed)ApplyAppTheme();});}
    }
}
