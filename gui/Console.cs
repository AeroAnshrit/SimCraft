using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Linq;
using System.Text;
partial class Workbench {
    int inletFactor=1,outletFactor=1,wallFactor=1,top=1,bottom=1;
    Dictionary<string,int> levels=new Dictionary<string,int>();
    TextBox terminal;
    StackPanel sizing;
    string Install(string name){
        string portable=Path.Combine(root,"apps","SolidCraft",name);
        return File.Exists(portable)?portable:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"SolidCraft",name);
    }
    void AddConsole(DockPanel page){
        var console=new DockPanel{Height=156};
        var title=new DockPanel{Background=B("#213a57")};
        var tools=Row();tools.Background=B(pale);DockIn(title,tools,Dock.Right);
        tools.Children.Add(Btn("E8C8","Copy",()=>Try(()=>Clipboard.SetText(terminal.Text))));
        tools.Children.Add(Btn("E74D","Clear",()=>terminal.Clear()));
        tools.Children.Add(Btn("E70D","Toggle",()=>console.Height=console.Height>40?30:156));
        title.Children.Add(T("OpenFOAM terminal    /    Live log",13,"White",true));
        DockIn(console,title);
        terminal=new TextBox{IsReadOnly=true,FontFamily=new FontFamily("Consolas"),FontSize=12,Foreground=B("#d2f1f5"),Background=B("#102339"),Padding=new Thickness(10,4,10,4),BorderThickness=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        console.Children.Add(terminal);DockIn(page,console,Dock.Bottom);
        AppendLog("Ready. Change sizing or refinement, then select Update mesh.\n");
    }
    void AppendLog(string line){
        if(terminal==null)return;
        if(terminal.Text.Length>96000)terminal.Text=terminal.Text.Substring(48000);
        terminal.AppendText(line);terminal.ScrollToEnd();
    }
    async Task<string> RunMesh(string args){
        var start=new ProcessStartInfo(Solver,args){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        start.EnvironmentVariables["SIMCRAFT_LOG"]="1";AppendLog("\n> "+args.Split(' ')[0]+"   "+DateTime.Now.ToString("T")+"\n");
        try{
            using(var child=Process.Start(start)){
                var result=child.StandardOutput.ReadToEndAsync();
                string line=await child.StandardError.ReadLineAsync();
                if(line!=null&&line.StartsWith("SIMCRAFT_CASE ")){
                    var stderr=child.StandardError.ReadToEndAsync();var files=new Dictionary<string,long>();string dir=line.Substring(14);
                    AppendLog(dir+"\n");
                    for(;;){
                        bool end=child.HasExited;
                        foreach(string name in new[]{"mesh.log","snappy.log","check.log"}){
                            string path=Path.Combine(dir,name);
                            if(!File.Exists(path))continue;
                            try{
                                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                                    if(!files.ContainsKey(name)){AppendLog("\n--- "+name+" ---\n");files[name]=0;}
                                    stream.Position=files[name];
                                    using(var reader=new StreamReader(stream)){
                                        string delta=reader.ReadToEnd();files[name]=stream.Position;
                                        if(delta.Length>0)AppendLog(delta);
                                    }
                                }
                            }catch(IOException){}
                        }
                        if(end)break;await Task.Delay(220);
                    }
                    line=await stderr;
                }
                var errors=line+await child.StandardError.ReadToEndAsync();
                await Task.Run(()=>child.WaitForExit());
                if(child.ExitCode!=0)throw new Exception(errors);
                AppendLog("\nCompleted • mesh checks passed.\n");return await result;
            }
        }catch(Exception ex){AppendLog("Failed: "+ex.Message+"\n");throw;}
    }
    static double[] Edges(int n,int a,int b){
        var coords=new List<double>{0};int q=Math.Max(1,n/4);
        for(int i=0;i<n;i++){
            int factor=i<q?a:i>=n-q?b:1;
            for(int j=1;j<=factor;j++)coords.Add((i+(double)j/factor)/n);
        }
        return coords.ToArray();
    }
    static int Factor(Dictionary<string,object> data,string key){return data!=null&&data.ContainsKey(key)?Math.Min(3,Math.Max(1,Convert.ToInt32(data[key]))):1;}
    void Factors(Dictionary<string,object> data){
        inletFactor=Factor(data,"inletFactor");outletFactor=Factor(data,"outletFactor");wallFactor=Factor(data,"wallFactor");
        bottom=Factor(data,"bottom");top=Factor(data,"top");
    }
    void AddFactor(StackPanel parent,string name,int value,Action<int> set){
        var row=Row();parent.Children.Add(row);
        var t=T(name);t.Width=126;row.Children.Add(t);
        var combo=new ComboBox{Width=98,Margin=new Thickness(3),Padding=new Thickness(4),ItemsSource=new[]{"1× base","2× finer","3× finer"},SelectedIndex=value-1};
        combo.SelectionChanged+=(s,e)=>{set(combo.SelectedIndex+1);meshDir="";report=null;UpdateEditor();};
        row.Children.Add(combo);
    }
    void AddSizing(StackPanel parent){
        sizing=parent;parent.Children.Add(Bar("Boundary refinement   /   outer bands"));
        if(Pipe){
            AddFactor(parent,"Inlet",inletFactor,k=>inletFactor=k);
            AddFactor(parent,"Outlet",outletFactor,k=>outletFactor=k);
            AddFactor(parent,"Wall",wallFactor,k=>wallFactor=k);
        }else{
            AddFactor(parent,"Top wall",top,k=>top=k);
            AddFactor(parent,"Bottom wall",bottom,k=>bottom=k);
        }
        var actions=Row();parent.Children.Add(actions);
        actions.Children.Add(Btn("E8A3","Finer",()=>Adjust(1.5)));
        actions.Children.Add(Btn("E71F","Coarser",()=>Adjust(.67)));
    }
    void Adjust(double ratio){
        if(Pipe)nx.Text=Math.Min(500,Math.Max(4,(int)Math.Round(axial*ratio))).ToString();
        ny.Text=Math.Min(Pipe?128:64,Math.Max(Pipe?3:8,(int)Math.Round((Pipe?radial:rows)*ratio))).ToString();
    }
}
