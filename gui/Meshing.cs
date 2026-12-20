using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using System.Globalization;

partial class Workbench {
    string linked="",meshDir="",quality="",failure="";
    DateTime stamp,armed;
    int axial=100,radial=20;
    double length,radius;
    bool importing,meshing;
    bool Pipe {get{return archive||linked.Length>0;}}
    string Inbox {get{return Path.Combine(root,"Geometry");}}
    string MeshEngine {get{return Solver;}}
    readonly DispatcherTimer poll=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    void StartLink(){
        Directory.CreateDirectory(Inbox);
        armed=DateTime.UtcNow;
        poll.Tick+=async(s,e)=>{try{await CheckSave();}catch(Exception ex){Say(ex.Message);}};
        poll.Start();
    }
    void Unlink(){
        Factors(null);archive=false;inlet=.0005;viscosity=1e-6;ResetSurface();watchRecent=false;linked=meshDir=failure=quality="";length=radius=0;armed=DateTime.UtcNow;
    }
    string RecentSave(){
        var files=Directory.GetFiles(Inbox,"*.sc").Concat(Directory.GetFiles(Inbox,"*.stl")).ToList();
        // SolidCraft stores the recent list as escaped JSON inside app.ron.
        if(watchRecent){
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SolidCraft","data","app.ron");
            if(File.Exists(path)){
                string data=File.ReadAllText(path).Replace("\\\"","\"").Replace("\\\\","\\");
                foreach(Match hit in Regex.Matches(data,@"(?i)""recent""\s*:\s*\[\s*""([A-Z]:[^""]+\.sc)""")){
                    string file=hit.Groups[1].Value.Replace("\\\\","\\");
                    if(file.IndexOf("\\recovery\\",StringComparison.OrdinalIgnoreCase)<0)files.Add(file);
                }
            }
        }
        return files.Where(x=>File.Exists(x)&&(File.GetLastWriteTimeUtc(x)>armed||File.GetCreationTimeUtc(x)>armed))
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }
    bool watchRecent;
    async Task CheckSave(){
        if((editor!=null&&domain!=null)||archive||importing||meshing||busy||!geometryPresent||editor!=null&&!Pipe)return;
        string file=Pipe?linked:null;
        if(!Pipe||watchRecent){
            string newer=null;try{newer=RecentSave();}catch(IOException){return;}
            if(newer!=null&&(!Pipe||File.GetLastWriteTimeUtc(newer)>stamp))file=newer;
        }
        if(file==null)return;
        var when=File.GetLastWriteTimeUtc(file);
        if((file!=linked||when!=stamp)&&when<DateTime.UtcNow.AddMilliseconds(-450))await Import(file);
    }
    async void Choose(){
        if(importing||meshing||busy)return;
        var d=new OpenFileDialog{Filter="SolidCraft or named ASCII STL|*.sc;*.stl",InitialDirectory=Inbox};
        if(d.ShowDialog()==true){systemPresent=geometryPresent=true;await Import(d.FileName);}
    }
    async Task<string> ExecFile(string exe,string args){
        var start=new ProcessStartInfo(exe,args){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
        using(var proc=Process.Start(start)){
            var output=proc.StandardOutput.ReadToEndAsync();var errors=proc.StandardError.ReadToEndAsync();
            if(!await Task.Run(()=>proc.WaitForExit(90000))){proc.Kill();throw new Exception("Operation timed out.");}
            string text=await output,err=await errors;
            if(proc.ExitCode!=0&&!(args.StartsWith("pipe ")&&text.TrimStart().StartsWith("{")))throw new Exception(err.Length>0?err:"Command failed.");
            return text;
        }
    }
    static double[] Vec(object value){return ((System.Collections.IEnumerable)value).Cast<object>().Select(z=>Convert.ToDouble(z)).ToArray();}
    static double Dot(double[] a,double[] b){return a.Zip(b,(x,y)=>x*y).Sum();}
    static double[] Cylinder(string path){
        var parser=new JavaScriptSerializer{MaxJsonLength=64000000};
        var model=parser.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
        var bodies=(System.Collections.IList)model["bodies"];
        if((string)model["unit"]!="mm"||bodies.Count!=1)throw new Exception("Use a single cylindrical fluid body in mm.");
        var body=(Dictionary<string,object>)bodies[0];
        var surfaces=((System.Collections.IEnumerable)body["faces"]).Cast<Dictionary<string,object>>().Select(f=>(Dictionary<string,object>)f["surface"]).ToList();
        var planes=surfaces.Where(f=>(string)f["type"]=="plane").ToList();
        var side=surfaces.FirstOrDefault(f=>(string)f["type"]=="cylinder");
        if(!(bool)body["closed"]||surfaces.Count!=3||planes.Count!=2||side==null)
            throw new Exception("Unsupported geometry. Use one closed cylinder representing the fluid volume.");
        var axis=Vec(side["axis"]);
        if(planes.Any(f=>Math.Abs(Math.Abs(Dot(axis,Vec(f["normal"])))-1)>1e-7))
            throw new Exception("The pipe ends must be perpendicular to the axis.");
        var ends=planes.Select(f=>Dot(axis,Vec(f["point"]))).ToArray();
        double l=Math.Abs(ends[1]-ends[0]),r=Convert.ToDouble(side["radius"]);
        if(!(l>=.01&&l<=100000&&r>=.01&&r<=100000))throw new Exception("Unsupported CAD dimensions.");
        return new[]{l,r};
    }
    async Task Import(string file){
        if(importing||busy||meshing)return;
        ResetSurface();importing=true;archive=false;linked=file;stamp=File.GetLastWriteTimeUtc(file);watchRecent=false;
        meshDir=quality=failure="";length=radius=0;report=null;selected=0;
        string tmp=Path.Combine(Inbox,Guid.NewGuid()+".json");
        try{
            Say("Reading "+Path.GetFileName(file)+" …");
            if(file.EndsWith(".stl",StringComparison.OrdinalIgnoreCase)){
                internalOnly=true;await ReadSurface(file);Say("Named fluid STL linked. Select Mesh.");return;
            }
            string cli=Install("solidcraft-cli.exe");
            await ExecFile(cli,"export-snapshot \""+file+"\" --out \""+tmp+"\" --tolerance 0.05");
            await ReadSurface(tmp);
            double[] size;
            try{size=await Task.Run(()=>Cylinder(tmp));}
            catch{internalOnly=true;Say("Inner bore extracted and openings capped. Select Mesh.");return;}
            length=size[0];radius=size[1];
            Say("Linked "+Path.GetFileName(file)+"   •   "+Dimensions()+"   •   Select Mesh to generate cells.");
        }catch(Exception ex){failure=ex.Message;Say("CAD link: "+failure);}
        finally{
            importing=false;Refresh();UpdateEditor();
            if(File.Exists(tmp))Try(()=>File.Delete(tmp));
        }
    }
    string Dimensions(){return length.ToString("G6")+" mm × Ø "+(2*radius).ToString("G6")+" mm";}
    void CadDetails(StackPanel p){
        p.Children.Add(Btn("E8A7","Edit in SolidCraft",OpenCad,blue,true));
        Prop(p,"Design",Path.GetFileName(linked));
        if(length>0){
            Prop(p,"Fluid volume",Dimensions());Prop(p,"Model","Axisymmetric • 5°");
            Prop(p,"Mesh",meshDir==""?"Generate required":"Checked");
            p.Children.Add(Btn("E80A","Open meshing",OpenMesh));if(surface!="")p.Children.Add(Btn("E809","3D internal STL",()=>FluidEditor()));
            p.Children.Add(T("Steady flow   •   Select Setup to configure",12));
        }else p.Children.Add(new TextBlock{Text=failure,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8),Foreground=B("#ad431f")});
        p.Children.Add(Btn("E72B","Return to Couette",()=>{if(!busy&&!importing){Unlink();NewProject();}}));
    }
    Window editor;
    Canvas view;
    TextBox nx,ny;
    TextBlock summary,meta;
    void UpdateEditor(){
        if(editor==null||domain!=null)return;
        meta.Text=Pipe?Path.GetFileName(linked)+"\n"+Dimensions()+"\nAxisymmetric wedge   •   5°":"Couette channel\n10 × 10 mm   •   2D";
        summary.Text=meshing?"Running blockMesh and checkMesh…":failure!=""?failure:meshDir==""?"Preview only • Update to check the grid.":quality;
        RenderGrid(view,true);
    }
    void RenderGrid(Canvas c,bool full){
        c.Children.Clear();double w=c.ActualWidth,h=c.ActualHeight;
        if(w<120||h<100)return;
        if(Pipe&&length==0){Place(c,T("Waiting for a valid cylindrical fluid body.",13),10,30);return;}
        double l=Pipe?length:10,r=Pipe?radius:10;
        var xg=Pipe?Edges(axial,inletFactor,outletFactor):Edges(4,1,1);
        var yg=Pipe?Edges(radial,1,wallFactor):Edges(rows,bottom,top);
        int n=xg.Length-1,m=yg.Length-1;
        double scale=Math.Min((w-116)/l,(h-94)/r)*(full?magnify:1);
        double x=(w-scale*l)/2,y=(h-scale*r)/2,a=w-x,b=h-y;
        var rect=new System.Windows.Shapes.Rectangle{Width=a-x,Height=b-y,Fill=B("#d6f1fc")};Place(c,rect,x,y);
        if(full||selected==1){
            for(int i=1;i<n;i++)LineTo(c,x+(a-x)*xg[i],y,x+(a-x)*xg[i],b,"#5086a9",.65);
            for(int i=1;i<m;i++)LineTo(c,x,b-(b-y)*yg[i],a,b-(b-y)*yg[i],"#5086a9",.65);
        }
        LineTo(c,x,y,a,y,ink,2);LineTo(c,x,b,a,b,"#9956b1",2);LineTo(c,x,y,x,b,green,3);LineTo(c,a,y,a,b,"#c45320",3);
        Place(c,T((Pipe?"Wall":"Top")+"   •   "+l.ToString("G5")+" mm",12,ink,true),w/2-64,y-28);
        Place(c,T(Pipe?"Axis of symmetry":"Bottom",12,"#75348c",true),w/2-65,b+4);
        Place(c,T(Pipe?"Inlet":"Cyclic",12,green,true),x-54,h/2-11);
        Place(c,T(Pipe?"Outlet":"Cyclic",12,"#b64911",true),a-4,h/2-11);
        if(full)Place(c,T(n+" × "+m+"   /   "+n*m+" cells     •     "+(Pipe?"Radius ":"Height ")+r.ToString("G5")+" mm",13,ink,true),8,8);
    }
    double magnify=1;
    bool Counts(){
        int n,m;
        if(!int.TryParse(nx.Text,out n)||!int.TryParse(ny.Text,out m)||n<4||n>500||m<(Pipe?3:8)||m>(Pipe?128:64))return false;
        if(Pipe){axial=n;radial=m;}else{if(rows!=m)report=null;rows=m;}
        return true;
    }
    async Task Generate(){
        if(meshing||importing)return;
        await CheckSave();
        if(importing||meshing||editor==null)return;
        if(internalOnly){summary.Text="Geometry changed. Reopen the internal mesh.";return;}if(!Counts()){summary.Text=Pipe?"Axial 4–500, radial 3–128.":"Rows must be 8–64.";return;}
        if(Pipe&&!archive&&(length<=0||File.GetLastWriteTimeUtc(linked)!=stamp)){summary.Text="Wait for a valid saved cylinder.";return;}
        sizing.IsEnabled=false;meshing=true;report=null;meshDir="";UpdateEditor();nx.IsEnabled=ny.IsEnabled=false;
        try{
            string input=json.Serialize(new {kind=Pipe?"pipe":"channel",length,radius,axial,radial=Pipe?radial:rows,inletFactor=Pipe?inletFactor:1,outletFactor=Pipe?outletFactor:1,wallFactor,top,bottom});
            string text=await RunMesh("mesh \""+input.Replace("\"","\\\"")+"\"");
            var info=json.Deserialize<Dictionary<string,object>>(text);
            if(Pipe&&!archive&&stamp!=File.GetLastWriteTimeUtc(linked))throw new Exception("Geometry changed. Regenerate.");
            string dir=(string)info["case_dir"];
            var metrics=File.ReadLines(Path.Combine(dir,"check.log")).Select(x=>x.Trim()).Where(x=>x.StartsWith("Max aspect ratio")||x.StartsWith("Max skewness")||x.StartsWith("Mesh non-orthogonality Max")).Select(x=>x.Replace("Mesh non-orthogonality Max:","Max non-orthogonality").Split(new[]{" average:"," OK."},StringSplitOptions.None)[0]);
            quality="Mesh OK   •   "+info["cells"]+" cells\n"+info["points"]+" points   /   "+info["faces"]+" faces\n"+string.Join("\n",metrics);
            meshDir=dir;Say("checkMesh passed   •   "+info["cells"]+" cells   •   "+Path.GetFileName(dir));
        }catch(Exception ex){Say(ex.Message);quality=ex.Message;}
        finally{sizing.IsEnabled=true;meshing=false;nx.IsEnabled=Pipe;ny.IsEnabled=true;Refresh();UpdateEditor();if(meshDir=="")summary.Text=quality;}
    }

    async void Example(){await LoadExample();}
    async Task LoadExample(){
        if(busy||importing)return;
        string design=Path.Combine(Inbox,"Pipe.sc");
        try{if(!File.Exists(design))File.Copy(Path.Combine(root,"examples","pipe.sc"),design);}catch(Exception ex){Say(ex.Message);return;}
        systemPresent=geometryPresent=true;await Import(design);
    }
    void OpenMesh(){
        if(!geometryPresent||busy||importing||editor!=null||!Apply())return;
        if(internalOnly){FluidEditor();return;}
        selected=1;Refresh();magnify=1;
        editor=new Window{Owner=this,Title="SimCraft Meshing   •   OpenFOAM",Width=1160,Height=845,MinWidth=850,MinHeight=610,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
        var page=new DockPanel();editor.Content=page;
        var ribbon=Row();ribbon.Margin=new Thickness(6);DockIn(page,Box(ribbon,"White"));
        ribbon.Children.Add(Btn("E768","Update mesh",async()=>await Generate(),blue,true));
        ribbon.Children.Add(Btn("E8B7","Mesh files",()=>{if(meshDir!="")Browse(meshDir);else summary.Text="Generate a mesh first."; }));
        ribbon.Children.Add(Btn("E8A5","Check log",()=>{if(meshDir!="")Process.Start("notepad.exe","\""+Path.Combine(meshDir,"check.log")+"\"");else summary.Text="Generate a mesh first."; }));
        ribbon.Children.Add(Btn("E71F","Zoom out",()=>{magnify=Math.Max(.3,magnify-.15);UpdateEditor();}));
        ribbon.Children.Add(Btn("E9A6","Fit",()=>{magnify=1;UpdateEditor();}));
        ribbon.Children.Add(Btn("E8A3","Zoom in",()=>{magnify=Math.Min(1.1,magnify+.15);UpdateEditor();}));
        ribbon.Children.Add(Btn("E72B","Workbench",()=>editor.Close()));
        DockIn(page,Box(T("OpenFOAM v2406     /     blockMesh    →    checkMesh      •      SI units",13,"White"),"#193858"),Dock.Bottom);
        AddConsole(page);var stack=new StackPanel();DockIn(page,new ScrollViewer{Width=282,Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.White},Dock.Left);
        stack.Children.Add(Bar("Outline"));
        var tree=new TreeView{Height=104,BorderThickness=new Thickness(0),Margin=new Thickness(6)};
        var node=new TreeViewItem{Header="Fluid domain",IsExpanded=true};
        node.Items.Add(Pipe?"SolidCraft cylinder":"Planar channel");node.Items.Add(Pipe?"Inlet / Outlet":"Cyclic pair");node.Items.Add(Pipe?"Wall / Axis / Wedge pair":"Top / Bottom / Empty");node.Items.Add("Structured mesh");tree.Items.Add(node);stack.Children.Add(tree);
        stack.Children.Add(Bar("Geometry"));meta=T("",13,ink,true);meta.TextTrimming=TextTrimming.CharacterEllipsis;meta.Margin=new Thickness(12);stack.Children.Add(meta);
        stack.Children.Add(Bar("Sizing   /   base divisions"));
        nx=new TextBox{Text=(Pipe?axial:4).ToString(),IsEnabled=Pipe};ny=new TextBox{Text=(Pipe?radial:rows).ToString()};
        foreach(var field in new[]{nx,ny}){
            var r=Row();var k=T(field==nx?"Axial divisions":Pipe?"Radial divisions":"Rows");k.Width=127;r.Children.Add(k);
            field.Width=85;field.Padding=new Thickness(5);field.Margin=new Thickness(3);r.Children.Add(field);stack.Children.Add(r);
            field.TextChanged+=(s,e)=>{meshDir="";report=null;if(Counts())UpdateEditor();else summary.Text="Invalid division count.";};
        }
        AddSizing(stack);stack.Children.Add(Bar("Mesh statistics"));summary=T("",13,ink);summary.TextWrapping=TextWrapping.Wrap;summary.Margin=new Thickness(12);stack.Children.Add(summary);
        view=new Canvas{Background=new LinearGradientBrush(B("#accbef").Color,B("#f8fcff").Color,90),ClipToBounds=true};
        page.Children.Add(view);view.SizeChanged+=(s,e)=>RenderGrid(view,true);
        editor.Closing+=(s,e)=>{if(meshing||importing)e.Cancel=true;};
        UpdateEditor();editor.ShowDialog();editor=null;Refresh();
    }
    async Task TestMesh(string prefix){
        var name=Path.Combine(Inbox,"Pipe-"+Guid.NewGuid().ToString("N").Substring(0,6)+".sc");
        File.Copy(Path.Combine(root,"examples","pipe.sc"),name);
        await Task.Delay(700);await CheckSave();
        while(importing)await Task.Delay(100);
        if(length!=100||radius!=10)throw new Exception("CAD sync "+failure);
        inletFactor=2;wallFactor=2;Snapshot(prefix+"-workbench.png");Exception error=null;
        var callback=Dispatcher.BeginInvoke(new Action(async()=>{
            try{
                await Generate();
                if(!terminal.Text.Contains("Mesh OK"))throw new Exception(terminal.Text);if(meshDir=="")throw new Exception(summary.Text);
                editor.UpdateLayout();
                var panel=(FrameworkElement)editor.Content;
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(panel);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using(var f=File.Create(prefix+".png"))png.Save(f);
                string revised=Path.ChangeExtension(name,".json");
                File.WriteAllText(revised,File.ReadAllText(Path.Combine(root,"examples","pipe.json")).Replace("100","125"));
                string cli=Install("solidcraft-cli.exe");
                await ExecFile(cli,"run \""+revised+"\" --save \""+name+"\" --quiet");
                File.Delete(revised);await Task.Delay(800);await CheckSave();while(importing)await Task.Delay(100);
                if(meshDir!=""||length!=125)throw new Exception("Reimport did not invalidate mesh");
            }catch(Exception ex){error=ex;}finally{editor.Close();}
        }));
        OpenMesh();File.Delete(name);if(File.Exists(name+".bak"))File.Delete(name+".bak");if(error!=null)throw error;
    }
}
