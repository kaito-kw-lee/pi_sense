using static PiSense.LocalizationService;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace PiSense;

public partial class MainWindow : Window
{
    static readonly string[] Actions = ("SQUARE CROSS CIRCLE TRIANGLE L1 R1 L2 R2 CREATE OPTIONS L3 R3 PS TOUCH MUTE UP RIGHT DOWN LEFT LS_UP LS_RIGHT LS_DOWN LS_LEFT RS_UP RS_RIGHT RS_DOWN RS_LEFT").Split(' ');
    static readonly string[] Sticks = ["off","left","right"], Curves=["none","axis","radial"];
    static readonly int[] Ticks=[2,4,8];
    readonly Dictionary<string,Slider> sliders=new();
    readonly Dictionary<string,string> bindings=new();
    readonly Dictionary<Canvas,Ellipse> marks=new();
    readonly Dictionary<Canvas,Queue<Point>> trails=new();
    readonly Dictionary<Canvas,Polyline> traces=new();
    readonly Dictionary<Canvas,Ellipse> zones=new();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(60)};
    Client? pi;
    long revision;
    bool loading=true,dirty,busy,polling,uncertain;
    int errors;
    string devices="";
    JsonArray available=new();
    record Device(string Id,string Label);

    public MainWindow() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PiSense", "Presets"), null) {}
    internal MainWindow(string presetDirectory, string? testLanguage = null)
    {
        settingsPath = Path.Combine(Path.GetDirectoryName(presetDirectory)!, "settings.json");
        Current.Select(testLanguage ?? AppSettings.Read(settingsPath));
        InitializeComponent();
        ApplyFont();
        SetupChoices();
        ApplyTheme(AppSettings.IsDark(settingsPath));
        LanguageChoice.SelectedValue = Current.Code;
        Nav.SelectedIndex=0;
        SliderRow(MouseSliders,"sx","SensitivityX",0.01,100,0.01);
        SliderRow(MouseSliders,"sy","SensitivityY",0.01,100,0.01);
        SliderRow(MouseSliders,"deadzone","Deadzone",0,127,1);
        SliderRow(TimerSliders,"return_ms","ReturnTime",5,10,1);
        SliderRow(KeySliders,"strength","Tilt",1,128,1);
        SliderRow(KeySliders,"l2","L2",1,255,1);
        SliderRow(KeySliders,"r2","R2",1,255,1);
        RefreshActions();
        BuildInputLayout();
        foreach(var (name,x,y) in new (string,int,int)[]{
            ("UP",95,39),("LEFT",61,73),("DOWN",95,105),("RIGHT",129,73),
            ("TRIANGLE",399,39),("SQUARE",365,73),("CROSS",399,105),("CIRCLE",433,73),
            ("L1",72,0),("L2",112,0),("R1",382,0),("R2",422,0),
            ("L3",164,100),("R3",330,100),("CREATE",159,40),("OPTIONS",309,40),
            ("TOUCH",200,113),("PS",235,76),("MUTE",268,113)})
        {
            var label = ActionLabel(name);
            var face = name switch { "UP"=>"▲", "LEFT"=>"◀", "DOWN"=>"▼", "RIGHT"=>"▶", _=>label };
            var button=new Button{Content=face,Tag=name,MinHeight=0,Margin=new Thickness(0),Width=face.Length>2?60:34,Height=31,Padding=new Thickness(0),ToolTip=label};
            System.Windows.Automation.AutomationProperties.SetName(button,label);
            button.Click+=(_,_)=>ActionChoice.SelectedValue=name;
            Canvas.SetLeft(button,x); Canvas.SetTop(button,y); Pad.Children.Add(button);
        }
        HighlightTarget();
        SetupPad(LeftPad); SetupPad(RightPad);
        DrawPad(LeftPad,128,128);DrawPad(RightPad,128,128);
        LeftValue.Text="L   128, 128"; RightValue.Text="R   128, 128"; Trig.Text="LT   0      RT   0";
        presets=new PresetService(presetDirectory,p=>ParseProfile(p));
        var loadErrors=presets.Load();
        RefreshPresetList();
        LoadConfig(Defaults());
        piBaseline=EditorProfile();
        if(loadErrors.Count>0){
            ShowNotice(() => T("LoadErrors", loadErrors.Count));
            PresetStatus.ToolTip=string.Join("\n",loadErrors);
        }
        timer.Tick+=async(_,_)=>await Poll();
        Closed+=(_,_)=>{timer.Stop();pi?.Dispose();};
        if (testLanguage == null) Closing+=(_,e)=>{if(!Discard())e.Cancel=true;};
    }

    static JsonObject Defaults()=>JsonNode.Parse(Assembly.GetExecutingAssembly().GetManifestResourceStream("DefaultProfile")!)!.AsObject();
    internal void RenderTest(string folder)
    {
        var root=(Grid)Content;
        var size=new Size(1140,815);
        var p=Config();
        LoadConfig(JsonNode.Parse(p.ToJsonString())!.AsObject());
        if(!JsonNode.DeepEquals(p,Config()))throw new InvalidDataException("Profile roundtrip failed");
        for(int i=0;i<=Pages.Children.Count;i++){
            if(i==2)PresetChoice.SelectedIndex=0;
            if(i==3){LoadConfig(p);ShowNotice(() => T("Start"));}
            Nav.SelectedIndex=i==Pages.Children.Count?4:i;
            if(i==4 || i==Pages.Children.Count){
                // Offline UI fixture. No network request or real pairing.
                var r=new JsonObject{["state"]="connected",["connected"]=true,["bonded"]=true,
                    ["peer"]="01:23:45:67:89:AB",["name"]="Test phone",
                    ["powered"]=true,["connectable"]=true,["alias"]="Pi Sense",["channels"]=new JsonArray(17,19)};
                if(i!=4){
                    r["state"]="confirming";r["pairing"]=true;
                    r["request"]=new JsonObject{["number"]="000123",["name"]="Test phone",["address"]="01:23:45:67:89:AB"};
                }
                RenderRadio(r);
                if((BtOverlay.Visibility==Visibility.Visible)!=(i!=4))throw new InvalidDataException("Pairing prompt");
            }
            CapturePage($"screen-{i}",size);
            CapturePage($"compact-light-{i}",new Size(960,660));
            if(i==2) CaptureMenus("light");
            ApplyTheme(true);
            CapturePage($"dark-{i}",size);
            CapturePage($"compact-{i}",new Size(960,660));
            if(i==2) CaptureMenus("dark");
            ApplyTheme(false);
            if(i==2){
                Scroll.ScrollToBottom();
                CapturePage("inputs",size);
                ApplyTheme(true);
                Scroll.ScrollToBottom();
                CapturePage("inputs-dark",new Size(960,660));
                ApplyTheme(false);
            }
        }
        // WPF popups use a separate presentation source. Render their contents
        // explicitly so this check works without opening a window or using the Pi.
        void CaptureMenus(string mode)
        {
            var popup = (System.Windows.Controls.Primitives.Popup)ActionChoice.Template.FindName("PART_Popup", ActionChoice);
            RefreshSearch();
            foreach (var (label, child) in new[] { ("actions", popup.Child), ("search", SearchPopup.Child) })
            {
                child.Measure(new Size(320, 290));
                var bounds = child.DesiredSize;
                if (bounds.Height < 100 || bounds.Height > 290) throw new InvalidDataException("Popup height: " + label + bounds);
                child.Arrange(new Rect(bounds));
                child.UpdateLayout();
                SaveImage(child, $"{label}-{mode}", bounds);
            }
        }
        void CapturePage(string name,Size dimensions)
        {
            root.Measure(dimensions);root.Arrange(new Rect(dimensions));root.UpdateLayout();
            CheckCaption(dimensions);
            SaveImage(root, name, dimensions);
            if(name=="compact-3")
                foreach(int dpi in new[] {120,144,192}) SaveImage(root, $"sticks-{dpi}dpi", dimensions, dpi);
        }
        void CheckCaption(Size dimensions)
        {
            double x = dimensions.Width - 12 - 124;
            if (ProfileLabel.TranslatePoint(new Point(ProfileLabel.ActualWidth, 0), root).X > x - 12)
                throw new InvalidDataException("Profile label overlaps caption controls");
            foreach (var (button, title) in new[] {
                (MinimizeButton, T("WindowMinimize")), (MaximizeButton, T("WindowMaximize")), (CloseButton, T("WindowClose"))
            }) {
                var pos = button.TranslatePoint(new Point(), root);
                if (Math.Abs(pos.X - x) > 1 || Math.Abs(pos.Y - 12) > 1 ||
                    button.RenderSize != new Size(36,36) ||
                    System.Windows.Automation.AutomationProperties.GetName(button) != title)
                    throw new InvalidDataException($"Invalid caption button: {button.Name} at {pos}");
                x += 44;
            }
        }
        void SaveImage(Visual visual, string name, Size dimensions, int dpi=96)
        {
            var image=new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(dimensions.Width*dpi/96), (int)Math.Ceiling(dimensions.Height*dpi/96), dpi,dpi,PixelFormats.Pbgra32);
            image.Render(visual);
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using var stream=File.Create(Path.Combine(folder,name+".png"));
            png.Save(stream);
        }
    }
    static string Text(JsonNode? n)=>n?.ToString()??"";
    void Navigate(object sender,SelectionChangedEventArgs e)
    {
        if(Pages==null || Nav.SelectedIndex<0)return;
        InputMenu.IsOpen=false;
        for(int i=0;i<Pages.Children.Count;i++)Pages.Children[i].Visibility=i==Nav.SelectedIndex?Visibility.Visible:Visibility.Collapsed;
        Scroll.ScrollToTop();
    }

    void SliderRow(Panel panel,string field,string title,double min,double max,double step)
    {
        var row=new DockPanel{Margin=new Thickness(0,6,0,0)};
        var label = new TextBlock { Width = 150 };
        if (title is "L2" or "R2") label.Text = ActionLabel(title);
        else label.SetBinding(TextBlock.TextProperty, Current.Bind(title));
        row.Children.Add(label);
        var box=new TextBox{Width=74,TextAlignment=TextAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetLabeledBy(box, label);
        DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);
        var s=sliders[field]=new Slider{Minimum=min,Maximum=max,IsSnapToTickEnabled=true,TickFrequency=step,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,18,0)};
        System.Windows.Automation.AutomationProperties.SetLabeledBy(s, label);
        string Value()=>s.Value.ToString(step==1?"0":"0.00",CultureInfo.InvariantCulture);
        s.ValueChanged+=(_,e)=>{box.Text=Value();Edited(s,e);};
        box.LostFocus+=(_,_)=>{
            if(double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double v)&&double.IsFinite(v))
                s.Value=Math.Clamp(Math.Round(v/step)*step,min,max);
            box.Text=Value();
        };
        box.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter)s.Focus();};
        box.Text=Value(); row.Children.Add(s);panel.Children.Add(row);
    }

    void SetupPad(Canvas pad)
    {
        var outer=new Ellipse{Width=146,Height=146,StrokeThickness=1.5};
        outer.SetResourceReference(Shape.FillProperty,"Page");outer.SetResourceReference(Shape.StrokeProperty,"Line");
        Canvas.SetTop(outer,2);Canvas.SetLeft(outer,2);pad.Children.Add(outer);
        foreach (var axis in new[] { new Line { X1=3, X2=147, Y1=75, Y2=75 }, new Line { X1=75, X2=75, Y1=3, Y2=147 } })
        {
            axis.SetResourceReference(Shape.StrokeProperty, "Line");
            pad.Children.Add(axis);
        }
        var zone=zones[pad]=new Ellipse{StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,3}};
        zone.SetResourceReference(Shape.StrokeProperty,"Sub");pad.Children.Add(zone);
        var trace=traces[pad]=new Polyline{StrokeThickness=2,Opacity=.38};
        trace.SetResourceReference(Shape.StrokeProperty,"Accent");pad.Children.Add(trace);
        trails[pad]=new Queue<Point>();
        var dot=marks[pad]=new Ellipse{Width=14,Height=14};
        dot.SetResourceReference(Shape.FillProperty,"Accent");pad.Children.Add(dot);
    }

    void DrawPad(Canvas pad,int x,int y)
    {
        var p=new Point(75+(x-128)*.52,75+(y-128)*.52);
        var trail=trails[pad];trail.Enqueue(p);if(trail.Count>15)trail.Dequeue();
        traces[pad].Points=new PointCollection(trail);
        Canvas.SetLeft(marks[pad],p.X-7);Canvas.SetTop(marks[pad],p.Y-7);
        var r=(Stick.SelectedIndex==(pad==LeftPad?1:2)&&Curve.SelectedIndex>0)?sliders["deadzone"].Value*.52:0;
        zones[pad].Width=zones[pad].Height=2*r;
        Canvas.SetLeft(zones[pad],75-r);Canvas.SetTop(zones[pad],75-r);
    }

    void Edited(object sender,RoutedEventArgs e)
    {
        if(loading)return;
        UpdateChangeState();
        ShowNotice(() => uncertain?T("UnknownWrite"):
            dirty?T("Editing"):T("Unchanged"));
    }
    void Assign(object sender,RoutedEventArgs e)
    {
        string key=KeyChoice.Text.Trim().ToUpperInvariant();
        if(!(key.StartsWith("KEY_")||key.StartsWith("BTN_")||key.StartsWith("WHEEL_"))){ShowNotice(() => T("SelectInput"));return;}
        bindings[key]=(string)ActionChoice.SelectedValue;RenderBindings();Edited(sender,e);
    }
    async void CaptureClick(object sender,RoutedEventArgs e)
    {
        if(pi==null)return;
        Capture.IsEnabled=false;
        ShowNotice(() => T("DetectNow"));
        try{KeyChoice.Text=Text((await pi.Send("capture",new{}))["key"]);ShowNotice(() => T("Detected"));}
        catch(Exception ex){ShowNotice(() => ex.Message, "Error");}
        finally{Capture.IsEnabled=pi!=null;}
    }

    void RefreshDevices(string keyboard,string pointer)
    {
        bool old=loading;loading=true;
        var lines=new List<string>();
        foreach(var (box,role,selected) in new[]{(Keyboard,"keyboard",keyboard),(Pointer,"pointer",pointer)})
        {
            var status = box == Keyboard ? KeyboardStatus : PointerStatus;
            bool inUse = false;
            var list=new List<Device>{new("",T("Auto"))};
            foreach(var d in available)
            {
                if(!d!["roles"]!.AsArray().Any(r=>Text(r)==role))continue;
                string id=Text(d["id"]),name=Text(d["name"]);
                list.Add(new(id,name+"   ·   "+id));
                bool used=d["active"]!.AsArray().Any(x=>Text(x)==role);
                inUse |= used;
                lines.Add((used?T("InUse"):T("Idle"))+name+"    "+T(role=="keyboard"?"Keyboard":"Mouse"));
            }
            bool missing = !list.Any(d=>d.Id==selected);
            status.Text = missing ? T("Missing").Trim() : inUse ? T("InUse").Trim() :
                list.Count > 1 ? T("Idle").Trim() : pi == null ? T("Offline") : "—";
            status.SetResourceReference(TextBlock.ForegroundProperty, missing ? "Pending" : inUse ? "Good" : "Offline");
            if(missing)list.Add(new(selected,T("Missing")+selected));
            box.IsDropDownOpen=false;
            box.ItemsSource=list;box.SelectedValue=selected;
        }
        Devices.Text=lines.Count==0?T("NoDevices"):string.Join("\n\n",lines);
        loading=old;
    }

    record ParsedProfile(Dictionary<string,string> Bindings, int Tick, int Stick, int Curve,
                         Dictionary<string,double> Values, bool InvX, bool InvY, bool FirstCount, bool Instant);
    ParsedProfile ParseProfile(JsonObject p)
    {
        var defaults=Defaults();
        GamePreset.UpgradeMouseSettings(p);
        if(p["schema"]?.GetValue<int>()!=1 || p.Count!=defaults.Count || !defaults.All(k=>p.ContainsKey(k.Key)))
            throw new InvalidDataException(T("BadProfile"));
        var actionMap=p["bindings"]!.Deserialize<Dictionary<string,string>>()!;
        if(actionMap.Count>512 || actionMap.Values.Any(a=>!Actions.Contains(a)) ||
           actionMap.Keys.Any(k=>!(k.StartsWith("KEY_")||k.StartsWith("BTN_")||k.StartsWith("WHEEL_"))))
            throw new InvalidDataException(T("BadMapping"));
        int tick=Array.IndexOf(Ticks,p["tick_ms"]!.GetValue<int>()),stick=Array.IndexOf(Sticks,Text(p["stick"])),curve=Array.IndexOf(Curves,Text(p["mode"]));
        if(sliders.Keys.Any(key=>p[key]?.GetValueKind()!=JsonValueKind.Number))
            throw new InvalidDataException(T("NumbersOnly"));
        var values=sliders.ToDictionary(x=>x.Key,x=>double.Parse(Text(p[x.Key]),CultureInfo.InvariantCulture));
        bool ix=p["invert_x"]!.GetValue<bool>(),iy=p["invert_y"]!.GetValue<bool>();
        bool firstCount=p["first_count"]!.GetValue<bool>(),instant=p["instant_return"]!.GetValue<bool>();
        if(tick<0||stick<0||curve<0||(!instant && values["return_ms"]<=Ticks[tick])||
           values.Any(v=>!double.IsFinite(v.Value)||v.Value<sliders[v.Key].Minimum||v.Value>sliders[v.Key].Maximum||
                (v.Key is not ("sx" or "sy") && v.Value!=Math.Round(v.Value))))
            throw new InvalidDataException(T("Range"));
        return new(actionMap,tick,stick,curve,values,ix,iy,firstCount,instant);
    }

    void LoadConfig(JsonObject p, bool keepPreset=false)
    {
        var (actionMap,tick,stick,curve,values,ix,iy,firstCount,instant)=ParseProfile(p);
        loading=true;
        ProfileName.Text=ProfileLabel.Text=Text(p["name"]);
        Stick.SelectedIndex=stick;Curve.SelectedIndex=curve;Tick.SelectedIndex=tick;
        InvX.IsChecked=ix;InvY.IsChecked=iy;
        FirstCount.IsChecked=firstCount;ReturnMode.SelectedIndex=instant?0:1;
        foreach(var (key,s) in sliders)s.Value=values[key];
        RefreshDevices(Text(p["keyboard"]),Text(p["pointer"]));
        bindings.Clear();foreach(var pair in actionMap)bindings.Add(pair.Key,pair.Value);
        if(pi==null)
            inputCodes=Defaults()["bindings"]!.AsObject().Select(b=>b.Key)
                .Union(presets.Items.SelectMany(x=>x.Settings["bindings"]!.AsObject().Select(b=>b.Key)))
                .Union(bindings.Keys).Union(inputButtons.Keys).Order().ToArray();
        RenderBindings();loading=false;
        if(!keepPreset)TrackPreset(presets.Match(EditorProfile()));
        UpdateChangeState();
    }

    JsonObject Config()
    {
        if(string.IsNullOrWhiteSpace(ProfileName.Text))throw new InvalidDataException(T("EnterProfile"));
        if(ReturnMode.SelectedIndex==1 && sliders["return_ms"].Value<=Ticks[Tick.SelectedIndex])throw new InvalidDataException(T("BadTime"));
        return EditorProfile();
    }

    JsonObject EditorProfile()
    {
        var p=new JsonObject{
            ["schema"]=1,["name"]=ProfileName.Text,["bindings"]=JsonSerializer.SerializeToNode(bindings),
            ["stick"]=Sticks[Stick.SelectedIndex],["mode"]=Curves[Curve.SelectedIndex],["tick_ms"]=Ticks[Tick.SelectedIndex],
            ["invert_x"]=InvX.IsChecked==true,["invert_y"]=InvY.IsChecked==true,
            ["first_count"]=FirstCount.IsChecked==true,["instant_return"]=ReturnMode.SelectedIndex==0,
            ["keyboard"]=(string?)Keyboard.SelectedValue??"",["pointer"]=(string?)Pointer.SelectedValue??""};
        foreach(var (key,s) in sliders)
            if(key=="sx"||key=="sy")p[key]=Math.Round(s.Value,2);else p[key]=(int)Math.Round(s.Value);
        return p;
    }
    bool Discard()=>!(dirty||presetDirty) || MessageBox.Show(this,
        T("Discard"),
        "Pi Sense",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void DefaultClick(object sender,RoutedEventArgs e){if(Discard()){LoadConfig(Defaults());Edited(sender,e);}}
    void OpenClick(object sender,RoutedEventArgs e)
    {
        var f=new OpenFileDialog{Filter="Pi Sense (*.json)|*.json"};
        if(!Discard()||f.ShowDialog()!=true)return;
        try{LoadConfig(JsonNode.Parse(File.ReadAllText(f.FileName))!.AsObject());Edited(sender,e);}
        catch(Exception ex){ShowNotice(() => ex.Message, "Error");}
    }
    void SaveClick(object sender,RoutedEventArgs e)
    {
        var f=new SaveFileDialog{Filter="Pi Sense (*.json)|*.json",FileName="PiSense.json"};
        if(f.ShowDialog()!=true)return;
        try{File.WriteAllText(f.FileName,Config().ToJsonString(new JsonSerializerOptions{WriteIndented=true}));ShowNotice(() => T("SavedFile"));}
        catch(Exception ex){ShowNotice(() => ex.Message, "Error");}
    }
    void Enable(bool active)
    {
        busy=!active;Connect.IsEnabled=Pages.IsEnabled=active;
        Reload.IsEnabled=Capture.IsEnabled=active&&pi!=null;
        Write.IsEnabled=Restore.IsEnabled=Reload.IsEnabled&&!uncertain;
    }

    void Received(JsonObject data,bool keepPreset=false)
    {
        LoadConfig(data["profile"]!.AsObject(),keepPreset);
        piBaseline=EditorProfile();
        UpdateChangeState();
        revision=data["revision"]!.GetValue<long>();uncertain=false;
        if(data["keys"] is JsonArray keys)inputCodes=keys.Select(Text).ToArray();
        revisionSource = "    "+Text(data["source"]);
        Revision.Text=T("Revision")+revision+revisionSource;
    }

    async void ConnectClick(object sender,RoutedEventArgs e)
    {
        Enable(false);timer.Stop();
        Client? client=null;
        try
        {
            ShowNotice(() => T("Connecting"), "Connecting");
            client=await Client.Connect(Host.Text.Trim(),Code.Password.Trim(),this);
            Code.Clear();
            var data=await client.Send("profile");
            if(!(dirty||presetDirty) || MessageBox.Show(this,
                T("LoadRemote"),
                T("ConnectTitle"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes) Received(data);
            else{
                var remote=data["profile"]!.AsObject();
                GamePreset.UpgradeMouseSettings(remote);
                if(pi==null && Text(piBaseline?["keyboard"])==(string?)Keyboard.SelectedValue &&
                    Text(piBaseline?["pointer"])==(string?)Pointer.SelectedValue)
                    RefreshDevices(Text(remote["keyboard"]),Text(remote["pointer"]));
                piBaseline=remote;
                UpdateChangeState();
                revision=data["revision"]!.GetValue<long>();
                inputCodes=data["keys"]!.AsArray().Select(Text).ToArray();
                revisionSource = "";
                Revision.Text=T("Revision")+revision;
                uncertain=false;
            }
            lastStatus=null;
            RenderRadio(null);pi?.Dispose();pi=client;client=null;
            Online.Text="●  "+pi.Host;
            Online.SetResourceReference(TextBlock.ForegroundProperty,"Good");
            ShowNotice(() => dirty?T("Kept"):T("ReadDone"));
            errors=0;
        }
        catch(Exception ex){ShowNotice(() => T("ConnectFailed")+ex.Message, "Error");}
        finally{client?.Dispose();Enable(true);if(pi!=null)timer.Start();}
    }
    async void ReloadClick(object sender,RoutedEventArgs e)
    {
        if(pi==null||!Discard())return;
        Enable(false);
        try{Received(await pi.Send("profile"));ShowNotice(() => T("Loaded"));}
        catch(Exception ex){ShowNotice(() => ex.Message, "Error");}
        finally{Enable(true);}
    }
    async void RestoreClick(object sender,RoutedEventArgs e)
    {
        if(MessageBox.Show(this,T("RestoreQuestion"),T("RestoreTitle"),MessageBoxButton.YesNo)==MessageBoxResult.Yes)await Commit(true);
    }
    async void WriteClick(object sender,RoutedEventArgs e)=>await Commit(false);
    async Task Commit(bool restore)
    {
        if(pi==null)return;
        Enable(false);
        bool sent=false;
        try{
            var data=new JsonObject{["revision"]=revision};
            if(!restore)data["profile"]=Config();
            ShowNotice(() => T("Writing")); sent=true;
            Received(await pi.Send(restore?"restore":"profile",data),keepPreset:!restore);
            ShowNotice(() => T("Applied")+revision);
        }
        catch(Exception ex){
            uncertain=sent && ex is not InvalidOperationException;
            ShowNotice(() => (uncertain?T("Verify"):T("WriteFailed"))+ex.Message, "Error");
        }
        finally{Enable(true);}
    }
    void ShowStatus(JsonObject s)
    {
        Phone.Text=s["radio"]==null
            ? (s["connected"]!.GetValue<bool>()?T("Connected"):s["bonded"]!.GetValue<bool>()?T("Standby"):T("NeedPair"))
            : BtState.Text;
        Channel.Text=Text(s["radio_error"]).Length>0?Text(s["radio_error"]):T("Channels")+s["channels"]!.AsArray().Count+" / 2";
        Report.Text=T("Basic");
        var stats=s["stats"]!;
        string Times(string k)=>stats[k]!.AsArray().Count==0?"—":string.Join(" / ",stats[k]!.AsArray().Select(Text));
        Stats.Text=T("Stats")+Times("interval")+T("Return")+Times("return")+T("InputTime")+Times("input")+T("Missed")+stats["missed"]+T("Blocked")+s["blocked"];
    }
    async Task Poll()
    {
        if(polling||busy||pi==null)return;
        polling=true;
        var client=pi;
        try{
            var s=await client.Send("status");
            if(client!=pi||busy)return;
            if(errors >= 2) {
                Online.Text="●  "+pi.Host;
                Online.SetResourceReference(TextBlock.ForegroundProperty,"Good");
            }
            errors=0;
            RenderRadio(s["radio"] as JsonObject);
            ShowStatus(s);
            lastStatus=s;
            string json=s["devices"]!.ToJsonString();
            if(json!=devices){
                devices=json;available=s["devices"]!.AsArray();
                RefreshDevices((string?)Keyboard.SelectedValue??"",(string?)Pointer.SelectedValue??"");
            }
            var state=s["state"]!;
            var a=state["axes"]!.Deserialize<int[]>()!;
            DrawPad(LeftPad,a[0],a[1]);DrawPad(RightPad,a[2],a[3]);
            LeftValue.Text=$"L   {a[0]}, {a[1]}"; RightValue.Text=$"R   {a[2]}, {a[3]}";
            var t=state["triggers"]!.AsArray(); Trig.Text=$"LT   {t[0]}      RT   {t[1]}";
            int hat=state["hat"]!.GetValue<int>();
            Pressed.Text=(hat<8?"↑↗→↘↓↙←↖"[hat]+"  ":"")+string.Join(" · ",state["buttons"]!.AsArray().Select(b=>ActionLabel(Text(b))));

        }
        catch(Exception){
            if (++errors >= 2) {
                Online.Text=T("Checking");
                Online.SetResourceReference(TextBlock.ForegroundProperty,"Connecting");
                RenderRadio(null);
            }
        }
        finally{polling=false;}
    }
    void ApplyTheme(bool dark)
    {
        DarkMode.IsChecked = dark;
        var name = dark ? "Dark" : "Light";
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary {
            Source = new Uri($"/PiSense;component/Themes/{name}.xaml", UriKind.Relative)
        };
    }

    void DarkClick(object sender, RoutedEventArgs e)
    {
        bool dark = DarkMode.IsChecked == true;
        ApplyTheme(dark);
        if (!AppSettings.Save(settingsPath, Current.Code, dark))
            ShowNotice(() => T("SaveFailed"), "Error");
    }
}
