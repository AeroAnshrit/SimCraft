using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Globalization;
using Microsoft.Win32;

partial class Workbench {
    double inlet=.0005, viscosity=.000001;
    bool archive;
    string pv="";
    double Reynolds {get{return .002*radius*inlet/viscosity;}}
    bool Fluid(double u,double v){
        double re=.002*radius*u/v;
        if(!(u>=1e-6&&u<=1&&v>=1e-8&&v<=.01&&re>=.01&&re<=2000)){
            Say("Inlet 1e-6–1 m/s, ν 1e-8–0.01 m²/s and Reynolds 0.01–2000 required.");return false;
        }
        if(u!=inlet||v!=viscosity)report=null;
        inlet=u;viscosity=v;return true;
    }
    bool PipeApply(){
        if(fields[1]==null)return true;
        double u,v;
        if(!double.TryParse(fields[1].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out u)||
            !double.TryParse(fields[2].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out v)){
            Say("Enter numeric inlet and viscosity values.");return false;
        }
        return Fluid(u,v);
    }
    void FlowPanel(StackPanel p){
        bool graph=selected==4&&report!=null;
        if(selected<2||length==0){
            if(archive)p.Children.Add(T("Saved case. Relink CAD to edit geometry."));else CadDetails(p);
        }else if(selected==2){
            Prop(p,"Model","Steady laminar");
            Prop(p,"Inlet (m/s)",inlet.ToString("G8"),1);
            Prop(p,"Viscosity ν (m²/s)",viscosity.ToString("G8"),2);
            Prop(p,"Outlet / wall","0 Pa gauge / no slip");
            Prop(p,"Reynolds number",Reynolds.ToString("G5"));
            var a=Row();p.Children.Add(a);
            a.Children.Add(Btn("E73E","Apply",()=>Select(2)));
            a.Children.Add(Btn("E81E","Water ν = 1e-6",()=>{if(!busy)fields[2].Text="0.000001";}));
            p.Children.Add(Btn("E72A","Next: Solution",()=>Select(3)));
        }else if(!graph){
            Prop(p,"Solver","simpleFoam • SIMPLE");Prop(p,"Mesh",(Edges(axial,inletFactor,outletFactor).Length-1)+" × "+(Edges(radial,1,wallFactor).Length-1)+" × 1");
            Prop(p,"Inlet (m/s)",inlet.ToString());Prop(p,"Residual targets","U, p ≤ 1e-6");
            Prop(p,"Status",busy?"Running…":report==null?"Ready":(bool)report["converged"]?"Converged":"Iteration limit");
            if(!busy)p.Children.Add(Btn("E768","Check mesh and solve",()=>Launch(false),blue,true));
            if(report!=null)p.Children.Add(Btn("E72A","Results",()=>Select(4)));
        }else{
            p.Children.Add(Btn("E8A7","Open in ParaView",ParaView,blue,true));
            Prop(p,"Solver check",(bool)report["passed"]?"Passed":"Review log");
            Prop(p,"Iterations",report["iterations"].ToString());
            Prop(p,"Near axis (m/s)",Num("near_axis").ToString("G6"));
            Prop(p,"Outlet mean (m/s)",Num("outlet_mean").ToString("G6"));
            Prop(p,"Flow imbalance",(Num("flow_imbalance")*100).ToString("G4")+" %");
            Prop(p,"Profile difference",(100*Num("profile_difference")).ToString("G4")+" % of ref. peak");
            p.Children.Add(Btn("E896","Export profile CSV",Export));
        }
        DockIn(preview,Bar(graph?"Outlet velocity   /   Fully developed reference": "Pipe   /   axial–radial section"));
        preview.Children.Add(plot);DrawPlot();
    }
    double Num(string key){return Convert.ToDouble(report[key]);}
    void ViewPipe(string dir,Dictionary<string,object> data,bool saved){
        var pars=(Dictionary<string,object>)data["inputs"];
        int n=Convert.ToInt32(pars["axial"]),m=Convert.ToInt32(pars["radial"]);
        var a=File.ReadLines(Path.Combine(dir,"profile.csv")).Skip(1).Take(257)
            .Select(s=>s.Split(',').Select(z=>double.Parse(z,CultureInfo.InvariantCulture)).ToArray()).ToArray();
        double r=Convert.ToDouble(pars["radius"]),l=Convert.ToDouble(pars["length"]),u=Convert.ToDouble(pars["inlet"]),v=Convert.ToDouble(pars["viscosity"]);
        if(n<4||n>500||m<3||m>128||a.Length!=Edges(m,1,Factor(pars,"wallFactor")).Length-1||a.Any(row=>row.Length!=3||row.Any(x=>!(Math.Abs(x)<200)))||
           !(r>=.01&&r<=100000&&l>=.01&&l<=100000&&u>=1e-6&&u<=1&&v>=1e-8&&v<=.01)||
           !(data["passed"] is bool)||!(data["converged"] is bool))throw new Exception("Invalid pipe report.");
        foreach(string key in new[]{"iterations","outlet_mean","near_axis","flow_imbalance","profile_difference"})Convert.ToDouble(data[key]);
        if(saved){Unlink();archive=true;systemPresent=geometryPresent=true;}
        Factors(pars);radius=r;length=l;axial=n;radial=m;inlet=u;viscosity=v;
        folder=meshDir=dir;report=data;profile=a;selected=4;
        quality="Solved case • "+n*m+" cells";
        Say(((bool)data["passed"]?"Convergence and flow checks passed":"Review solver log")+"   •   Re "+Reynolds.ToString("G4")+"   •   "+data["iterations"]+" iterations");
        Refresh();
    }
    async Task SolvePipe(){
        if(busy||importing||meshing||!Apply())return;
        if(length<=0||(!archive&&File.GetLastWriteTimeUtc(linked)!=stamp)){Say("Wait for a valid CAD link.");return;}
        busy=true;selected=3;report=null;Refresh();Say("Regenerating a checked mesh and solving steady pipe flow…");
        try{
            var input=json.Serialize(new {length,radius,axial,radial,inlet,viscosity,inletFactor,outletFactor,wallFactor});
            var text=await ExecFile(Solver,"pipe \""+input.Replace("\"","\\\"")+"\"");
            if(!archive&&File.GetLastWriteTimeUtc(linked)!=stamp)throw new Exception("Design changed during solve. Run again.");
            var data=json.Deserialize<Dictionary<string,object>>(text);
            ViewPipe((string)data["case_dir"],data,false);
        }catch(Exception ex){Say("Solve failed. "+ex.Message);}
        finally{busy=false;Refresh();}
    }
    void ParaView(){
        if(!geometryPresent||busy||importing||!Apply())return;
        if(internalOnly&&fluidCase!=""){LaunchViewer(fluidCase,true);return;}
        if(report==null){Say("Solve first or load a report.");return;}
        LaunchViewer(folder,false);
    }
    void LaunchViewer(string source,bool grid){
        Try(()=>{
            string file=Path.Combine(source,"case.foam");
            if(!File.Exists(file))throw new Exception("case.foam is missing.");
            string portable=Path.Combine(root,"apps","ParaView","bin","paraview.exe");if(File.Exists(portable))pv=portable;
            if(!File.Exists(pv)){
                foreach(var key in new[]{Registry.LocalMachine,Registry.CurrentUser}){
                    using(var apps=key.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")){
                        if(apps==null)continue;
                        foreach(string name in apps.GetSubKeyNames()){
                            using(var item=apps.OpenSubKey(name)){
                                if(item==null||!Convert.ToString(item.GetValue("DisplayName")).StartsWith("ParaView"))continue;
                                string location=Convert.ToString(item.GetValue("InstallLocation"));
                                if(!Path.IsPathRooted(location))continue;
                                string candidate=Path.Combine(location,"bin","paraview.exe");
                                if(File.Exists(candidate))pv=candidate;
                            }
                        }
                    }
                }
            }
            if(!File.Exists(pv)){
                var d=new OpenFileDialog{Filter="ParaView|paraview.exe",Title="Locate ParaView"};
                if(d.ShowDialog()!=true)return;pv=d.FileName;
            }
            string script=Path.Combine(root,"gui",grid?"grid.py":"view.py");
            var start=new ProcessStartInfo(pv,"--script=\""+script+"\""){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(pv)};
            start.EnvironmentVariables["SIMCRAFT_FOAM"]=file;
            Process.Start(start).Dispose();Say("Opening ParaView   •   "+Path.GetFileName(source));
        });
    }
}
