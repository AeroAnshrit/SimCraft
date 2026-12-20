using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

partial class Workbench {
    Window assistant;
    TextBox transcript,request;
    ComboBox provider;
    string codex;
    bool thinking;
    void Chat(string text){
        if(transcript==null)return;
        transcript.AppendText(text+"\r\n\r\n");transcript.ScrollToEnd();
    }
    void Agent(){
        if(assistant!=null){assistant.Activate();return;}
        assistant=new Window{Owner=this,Title="SimCraft   /   Simulation agent",Width=425,Height=620,MinWidth=350,MinHeight=480,FontFamily=FontFamily,FontSize=14,Background=System.Windows.Media.Brushes.White,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new DockPanel();assistant.Content=layout;
        DockIn(layout,Box(T("Simulation agent",16,"White",true),"#173958"));
        provider=new ComboBox{Margin=new Thickness(10),Padding=new Thickness(6)};
        provider.Items.Add("Local controls • offline");provider.Items.Add("Codex CLI • installed account");provider.SelectedIndex=0;
        DockIn(layout,provider);
        var note=T("Local controls use the commands below.",12);note.TextWrapping=TextWrapping.Wrap;
        provider.SelectionChanged+=(s,e)=>note.Text=provider.SelectedIndex==0?"Local controls use the commands below.":"Send your prompt and numeric simulation state to Codex. Review each action before it runs.";
        DockIn(layout,note);
        var actions=Row();DockIn(layout,actions,Dock.Bottom);
        actions.Children.Add(Btn("E724","Send",Ask,blue,true));
        actions.Children.Add(Btn("E838","Status",()=>Chat(State())));
        actions.Children.Add(Btn("E8E5","Locate Codex",()=>{
            var d=new OpenFileDialog{Filter="Codex CLI|codex.exe"};if(d.ShowDialog()==true){codex=d.FileName;provider.SelectedIndex=1;}
        }));
        request=new TextBox{Margin=new Thickness(10),Padding=new Thickness(7),TextWrapping=TextWrapping.Wrap,MinHeight=53};
        request.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;Ask();}};
        DockIn(layout,request,Dock.Bottom);
        transcript=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,BorderThickness=new Thickness(0),Margin=new Thickness(12)};
        layout.Children.Add(transcript);
        Chat("Commands\npipe example  ·  mesh  ·  fluid mesh  ·  setup  ·  solve\nresults  ·  paraview  ·  status\ninlet 0.0005   or   viscosity 1e-6\n\nSelect Codex for natural language. Only a single supported action can run per message.");
        Chat(State());
        assistant.Closed+=(s,e)=>{assistant=null;};assistant.Show();request.Focus();
    }
    string State(){
        if(!geometryPresent)return "No active geometry";if(internalOnly)return surface==""?"Invalid STL":"Internal flow • "+CoordinateText()+" mm • "+(fluidCase==""?"preview":"checked mesh");
        string s=Pipe?"Pipe "+Dimensions()+", "+axial+" × "+radial+", inlet "+inlet+" m/s, ν "+viscosity+" m²/s, Re "+Reynolds.ToString("G5"):
            "Couette • "+rows+" rows, wall "+speed+" m/s, ν "+nu+" m²/s";
        if(busy)return s+" • running";
        if(report==null)return s+" • no current result";
        return s+((bool)report["passed"]?" • checks passed":" • review required")+
            (Pipe?" • outlet mean "+Num("outlet_mean").ToString("G6")+", near axis "+Num("near_axis").ToString("G6")+" m/s":" • maximum error "+ErrorText());
    }
    async Task<string> Plan(string prompt){
        if(!File.Exists(codex))codex=(Environment.GetEnvironmentVariable("PATH")??"").Split(';')
            .Select(p=>Path.Combine(p.Trim('"'),"codex.exe")).FirstOrDefault(File.Exists);
        if(!File.Exists(codex))throw new Exception("Choose Locate Codex and select codex.exe.");
        string work=Path.Combine(Runs,"agent-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        var info=new ProcessStartInfo(codex,"exec --ignore-user-config --ignore-rules --no-subagents --ephemeral --skip-git-repo-check --sandbox read-only -o reply.txt -"){
            WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var child=Process.Start(info)){
            var output=child.StandardOutput.ReadToEndAsync();var error=child.StandardError.ReadToEndAsync();
            string context="You are SimCraft's CFD planner. Do not use tools. Reply with exactly one line. For an action return exactly one command: pipe example, mesh, fluid mesh, setup, solve, results, paraview, status, inlet NUMBER (m/s), viscosity NUMBER (m2/s). For questions or unsupported actions return a short explanation starting with answer: . Do not claim to have run actions. State: "+State()+"\nUser: "+prompt;
            byte[] bytes=Encoding.UTF8.GetBytes(context);await child.StandardInput.BaseStream.WriteAsync(bytes,0,bytes.Length);child.StandardInput.Close();
            if(!await Task.Run(()=>child.WaitForExit(90000))){child.Kill();throw new Exception("Codex timed out.");}
            await output;await error;
            string reply=Path.Combine(work,"reply.txt");
            if(child.ExitCode!=0||!File.Exists(reply))throw new Exception("Codex could not respond. Check your CLI sign-in or use Local controls.");
            string result=File.ReadAllText(reply).Trim();File.Delete(reply);return result;
        }
    }
    async void Ask(){
        if(thinking||busy||meshing||importing||editor!=null||!Apply()){Chat("Wait for the current task or check inputs.");return;}
        string prompt=request.Text.Trim();if(prompt=="")return;
        var owner=assistant;thinking=true;request.Clear();Chat("You   "+prompt);
        try{
            string before=State();string action=provider.SelectedIndex==0?prompt:await Plan(prompt);
            if(assistant!=owner)return;
            if(action.StartsWith("answer:",StringComparison.OrdinalIgnoreCase)){Chat(action.Substring(7));return;}
            if(!Apply()||before!=State()||busy||importing||editor!=null){Chat("State changed. Ask again.");return;}
            await ActionFor(action,true);
        }catch(Exception ex){Chat(ex.Message);}finally{thinking=false;}
    }
    async Task ActionFor(string input,bool review){
        string cmd=input.Trim().ToLowerInvariant();
        if(cmd=="status"){Chat(State());return;}
        if(!Regex.IsMatch(cmd,@"^(pipe example|mesh|fluid mesh|setup|solve|results|paraview|(inlet|viscosity) [0-9]+(\.[0-9]+)?(e[+-]?[0-9]+)?)$")){
            Chat("Unsupported command. Use the listed controls or switch to Codex.");return;
        }
        if(cmd!="pipe example"&&!geometryPresent){Chat("Restore the system first.");return;}
        if(review&&MessageBox.Show(assistant,"Apply “"+cmd+"” to the current simulation?","Review action",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){Chat("Cancelled.");return;}
        if(busy||meshing||importing||editor!=null)return;
        switch(cmd){
            case "pipe example":await LoadExample();break;
            case "mesh":OpenMesh();break;
            case "fluid mesh":FluidEditor();break;
            case "setup":Select(2);break;
            case "solve":await Run(false);break;
            case "results":Select(4);break;
            case "paraview":ParaView();break;
            default:
                if(!Pipe||internalOnly){Chat("Open a pipe first.");return;}
                double val=double.Parse(cmd.Split(' ')[1],System.Globalization.CultureInfo.InvariantCulture);
                if(Fluid(cmd.StartsWith("inlet")?val:inlet,cmd.StartsWith("viscosity")?val:viscosity)){selected=2;Refresh();}else Chat(status.Text);
                break;
        }
        Chat(State()+"\n"+status.Text);
    }
}
