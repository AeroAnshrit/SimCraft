using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path=System.IO.Path;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Workbench {
    string surface="",fluidCase="";
    bool internalOnly;
    double[] marker,low,high;
    object[] triangles;
    string[] patches;
    Dictionary<string,string> labels=new Dictionary<string,string>();
    int density=12;
    TextBlock status3;
    TextBox[] coords;
    Canvas domain;
    int projection;
    string FluidSource {get{return Path.Combine(surface,"fluid-mm.stl");}}
    void ResetSurface(){
        internalOnly=false;surface=fluidCase="";marker=null;triangles=null;labels.Clear();levels.Clear();
    }
    static object[] ArrayOf(object a){return ((System.Collections.IEnumerable)a).Cast<object>().ToArray();}
    async Task<Map> SurfaceCommand(string path,bool preview,double[] point){
        var factors=new Dictionary<string,int>();if(!preview)foreach(var key in patches)factors[labels[key]]=levels[key];
        string input=json.Serialize(new {path,preview,point,resolution=density,names=preview?null:labels,levels=factors});
        var text=preview?await ExecFile(Solver,"fluid \""+input.Replace("\"","\\\"")+"\""):await RunMesh("fluid \""+input.Replace("\"","\\\"")+"\"");
        return json.Deserialize<Map>(text);
    }
    async Task ReadSurface(string path){
        Map data=await SurfaceCommand(path,true,null);
        string dir=(string)data["case_dir"];
        triangles=json.Deserialize<object[]>(File.ReadAllText(Path.Combine(dir,"preview.json")));
        patches=ArrayOf(data["patches"]).Cast<string>().ToArray();
        marker=Vec(data["point"]);low=Vec(data["min"]);high=Vec(data["max"]);
        levels=patches.ToDictionary(x=>x,x=>1);labels=patches.ToDictionary(x=>x,x=>x);surface=dir;
    }
    string CoordinateText(){return string.Join(", ",marker.Select(x=>x.ToString("G7")));}
    string RegionColor(string patch){
        if(patch.StartsWith("inlet"))return patch=="inlet_1"?"#00866d":"#009dc0";
        return patch.StartsWith("outlet")?"#df6325":patch.StartsWith("mini")?"#824abd":"#3978af";
    }
    void PaintSurface(Canvas c){
        c.Children.Clear();if(marker==null||c.ActualWidth<120||c.ActualHeight<90)return;
        double w=c.ActualWidth,h=c.ActualHeight;
        double[] mid=low.Zip(high,(l,r)=>(l+r)/2).ToArray();
        Func<double[],Point> ortho=v=>{
            double x=v[0]-mid[0],y=v[1]-mid[1],z=v[2]-mid[2];
            if(projection==1)return new Point(x,-y);
            if(projection==2)return new Point(x,-z);
            if(projection==3)return new Point(y,-z);
            return new Point(.88*x-.48*y,.22*x+.4*y-.89*z);
        };
        var corners=Enumerable.Range(0,8).Select(i=>ortho(Enumerable.Range(0,3).Select(k=>(i&(1<<k))!=0?high[k]:low[k]).ToArray())).ToArray();
        double scale=Math.Min((w-98)/Math.Max(.001,2*corners.Max(q=>q.X)),(h-86)/Math.Max(.001,2*corners.Max(q=>q.Y)));
        Func<double[],Point> project=v=>{var q=ortho(v);return new Point(w/2+scale*q.X,h/2+scale*q.Y);};
        foreach(var patch in patches.OrderBy(x=>x.StartsWith("wall")?0:1)){
            var geometry=new StreamGeometry{FillRule=FillRule.Nonzero};
            using(var g=geometry.Open()){
                foreach(var face in triangles){
                    var pair=ArrayOf(face);if((string)pair[0]!=patch)continue;
                    var pts=ArrayOf(pair[1]).Select(v=>project(Vec(v))).ToArray();
                    g.BeginFigure(pts[0],true,true);g.LineTo(pts[1],true,false);g.LineTo(pts[2],true,false);
                }
            }
            geometry.Freeze();
            var color=B(RegionColor(patch));
            c.Children.Add(new System.Windows.Shapes.Path{Data=geometry,Stroke=color,StrokeThickness=.7,Fill=color,Opacity=patch.StartsWith("wall")?.26:.78,ToolTip=patch});
        }
        var m=project(marker);
        Place(c,new Ellipse{Width=17,Height=17,Fill=B("#ffbd26"),Stroke=B("#202f44"),StrokeThickness=2},m.X-8.5,m.Y-8.5);
        Place(c,T("Fluid point   •   ("+CoordinateText()+") mm",13,ink,true),7,5);
        Place(c,T("Surface projection   /   "+new[]{"Isometric","XY","XZ","YZ"}[projection],12),8,h-30);
    }
    void FluidPanel(StackPanel panel){
        if(surface==""){panel.Children.Add(T("No valid surface",14,ink,true));return;}
        panel.Children.Add(Btn("E80A","Open internal meshing",()=>FluidEditor(),blue,true));
        Prop(panel,"Fluid point (mm)",CoordinateText());Prop(panel,"Patches",labels.Count.ToString());
        Prop(panel,"Volume mesh",fluidCase==""?"Not generated":"Checked");
        panel.Children.Add(Btn("E8B7","Surface STL",()=>Browse(surface)));
        panel.Children.Add(T("3D meshing only. Setup requires a separate case.",12));
    }
    async Task PlacePoint(bool auto){
        if(meshing)return;
        meshing=true;
        try{
            var p=auto?null:coords.Select(x=>double.Parse(x.Text,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var data=await SurfaceCommand(FluidSource,true,p);
            marker=Vec(data["point"]);fluidCase="";
            for(int k=0;k<3;k++)coords[k].Text=marker[k].ToString("R");
            PaintSurface(domain);status3.Text="Inside fluid   •   "+CoordinateText()+" mm";
        }catch(Exception ex){status3.Text=ex.Message;}finally{meshing=false;}
    }
    async Task CreateFluid(){
        if(meshing)return;
        meshing=true;fluidCase="";
        try{
            if(File.GetLastWriteTimeUtc(linked)!=stamp)throw new Exception("CAD changed. Close this window to refresh.");
            status3.Text="Generating background grid → snappyHexMesh → checkMesh…";
            var p=coords.Select(x=>double.Parse(x.Text,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var data=await SurfaceCommand(FluidSource,false,p);
            if(File.GetLastWriteTimeUtc(linked)!=stamp)throw new Exception("Geometry changed while meshing. Reopen Mesh.");
            marker=Vec(data["point"]);PaintSurface(domain);
            fluidCase=(string)data["case_dir"];
            status3.Text="Mesh OK   •   "+data["cells"]+" cells   •   "+Convert.ToDouble(data["volume_mm3"]).ToString("N2")+" mm³\n"+
                string.Join("   /   ",((Map)data["faces"]).Select(x=>x.Key+" "+x.Value))+" faces";
            Say(status3.Text.Split('\n')[0]);
        }catch(Exception ex){status3.Text=ex.Message;Say(ex.Message);}finally{meshing=false;}
    }
    void FluidEditor(string test=null){
        if(busy||importing||meshing||editor!=null||!geometryPresent||!Apply())return;
        if(surface==""){Say("Link a named fluid STL or a straight pipe first.");return;}
        selected=1;Refresh();
        editor=new Window{Owner=this,Title="SimCraft   /   Internal fluid meshing",Width=1170,Height=775,MinHeight=620,MinWidth=890,FontFamily=FontFamily,FontSize=13,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var page=new DockPanel();editor.Content=page;
        var ribbon=Row();ribbon.Margin=new Thickness(6);DockIn(page,Box(ribbon,"White"));
        var settings=new StackPanel();
        ribbon.Children.Add(Btn("E768","Update mesh",async()=>{if(meshing)return;settings.IsEnabled=false;await CreateFluid();settings.IsEnabled=true;},blue,true));
        ribbon.Children.Add(Btn("E8B7","STL files",()=>Browse(fluidCase==""?surface:Path.Combine(fluidCase,"constant","triSurface"))));
        ribbon.Children.Add(Btn("E8B7","Case folder",()=>{if(fluidCase!="")Browse(fluidCase);else status3.Text="Generate a mesh first.";}));
        ribbon.Children.Add(Btn("E8A7","ParaView",()=>{if(fluidCase!="")LaunchViewer(fluidCase,true);else status3.Text="Generate a mesh first.";}));
        foreach(var i in Enumerable.Range(0,4))ribbon.Children.Add(Btn("E809",new[]{"Iso","XY","XZ","YZ"}[i],()=>{projection=i;PaintSurface(domain);}));
        ribbon.Children.Add(Btn("E72B","Back",()=>editor.Close()));
        status3=T(fluidCase==""?"Preview   •   Dot marks the region OpenFOAM will retain.":"Checked   •   "+Path.GetFileName(fluidCase),13,"White");
        status3.TextWrapping=TextWrapping.Wrap;status3.MaxHeight=80;status3.Margin=new Thickness(12);
        DockIn(page,Box(status3,"#193858"),Dock.Bottom);
        AddConsole(page);DockIn(page,new ScrollViewer{Content=settings,Background=Brushes.White,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Width=340},Dock.Left);
        settings.Children.Add(Bar("Fluid boundary   /   millimetres"));
        settings.Children.Add(T(Path.GetFileName(linked),14,blue,true));
        settings.Children.Add(T("Named regions   •   "+patches.Length));
        settings.Children.Add(Bar("Region                  Patch name            Level"));
        foreach(var key in patches){
            var line=Row();settings.Children.Add(line);var t=T("●  "+key,13,RegionColor(key),true);t.Width=87;line.Children.Add(t);
            var f=new TextBox{Width=107,Padding=new Thickness(5),Margin=new Thickness(3),Text=labels[key]};line.Children.Add(f);
            var level=new ComboBox{Width=76,ItemsSource=new[]{"1  •  2×","2  •  4×","3  •  8×"},SelectedIndex=this.levels[key]-1,Margin=new Thickness(2),Padding=new Thickness(3)};
            level.SelectionChanged+=(s,e)=>{this.levels[key]=level.SelectedIndex+1;MeshChanged();};line.Children.Add(level);
            f.TextChanged+=(s,e)=>{labels[key]=f.Text.Trim().ToLowerInvariant();MeshChanged();};
        }
        settings.Children.Add(Bar("Fluid point   /   locationInMesh"));
        coords=new TextBox[3];
        for(int i=0;i<3;i++){
            var line=Row();settings.Children.Add(line);var axis=T("XYZ"[i]+" (mm)");axis.Width=80;line.Children.Add(axis);
            var f=new TextBox{Width=161,Margin=new Thickness(3),Padding=new Thickness(5),Text=marker[i].ToString("R")};coords[i]=f;line.Children.Add(f);
            f.TextChanged+=(s,e)=>MeshChanged();
        }
        var actions=Row();settings.Children.Add(actions);
        actions.Children.Add(Btn("E81E","Auto point",async()=>await PlacePoint(true)));
        actions.Children.Add(Btn("E73E","Check XYZ",async()=>await PlacePoint(false)));
        settings.Children.Add(Bar("Background mesh"));
        var levels=new ComboBox{Margin=new Thickness(10),Padding=new Thickness(6),ItemsSource=new[]{6,8,10,12,16,20,24,32},SelectedItem=density};
        settings.Children.Add(T("Cells across shortest span"));settings.Children.Add(levels);
        levels.SelectionChanged+=(s,e)=>{density=(int)levels.SelectedItem;MeshChanged();};
        settings.Children.Add(T("Levels halve the local cell size each step.",12));
        domain=new Canvas{Background=new LinearGradientBrush(B("#c3d9ef").Color,B("#f6faff").Color,90),ClipToBounds=true};page.Children.Add(domain);
        domain.SizeChanged+=(s,e)=>PaintSurface(domain);editor.Closing+=(s,e)=>e.Cancel=meshing;
        if(test!=null&&this.levels.ContainsKey("inlet_1"))((ComboBox)((StackPanel)settings.Children[4]).Children[2]).SelectedIndex=1;
        if(test!=null)editor.ContentRendered+=async(s,e)=>{
            try{
                await CreateFluid();if(fluidCase=="")throw new Exception(status3.Text);
                editor.UpdateLayout();
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)page.ActualWidth,(int)page.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(page);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using(var f=File.Create(test+".png"))png.Save(f);
                File.WriteAllText(test+".txt","PASS "+fluidCase);
            }catch(Exception ex){File.WriteAllText(test+".txt",ex.ToString());}finally{editor.Close();}
        };
        editor.ShowDialog();editor=null;domain=null;Refresh();
    }
    void MeshChanged(){fluidCase="";status3.Text="Settings changed. Check XYZ or generate the mesh.";}
}
