using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static partial class Probe
    {
        static string DuplicateTemplate(ProjectState s)
        {return new JavaScriptSerializer().Serialize(new{s.Color,s.Count,s.ActivePane,s.Names,s.Colors,s.Selected,s.Ratios,Paths=s.Tabs.Select(p=>p.Select(t=>t.Path.TrimEnd('\\')).ToArray()).ToArray()});}
        static string ManagementText(ProjectState s){return new JavaScriptSerializer().Serialize(s.Management);}
        static async Task<Form> DuplicateDialog()
        {
            var menu=await ProjectMenu();await MenuClick(menu,menu.Items.Cast<ToolStripItem>().First(i=>i.Text=="이 프로젝트 복제…"));
            if(!await Until(()=>Application.OpenForms.Cast<Form>().Any(f=>f.Text=="프로젝트 복제"),3000))throw new Exception("Duplicate dialog");
            return Application.OpenForms.Cast<Form>().First(f=>f.Text=="프로젝트 복제");
        }
        // Duplicate through the real menu, restart, then confirm both projects persist independently.
        // Leaves the source project and the open project list as it found them.
        static async Task ProjectDuplicate(string source)
        {
            form.SwitchProject(source);await ReadyPane(2);await VisibleOpened(form,4000);
            var keep=form.Management;
            var filled=ProjectManagement.Copy(keep);filled.Start="2026-11-01";filled.End="2027-01-31";filled.Amount=1234.5m;filled.Currency="USD";filled.Roots=new[]{root};
            filled.Contacts.Add(new ProjectContact{Role="합성 담당",Name="시험 담당자",Email="fixture@example.invalid"});
            filled.Milestones.Add(new ProjectMilestone{Name="합성 단계",Date="2026-12-01",Preset=form.CapturePreset()});filled.Undo=form.CapturePreset();
            form.SaveManagement(source,filled);
            Func<string,ProjectState> state=id=>form.ProjectStates.First(p=>p.Id==id);
            string name=form.ProjectName,template=DuplicateTemplate(state(source)),managed=ManagementText(state(source));int count=form.ProjectCount;

            var dialog=await DuplicateDialog();dialog.Close();await Task.Delay(180);
            Check("workspace_duplicate_cancel",form.ProjectCount==count&&form.CurrentProjectId==source,form.ProjectCount);
            dialog=await DuplicateDialog();var box=Descendants(dialog).OfType<TextBox>().First();string suggested=box.Text;
            await Mouse(Descendants(dialog).OfType<Button>().First(b=>b.Text=="복제"),new Point(25,15));
            await Until(()=>form.CurrentProjectId!=source,3000);string copy=form.CurrentProjectId;await ReadyPane(2);await VisibleOpened(form,4000);form.SavePaneSettings();
            Check("workspace_duplicate_real_menu",form.ProjectCount==count+1&&copy!=source&&suggested==name+" 복사본"&&form.ProjectName==suggested,new{name=form.ProjectName,suggested=suggested});
            Check("workspace_duplicate_layout_tabs",DuplicateTemplate(state(copy))==template,new{source=template,copy=DuplicateTemplate(state(copy))});
            Check("workspace_duplicate_no_management",ManagementText(state(copy))==new JavaScriptSerializer().Serialize(new ProjectManagement()),ManagementText(state(copy)));
            Check("workspace_duplicate_source_unchanged",DuplicateTemplate(state(source))==template&&ManagementText(state(source))==managed,DuplicateTemplate(state(source)));

            string other=Path.Combine(root,"B","Other");
            form.SetPaneIdentity(2,"복제본에서만 바꾼 패널",System.Drawing.Color.Peru);await Add(other);form.SetPaneCount(3);form.SavePaneSettings();
            string changed=DuplicateTemplate(state(copy));
            using(var restored=new ExplorerForm(null,true))
            {
                var a=restored.ProjectStates.First(p=>p.Id==source);var b=restored.ProjectStates.First(p=>p.Id==copy);
                Check("workspace_duplicate_restart_independent",restored.ProjectCount==count+1&&restored.CurrentProjectId==copy&&changed!=template&&DuplicateTemplate(a)==template&&ManagementText(a)==managed&&DuplicateTemplate(b)==changed&&ManagementText(b)==new JavaScriptSerializer().Serialize(new ProjectManagement()),new{source=DuplicateTemplate(a),copy=DuplicateTemplate(b)});
            }
            await ReadyPane(2);await RemoveViaMenu();form.SwitchProject(source);form.SaveManagement(source,keep);await ReadyPane(2);
        }
    }
}
