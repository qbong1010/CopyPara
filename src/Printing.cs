using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class PrintRequest
    {
        internal readonly string File;
        internal readonly OutputProfile Profile;
        internal readonly CancellationTokenSource Deadline=new CancellationTokenSource();
        internal PrintRequest(string file,OutputProfile profile){File=file;Profile=profile.Clone();}
    }
    internal sealed class PrintOutcome
    {
        internal bool Accepted,Uncertain;
        internal string Message;
    }
    internal interface IOutputAdapter {PrintOutcome Submit(PrintRequest request);}
    internal sealed class PrintBatch
    {
        readonly HashSet<string> attempted=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal PrintOutcome Submit(PrintRequest request,IOutputAdapter adapter)
        {
            lock(attempted)if(!attempted.Add(request.File))return new PrintOutcome {Message="중복 제출 차단 · 이 확인 창에서 이미 처리한 파일입니다."};
            try{return adapter.Submit(request);}catch(Exception ex){return new PrintOutcome {Message="처리 실패 · "+ex.Message};}
        }
    }
    internal sealed class WindowsOutputAdapter:IOutputAdapter
    {
        internal static string EnginePath
        {
            get
            {
                string custom=ActionStore.Read().PdfEngine;if(!string.IsNullOrWhiteSpace(custom)&&File.Exists(custom))return custom;
                string[] paths={Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","SumatraPDF.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ProjectExplorer","tools","SumatraPDF.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"SumatraPDF","SumatraPDF.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SumatraPDF","SumatraPDF.exe")};
                return paths.FirstOrDefault(File.Exists);
            }
        }
        internal static string Support(string file)
        {
            string extension=Path.GetExtension(file).ToLowerInvariant();
            if(extension==".dwg")return "미지원 · AutoCAD/플롯 구성(PC3·CTB) 검증 필요. 앱에서 직접 인쇄하세요.";
            if(extension==".hwpx"||extension==".hwp")return "미지원 · 한글 자동화 인쇄 옵션 미검증. 한글에서 직접 인쇄하세요.";
            if(extension!=".pdf"&&extension!=".xlsx")return "미지원 포맷 · PDF로 내보낸 뒤 선택하세요.";
            if(extension==".xlsx"&&Type.GetTypeFromProgID("Excel.Application")==null)return "Excel 데스크톱 설치 필요 · XLSX→PDF 변환";
            if(EnginePath==null)return "SumatraPDF 설치/위치 선택 필요 · PDF 출력 엔진";
            return extension==".pdf"?"PDF · SumatraPDF · 장치 출력 결과 미확인":"XLSX · Excel 읽기 전용 PDF 변환 → SumatraPDF · 호스트/장치 실출력 미확인";
        }
        internal static bool Supported(string file){string s=Support(file);return s.StartsWith("PDF ·")||s.StartsWith("XLSX ·");}
        internal static string ValidatePrinter(OutputProfile p)
        {
            if(!p.Valid)return "지원하지 않는 출력 옵션입니다.";
            var settings=new PrinterSettings {PrinterName=p.Printer};
            if(!settings.IsValid)return "연결된 Windows 프린터를 선택하세요.";
            int kind=p.Paper=="A3"?8:9;
            if(!settings.PaperSizes.Cast<PaperSize>().Any(s=>s.RawKind==kind))return "이 프린터 드라이버는 "+p.Paper+" 용지를 제공하지 않습니다.";
            if(p.Color=="컬러"&&!settings.SupportsColor)return "이 프린터는 컬러 출력을 지원하지 않습니다.";
            if(p.Sides!="단면"&&!settings.CanDuplex)return "이 프린터는 양면 출력을 지원하지 않습니다.";
            return null;
        }
        internal static string SettingsTokens(OutputProfile p)
        {return "paper="+p.Paper+","+(p.Color=="컬러"?"color":"monochrome")+","+(p.Sides=="단면"?"simplex":p.Sides=="양면 긴쪽"?"duplexlong":"duplexshort")+","+(p.Fit=="맞춤"?"fit":p.Fit=="축소만"?"shrink":"noscale");}
        internal static string Quote(string text)
        {
            var b=new System.Text.StringBuilder("\"");int slashes=0;
            foreach(char c in text){if(c=='\\'){slashes++;continue;}if(c=='"'){b.Append('\\',slashes*2+1).Append(c);slashes=0;continue;}b.Append('\\',slashes).Append(c);slashes=0;}return b.Append('\\',slashes*2).Append('"').ToString();
        }
        public PrintOutcome Submit(PrintRequest request)
        {
            if(!File.Exists(request.File))return new PrintOutcome {Message="파일이 이동·삭제되었거나 접근할 수 없습니다."};
            if(!Supported(request.File))return new PrintOutcome {Message=Support(request.File)};
            string error=ValidatePrinter(request.Profile);if(error!=null)return new PrintOutcome {Message=error};
            if(request.Deadline.IsCancellationRequested)return new PrintOutcome {Message="준비 시간 초과로 취소 · 출력 엔진에 제출하지 않았습니다."};
            string source=request.File,temp=null;bool keepTemp=false;
            try
            {
                if(Path.GetExtension(source).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
                {temp=Path.Combine(Path.GetTempPath(),"ProjectExplorerPrint",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);source=Path.Combine(temp,"output.pdf");ExportExcel(request.File,source,request.Profile);}
                string engine=EnginePath;
                if(request.Deadline.IsCancellationRequested)return new PrintOutcome {Message="준비 시간 초과로 취소 · 출력 엔진에 제출하지 않았습니다."};
                if(!FileVersionInfo.GetVersionInfo(engine).ProductName.Contains("SumatraPDF"))return new PrintOutcome {Message="선택한 실행 파일이 SumatraPDF가 아닙니다."};
                var info=new ProcessStartInfo(engine,"-print-to "+Quote(request.Profile.Printer)+" -print-settings "+Quote(SettingsTokens(request.Profile))+" "+Quote(source)) {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
                using(var process=Process.Start(info))
                {
                    if(!process.WaitForExit(120000)){keepTemp=true;return new PrintOutcome {Uncertain=true,Message="120초 응답 없음 · 제출 여부 불명. 프린터 큐를 확인하세요. 자동 재시도하지 않습니다."};}
                    if(process.ExitCode!=0)return new PrintOutcome {Message="출력 엔진 오류 "+process.ExitCode+" · 암호/인쇄 권한/드라이버/문서를 확인하세요. 큐와 용지 출력은 별도 확인하세요."};
                }
                return new PrintOutcome {Accepted=true,Message="엔진 처리 완료 · 요청 설정 전달됨. 실제 큐·용지·장치 결과는 프린터에서 확인하세요."};
            }
            finally{if(temp!=null&&!keepTemp)try{Directory.Delete(temp,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        static void Release(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);}
        static void ExportExcel(string file,string pdf,OutputProfile profile)
        {
            object appObject=null,booksObject=null,bookObject=null,sheetsObject=null;
            try
            {
                appObject=Activator.CreateInstance(Type.GetTypeFromProgID("Excel.Application",true));dynamic app=appObject;app.Visible=false;app.DisplayAlerts=false;app.EnableEvents=false;app.AskToUpdateLinks=false;app.AutomationSecurity=3;
                booksObject=app.Workbooks;dynamic books=booksObject;
                bookObject=books.Open(file,0,true,Type.Missing,"","",true,Type.Missing,Type.Missing,false,false,Type.Missing,false);dynamic book=bookObject;
                sheetsObject=book.Worksheets;dynamic sheets=sheetsObject;
                for(int i=1;i<=sheets.Count;i++)
                {
                    object sheetObject=null,setupObject=null;
                    try{sheetObject=sheets.Item[i];dynamic sheet=sheetObject;setupObject=sheet.PageSetup;dynamic setup=setupObject;setup.PaperSize=profile.Paper=="A3"?8:9;setup.BlackAndWhite=profile.Color!="컬러";
                        if(profile.Fit=="맞춤"){setup.Zoom=false;setup.FitToPagesWide=1;setup.FitToPagesTall=false;}else setup.Zoom=100;
                    }finally{Release(setupObject);Release(sheetObject);}
                }
                book.ExportAsFixedFormat(0,pdf,0,false,false,Type.Missing,Type.Missing,false,Type.Missing);
                if(!File.Exists(pdf)||new FileInfo(pdf).Length==0)throw new IOException("Excel PDF 변환 결과가 없습니다.");
            }
            finally
            {
                if(bookObject!=null)try{((dynamic)bookObject).Close(false);}catch(COMException){}
                Release(sheetsObject);Release(bookObject);Release(booksObject);
                if(appObject!=null)try{((dynamic)appObject).Quit();}catch(COMException){}
                Release(appObject);
            }
        }
        internal static Task<T> Sta<T>(Func<T> work)
        {var completion=new TaskCompletionSource<T>();var thread=new Thread(()=>{try{completion.SetResult(work());}catch(Exception ex){completion.SetException(ex);}}){IsBackground=true};thread.SetApartmentState(ApartmentState.STA);thread.Start();return completion.Task;}
    }
    internal sealed class PrintConfirmation:DarkToolWindow
    {
        readonly FileScope snapshot;
        internal readonly DataGridView Rows=new DataGridView();
        readonly ComboBox printer=new ActionChoice();
        readonly Label summary=new Label();
        readonly ChromeButton submit=new ChromeButton("체크한 파일 인쇄",null);
        readonly PrintBatch batch=new PrintBatch();
        readonly System.Collections.Generic.HashSet<string> processed=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly IOutputAdapter adapter;
        bool running;
        internal PrintConfirmation(FileScope scope,IOutputAdapter testAdapter=null)
        {
            if(testAdapter!=null&&!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))throw new InvalidOperationException("격리 시험 전용 어댑터입니다.");adapter=testAdapter;
            snapshot=scope;Text="파일별 인쇄 확인";ClientSize=new Size(1000,600);MinimumSize=new Size(800,480);MinimizeBox=MaximizeBox=false;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,RowCount=5,ColumnCount=1,Padding=new Padding(18)};
            foreach(int h in new[]{64,40})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,90));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            var heading=new Label {Dock=DockStyle.Fill,Text=scope.Summary+"\r\n파일마다 설정과 확인 체크박스를 검토하세요. 마지막 엔진 처리 완료 프로필을 확장자별로 기억합니다.",AutoEllipsis=true};layout.Controls.Add(heading,0,0);
            var printers=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3};printers.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,86));printers.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));printers.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,162));printers.Controls.Add(new Label {Text="출력 프린터",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);printer.Dock=DockStyle.Fill;printer.DropDownStyle=ComboBoxStyle.DropDownList;printer.AccessibleName="출력 프린터 선택";printers.Controls.Add(printer,1,0);
            var engine=new ChromeButton("PDF 엔진 위치…",null){Dock=DockStyle.Fill};engine.Click+=delegate{ChooseEngine();};printers.Controls.Add(engine,2,0);layout.Controls.Add(printers,0,1);
            Rows.Dock=DockStyle.Fill;Rows.BackgroundColor=Palette.Surface;Rows.BorderStyle=BorderStyle.None;Rows.RowHeadersVisible=false;Rows.AllowUserToAddRows=Rows.AllowUserToDeleteRows=false;Rows.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;Rows.RowTemplate.Height=58;Rows.ColumnHeadersHeight=34;Rows.EnableHeadersVisualStyles=false;Rows.AccessibleName="파일별 인쇄 설정과 확인";
            Rows.Columns.Add(new DataGridViewCheckBoxColumn {Name="Confirm",HeaderText="확인",Width=45,CellTemplate=new ActionCheckCell()});Rows.Columns.Add(new DataGridViewTextBoxColumn {Name="File",HeaderText="파일",ReadOnly=true,Width=210});
            AddOptions("Paper","용지",new[]{"A3","A4"},58);AddOptions("Color","색",new[]{"컬러","흑백"},68);AddOptions("Sides","면",new[]{"단면","양면 긴쪽","양면 짧은쪽"},100);AddOptions("Fit","배율",new[]{"맞춤","실제 크기","축소만"},92);
            Rows.Columns.Add(new DataGridViewTextBoxColumn {Name="Result",HeaderText="지원 / 처리 결과",ReadOnly=true,AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,MinimumWidth=210});Rows.DefaultCellStyle.WrapMode=DataGridViewTriState.True;Rows.DefaultCellStyle.BackColor=Palette.Surface;Rows.DefaultCellStyle.ForeColor=Palette.Text;Rows.DefaultCellStyle.SelectionBackColor=Palette.ProjectTint;Rows.DefaultCellStyle.SelectionForeColor=Palette.Text;Rows.ColumnHeadersDefaultCellStyle.BackColor=Palette.Address;Rows.ColumnHeadersDefaultCellStyle.ForeColor=Palette.Text;Rows.GridColor=Palette.PanelEdge;Rows.DataError+=delegate(object s,DataGridViewDataErrorEventArgs e){e.ThrowException=false;};Rows.EditingControlShowing+=delegate(object s,DataGridViewEditingControlShowingEventArgs e){e.Control.BackColor=Palette.Address;e.Control.ForeColor=Palette.Text;};layout.Controls.Add(Rows,0,2);
            summary.Dock=DockStyle.Fill;summary.AutoEllipsis=true;summary.Text="DWG: AutoCAD PC3/CTB 검증 필요 · HWPX: 한글 자동화 옵션 미검증 → 이 앱에서 제출하지 않습니다.\r\nPDF: SumatraPDF 필요 · XLSX: Excel 데스크톱 PDF 변환 후 출력. Excel이 별도로 실행될 수 있습니다.\r\n장치가 지원하지 않는 옵션은 거부합니다. 실제 큐/용지 결과는 미확인입니다. 확인 버튼 전에는 제출하지 않습니다.";layout.Controls.Add(summary,0,3);
            submit.Dock=DockStyle.Right;submit.Width=220;submit.AccessibleName="확인 체크한 파일 실제 인쇄";submit.Click+=async delegate{await SubmitChecked();};layout.Controls.Add(submit,0,4);Content.Controls.Add(layout);
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(running){e.Cancel=true;summary.Text="출력 처리가 진행 중입니다. 완료 후 닫으세요. 중복 제출을 방지하고 있습니다.";}};
            Load+=async delegate{await LoadProfiles();};
            Rows.HandleCreated+=delegate{foreach(ScrollBar bar in Rows.Controls.OfType<ScrollBar>().ToArray())new ActionGridScroll(bar);};
        }
        void AddOptions(string name,string title,string[] values,int width){var column=new DataGridViewComboBoxColumn {Name=name,HeaderText=title,Width=width,CellTemplate=new ActionOptionCell(),FlatStyle=FlatStyle.Flat};column.Items.AddRange(values);Rows.Columns.Add(column);}
        async Task LoadProfiles()
        {
            submit.Enabled=false;
            try
            {
                var state=ActionStore.Read();string[] installed=await Task.Run(()=>PrinterSettings.InstalledPrinters.Cast<string>().ToArray());foreach(string name in installed)printer.Items.Add(name);
                string last=null;
                foreach(string file in snapshot.Files)
                {OutputProfile p;if(!state.Profiles.TryGetValue(Path.GetExtension(file).ToLowerInvariant(),out p)||p==null||!p.Valid)p=new OutputProfile();if(last==null&&p.Printer.Length>0)last=p.Printer;int i=Rows.Rows.Add(false,Path.GetFileName(file),p.Paper,p.Color,p.Sides,p.Fit,WindowsOutputAdapter.Support(file));Rows.Rows[i].Tag=file;Rows.Rows[i].Cells[1].ToolTipText=file;MarkSupport(Rows.Rows[i]);}
                // Require an explicit printer choice if no prior successful profile exists.
                if(last!=null&&printer.Items.Contains(last))printer.SelectedItem=last;submit.Enabled=true;
            }
            catch(Exception ex){summary.Text="설정을 읽을 수 없습니다 · "+ex.Message;}
        }
        void MarkSupport(DataGridViewRow row)
        {
            string file=(string)row.Tag;bool available=WindowsOutputAdapter.Supported(file);row.ReadOnly=!available||processed.Contains(file);row.DefaultCellStyle.ForeColor=available?Palette.Text:Palette.Muted;
            foreach(string name in new[]{"Confirm","Paper","Color","Sides","Fit"}){row.Cells[name].Tag=available?null:"unavailable";row.Cells[name].ToolTipText=available?"파일별로 검토한 뒤 확인하세요.":"이 포맷/설치 환경은 앱 내 제출을 지원하지 않습니다. 등록 앱에서 직접 인쇄하세요.";}Rows.InvalidateRow(row.Index);
        }
        void ChooseEngine()
        {
            using(var picker=new OpenFileDialog {Title="설치된 SumatraPDF.exe 선택",Filter="SumatraPDF|SumatraPDF*.exe",CheckFileExists=true})
            if(picker.ShowDialog(this)==DialogResult.OK)try{if(!(FileVersionInfo.GetVersionInfo(picker.FileName).ProductName??"").Contains("SumatraPDF"))throw new IOException("SumatraPDF 실행 파일이 필요합니다.");ActionStore.Patch(s=>s.PdfEngine=picker.FileName);foreach(DataGridViewRow row in Rows.Rows){row.Cells["Result"].Value=WindowsOutputAdapter.Support((string)row.Tag);MarkSupport(row);}}catch(Exception ex){summary.Text=ex.Message;}
        }
        async Task SubmitChecked()
        {
            if(running)return;Rows.EndEdit();if(printer.SelectedItem==null){summary.Text="연결된 Windows 프린터를 명시적으로 선택하세요.";return;}
            var selected=Rows.Rows.Cast<DataGridViewRow>().Where(r=>!r.ReadOnly&&Equals(r.Cells["Confirm"].Value,true)).ToArray();
            if(selected.Length==0){summary.Text="검토한 파일의 ‘확인’ 체크박스를 선택하세요.";return;}
            string selectedPrinter=(string)printer.SelectedItem;
            var requests=selected.Select(r=>new PrintRequest((string)r.Tag,new OutputProfile {Paper=(string)r.Cells["Paper"].Value,Color=(string)r.Cells["Color"].Value,Sides=(string)r.Cells["Sides"].Value,Fit=(string)r.Cells["Fit"].Value,Printer=selectedPrinter})).ToArray();
            running=true;submit.Enabled=false;printer.Enabled=false;Rows.Enabled=false;
            try
            {
                for(int i=0;i<requests.Length;i++)
                {
                    var request=requests[i];var row=selected[i];row.Cells["Result"].Value="출력 처리 중…";
                    var processing=WindowsOutputAdapter.Sta(()=>batch.Submit(request,adapter??new WindowsOutputAdapter()));
                    PrintOutcome outcome;
                    if(await Task.WhenAny(processing,Task.Delay(125000))!=processing){request.Deadline.Cancel();outcome=new PrintOutcome {Uncertain=true,Message="응답 시간 초과 · 제출 여부와 호스트 상태를 확인하세요. 지연 변환 후 새 제출은 취소합니다."};var observation=processing.ContinueWith(t=>{var ignored=t.Exception;request.Deadline.Dispose();},TaskScheduler.Default);GC.KeepAlive(observation);}
                    else{outcome=await processing;request.Deadline.Dispose();}
                    processed.Add(request.File);row.ReadOnly=true;row.Cells["Confirm"].Value=false;row.Cells["Result"].Value=outcome.Message;
                    if(outcome.Accepted)try{ActionStore.Patch(s=>s.Profiles[Path.GetExtension(request.File).ToLowerInvariant()]=request.Profile.Clone());}catch(Exception ex){row.Cells["Result"].Value=outcome.Message+" · 프로필 저장 실패: "+ex.Message;}
                }
                summary.Text="파일별 결과를 확인하세요. 이 창에서 처리한 파일은 다시 제출하지 않습니다. 엔진 완료는 실제 용지 출력의 보증이 아닙니다.";
            }
            finally{running=false;submit.Enabled=true;printer.Enabled=true;Rows.Enabled=true;}
        }
    }
}
