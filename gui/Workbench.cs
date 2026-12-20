using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path=System.IO.Path;

partial class Workbench:Window {
    const string ink="#203247", blue="#155eac", border="#c6d1de", pale="#eef3f9", green="#07816a";
    static SolidColorBrush B(string c){return (SolidColorBrush)new BrushConverter().ConvertFromString(c);}
    static TextBlock T(string s,double size=13,string c=ink,bool bold=false){
        return new TextBlock{Text=s,FontSize=size,Foreground=B(c),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(9,3,9,3)};
    }
    static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal};}
    static Border Box(UIElement child,string bg,string edge=border,double line=1){
        return new Border{Child=child,Background=B(bg),BorderBrush=B(edge),BorderThickness=new Thickness(line)};
    }
    static void DockIn(DockPanel p,UIElement x,Dock d=Dock.Top){DockPanel.SetDock(x,d);p.Children.Add(x);}
    static Border Bar(string text){
        var b=Box(T(text,13,ink,true),"#e5ecf4");b.Height=30;return b;
    }
    static TextBlock Glyph(string code,string color){
        var t=T(char.ConvertFromUtf32(Convert.ToInt32(code,16)),16,color);
        t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.Margin=new Thickness(10,0,1,0);return t;
    }
    static Border Btn(string glyph,string label,Action fn,string color=blue,bool primary=false){
        var r=Row();r.Children.Add(Glyph(glyph,primary?"White":color));r.Children.Add(T(label,13,primary?"White":ink,primary));
        var b=Box(r,primary?blue:"Transparent",border,0);b.Height=30;b.Cursor=Cursors.Hand;b.Focusable=true;
        b.MouseEnter+=(s,e)=>b.Background=B(primary?"#104780":"#daeafc");
        b.MouseLeave+=(s,e)=>b.Background=B(primary?blue:"Transparent");
        b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;fn();};
        b.KeyDown+=(s,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space){e.Handled=true;fn();}};
        return b;
    }
    static void Place(Canvas c,UIElement o,double x,double y){Canvas.SetLeft(o,x);Canvas.SetTop(o,y);c.Children.Add(o);}
    static void LineTo(Canvas c,double x,double y,double a,double b,string color,double width=1){
        c.Children.Add(new Line{X1=x,Y1=y,X2=a,Y2=b,Stroke=B(color),StrokeThickness=width});
    }
    static readonly string[] names={"Geometry","Mesh","Setup","Solution","Results"};
    static readonly string[] icons={"E809","E80A","E713","E945","E9D2"};
    static readonly string[] colors={"#a06b16","#146dac","#7150b0","#087d74","#b64e21"};
    readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly Canvas board=new Canvas(), plot=new Canvas();
    readonly DockPanel inspector=new DockPanel(), preview=new DockPanel(), toolbox=new DockPanel();
    readonly TextBlock status=T("Ready"), title=T("Startup Couette",14,"White",true);
    readonly StackPanel toolbar=Row();
    readonly TextBox[] fields=new TextBox[3];
    readonly List<string> history=new List<string>();
    int selected=2,rows=32;
    double speed=.1,nu=.0001,zoom=1;
    bool busy=false;
    string folder="", project="Startup Couette";
    Dictionary<string,object> report;
    string Runs{get{return Path.Combine(root,"runs");}}
    string Solver{get{return Path.Combine(root,"bin","simcraft.exe");}}
    string Inputs(){return json.Serialize(new {rows=rows,speed=speed,nu=nu,top,bottom});}
    void Say(string msg){status.Text=msg;history.Add(DateTime.Now.ToString("HH:mm:ss")+"   "+msg);}
    void MenuGroup(Menu m,string header,params object[] pairs){
        var item=new MenuItem{Header=header};m.Items.Add(item);
        for(int i=0;i<pairs.Length;i+=2){
            var it=new MenuItem{Header=(string)pairs[i]};var act=(Action)pairs[i+1];it.Click+=(s,e)=>act();item.Items.Add(it);
        }
    }
    void Group(string label,params UIElement[] items){
        var p=new StackPanel();foreach(var x in items)p.Children.Add(x);
        var exp=new Expander{Header=label,IsExpanded=true,Content=Box(p,"White",border,0),Background=B(pale),FontWeight=FontWeights.SemiBold,Padding=new Thickness(3),Margin=new Thickness(0,0,0,2)};
        p.SetValue(TextElementWeight(),FontWeights.Normal);
        DockIn(toolbox,exp);
    }
    static DependencyProperty TextElementWeight(){return System.Windows.Documents.TextElement.FontWeightProperty;}
    public Workbench(bool test){
        Title="SimCraft Workbench  •  Fluid Flow + Mesh Controls";Width=1280;Height=840;MinWidth=980;MinHeight=690;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        if(!test)WindowState=WindowState.Maximized;
        FontFamily=new FontFamily("Segoe UI");FontSize=13;Background=B("#d3dce7");
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);UseLayoutRounding=true;
        var app=new DockPanel{Background=B(border)};Content=app;
        var head=new DockPanel{Height=40,Background=B("#162e4c")};DockIn(app,head);
        DockIn(head,Glyph("E9D9","#65caff"),Dock.Left);DockIn(head,T("SimCraft",18,"White",true),Dock.Left);
        DockIn(head,T("WORKBENCH    /    FLUID FLOW",12,"#bdd2eb",true),Dock.Left);
        DockIn(head,T("OpenFOAM  v2406    ",13,"#d4e8ff"),Dock.Right);
        title.HorizontalAlignment=HorizontalAlignment.Center;head.Children.Add(title);
        var menu=new Menu{Background=B("#f6f8fb"),Height=26};DockIn(app,menu);
        MenuGroup(menu,"_File","New project",(Action)NewProject,"Open project…",(Action)Open,"Save project as…",(Action)Save,"Exit",(Action)Close);
        MenuGroup(menu,"_View","Toggle toolbox",(Action)(()=>toolbox.Visibility=toolbox.IsVisible?Visibility.Collapsed:Visibility.Visible),"Fit schematic",(Action)(()=>Zoom(1)),"Velocity profile",(Action)(()=>Select(4)));
        MenuGroup(menu,"_Tools","Internal STL mesh",(Action)(()=>FluidEditor()),"Link .sc or .stl…",(Action)Choose,"Pipe example",(Action)(Example),"Meshing",(Action)OpenMesh,"Check OpenFOAM",(Action)(()=>Launch(true)),"Open runs folder",(Action)(()=>Browse(Runs)));
        MenuGroup(menu,"_Jobs","Update project",(Action)(()=>Launch(false)),"Messages",(Action)Messages);
        MenuGroup(menu,"_Help","Workflow",(Action)(()=>MessageBox.Show("Tools → Pipe example links an editable cylinder. Select Mesh → Update mesh for a checked axisymmetric grid. CAD changes invalidate the grid. Set inlet speed and viscosity in Setup. Run Solution and open ParaView from Results.\n\nFor Couette flow, start a new project. Set the mesh rows, wall speed and viscosity. Update Project generates and checks the mesh, solves the flow, then compares the velocity profile with the analytical solution.\n\nSave stores inputs. Completed cases stay in runs. Use Load result to reopen a report.\n\nSimCraft • MIT • OpenFOAM v2406","Fluid Flow workflow")));
        var tools=Box(toolbar,"White");tools.Padding=new Thickness(5,4,5,4);DockIn(app,tools);
        toolbar.Children.Add(Btn("E710","New",NewProject));toolbar.Children.Add(Btn("E8E5","Open",Open));toolbar.Children.Add(Btn("E74E","Save as",Save));
        toolbar.Children.Add(T("│",15,border));toolbar.Children.Add(Btn("E895","Load result",LoadResult));
        toolbar.Children.Add(Btn("E73E","Check solver",()=>Launch(true),green));toolbar.Children.Add(Btn("E768","Update Project",()=>Launch(false),blue,true));
        toolbar.Children.Add(T("│",15,border));toolbar.Children.Add(Btn("E8B7","Case files",()=>Browse(!geometryPresent||report==null?Runs:folder)));
        toolbar.Children.Add(Btn("E8A5","Messages",Messages));toolbar.Children.Add(Btn("E8BD","Agent",Agent,blue,true));
        var foot=new DockPanel{Background=B("#193858"),Height=27};DockIn(app,foot,Dock.Bottom);
        DockIn(foot,T("SI   │   OpenFOAM   │   Laminar  ",12,"White"),Dock.Right);status.Foreground=Brushes.White;foot.Children.Add(status);
        toolbox.Width=213;toolbox.Background=Brushes.White;toolbox.LastChildFill=false;DockIn(app,new ScrollViewer{Content=toolbox,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.White},Dock.Left);
        DockIn(toolbox,Bar("Toolbox"));
        Group("Analysis Systems",Btn("E9D9","Fluid Flow (CFD)",()=>{if(!geometryPresent)Restore();else Select(2);}));
        var items=new List<UIElement>();for(int i=0;i<5;i++){int j=i;items.Add(Btn(icons[i],i==0?"Geometry · SolidCraft":names[i],()=>ActivateCell(j),colors[i]));}
        Group("Components",items.ToArray());
        Group("Postprocessing",Btn("E8A7","ParaView",ParaView),Btn("E9D2","Velocity profile",()=>Select(4)),Btn("E896","Export CSV",Export),Btn("E8A5","Solver log",Log));
        Group("Schematic",Btn("E74D","Delete selection",DeleteSelection,"#ac442b"),Btn("E7A7","Restore system",Restore));
        Group("CAD link",Btn("E809","Internal STL mesh",()=>FluidEditor()),Btn("E8E5","Link .sc / .stl",Choose),Btn("E8B7","Geometry folder",()=>Browse(Inbox)),Btn("E80A","Pipe example",Example));
        Group("Project Data",Btn("E8B7","All runs",()=>Browse(Runs)),Btn("E838","Latest result",Latest));
        var right=new Grid{Margin=new Thickness(4,0,0,0)};app.Children.Add(right);
        right.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star),MinHeight=205});
        right.RowDefinitions.Add(new RowDefinition{Height=new GridLength(5)});
        right.RowDefinitions.Add(new RowDefinition{Height=new GridLength(.78,GridUnitType.Star),MinHeight=210});
        var upper=new DockPanel();right.Children.Add(upper);
        var strip=new DockPanel{Background=B("#24598c"),Height=31};DockIn(upper,strip);
        var controls=Row();DockIn(strip,controls,Dock.Right);controls.Background=B(pale);
        controls.Children.Add(Btn("E71F","",()=>Zoom(zoom-.1)));controls.Children.Add(Btn("E9A6","Fit",()=>Zoom(1)));controls.Children.Add(Btn("E8A3","",()=>Zoom(zoom+.1)));
        strip.Children.Add(T("Project Schematic",13,"White",true));
        var dots=new DrawingBrush(new GeometryDrawing(B("#dbe4ef"),null,new EllipseGeometry(new Point(1,1),1,1))){Viewport=new Rect(0,0,18,18),ViewportUnits=BrushMappingMode.Absolute,TileMode=TileMode.Tile,Stretch=Stretch.None};
        host=new Grid{Background=dots};upper.Children.Add(Box(host,"#fafcff",border,0));
        board.Width=870;board.Height=315;
        fit=new Viewbox{Child=board,StretchDirection=StretchDirection.Both};
        host.Children.Add(new ScrollViewer{Content=fit,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        host.SizeChanged+=(s,e)=>{fit.Width=Math.Min(1100,host.ActualWidth)*zoom;fit.Height=host.ActualHeight*zoom;};
        var div=new GridSplitter{Height=5,HorizontalAlignment=HorizontalAlignment.Stretch,Background=B(border)};
        Grid.SetRow(div,1);right.Children.Add(div);
        var lower=new DockPanel{Background=B(border)};Grid.SetRow(lower,2);right.Children.Add(lower);
        inspector.Width=365;inspector.Margin=new Thickness(0,0,4,0);inspector.Background=Brushes.White;DockIn(lower,inspector,Dock.Left);
        preview.Background=Brushes.White;lower.Children.Add(preview);plot.ClipToBounds=true;plot.SizeChanged+=(s,e)=>DrawPlot();
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Delete&&!(Keyboard.FocusedElement is TextBox)){e.Handled=true;DeleteSelection();}};
        Closing+=(s,e)=>{if(busy||importing){e.Cancel=true;Say("Wait for the current job to finish before closing.");}};
        StartLink();Select(2);Say("Ready   •   Startup Couette flow   •   Select a cell to inspect its settings.");
    }
    Grid host;Viewbox fit;
    void Zoom(double value){
        zoom=Math.Max(.6,Math.Min(1.6,value));fit.Width=Math.Min(1100,host.ActualWidth)*zoom;fit.Height=host.ActualHeight*zoom;
    }
    void Card(double x,double y,double w,string letter,string label,int[] steps,string caption){
        var stack=new StackPanel();var outer=Box(stack,"White","#9caec4");outer.Width=w;
        Place(board,Box(null,"#e2e9f1",border,0),x+4,y+4);
        var shadow=(Border)board.Children[board.Children.Count-1];shadow.Width=w;shadow.Height=65+steps.Length*34;
        Place(board,outer,x,y);
        var top=T(letter,13,ink,true);top.HorizontalAlignment=HorizontalAlignment.Center;
        var cap=Box(top,"#e4ebf3",border,0);cap.Height=25;stack.Children.Add(cap);
        var header=Row();header.Height=38;header.Background=B("#2865a1");
        header.Children.Add(Glyph(letter=="B"?"E9D9":icons[steps[0]],"White"));header.Children.Add(T(label,14,"White",true));stack.Children.Add(header);
        int index=1;
        foreach(int step in steps){
            var cell=new DockPanel{Height=33,Cursor=Cursors.Hand};
            var num=T((++index).ToString(),12,"#506981");num.HorizontalAlignment=HorizontalAlignment.Center;
            var gutter=Box(num,"#edf2f7",border,0);gutter.Width=29;DockIn(cell,gutter,Dock.Left);
            DockIn(cell,Glyph(icons[step],colors[step]),Dock.Left);
            bool done=geometryPresent&&(internalOnly?(step==0?surface!="":step==1&&fluidCase!=""):Pipe?(step==0?length>0:step==1?meshDir!="":step==2?length>0&&Reynolds>=.01&&Reynolds<=2000:report!=null):(step==0||step==2||step==1&&meshDir!=""||report!=null));
            bool failed=geometryPresent&&step==4&&report!=null&&!(bool)report["passed"];
            var mark=T(failed?"!":done?"✓":busy?"…":"○",17,failed?"#be4223":done?green:"#788ba1",true);
            DockIn(cell,mark,Dock.Right);
            cell.Children.Add(T(letter=="C"?"Velocity profile":names[step],14,ink,selected==step));
            var row=Box(cell,selected==step?"#dcecff":"White",selected==step?blue:border);row.BorderThickness=selected==step?new Thickness(2,1,2,1):new Thickness(0,1,0,0);row.Height=34;
            row.ToolTip=step<3?"Configured • Click to inspect":report==null?"Update Project to compute this cell":"Click to inspect output";
            if(step==1)row.ToolTip="Open OpenFOAM Meshing";
            if(step==0)row.ToolTip="Open SolidCraft in a separate window";
            row.Focusable=true;
            row.MouseLeftButtonUp+=(s,e)=>{Keyboard.ClearFocus();ActivateCell(step);};
            var context=new ContextMenu();
            if(step==1){var edit=new MenuItem{Header="Edit mesh…"};edit.Click+=(s,e)=>OpenMesh();context.Items.Add(edit);}
            var remove=new MenuItem{Header=step==0?"Remove geometry":"Remove flow system"};
            remove.Click+=(s,e)=>Remove(step==0);context.Items.Add(remove);row.ContextMenu=context;
            stack.Children.Add(row);
        }
        var tag=T(caption,12,"#516a82",true);tag.Width=w;tag.TextAlignment=TextAlignment.Center;tag.Margin=new Thickness(0);Place(board,tag,x,y+76+34*steps.Length);
    }
    void Link(double x,double y,double u,double v,string color){
        var path=new System.Windows.Shapes.Path{Stroke=B(color),StrokeThickness=2.5,Data=Geometry.Parse(string.Format("M {0},{1} C {2},{1} {3},{4} {5},{4}",x,y,x+43,u-43,v,u))};
        board.Children.Add(path);Place(board,new Rectangle{Width=8,Height=8,Fill=B(color)},u-4,v-4);
        Place(board,new Ellipse{Width=7,Height=7,Fill=B(color)},x-3,y-3);
    }
    void Schematic(){
        board.Children.Clear();
        if(!systemPresent){Place(board,Btn("E710","Add Fluid Flow (CFD)",Restore,blue,true),330,135);return;}
        if(geometryPresent)Card(15,50,190,"A","SolidCraft",new[]{0},"External CAD editor");
        else Place(board,Btn("E710","Restore geometry",Restore,blue,true),25,110);
        Card(294,24,255,"B","Fluid Flow (CFD)",new[]{0,1,2,3,4},internalOnly?"Internal fluid volume":Pipe?"Axisymmetric pipe":"Startup Couette");
        Card(640,122,215,"C","Postprocessing",new[]{4},"Profile verification");
        if(geometryPresent)Link(205,131,294,105,"#3174b7");Link(549,241,640,203,"#8257bc");
    }
    void Prop(StackPanel p,string name,string value,int input=-1){
        var line=new DockPanel{Height=31};var k=T(name);k.Width=155;DockIn(line,k,Dock.Left);
        if(input<0)line.Children.Add(T(value,13,ink,true));
        else{
            var f=new TextBox{Text=value,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,0,0,0),Margin=new Thickness(2,2,10,2),BorderBrush=B("#89a5c4"),Background=B("#f4f9ff"),IsEnabled=!busy};
            fields[input]=f;line.Children.Add(f);
            f.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)Select(selected);};
        }
        var b=Box(line,"White","#e6ecf3");b.BorderThickness=new Thickness(0,0,0,1);p.Children.Add(b);
    }
    bool Apply(){
        if(Pipe)return PipeApply();
        int n=rows;double u=speed,v=nu;
        if((fields[0]!=null&&!int.TryParse(fields[0].Text,out n))||
           (fields[1]!=null&&!double.TryParse(fields[1].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out u))||
           (fields[2]!=null&&!double.TryParse(fields[2].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out v))||
           n<8||n>64||!(u>=.001&&u<=1&&v>=.000001&&v<=.001&&u*.01/v<=100.000001)){
            Say("Check inputs   •   Rows 8–64   |   Speed 0.001–1 m/s   |   ν 0.000001–0.001 m²/s   |   Re ≤ 100");return false;
        }
        if(rows!=n)meshDir="";if(rows!=n||speed!=u||nu!=v){rows=n;speed=u;nu=v;report=null;Say("Inputs changed. Update Project to compute a new solution.");}
        return true;
    }
    bool systemPresent=true,geometryPresent=true;
    DateTime launchingUntil;
    static Process Editor(){
        foreach(var app in Process.GetProcessesByName("solidcraft")){
            try{if(app.MainWindowHandle!=IntPtr.Zero)return app;}catch(InvalidOperationException){}
            app.Dispose();
        }
        return null;
    }
    void OpenCad(){
        if(importing||busy||!Apply())return;
        systemPresent=geometryPresent=true;
        selected=0;Refresh();
        Try(()=>{
            watchRecent=true;armed=DateTime.UtcNow;
            using(var cad=Editor())if(cad!=null&&!Pipe){
                if(IsIconic(cad.MainWindowHandle))ShowWindow(cad.MainWindowHandle,9);
                SetForegroundWindow(cad.MainWindowHandle);
            }else{
                if(DateTime.UtcNow<launchingUntil){Say("Starting SolidCraft…");return;}
                string exe=Install("solidcraft.exe");
                if(!File.Exists(exe)){
                    var picker=new OpenFileDialog{Title="Locate the installed SolidCraft application",Filter="SolidCraft|solidcraft.exe"};
                    if(picker.ShowDialog()!=true){Say("SolidCraft launch cancelled.");return;}
                    exe=picker.FileName;
                }
                Process.Start(new ProcessStartInfo(exe,Pipe?"\""+linked+"\"":""){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false}).Dispose();
                launchingUntil=DateTime.UtcNow.AddSeconds(15);
            }
            Say("Save a .sc in the Geometry folder or link one file. Future saves refresh automatically.");
        });
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
    void ActivateCell(int step){
        if(step==0){if(archive||linked.EndsWith(".stl",StringComparison.OrdinalIgnoreCase))Choose();else OpenCad();}else if(step==1)OpenMesh();else Select(step);
    }
    void Remove(bool geometryOnly){
        if(importing||busy||!systemPresent||!Apply())return;
        systemPresent=geometryOnly;geometryPresent=false;selected=0;Refresh();
        Say((geometryOnly?"Geometry":"Flow system")+" removed. Restore to undo. Saved files are unchanged.");
    }
    void Restore(){
        if(importing||busy||!Apply())return;
        systemPresent=geometryPresent=true;selected=2;Refresh();Say("Flow system and channel restored.");
    }
    void DeleteSelection(){
        if(selected==0&&geometryPresent)Remove(true);
        else if(systemPresent&&MessageBox.Show("Remove the entire flow system from this schematic? Saved files will be kept.","Remove flow system",MessageBoxButton.YesNo)==MessageBoxResult.Yes)Remove(false);
    }
    void Select(int stage){
        if(importing)return;if(!geometryPresent){Say("Restore the channel before editing the flow system.");return;}
        if(internalOnly&&stage>1){Say("Internal STL is mesh-only. Use ParaView to inspect cells.");return;}if(!Apply())return;selected=stage;Refresh();
    }
    void Refresh(){
        Array.Clear(fields,0,3);title.Text=archive?"Saved pipe case":Pipe?Path.GetFileName(linked):project;Schematic();inspector.Children.Clear();preview.Children.Clear();
        if(!geometryPresent){
            DockIn(inspector,Bar("Project"));
            inspector.Children.Add(Btn("E7A7",systemPresent?"Restore geometry":"Restore flow system",Restore));
            preview.Children.Add(T("Restore the project components to run a simulation."));return;
        }
        DockIn(inspector,Bar("Details of "+names[selected]));
        var p=new StackPanel();inspector.Children.Add(new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        if(internalOnly){
            FluidPanel(p);DockIn(preview,Bar("Fluid region   /   STL"));preview.Children.Add(plot);DrawPlot();return;
        }
        if(Pipe){
            FlowPanel(p);return;
        }
        if(selected==0){
            p.Children.Add(Btn("E8A7","Open SolidCraft",OpenCad,blue,true));
            p.Children.Add(T("Save .sc in Geometry or use Tools → Link SolidCraft file.",12));
            Prop(p,"Domain","Planar channel");Prop(p,"Length × gap","10 × 10 mm");Prop(p,"Depth","1 mm • empty");Prop(p,"Left / right","Cyclic");Prop(p,"Bottom wall","Stationary");Prop(p,"Top wall","Moving  →");
        }else if(selected==1){
            p.Children.Add(Btn("E80A","Edit mesh…",OpenMesh));Prop(p,"Generator","blockMesh");Prop(p,"Rows across gap",rows.ToString(),0);Prop(p,"Columns × layers","4 × 1");Prop(p,"Total cells",((Edges(rows,bottom,top).Length-1)*4).ToString());Prop(p,"Spacing", (10.0/rows).ToString("G5")+" mm");
        }else if(selected==2){
            Prop(p,"Solver","icoFoam");Prop(p,"Model","Transient laminar");Prop(p,"Wall speed (m/s)",speed.ToString(),1);Prop(p,"Viscosity ν (m²/s)",nu.ToString(),2);
            Prop(p,"Reynolds number",(.01*speed/nu).ToString("G5"));Prop(p,"End time",(2e-5/nu).ToString("G5")+" s");
        }else{
            Prop(p,"Status",busy?"Running…":report==null?"Awaiting solve":(bool)report["passed"]?"Verified":"Outside tolerance");
            Prop(p,"Time steps",Math.Max(200,(rows*rows*Math.Max(top,bottom)*Math.Max(top,bottom)+3)/4).ToString());
            Prop(p,"Cells",((Edges(rows,bottom,top).Length-1)*4).ToString());
            if(report!=null){
                p.Children.Add(Btn("E8A7","Open in ParaView",ParaView,blue,true));Prop(p,"Max. velocity error",ErrorText());Prop(p,"Tolerance","0.5 % of wall speed");
                p.Children.Add(Btn("E896","Export profile CSV",Export));p.Children.Add(Btn("E8A5","View solver log",Log));
            }
        }
        if(!busy&&selected<4){
            var actions=Row();p.Children.Add(actions);
            if(selected==1||selected==2)actions.Children.Add(Btn("E73E","Apply",()=>Select(selected)));
            if(selected<3)actions.Children.Add(Btn("E72A","Next: "+names[selected+1],()=>ActivateCell(selected+1)));
        }
        if(!busy&&selected>=3)p.Children.Add(Btn("E768","Run calculation",()=>Launch(false)));
        DockIn(preview,Bar(selected>=3&&report!=null?"Velocity Profile    /    OpenFOAM vs. analytical":"Domain Preview    /    "+(selected==1?"Structured mesh":"Boundary conditions (schematic)")));
        preview.Children.Add(plot);DrawPlot();
    }
    string ErrorText(){return (100*Convert.ToDouble(report["max_error_fraction_of_wall_speed"])).ToString("0.0000")+" %";}
    void DrawPlot(){
        if(internalOnly){PaintSurface(plot);return;}if(Pipe&&(selected!=4||report==null)){RenderGrid(plot,false);return;}plot.Children.Clear();double w=plot.ActualWidth,h=plot.ActualHeight;if(w<180||h<100)return;
        double l=66,r=w-56,t=43,b=h-43;
        if(selected>=3&&report!=null){
            double height=Pipe?radius:10,peak=Pipe?Math.Max(2*inlet,profile.Max(v=>v[1])):speed;
            Place(plot,T("●   OpenFOAM",12,blue,true),l-8,4);Place(plot,T(Pipe?"━   Fully developed":"━   Analytical",12,"#c45e19",true),l+105,4);
            Place(plot,T(Pipe?"r (mm)":"y (mm)",11),0,t-25);
            for(int k=0;k<=4;k++){
                double x=l+(r-l)*k/4,y=b-(b-t)*k/4;
                LineTo(plot,l,y,r,y,border);LineTo(plot,x,t,x,b,border);
                Place(plot,T((k*height/4).ToString("G4"),11),l-40,y-10);Place(plot,T((k*peak/4).ToString("G3"),11),x-19,b);
            }
            Place(plot,T("Velocity Ux (m/s)",12),w/2-50,b+17);
            double px=Pipe?l+(r-l)*2*inlet/peak:l,py=b;
            foreach(var a in profile){
                double y=b-(b-t)*a[0]*1000/height,x=l+(r-l)*a[2]/peak;
                LineTo(plot,px,py,x,y,"#db7129",2);px=x;py=y;
                Place(plot,new Ellipse{Width=5,Height=5,Stroke=B(blue),Fill=Brushes.White,StrokeThickness=1.5},l+(r-l)*a[1]/peak-2.5,y-2.5);
            }
            LineTo(plot,px,py,Pipe?l:r,t,"#db7129",2);return;
        }
        var fill=new LinearGradientBrush(B("#b7def8").Color,B("#f0f8ff").Color,90);
        Place(plot,new Rectangle{Width=r-l,Height=b-t,Fill=fill},l,t);
        if(selected==1){
            for(int k=1;k<rows;k++)LineTo(plot,l,t+(b-t)*k/rows,r,t+(b-t)*k/rows,"#79a9d2");
            for(int k=1;k<4;k++)LineTo(plot,l+(r-l)*k/4,t,l+(r-l)*k/4,b,"#79a9d2");
        }
        for(int k=0;k<4;k++){
            double x=l+(r-l)*(k+.12)/4,a=x+(r-l)*.18;
            LineTo(plot,x,t-11,a,t-11,blue,2);LineTo(plot,a-6,t-15,a,t-11,blue,2);LineTo(plot,a-6,t-7,a,t-11,blue,2);
        }
        LineTo(plot,l,t,r,t,blue,4);LineTo(plot,l,b,r,b,ink,4);
        LineTo(plot,l,t,l,b,"#6799c5",1.5);LineTo(plot,r,t,r,b,"#6799c5",1.5);
        Place(plot,T("Moving wall    "+speed+" m/s",12,blue,true),l-9,1);
        Place(plot,T("Stationary wall    0 m/s",12,ink,true),l-9,b+5);
        Place(plot,T("10 mm",12),2,(t+b)/2-11);
        Place(plot,T("Cyclic",11,blue),r-3,(t+b)/2-10);
        if(selected!=1)Place(plot,T(busy?"Running OpenFOAM…":"Fluid domain   •   2D",14,"#315f88",true),w/2-80,(t+b)/2-12);
    }
    void Messages(){MessageBox.Show(string.Join("\n",history.Skip(Math.Max(0,history.Count-16))),"Messages");}
    void Browse(string dir){Directory.CreateDirectory(dir);Process.Start("explorer.exe","\""+dir+"\"");}
    void Log(){if(!geometryPresent)return;if(!Apply())return;Refresh();if(report!=null)Process.Start("notepad.exe","\""+Path.Combine(folder,"solve.log")+"\"");else Say("Run a calculation or load a result first.");}
    void Export(){
        if(!geometryPresent){Say("Restore the system first.");return;}
        if(!Apply())return;
        if(report==null){Refresh();Say("Run a calculation or load a result first.");return;}
        var d=new SaveFileDialog{Filter="CSV|*.csv",FileName="velocity-profile.csv"};
        if(d.ShowDialog()==true)Try(()=>File.Copy(Path.Combine(folder,"profile.csv"),d.FileName,true));
    }
    void Try(Action action){try{action();}catch(Exception ex){Say(ex.Message);}}
    void NewProject(){if(busy||importing)return;Unlink();systemPresent=geometryPresent=true;project="Untitled";rows=32;speed=.1;nu=.0001;report=null;selected=0;Refresh();Say("New startup Couette project.");}
    void Save(){
        if(archive){Say("Link the original CAD file before saving a new project.");return;}
        if(!Apply())return;Refresh();
        var d=new SaveFileDialog{Filter="SimCraft project|*.simcraft",FileName=project+".simcraft"};
        if(d.ShowDialog()==true)Try(()=>{File.WriteAllText(d.FileName,json.Serialize(new {rows,speed,nu,systemPresent,geometryPresent,linked,axial,radial,inlet,viscosity,top,bottom,inletFactor,outletFactor,wallFactor}));title.Text=project=Path.GetFileNameWithoutExtension(d.FileName);Say("Project inputs saved.");});
    }
    void SetInputs(int n,double u,double v){
        if(n<8||n>64||!(u>=.001&&u<=1&&v>=.000001&&v<=.001&&u*.01/v<=100.000001))throw new Exception("Invalid project inputs.");
        Unlink();rows=n;speed=u;nu=v;report=null;systemPresent=geometryPresent=true;
    }
    void Open(){
        if(busy||importing)return;
        var d=new OpenFileDialog{Filter="SimCraft project|*.simcraft"};
        if(d.ShowDialog()==true)Try(()=>{
            var a=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(d.FileName));
            SetInputs(Convert.ToInt32(a["rows"]),Convert.ToDouble(a["speed"]),Convert.ToDouble(a["nu"]));
            Factors(a);systemPresent=!a.ContainsKey("systemPresent")||true.Equals(a["systemPresent"]);
            geometryPresent=systemPresent&&(!a.ContainsKey("geometryPresent")||true.Equals(a["geometryPresent"]));
            project=Path.GetFileNameWithoutExtension(d.FileName);selected=geometryPresent?2:0;Refresh();Say("Opened project inputs.");
            if(a.ContainsKey("linked")&&!string.IsNullOrEmpty(a["linked"] as string)){
                string design=(string)a["linked"];
                if(!Path.IsPathRooted(design)||(!design.EndsWith(".sc",StringComparison.OrdinalIgnoreCase)&&!design.EndsWith(".stl",StringComparison.OrdinalIgnoreCase))||design.Contains("\"")||design.StartsWith(@"\")||!File.Exists(design)){
                    geometryPresent=false;Refresh();Say("Missing design. Use Link .sc file.");return;
                }
                axial=Math.Max(4,Math.Min(500,Convert.ToInt32(a["axial"])));
                radial=Math.Max(3,Math.Min(128,Convert.ToInt32(a["radial"])));
                if(a.ContainsKey("inlet")){inlet=Convert.ToDouble(a["inlet"]);viscosity=Convert.ToDouble(a["viscosity"]);}var pending=Import(design);
            }});
    }
    void LoadResult(){
        if(busy||importing)return;
        var d=new OpenFileDialog{InitialDirectory=Runs,Filter="SimCraft report|report.json"};
        if(d.ShowDialog()==true)Try(()=>ReadReport(d.FileName));
    }
    void Latest(){
        if(!busy&&!importing)Try(()=>ReadReport(Directory.GetFiles(Runs,"report.json",SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First()));
    }
    double[][] profile;
    void ReadReport(string file){
        var data=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file));
        string dir=Path.GetDirectoryName(file);
        if((string)data["case"]=="pipe"){ViewPipe(dir,data,true);return;}
        int n=Convert.ToInt32(data["cells"])/4;
        var values=File.ReadLines(Path.Combine(dir,"profile.csv")).Skip(1).Take(129).Select(line=>line.Split(',').Select(z=>double.Parse(z,CultureInfo.InvariantCulture)).ToArray()).ToArray();
        if(values.Length!=n||values.Any(a=>a.Length!=3||a.Any(x=>!(Math.Abs(x)<10)))||!(data["passed"] is bool)||Convert.ToString(data["case"])!="startup Couette"||!(Convert.ToDouble(data["max_error_fraction_of_wall_speed"])>=0))throw new Exception("Invalid Couette result.");
        var stored=data.ContainsKey("inputs")?data["inputs"] as Dictionary<string,object>:null;SetInputs(stored!=null&&stored.ContainsKey("rows")?Convert.ToInt32(stored["rows"]):n,Convert.ToDouble(data["speed_m_s"]),Convert.ToDouble(data["nu_m2_s"]));Factors(stored);
        folder=dir;report=data;profile=values;selected=4;Refresh();Say(((bool)data["passed"]?"Verified":"Outside tolerance")+"   •   "+n*4+" cells   •   Maximum velocity error "+ErrorText());
    }
    async void Launch(bool doctor){await Run(doctor);}
    async Task Run(bool doctor){
        if(!doctor&&internalOnly){OpenMesh();return;}if(!doctor&&Pipe&&geometryPresent){await SolvePipe();return;}if(!doctor&&!geometryPresent){Say("Restore geometry before solving.");return;}
        if(importing||busy||!Apply())return;busy=true;
        if(!doctor){report=null;selected=3;}
        Refresh();Say(doctor?"Checking OpenFOAM…":"Running blockMesh → checkMesh → icoFoam…");
        try{
            string args=doctor?"doctor":"couette \""+Inputs().Replace("\"","\\\"")+"\"";
            var start=new ProcessStartInfo(Solver,args){WorkingDirectory=root,CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
            using(var child=Process.Start(start)){
                var output=child.StandardOutput.ReadToEndAsync();var errors=child.StandardError.ReadToEndAsync();
                await Task.Run(()=>child.WaitForExit());
                string text=await output,err=await errors;
                if(string.IsNullOrWhiteSpace(text)||doctor&&child.ExitCode!=0)throw new Exception(err);
                if(doctor)Say("Solver available   •   blockMesh, checkMesh and icoFoam found.");
                else{
                    var data=json.Deserialize<Dictionary<string,object>>(text);
                    ReadReport(Path.Combine((string)data["case_dir"],"report.json"));
                }
            }
        }catch(Exception ex){Say("Job failed. "+ex.Message.Replace("\n"," "));}
        finally{busy=false;Refresh();}
    }
    void Snapshot(string path){
        UpdateLayout();var img=new RenderTargetBitmap((int)((FrameworkElement)Content).ActualWidth,(int)((FrameworkElement)Content).ActualHeight,96,96,PixelFormats.Pbgra32);
        img.Render((Visual)Content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(img));
        using(var f=File.Create(path))encoder.Save(f);
    }
    [STAThread] static void Main(string[] args){
        System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        var app=new Application();bool test=args.Length>0&&args[0]=="--test";
        var win=new Workbench(test);
        if(!test&&args.Contains("--fluid"))win.Loaded+=async(s,e)=>{await win.Import(Path.Combine(win.root,"examples","dual-inlet.stl"));win.FluidEditor();};
        if(!test&&args.Contains("--latest"))win.Loaded+=(s,e)=>{win.Latest();if(args.Contains("--view"))win.ParaView();if(args.Contains("--agent"))win.Agent();};
        if(!test&&args.Contains("--channel"))win.Loaded+=(s,e)=>win.OpenMesh();
        if(!test&&args.Contains("--pipe"))win.Loaded+=async(s,e)=>{
            await win.LoadExample();
            if(args.Contains("--mesh")&&win.length>0){
                var opening=win.Dispatcher.BeginInvoke(new Action(async()=>await win.Generate()));
                win.OpenMesh();
            }
        };
        if(test)win.ContentRendered+=async(s,e)=>{
            try{
                if(args.Length>2&&args[2]=="--fluid"){
                    await win.Import(Path.Combine(win.root,"examples",args[3]));
                    if(win.surface=="")throw new Exception(win.failure);
                    win.FluidEditor(args[1]);return;
                }
                if(args.Length>2&&args[2]=="--flow"){
                    await win.ActionFor("pipe example",false);await win.ActionFor("inlet 0.0005",false);
                    await win.ActionFor("solve",false);
                    if(win.report==null||!(bool)win.report["passed"]||win.Num("profile_difference")>.01)throw new Exception(win.status.Text);
                    win.ReadReport(Path.Combine(win.folder,"report.json"));win.Snapshot(args[1]+".png");
                    await win.ActionFor("viscosity 0.000002",false);if(win.report!=null)throw new Exception("Stale flow");
                    File.WriteAllText(args[1]+".txt","PASS "+win.folder);return;
                }
                if(args.Length>2&&args[2]=="--mesh"){await win.TestMesh(args[1]);File.WriteAllText(args[1]+".txt","PASS mesh");return;}
                win.Remove(true);await win.Run(false);
                if(win.geometryPresent||!win.systemPresent||win.report!=null)throw new Exception("Geometry removal failed");
                win.Restore();win.Remove(false);if(win.systemPresent)throw new Exception("System removal failed");
                win.Restore();
                if(args.Length>2&&args[2]=="--cad"){
                    win.ActivateCell(0);
                    for(int i=0;i<120&&Editor()==null;i++)await Task.Delay(250);
                    if(Editor()==null||win.selected!=0)throw new Exception("SolidCraft failed to open");
                }
                win.Snapshot(args[1]+".png");win.Zoom(.9);win.Select(1);win.fields[0].Text="24";win.Select(2);
                await win.Run(false);
                if(win.report==null||win.rows!=24||!(bool)win.report["passed"])throw new Exception(win.status.Text);
                win.Snapshot(args[1]+"-result.png");win.Select(2);win.fields[1].Text="0.12";win.Select(3);
                if(win.report!=null)throw new Exception("Stale result");
                File.WriteAllText(args[1]+".txt","PASS "+win.folder);
            }catch(Exception ex){File.WriteAllText(args[1]+".txt",ex.ToString());}finally{win.Close();}
        };
        app.Run(win);
    }
}
