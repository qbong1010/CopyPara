using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    public sealed partial class ExplorerForm
    {
        Panel actionDock;
        Label dockScope;
        QuickDropWindow quickDrop;
        FileScope dockSnapshot;
        string dockKey="";
        int dockGeneration;
        internal QuickDropWindow QuickDrop {get{return quickDrop;}}
        internal bool DockVisible {get{return actionDock!=null&&actionDock.Visible;}}
        internal FileScope DockSnapshot {get{return dockSnapshot;}}
        internal void ActionNotice(string text){notice=text;status.Text=text;tips.SetToolTip(status,text);}
        void InitializeSelectionActions()
        {
            actionDock=new ActionDockSurface {Height=Tokens.ActionDockHeight,Visible=false,AccessibleName="선택 파일 액션바",TabStop=false,Padding=Tokens.ActionDockPadding};
            dockScope=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Padding=Tokens.ActionScopePadding,AccessibleName="액션 대상 파일 범위"};
            var print=new ChromeButton("인쇄 확인…","print"){Dock=DockStyle.Right,Width=Tokens.ActionPrintWidth,AccessibleName="선택 파일 인쇄 확인"};
            var workflow=new ChromeButton("초안 만들기…","description"){Dock=DockStyle.Right,Width=Tokens.ActionDraftWidth,AccessibleName="선택 파일 워크플로우 초안"};
            print.Click+=delegate{FileScope scope=dockSnapshot;if(scope!=null)ShowPrintConfirmation(scope);};
            workflow.Click+=delegate{FileScope scope=dockSnapshot;if(scope!=null)ShowDraftChooser(scope);};
            actionDock.Controls.Add(dockScope);actionDock.Controls.Add(workflow);actionDock.Controls.Add(print);Controls.Add(actionDock);actionDock.BringToFront();
            tips.SetToolTip(print,"파일별 설정과 체크박스를 검토한 뒤 인쇄합니다.");tips.SetToolTip(workflow,"착수계 RTF / 첨부 메일 EML · 로컬 초안만 저장");
            Resize+=delegate{PlaceActionDock();if(quickDrop!=null&&!quickDrop.IsDragging)quickDrop.Dismiss();};
            VisibleChanged+=delegate{if(!Visible){HideActionDock();if(quickDrop!=null)quickDrop.Dismiss();}};
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(AppFileCommands.Busy>0||quickDrop!=null&&quickDrop.IsDragging){e.Cancel=true;ActionNotice("파일 작업이나 드래그를 마친 뒤 창을 닫으세요.");}};
            FormClosed+=delegate{dockGeneration++;if(quickDrop!=null)quickDrop.CloseSafely();};
        }
        void QuickPlace(string title,string glyph,string key)
        {
            var b=MakeButton(title,glyph,delegate{OpenQuickDrop(key);});b.Dock=DockStyle.None;b.Width=Tokens.PlaceWidth;b.Height=Tokens.PlaceHeight;b.Margin=new Padding(0,Tokens.PlaceGap,0,Tokens.PlaceGap);b.BackColor=Palette.Background;b.Tag="quick:"+key;b.AccessibleName=title+" Quick Drop";
            tips.SetToolTip(b,"받은 파일을 끌어 복사 · 전체 폴더 탐색은 팝오버의 ‘폴더 열기’");places.Controls.Add(b);locationButtons.Add(b);
        }
        internal void OpenQuickDrop(string key,string overrideFolder=null)
        {
            var clickClock=System.Diagnostics.Stopwatch.StartNew();
            if(quickDrop==null||quickDrop.IsDisposed)quickDrop=new QuickDropWindow(this);
            var custom=key.StartsWith("custom:",StringComparison.Ordinal)?sidebarState.Items.FirstOrDefault(x=>x.Id==key.Substring(7)):null;
            var anchor=locationButtons.FirstOrDefault(b=>Equals(b.Tag,"quick:"+key)||custom!=null&&Equals(b.Tag,custom.Path))??sidebarToggle;
            if(quickDrop.Visible&&quickDrop.FolderPath!=null&&overrideFolder==null&&quickKey==key){quickDrop.Dismiss();return;}
            quickKey=key;quickDrop.Open(key,anchor.Text,anchor,overrideFolder,clickClock);
        }
        string quickKey;
        void PlaceActionDock()
        {
            if(actionDock==null||!status.IsHandleCreated)return;
            Rectangle footer=RectangleToClient(status.RectangleToScreen(status.ClientRectangle));int width=Math.Min(450,Math.Max(300,footer.Width-24));
            actionDock.SetBounds(footer.Left+Tokens.Space12,footer.Top+1,width,Math.Max(24,footer.Height-2));actionDock.BringToFront();status.ReserveLeft=actionDock.Visible?actionDock.Right-footer.Left:0;
            actionDock.BackColor=Palette.Address;dockScope.ForeColor=Palette.Text;
            foreach(Control c in actionDock.Controls){c.BackColor=Palette.Address;c.ForeColor=Palette.Text;c.Invalidate();}
            if(actionDock.Visible&&notice.Length==0)status.Text="";
        }
        void HideActionDock(){if(actionDock!=null)actionDock.Hide();status.ReserveLeft=0;dockSnapshot=null;dockKey="";dockGeneration++;}
        async void UpdateActionDock(ExplorerHost host)
        {
            if(actionDock==null)return;
            if(productOverlay!=null||!Visible||WindowState==FormWindowState.Minimized||host==null||!panes[activePane].Opened||!host.CanInteract||host.HasEditWindow){HideActionDock();return;}
            string[] paths;
            try{paths=host.SelectedPaths();}catch(System.Runtime.InteropServices.COMException){HideActionDock();return;}
            if(paths.Length==0){HideActionDock();return;}
            string selectionId=CurrentProjectId+"|"+activePane+"|"+host.InstanceId+"|"+string.Join("\0",paths);
            if(selectionId==dockKey){if(dockSnapshot!=null)PlaceActionDock();return;}
            actionDock.Hide();status.ReserveLeft=0;dockSnapshot=null;dockKey=selectionId;int ticket=++dockGeneration;
            var snapshot=new FileScope(CurrentProjectId,ProjectName,CurrentPath(),panes[activePane].PaneName,paths);
            // Stat only a changed selection, off the UI thread. No folder enumeration,
            // watchers, metadata lookup or work in inactive projects/panes.
            string[] files=await Task.Run(()=>snapshot.Files.Where(File.Exists).ToArray());
            if(IsDisposed||ticket!=dockGeneration||host!=ActiveHost||host.HasEditWindow||!Visible||WindowState==FormWindowState.Minimized)return;
            if(files.Length==0)return;
            dockSnapshot=new FileScope(snapshot.ProjectId,snapshot.ProjectName,snapshot.ProjectPath,snapshot.PaneName,files);dockScope.Text=files.Length+"개 파일 · "+snapshot.PaneName;tips.SetToolTip(dockScope,dockSnapshot.Summary+"\r\n"+string.Join("\r\n",files));
            PlaceActionDock();actionDock.Show();actionDock.BringToFront();PlaceActionDock();if(notice.Length==0)status.Text="";
        }
        void ShowPrintConfirmation(FileScope scope)
        {if(quickDrop!=null)quickDrop.Dismiss();using(var dialog=new PrintConfirmation(scope))dialog.ShowDialog(this);}
        void ShowDraftChooser(FileScope scope)
        {if(quickDrop!=null)quickDrop.Dismiss();using(var dialog=new DraftDialog(scope))dialog.ShowDialog(this);}
    }
    internal sealed class DraftDialog:DarkToolWindow
    {
        readonly FileScope snapshot;
        readonly TextBox client=new TextBox(),date=new TextBox(),editor=new TextBox();
        readonly Label result=new Label();
        readonly System.Threading.CancellationTokenSource cancellation=new System.Threading.CancellationTokenSource();
        bool saving,closeRequested;
        internal DraftDialog(FileScope scope)
        {
            snapshot=scope;Text="워크플로우 · 로컬 검토용 초안";ClientSize=new Size(620,500);MinimizeBox=MaximizeBox=false;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=2,RowCount=8};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var title=new Label {Text=scope.Summary+"\r\n조직 승인 양식이 없어 공란을 포함한 초안으로 저장합니다.",Dock=DockStyle.Fill,AutoEllipsis=true};layout.Controls.Add(title,0,0);layout.SetColumnSpan(title,2);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
            TextBox[] fields={client,date,editor};string[] names={"발주처","착수일","작성자"};
            for(int i=0;i<3;i++){layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));layout.Controls.Add(new Label {Text=names[i],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,i+1);fields[i].Dock=DockStyle.Fill;fields[i].BorderStyle=BorderStyle.None;fields[i].AccessibleName=names[i]+" 초안 필드";fields[i].BackColor=Palette.Address;fields[i].ForeColor=Palette.Text;layout.Controls.Add(fields[i],1,i+1);}
            var selected=new RichTextBox {Multiline=true,ReadOnly=true,ScrollBars=RichTextBoxScrollBars.Vertical,WordWrap=true,DetectUrls=false,Dock=DockStyle.Fill,Text=scope.ProjectPath+"\r\n\r\n"+string.Join("\r\n",scope.Files),AccessibleName="실행 당시 프로젝트와 첨부 목록",BackColor=Palette.Address,ForeColor=Palette.Text,BorderStyle=BorderStyle.None};layout.Controls.Add(selected,0,4);layout.SetColumnSpan(selected,2);layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var actions=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};layout.Controls.Add(actions,0,5);layout.SetColumnSpan(actions,2);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,45));
            foreach(string kind in new[]{"start","mail"}){string captured=kind;var b=new ChromeButton(kind=="start"?"착수계 RTF 저장…":"첨부 메일 EML 저장…",null){Width=245,Height=34,AccessibleName=kind=="start"?"착수계 초안 로컬 저장":"메일 초안 로컬 저장"};b.Click+=delegate{Save(captured);};actions.Controls.Add(b);}
            result.Dock=DockStyle.Fill;result.AutoEllipsis=true;result.Text="메일 발송·외부 전송 없음. EML에는 실제 선택 파일이 첨부됩니다.\r\n파일당 100MiB / 합계 200MiB · 메일 서비스 용량은 별도 확인하세요.";layout.Controls.Add(result,0,6);layout.SetColumnSpan(result,2);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,68));Content.Controls.Add(layout);
            var pathScroll=new ScrollOverlay(layout,delegate{return selected.IsHandleCreated?selected.Handle:IntPtr.Zero;},null,null,delegate(bool vertical,int position){if(vertical)Native.SendMessage(selected.Handle,0x115,new IntPtr(4|(position<<16)),IntPtr.Zero);});Disposed+=delegate{pathScroll.Dispose();};
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(saving){e.Cancel=true;closeRequested=true;cancellation.Cancel();result.Text="저장을 취소하고 임시 파일을 정리하는 중…";}};Disposed+=delegate{cancellation.Dispose();};
        }
        async void Save(string kind)
        {
            if(saving)return;
            using(var picker=new FolderBrowserDialog {Description="검토용 초안을 저장할 로컬 폴더",ShowNewFolderButton=true})
            if(picker.ShowDialog(this)==DialogResult.OK)
            {
                string directory=picker.SelectedPath,clientValue=client.Text,dateValue=date.Text,editorValue=editor.Text;saving=true;foreach(Button b in Descendants(Content).OfType<Button>())b.Enabled=false;result.Text="로컬 초안 저장 중… · 닫기를 누르면 취소합니다.";
                try{string path=await Task.Run(()=>DraftWriter.Create(snapshot,directory,kind,clientValue,dateValue,editorValue,cancellation.Token));result.Text="저장 완료 · 기존 파일을 보존했습니다.\r\n"+path;}
                catch(OperationCanceledException){result.Text="저장을 취소했습니다. 완성되지 않은 임시 파일을 정리했습니다.";}
                catch(Exception ex){result.Text="저장 실패 · "+ex.Message;}
                finally{saving=false;foreach(Button b in Descendants(Content).OfType<Button>())b.Enabled=true;if(closeRequested)Close();}
            }
        }
        static System.Collections.Generic.IEnumerable<Control> Descendants(Control c){foreach(Control child in c.Controls){yield return child;foreach(Control nested in Descendants(child))yield return nested;}}
    }
}
