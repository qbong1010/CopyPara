using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    public sealed class ProjectContact
    {
        public string Role="", Name="", Email="", Phone="";
        public override string ToString(){return (Role+" · "+Name).Trim(' ','·');}
    }
    public sealed class WorkspacePreset
    {
        public int Count=1, ActivePane;
        public double[] Ratios;
        public string[] Names;
        public int[] Colors, Selected;
        public string[][] Paths;
        public TabSnapshot[][] ViewStates;
    }
    public sealed class ProjectMilestone
    {
        public string Id=Guid.NewGuid().ToString("N"), Name="단계", Date="";
        public WorkspacePreset Preset;
    }
    public sealed class ProjectManagement
    {
        public string Start="", End="", Currency="KRW";
        public decimal? Amount;
        public List<ProjectContact> Contacts=new List<ProjectContact>();
        public List<ProjectMilestone> Milestones=new List<ProjectMilestone>();
        public string[] Roots=new string[0];
        public WorkspacePreset Undo;
        public string Endpoint="http://127.0.0.1:11434", Model="";
        public string AiProvider="ollama";
        public string CodexModel="",ClaudeModel="";
        public void Normalize()
        {
            Contacts=(Contacts??new List<ProjectContact>()).Where(c=>c!=null).Take(30).ToList();
            Milestones=(Milestones??new List<ProjectMilestone>()).Where(c=>c!=null).Take(24).ToList();
            Roots=(Roots??new string[0]).Where(s=>!string.IsNullOrWhiteSpace(s)).Take(16).ToArray();
            Endpoint=Endpoint??"http://127.0.0.1:11434";Model=Model??"";
            if(!new[]{"ollama","codex","claude"}.Contains(AiProvider))AiProvider="ollama";
        }
        internal static T Copy<T>(T value){var json=new JavaScriptSerializer();return json.Deserialize<T>(json.Serialize(value));}
        internal static bool DateValue(string value,out DateTime date){return DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date);}
        internal string Schedule(DateTime today)
        {
            DateTime start,end;if(!DateValue(Start,out start)||!DateValue(End,out end)||end<start)return "기간 미입력";
            int days=(end-today.Date).Days;
            int pct=end==start?(today.Date<end?0:100):(int)Math.Max(0,Math.Min(100,(today.Date-start).TotalDays/(end-start).TotalDays*100));
            return (today.Date<start?"아직 시작 전":today.Date>end?"종료": "진행 중")+" · "+pct+"% · "+(days>0?"D−"+days:days==0?"D-Day":"D+"+(-days));
        }
    }
    public sealed partial class ExplorerForm
    {
        ProductOverlay productOverlay;
        Control overlayReturn;
        bool overlayReturnShell;
        internal ProductOverlay ProductOverlay {get{return productOverlay;}}
        internal ProjectManagement Management {get{return currentProject.State.Management;}}
        void InitializeProductOverlays()
        {
            SizeChanged+=delegate{PlaceProductOverlay();};
            FormClosed+=delegate{CloseProductOverlay(false);};
        }
        internal void OpenManagement(){OpenProductOverlay(false);}
        internal void PlaceOverlayAfterDrag(){PlaceProductOverlay();}
        internal void OpenAssistant(){OpenProductOverlay(true);}
        void OpenProductOverlay(bool assistant)
        {
            if(ActiveHost!=null&&ActiveHost.HasEditWindow||quickDrop!=null&&quickDrop.IsDragging){ActionNotice("이름 편집이나 드래그를 마친 뒤 보조 창을 여세요.");return;}
            CloseProductOverlay(false);HideActionDock();if(quickDrop!=null&&quickDrop.Visible)quickDrop.Dismiss();
            overlayReturn=ActiveControl;
            IntPtr focused=FocusWindow();overlayReturnShell=ActiveHost!=null&&(focused==ActiveHost.Handle||Native.IsChild(ActiveHost.Handle,focused));
            productOverlay=assistant?(ProductOverlay)new AssistantOverlay(this):(ProductOverlay)new ManagementDrawer(this);
            Controls.Add(productOverlay);PlaceProductOverlay();productOverlay.BringToFront();productOverlay.SelectFirst();
        }
        void PlaceProductOverlay()
        {
            if(productOverlay==null||productOverlay.IsDisposed)return;
            float dpi=DeviceDpi/96f;int gap=(int)Math.Round(8*dpi),top=projectIndex==null?(int)Math.Round(44*dpi):PointToClient(projectIndex.PointToScreen(new Point(0,projectIndex.Height))).Y+gap;
            int width=Math.Min(ClientSize.Width-gap*2,(int)Math.Round((productOverlay is AssistantOverlay?650:360)*dpi));
            var area=new Rectangle(gap,top,Math.Max(100,ClientSize.Width-gap*2),Math.Max(160,ClientSize.Height-top-gap));
            if(productOverlay.UserPlaced)productOverlay.Constrain(area);else productOverlay.Bounds=new Rectangle(ClientSize.Width-width-gap,top,width,area.Height);productOverlay.BringToFront();
        }
        internal void CloseProductOverlay(bool focus)
        {
            var old=productOverlay;if(old==null)return;productOverlay=null;Controls.Remove(old);old.Dispose();
            if(focus&&!IsDisposed){if(overlayReturnShell&&ActiveHost!=null)FocusWhenReady(ActiveHost);else if(overlayReturn!=null&&!overlayReturn.IsDisposed&&overlayReturn.CanFocus)overlayReturn.Focus();else if(ActiveHost!=null)FocusWhenReady(ActiveHost);else projectIndex.Focus();}
        }
        internal WorkspacePreset CapturePreset()
        {return CapturePreset(false);}
        internal WorkspacePreset CapturePreset(bool includeViewState)
        {
            CaptureProject(currentProject);var s=currentProject.State;
            return new WorkspacePreset{Count=s.Count,ActivePane=s.ActivePane,Ratios=s.Ratios.ToArray(),Names=s.Names.ToArray(),Colors=s.Colors.ToArray(),Selected=s.Selected.ToArray(),Paths=s.Tabs.Select(t=>t.Select(x=>x.Path).ToArray()).ToArray(),ViewStates=includeViewState?ProjectManagement.Copy(s.Tabs):null};
        }
        internal bool SaveManagement(string id,ProjectManagement value)
        {
            if(id!=CurrentProjectId)return false;var before=Management;currentProject.State.Management=value;
            if(SavePaneSettings())return true;currentProject.State.Management=before;return false;
        }
        internal bool ApplyMilestone(string id,ProjectMilestone step,bool undo)
        {
            if(id!=CurrentProjectId||step==null||step.Preset==null)return false;
            if(panes.Any(p=>p.Tabs.TabPages.Cast<TabPage>().Any(t=>t.Tag is ExplorerHost&&(((ExplorerHost)t.Tag).IsBusy||((ExplorerHost)t.Tag).HasEditWindow))))return false;
            WorkspacePreset layout=ProjectManagement.Copy(step.Preset),before=CapturePreset(true);
            Management.Undo=before;if(!SavePaneSettings())return false;
            CancelVisibleOpen();changingProject=true;workspace.SuspendLayout();
            try
            {
                for(int i=0;i<4;i++)
                {
                    var p=panes[i];foreach(TabPage page in p.Tabs.TabPages.Cast<TabPage>().ToArray()){tabStates.Remove(page);var h=page.Tag as ExplorerHost;if(h!=null)h.Dispose();page.Dispose();}p.Tabs.TabPages.Clear();
                    if(layout.Names!=null&&i<layout.Names.Length)p.PaneName=SafeName(layout.Names[i],"패널 "+(i+1),32);
                    if(layout.Colors!=null&&i<layout.Colors.Length)p.PaneColor=Color.FromArgb(layout.Colors[i]);
                    if(layout.Paths!=null&&i<layout.Paths.Length&&layout.Paths[i]!=null)
                    {
                        int tab=0;foreach(string path in layout.Paths[i].Take(128))
                        {
                            TabSnapshot view=layout.ViewStates!=null&&i<layout.ViewStates.Length&&layout.ViewStates[i]!=null&&tab<layout.ViewStates[i].Length?layout.ViewStates[i][tab]:null;
                            AddDormantTab(p,view??new TabSnapshot{Path=path??""});tab++;
                        }
                    }
                    if(p.Tabs.TabCount>0)p.Tabs.SelectedIndex=layout.Selected!=null&&i<layout.Selected.Length?Math.Max(0,Math.Min(p.Tabs.TabCount-1,layout.Selected[i])):0;
                    p.ShowWaiting(PanePath(p));
                }
                LoadRatios(layout.Ratios);activePane=Math.Max(0,Math.Min(Math.Max(1,layout.Count)-1,Math.Min(3,layout.ActivePane)));SetPaneCount(layout.Count,false);
            }
            finally{workspace.ResumeLayout(true);changingProject=false;}
            EnsurePane(activePane);PaintPaneHeaders();UpdateState();bool saved=SavePaneSettings();ScheduleVisibleOpen();
            notice=saved?(undo?"직전 구성을 복원했습니다.":"단계의 폴더 프리셋을 적용했습니다. 직전 구성은 되돌릴 수 있습니다."):settingsError;
            return saved;
        }
    }
    internal abstract class ProductOverlay:Panel
    {
        protected readonly ExplorerForm Owner;
        internal readonly string ProjectId;
        internal readonly FlowLayoutPanel Body=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(14,8,14,18)};
        readonly Label heading=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        readonly ScrollOverlay scroll;
        readonly List<ScrollOverlay> fieldScrolls=new List<ScrollOverlay>();
        internal bool UserPlaced;bool geometryMove;int geometryEdge;Point geometryStart;Rectangle geometryBounds;
        protected ProductOverlay(ExplorerForm owner,string title)
        {
            Owner=owner;ProjectId=owner.CurrentProjectId;TabStop=false;AccessibleRole=AccessibleRole.Pane;AccessibleName=title;Padding=new Padding(1);
            var head=new Panel{Dock=DockStyle.Top,Height=44,Padding=new Padding(14,3,6,3)};
            heading.Text=title+" · "+owner.ProjectName;
            heading.AccessibleName=title+" 제목 · 끌어서 이동";head.MouseDown+=StartMove;heading.MouseDown+=StartMove;head.MouseMove+=MoveGeometry;heading.MouseMove+=MoveGeometry;head.MouseUp+=EndGeometry;heading.MouseUp+=EndGeometry;
            head.MouseCaptureChanged+=LostGeometryCapture;heading.MouseCaptureChanged+=LostGeometryCapture;
            var close=new ChromeButton("×","close"){IconOnly=true,Dock=DockStyle.Right,Width=34,AccessibleName=title+" 닫기, Esc"};close.Click+=delegate{owner.CloseProductOverlay(true);};
            head.Controls.Add(heading);head.Controls.Add(close);var scrollShell=new Panel{Dock=DockStyle.Fill};scrollShell.Controls.Add(Body);Controls.Add(scrollShell);Controls.Add(head);
            Body.SizeChanged+=delegate{Fit();};scroll=new ScrollOverlay(scrollShell,()=>Body.Handle,null,Body);ApplyPalette();
            MinimumSize=new Size(280,180);Padding=new Padding(5);
        }
        void StartMove(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;geometryMove=true;geometryEdge=0;geometryStart=((Control)sender).PointToScreen(e.Location);geometryBounds=Bounds;((Control)sender).Capture=true;}
        void EndGeometry(object sender,MouseEventArgs e){geometryMove=false;((Control)sender).Capture=false;}
        void LostGeometryCapture(object sender,EventArgs e){if(!((Control)sender).Capture)geometryMove=false;}
        void MoveGeometry(object sender,MouseEventArgs e){if(!geometryMove||!((Control)sender).Capture)return;Point at=((Control)sender).PointToScreen(e.Location);int dx=at.X-geometryStart.X,dy=at.Y-geometryStart.Y;var r=geometryBounds;if(geometryEdge==0)r.Offset(dx,dy);else{if((geometryEdge&1)!=0){r.X+=dx;r.Width-=dx;}if((geometryEdge&2)!=0)r.Width+=dx;if((geometryEdge&4)!=0){r.Y+=dy;r.Height-=dy;}if((geometryEdge&8)!=0)r.Height+=dy;}r.Width=Math.Max(MinimumSize.Width,r.Width);r.Height=Math.Max(MinimumSize.Height,r.Height);Bounds=r;UserPlaced=true;Owner.PlaceOverlayAfterDrag();}
        internal void Constrain(Rectangle area){var r=Bounds;r.Width=Math.Min(area.Width,Math.Max(MinimumSize.Width,r.Width));r.Height=Math.Min(area.Height,Math.Max(MinimumSize.Height,r.Height));r.X=Math.Max(area.Left,Math.Min(area.Right-r.Width,r.X));r.Y=Math.Max(area.Top,Math.Min(area.Bottom-r.Height,r.Y));Bounds=r;}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;geometryEdge=(e.X<7?1:e.X>=Width-7?2:0)|(e.Y<7?4:e.Y>=Height-7?8:0);if(geometryEdge==0)return;geometryMove=true;geometryStart=PointToScreen(e.Location);geometryBounds=Bounds;Capture=true;}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(geometryMove)MoveGeometry(this,e);else{bool x=e.X<7||e.X>=Width-7,y=e.Y<7||e.Y>=Height-7;Cursor=x&&y?Cursors.SizeNWSE:x?Cursors.SizeWE:y?Cursors.SizeNS:Cursors.Default;}}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);EndGeometry(this,e);}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)geometryMove=false;}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(!IsDisposed&&!Disposing&&Width>0&&Height>0){var old=Region;using(var path=Palette.Round(new RectangleF(0,0,Width,Height),Tokens.RadiusPane*DeviceDpi/96f))Region=new Region(path);if(old!=null)old.Dispose();}}
        protected void Fit(){int width=Math.Max(80,Body.ClientSize.Width-Body.Padding.Horizontal-18);foreach(Control c in Body.Controls)c.Width=width;}
        protected Label TextLine(string text,int height){var c=new Label{Text=text,Height=height,Margin=new Padding(0,5,0,3),AutoEllipsis=true};Body.Controls.Add(c);return c;}
        protected TextBox Field(string label,string value,int height)
        {
            TextLine(label,20);var c=new TextBox{Text=value??"",Height=height,Multiline=height>30,MaxLength=height>30?6000:240,BorderStyle=BorderStyle.FixedSingle,AccessibleName=label,Margin=new Padding(0,0,0,6)};
            if(height>30)
            {
                var holder=new Panel{Height=height,Margin=c.Margin};c.Dock=DockStyle.Fill;c.Margin=Padding.Empty;holder.Controls.Add(c);Body.Controls.Add(holder);
                fieldScrolls.Add(new ScrollOverlay(holder,()=>c.IsHandleCreated?c.Handle:IntPtr.Zero,null,null,delegate(bool vertical,int pos){Native.SendMessage(c.Handle,vertical?0x115u:0x114u,new IntPtr(4|(pos<<16)),IntPtr.Zero);},true));
            }
            else Body.Controls.Add(c);return c;
        }
        // Swaps the native square border for a thin token frame that turns accent on focus.
        protected static void Frame(TextBox box)
        {
            Control content=box.Multiline?box.Parent:box;var list=content.Parent;int at=list.Controls.GetChildIndex(content);
            var frame=new FieldFrame{Height=box.Multiline?content.Height+8:28,Margin=content.Margin,TabIndex=content.TabIndex};
            box.BorderStyle=BorderStyle.None;content.Margin=Padding.Empty;frame.Attach(content,box);list.Controls.Add(frame);list.Controls.SetChildIndex(frame,at);
        }
        protected ChromeButton Action(string text,Action action)
        {var c=new ChromeButton(text,null){Height=34,Margin=new Padding(0,3,0,3),AccessibleName=text};c.Click+=delegate{action();};Body.Controls.Add(c);return c;}
        internal virtual void SelectFirst(){SelectNextControl(null,true,true,true,false);}
        internal virtual void ApplyPalette(){PaintControls(this);if(scroll!=null)scroll.Update();foreach(var s in fieldScrolls)s.Update();Invalidate();}
        void PaintControls(Control control)
        {
            control.BackColor=control is TextBoxBase||control is ComboBox?Palette.Address:Palette.Surface;control.ForeColor=Palette.Text;
            foreach(Control child in control.Controls)PaintControls(child);control.Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(var p=new Pen(Palette.PanelActiveEdge))e.Graphics.DrawRectangle(p,0,0,Width-1,Height-1);}
        protected override void Dispose(bool disposing){if(disposing){scroll.Dispose();foreach(var s in fieldScrolls)s.Dispose();}base.Dispose(disposing);}
    }
    internal sealed class ManagementDrawer:ProductOverlay
    {
        internal readonly ProjectManagement Draft;
        internal TextBox Start,End,Amount,Roots,StepName,StepDate;
        internal readonly Label Feedback;
        readonly ComboBox currency=new OverlayChoice{Height=28};
        readonly FlowLayoutPanel timeline=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty};
        readonly ComboBox contacts=new OverlayChoice{Height=28};
        readonly TextBox role,name,email,phone;
        readonly Label schedule;
        readonly PrimaryButton save;
        string saved;
        internal ManagementDrawer(ExplorerForm owner):base(owner,"프로젝트 관리")
        {
            Draft=ProjectManagement.Copy(owner.Management);Draft.Normalize();
            TextLine("과업 기간",23);Start=Field("시작일 · YYYY-MM-DD",Draft.Start,26);End=Field("종료일 · YYYY-MM-DD",Draft.End,26);
            schedule=TextLine(Draft.Schedule(DateTime.Today),25);Start.TextChanged+=delegate{Schedule();};End.TextChanged+=delegate{Schedule();};
            Amount=Field("계약금액 · 비워두면 미입력",Draft.Amount.HasValue?Draft.Amount.Value.ToString("0.############################",CultureInfo.CurrentCulture):"",26);
            currency.Items.AddRange(new object[]{"KRW","USD","EUR","JPY"});currency.SelectedItem=Draft.Currency;if(currency.SelectedIndex<0)currency.SelectedIndex=0;currency.AccessibleName="계약 통화";Body.Controls.Add(currency);
            Roots=Field("프로젝트 자료 위치 · 한 줄에 한 폴더",string.Join(Environment.NewLine,Draft.Roots),68);Roots.MaxLength=8000;
            TextLine("등록한 로컬 폴더 안에서만 AI 범위를 만듭니다.",34);
            Feedback=new Label{Text="저장 전 편집 내용은 닫거나 프로젝트 전환 시 취소됩니다.",Dock=DockStyle.Fill,Padding=new Padding(14,6,14,4),AutoEllipsis=true,AccessibleName="프로젝트 관리 저장 상태"};
            TextLine("마일스톤 · 폴더 프리셋",25);Body.Controls.Add(timeline);timeline.SizeChanged+=delegate{foreach(Control c in timeline.Controls)c.Width=Math.Max(80,timeline.ClientSize.Width-4);};
            StepName=Field("단계 이름", "",26);StepDate=Field("단계 예정일 · YYYY-MM-DD (선택)","",26);
            Action("현재 1–4분할 구성을 단계로 저장",AddStep);
            Action("직전 구성으로 되돌리기",delegate{if(Owner.Management.Undo==null){Feedback.Text="되돌릴 구성이 없습니다.";return;}bool ok=Owner.ApplyMilestone(ProjectId,new ProjectMilestone{Preset=Owner.Management.Undo},true);Draft.Undo=Owner.Management.Undo;Feedback.Text=ok?"직전 구성을 복원했습니다.":"구성을 복원하지 못했습니다. 탐색/편집 또는 저장 오류를 확인하세요.";});
            TextLine("연락처 · 선택 정보",25);contacts.AccessibleName="연락처 선택";Body.Controls.Add(contacts);
            role=Field("역할", "",26);name=Field("이름", "",26);email=Field("메일", "",26);phone=Field("전화", "",26);
            Action("이 연락처를 편집 목록에 반영",UpdateContact);
            Action("역할·이름 복사",delegate{Copy((role.Text+" "+name.Text).Trim());});Action("메일 복사",delegate{Copy(email.Text);});Action("전화 복사",delegate{Copy(phone.Text);});
            contacts.SelectedIndexChanged+=delegate{int i=contacts.SelectedIndex-1;var c=i>=0&&i<Draft.Contacts.Count?Draft.Contacts[i]:new ProjectContact();role.Text=c.Role;name.Text=c.Name;email.Text=c.Email;phone.Text=c.Phone;};
            RefreshContacts();RefreshTimeline();
            // The one primary action stays below the scrolling body; tab order is body, save, close.
            save=new PrimaryButton{Text="변경 저장",AccessibleName="변경 저장",Dock=DockStyle.Fill};save.Click+=delegate{Save();};
            var action=new Panel{Dock=DockStyle.Bottom,Height=46,Padding=new Padding(14,0,32,10)};action.Controls.Add(save);
            var footer=new Panel{Dock=DockStyle.Bottom,Height=100,Padding=new Padding(0,1,0,0),TabIndex=1};footer.Controls.Add(Feedback);footer.Controls.Add(action);
            footer.Paint+=delegate(object sender,PaintEventArgs e){using(var p=new Pen(Palette.Line))e.Graphics.DrawLine(p,0,0,footer.Width,0);};
            Controls[1].TabIndex=2;Controls.Add(footer);MinimumSize=new Size(280,240);
            foreach(var box in new[]{Start,End,Amount,Roots,StepName,StepDate,role,name,email,phone})Frame(box);
            foreach(var box in new[]{Start,End,Amount})box.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyData!=Keys.Enter)return;e.SuppressKeyPress=true;Save();};
            saved=Snapshot();foreach(var box in new[]{Start,End,Amount,Roots})box.TextChanged+=delegate{MarkChanges();};
            currency.SelectedIndexChanged+=delegate{MarkChanges();};MarkChanges();
            Fit();ApplyPalette();
        }
        // Compares what Save would write from the editor with what was last saved.
        string Snapshot(){return new JavaScriptSerializer().Serialize(new object[]{Start.Text,End.Text,Amount.Text,currency.Text,Roots.Text,Draft.Contacts,Draft.Milestones});}
        void MarkChanges(){save.Dirty=Snapshot()!=saved;save.AccessibleDescription=save.Dirty?"저장하지 않은 변경 있음":"저장할 변경 없음";}
        void Schedule(){var m=new ProjectManagement{Start=Start.Text,End=End.Text};schedule.Text=m.Schedule(DateTime.Today);}
        void Copy(string value){try{if(!string.IsNullOrEmpty(value)){Clipboard.SetText(value);Feedback.Text="명시한 연락처 정보를 복사했습니다.";}}catch(Exception ex){Feedback.Text="복사 실패: "+ex.Message;}}
        void RefreshContacts(){contacts.Items.Clear();contacts.Items.Add("+ 새 연락처");foreach(var c in Draft.Contacts)contacts.Items.Add(c.ToString());contacts.SelectedIndex=0;}
        void UpdateContact()
        {
            if(string.IsNullOrWhiteSpace(role.Text+name.Text+email.Text+phone.Text)){Feedback.Text="연락처 값을 입력하세요.";return;}
            var c=new ProjectContact{Role=role.Text.Trim(),Name=name.Text.Trim(),Email=email.Text.Trim(),Phone=phone.Text.Trim()};int i=contacts.SelectedIndex-1;
            if(i>=0)Draft.Contacts[i]=c;else if(Draft.Contacts.Count<30)Draft.Contacts.Add(c);else{Feedback.Text="연락처는 최대 30개입니다.";return;}
            RefreshContacts();MarkChanges();Feedback.Text="편집 목록에 반영했습니다. 변경 저장을 눌러 보관하세요.";
        }
        internal bool Save()
        {
            try
            {
                DateTime a,b;bool hasA=!string.IsNullOrWhiteSpace(Start.Text),hasB=!string.IsNullOrWhiteSpace(End.Text);
                if(hasA&&!ProjectManagement.DateValue(Start.Text,out a)||hasB&&!ProjectManagement.DateValue(End.Text,out b))throw new InvalidDataException("날짜를 YYYY-MM-DD로 입력하세요.");
                if(hasA&&hasB&&DateTime.ParseExact(End.Text,"yyyy-MM-dd",CultureInfo.InvariantCulture)<DateTime.ParseExact(Start.Text,"yyyy-MM-dd",CultureInfo.InvariantCulture))throw new InvalidDataException("종료일은 시작일 이후여야 합니다.");
                decimal amount;if(!string.IsNullOrWhiteSpace(Amount.Text)&&(!decimal.TryParse(Amount.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out amount)||amount<0))throw new InvalidDataException("계약금액은 0 이상의 로컬 숫자로 입력하세요.");
                Draft.Start=Start.Text.Trim();Draft.End=End.Text.Trim();Draft.Amount=string.IsNullOrWhiteSpace(Amount.Text)?(decimal?)null:decimal.Parse(Amount.Text,NumberStyles.Number,CultureInfo.CurrentCulture);Draft.Currency=currency.Text;
                string[] roots=Roots.Lines.Where(x=>!string.IsNullOrWhiteSpace(x)).Select(x=>ScopeBuilder.ValidRoot(x.Trim())).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if(roots.Length>16)throw new InvalidDataException("자료 위치는 최대 16개입니다.");Draft.Roots=roots;
                bool ok=Owner.SaveManagement(ProjectId,ProjectManagement.Copy(Draft));if(ok){saved=Snapshot();MarkChanges();}Feedback.Text=ok?"이 프로젝트의 로컬 설정에 저장했습니다.":"저장 실패 · 기존 값을 보존했습니다. 파일 권한과 상태를 확인하세요.";return ok;
            }
            catch(Exception ex){Feedback.Text=ex.Message;return false;}
        }
        void AddStep()
        {
            DateTime date;if(string.IsNullOrWhiteSpace(StepName.Text)){Feedback.Text="단계 이름을 입력하세요.";return;}
            if(!string.IsNullOrWhiteSpace(StepDate.Text)&&!ProjectManagement.DateValue(StepDate.Text,out date)){Feedback.Text="예정일을 YYYY-MM-DD로 입력하세요.";return;}
            if(Draft.Milestones.Count>=24){Feedback.Text="단계는 최대 24개입니다.";return;}
            Draft.Milestones.Add(new ProjectMilestone{Name=StepName.Text.Trim(),Date=StepDate.Text.Trim(),Preset=Owner.CapturePreset()});RefreshTimeline();MarkChanges();Feedback.Text="단계를 편집 목록에 추가했습니다. 변경 저장을 눌러 보관하세요.";
        }
        void RefreshTimeline()
        {
            foreach(Control c in timeline.Controls.Cast<Control>().ToArray())c.Dispose();timeline.Controls.Clear();
            foreach(var item in Draft.Milestones.OrderBy(m=>string.IsNullOrEmpty(m.Date)?"9999":m.Date))
            {
                var step=item;var button=new ChromeButton("● "+step.Date+"  "+step.Name+"  ›",null){Height=36,Width=290,Margin=new Padding(0,1,0,3),AccessibleName=step.Name+" 폴더 프리셋 적용"};
                button.Click+=delegate{if(Owner.CurrentProjectId!=ProjectId)return;bool ok=Owner.ApplyMilestone(ProjectId,step,false);Draft.Undo=Owner.Management.Undo;Feedback.Text=ok?"단계를 적용했습니다. 다른 패널은 클릭할 때 열립니다.":"적용 실패 · 탐색/편집 또는 저장 상태를 확인하세요.";};timeline.Controls.Add(button);
            }
            foreach(Control c in timeline.Controls)c.Width=Math.Max(80,timeline.Width-4);
        }
    }
    // Filled accent button; with nothing to save it looks inactive but keeps its place in the tab order.
    internal sealed class PrimaryButton:Button
    {
        bool dirty,hover;
        internal bool Dirty{get{return dirty;}set{if(dirty!=value){dirty=value;Cursor=value?Cursors.Hand:Cursors.Default;Invalidate();}}}
        internal PrimaryButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        internal Color Fill{get{return !dirty?Palette.Address:hover&&!SystemInformation.HighContrast?Palette.Mix(Palette.ProjectAccent,Palette.Text,12):Palette.ProjectAccent;}}
        internal Color Ink{get{return SystemInformation.HighContrast?(dirty?SystemColors.HighlightText:SystemColors.GrayText):dirty?Palette.Surface:Palette.Muted;}}
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Surface);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var path=Palette.Round(new RectangleF(.5f,.5f,Width-1,Height-1),Tokens.RadiusControl*DeviceDpi/96f))
            {
                using(var b=new SolidBrush(Fill))e.Graphics.FillPath(b,path);
                if(!dirty)using(var p=new Pen(Palette.Line))e.Graphics.DrawPath(p,path);
            }
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(3,3,Width-6,Height-6),Ink,Fill);
        }
    }
    internal sealed class FieldFrame:Panel
    {
        Control content;TextBox box;
        internal FieldFrame(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);Cursor=Cursors.IBeam;}
        internal void Attach(Control inner,TextBox text){content=inner;box=text;content.Dock=DockStyle.None;Controls.Add(content);box.GotFocus+=delegate{Invalidate();};box.LostFocus+=delegate{Invalidate();};PerformLayout();}
        internal Color Edge{get{return box!=null&&box.Focused?Palette.ProjectAccent:Palette.Line;}}
        protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);if(content==null)return;int height=box.Multiline?Height-8:box.PreferredHeight;content.SetBounds(8,(Height-height)/2,Math.Max(0,Width-16),height);}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(box!=null)box.Focus();}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Surface);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float width=box!=null&&box.Focused?2:1;
            using(var path=Palette.Round(new RectangleF(width/2,width/2,Width-width-1,Height-width-1),Tokens.RadiusControl*DeviceDpi/96f))
            {using(var b=new SolidBrush(Palette.Address))e.Graphics.FillPath(b,path);using(var p=new Pen(Edge,width))e.Graphics.DrawPath(p,path);}
        }
    }
    internal sealed class OverlayChoice:ComboBox
    {
        internal OverlayChoice(){DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;FlatStyle=FlatStyle.Flat;}
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            Color fill=(e.State&DrawItemState.Selected)!=0?Palette.ProjectTint:Palette.Address;using(var b=new SolidBrush(fill))e.Graphics.FillRectangle(b,e.Bounds);
            string text=e.Index<0?Text:Convert.ToString(Items[e.Index]);TextRenderer.DrawText(e.Graphics,text,Font,e.Bounds,Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(!SystemInformation.HighContrast)Native.SetWindowTheme(Handle,"DarkMode_Explorer",null);}
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);if((m.Msg!=0xF&&m.Msg!=0x318)||SystemInformation.HighContrast||!IsHandleCreated)return;
            using(var g=m.Msg==0x318&&m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle))
            {
                var r=new Rectangle(Width-SystemInformation.VerticalScrollBarWidth-2,2,SystemInformation.VerticalScrollBarWidth,Height-4);using(var b=new SolidBrush(Palette.Address))g.FillRectangle(b,r);
                int x=r.Left+r.Width/2,y=r.Top+r.Height/2;using(var b=new SolidBrush(Enabled?Palette.Text:Palette.Muted))g.FillPolygon(b,new[]{new Point(x-3,y-1),new Point(x+3,y-1),new Point(x,y+2)});
                using(var p=new Pen(Focused?Palette.ProjectAccent:Palette.Line,2))g.DrawRectangle(p,1,1,Width-2,Height-2);
            }
        }
    }
}
