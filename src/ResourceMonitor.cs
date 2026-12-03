using System;using System.Collections.Generic;using System.Diagnostics;using System.Drawing;using System.Linq;using System.Runtime.InteropServices;using System.Text;using System.Windows.Forms;
namespace ProjectExplorer{
internal sealed class ResourceTabRow{internal string Project,Pane,Tab,State;internal long HostHwnd,ViewHwnd,Payload;}
internal sealed class ReferenceComparer:IEqualityComparer<object>{public new bool Equals(object x,object y){return ReferenceEquals(x,y);}public int GetHashCode(object x){return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x);}}
internal sealed partial class ShellDarkView{
 internal long CachePayloadBytes{get{long bytes=0;var seen=new HashSet<object>(new ReferenceComparer());Action<string> add=s=>{if(!string.IsNullOrEmpty(s)&&seen.Add(s))bytes+=s.Length*2L;};foreach(var item in items.Values.Concat(nameCache.Values)){if(!seen.Add(item))continue;add(item.Text);add(item.NativeText);add(item.Date);add(item.ShortDate);add(item.WideDate);add(item.Fitted);if(item.Columns!=null)foreach(string value in item.Columns)add(value);}if(documentIcon!=null)bytes+=documentIcon.Width*documentIcon.Height*4L;if(folderIcon!=null)bytes+=folderIcon.Width*folderIcon.Height*4L;return bytes;}}
}
public sealed partial class ExplorerHost{internal long TrackedCachePayload{get{return dark.CachePayloadBytes;}}}
public sealed partial class ExplorerForm{
 ResourceMonitorWindow resourceMonitor;
 readonly HashSet<TabPage> idleReleasedTabs=new HashSet<TabPage>();
 internal ResourceMonitorWindow ResourceMonitor{get{return resourceMonitor;}}
 internal ResourceTabRow[] ResourceTabs(){var rows=new List<ResourceTabRow>();foreach(var project in projects)for(int i=0;i<project.Panes.Count;i++){var pane=project.Panes[i];foreach(TabPage page in pane.Tabs.TabPages){var host=page.Tag as ExplorerHost;TabSnapshot saved;tabStates.TryGetValue(page,out saved);string path=host!=null?host.LocationPath:saved==null?"":saved.Path;rows.Add(new ResourceTabRow{Project=project.State.Name,Pane=(i+1)+" · "+pane.PaneName,Tab=ShortName(path),State=host==null?(idleReleasedTabs.Contains(page)?"20분 해제":"대기"):host.IsBusy?"여는 중":host.CanInteract?"열림":"오류/재시도",HostHwnd=host!=null&&host.IsHandleCreated?host.Handle.ToInt64():0,ViewHwnd=host==null?0:host.ListWindow.ToInt64(),Payload=host==null?0:host.TrackedCachePayload});}}return rows.ToArray();}
 internal void OpenResourceMonitor(){if(resourceMonitor!=null&&!resourceMonitor.IsDisposed){resourceMonitor.Activate();return;}resourceMonitor=new ResourceMonitorWindow(this);resourceMonitor.FormClosed+=delegate{resourceMonitor=null;};resourceMonitor.Show(this);}
}
internal sealed class ResourceMonitorWindow:DarkToolWindow{
 [StructLayout(LayoutKind.Sequential)]struct MemoryStatus{public uint Length,Load;public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,Extended;}
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalMemoryStatusEx(ref MemoryStatus data);
 readonly ExplorerForm owner;readonly Timer refresh=new Timer{Interval=2000};readonly Label summary=new Label{Dock=DockStyle.Top,Height=104,Padding=new Padding(10,6,10,4)};
 readonly Label definitions=new Label{Dock=DockStyle.Top,Height=50,Padding=new Padding(10,2,10,4),Text="전체 메모리: 이 프로세스의 Private/WS · WS/물리 비율 = WS ÷ 시스템 전체 물리 메모리\r\n탭 캐시: 앱이 추적한 탭 캐시만 집계 · 비율은 탭 캐시 합계 대비 (전체 메모리 분배 아님)",AccessibleName="전체 메모리와 탭 캐시 비율의 정의"};
 readonly CheckBox details=new CheckBox{Dock=DockStyle.Top,Height=26,Padding=new Padding(10,0,0,0),Text="HWND 상세 보기",AccessibleName="탭의 네이티브 창 핸들 상세 보기"};
 readonly TextBox rows=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both,BorderStyle=BorderStyle.None,AccessibleName="프로젝트 패널 탭별 열린 뷰와 앱이 추적한 탭 캐시"};
 readonly Label limits=new Label{Dock=DockStyle.Bottom,Height=44,Padding=new Padding(10,4,10,4),Text="문자·아이콘만 집계하며 객체·CLR·COM·Shell·공유 폰트 비용은 제외합니다.\r\n열린 동안만 2초 갱신 · 닫으면 해제 · 파일 탐색/대기 탭 열기/강제 GC 없음 · 최대 2,048행."};readonly ScrollOverlay scroll;TimeSpan previousCpu;readonly Stopwatch sampleClock=Stopwatch.StartNew();long previousTicks;internal int Samples;
 internal ResourceMonitorWindow(ExplorerForm form){owner=form;Text="리소스 모니터";AccessibleName=Text;ClientSize=new Size(880,470);MinimumSize=new Size(640,360);StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;MinimizeBox=MaximizeBox=false;var holder=new Panel{Dock=DockStyle.Fill,Padding=new Padding(10,4,10,6)};holder.Controls.Add(rows);Content.Controls.Add(holder);Content.Controls.Add(limits);Content.Controls.Add(details);Content.Controls.Add(definitions);Content.Controls.Add(summary);details.CheckedChanged+=delegate{if(Visible)UpdateSample();};scroll=new ScrollOverlay(holder,()=>rows.Handle,null,null,delegate(bool vertical,int position){Native.SendMessage(rows.Handle,vertical?0x115u:0x114u,new IntPtr(4|(position<<16)),IntPtr.Zero);},true);refresh.Tick+=delegate{if(Visible)UpdateSample();};Shown+=delegate{UpdateSample();refresh.Start();};ApplyPalette();}
 internal void ApplyPalette(){ApplyWindowPalette();BackColor=Palette.Line;foreach(Control c in new Control[]{Content,summary,definitions,details,rows,limits}){c.BackColor=Palette.Surface;c.ForeColor=c==limits||c==definitions?Palette.Muted:Palette.Text;}OwnedWindowFrame.Round(this);scroll.Update();}
 internal void UpdateSample()
 {
  using(var p=Process.GetCurrentProcess())
  {
   p.Refresh();long ticks=sampleClock.ElapsedTicks;double elapsed=(ticks-previousTicks)/(double)Stopwatch.Frequency;
   double core=Samples==0||elapsed<=0?0:(p.TotalProcessorTime-previousCpu).TotalSeconds/elapsed*100;
   previousCpu=p.TotalProcessorTime;previousTicks=ticks;
   var memory=new MemoryStatus{Length=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
   bool physical=GlobalMemoryStatusEx(ref memory)&&memory.TotalPhysical>0;
   var tabs=owner.ResourceTabs();long payload=tabs.Sum(t=>t.Payload);
   summary.Text=string.Format("프로세스 Private {0:F1} MiB · Working Set {1:F1} MiB\r\n{2}\r\nCPU {3}\r\n핸들 {4} · 탭 {5} · 실제 Shell 뷰 {6} · 탭 캐시 합계 {7:F1} KiB\r\n{8:HH:mm:ss} 로컬 실측 · 1 MiB = 1,048,576 bytes · CPU 1코어 100% / 전체 논리 CPU {9}개",
    p.PrivateMemorySize64/1048576.0,p.WorkingSet64/1048576.0,
    physical?"WS / 시스템 물리 "+(100.0*p.WorkingSet64/memory.TotalPhysical).ToString("F2")+"% (분모 "+(memory.TotalPhysical/1048576.0).ToString("F0")+" MiB)":"시스템 물리 메모리 확인 불가",
    Samples==0?"첫 표본 대기":core.ToString("F1")+"% (1코어), "+(core/Environment.ProcessorCount).ToString("F2")+"% (전체)",
    p.HandleCount,tabs.Length,tabs.Count(t=>t.ViewHwnd!=0),payload/1024.0,DateTime.Now,Environment.ProcessorCount);
   var text=new StringBuilder();
   foreach(var t in tabs.Take(2048))
   {
    text.AppendLine(t.Project+" / "+t.Pane+" / "+t.Tab+" · "+t.State);
    text.AppendLine("    캐시 "+(t.Payload/1024.0).ToString("F2")+" KiB · 탭 캐시 합계의 "+(payload==0?"—":(t.Payload*100.0/payload).ToString("F2")+"%"));
    if(details.Checked)text.AppendLine("    목록 HWND 0x"+t.ViewHwnd.ToString("X")+" · 호스트 HWND 0x"+t.HostHwnd.ToString("X"));
   }
   int first=Native.SendMessage(rows.Handle,0xCE,IntPtr.Zero,IntPtr.Zero).ToInt32();
   int start=rows.SelectionStart,length=rows.SelectionLength;rows.Text=text.ToString();
   rows.Select(Math.Min(start,rows.TextLength),Math.Min(length,Math.Max(0,rows.TextLength-start)));
   int current=Native.SendMessage(rows.Handle,0xCE,IntPtr.Zero,IntPtr.Zero).ToInt32();
   Native.SendMessage(rows.Handle,0xB6,IntPtr.Zero,new IntPtr(first-current));Samples++;scroll.Update();
  }
 }
 protected override void Dispose(bool disposing){if(disposing){refresh.Stop();refresh.Dispose();scroll.Dispose();}base.Dispose(disposing);}
}
}
