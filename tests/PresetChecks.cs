using static PiSense.LocalizationService;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace PiSense;

public partial class MainWindow
{
    // Only called by --render-test with an isolated preset directory.
    internal void CheckPresets(string directory)
    {
        static void Check(bool ok,string scenario){
            if(!ok)throw new InvalidDataException("Preset test: "+scenario);
        }
        var builtIn=presets.Items.Single();
        Check(builtIn.BuiltIn && !dirty && !presetDirty,"initial state");
        Check(KeyLayout.Children.Count==104 && inputButtons.Count==116,"full keyboard and mouse");
        Check(inputButtons["KEY_1"]!=inputButtons["KEY_KP1"] &&
            inputButtons["KEY_LEFTSHIFT"]!=inputButtons["KEY_RIGHTSHIFT"],"distinct keys");
        Check(string.Join(",", Actions.Take(15).Select(ActionLabel)) ==
            "X,A,B,Y,LB,RB,LT,RT,Select,Start,LS,RS,Home,Extra 1,Extra 2","generic labels");
        var keypad=inputButtons["KEY_KP1"];
        var space=inputButtons["KEY_SPACE"];
        Check(space.Background==FindResource("MappedFill") && keypad.Background==FindResource("FreeFill"),"mapping colors");
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(keypad);
        Check(KeyChoice.Text=="KEY_KP1" && !dirty && !presetDirty,"select unassigned input");
        ActionChoice.SelectedValue="CROSS";
        Assign(this,new RoutedEventArgs());
        Check(keypad.Background==space.Background && dirty && presetDirty,"assign duplicate action");
        var editedLayout = Config();
        var originalLanguage = Current.Code;
        Check(AppSettings.Read(settingsPath) == null, "fresh settings");
        File.WriteAllText(settingsPath, "{");
        Check(AppSettings.Read(settingsPath) == null, "invalid settings");
        File.WriteAllText(settingsPath, """{"language":"ko"}""");
        Check(AppSettings.Read(settingsPath) == "ko" && !AppSettings.IsDark(settingsPath), "legacy settings");
        DarkMode.IsChecked = true;
        DarkClick(DarkMode, new RoutedEventArgs());
        Check(AppSettings.IsDark(settingsPath) && AppSettings.Read(settingsPath) == originalLanguage, "dark theme saved");
        Current.Select("unsupported");
        Check(Current.Code == "en" && T("Profile") == "Profile", "English fallback");
        Current.Select(originalLanguage);
        foreach (var language in new[] { "ko", "zh-CN", "ja", "en", originalLanguage })
        {
            if (language == Current.Code) continue;
            LanguageChoice.SelectedValue = language;
            Check(AppSettings.IsDark(settingsPath), "language preserves dark mode");
            Check(Current.Code == language && AppSettings.Read(settingsPath) == language, "language persistence");
            Check(((ListBoxItem)Nav.Items[0]).Content.ToString() == T("Connection") &&
                Write.Content.ToString() == T("Write"), "live translation");
            Check(JsonNode.DeepEquals(editedLayout, Config()) && dirty && presetDirty, "language preserves edits");
        }
        DarkMode.IsChecked = false;
        DarkClick(DarkMode, new RoutedEventArgs());
        Check(!AppSettings.IsDark(settingsPath) && AppSettings.Read(settingsPath) == originalLanguage, "theme preserves language");
        Query.Text = "kp1";
        Check(Matches.Items.Cast<InputOption>().Any(x => x.Code == "KEY_KP1" && x.Mark != ""), "search selected code");
        Query.Text = "btn_";
        Check(Matches.Items.Count > 0 && Matches.Items.Cast<InputOption>().All(x => x.Group == T("Mouse")), "mouse group");
        Query.Text = "wheel_";
        Check(Matches.Items.Cast<InputOption>().Any(x => x.Code == "WHEEL_LEFT" && x.Group == T("Mouse")), "wheel group");
        Query.Text = "this-input-does-not-exist";
        Check(Matches.Items.Count == 0 && EmptySearch.Visibility == Visibility.Visible, "empty filter");
        Query.Clear();
        Check(KeyChoice.Text == "KEY_KP1" && JsonNode.DeepEquals(editedLayout, Config()), "filter preserves edits");
        AcceptCode(Matches.Items.Cast<InputOption>().Single(x => x.Code == "KEY_SPACE"));
        Check(KeyChoice.Text == "KEY_SPACE" && JsonNode.DeepEquals(editedLayout, Config()), "choose without assigning");
        int previousTick = Tick.SelectedIndex;
        Tick.SelectedIndex = -1;
        Check(Tick.SelectedIndex == previousTick && JsonNode.DeepEquals(editedLayout, Config()), "required segment");
        Click(keypad);
        Check(InputMenu.PlacementTarget==keypad && MenuMapping.Text=="KEY_KP1 → A","menu target");
        Click(CancelInput);
        Check(bindings["KEY_KP1"]=="CROSS" && !InputMenu.IsOpen,"cancel");
        KeyChoice.Text="KEY_W";ActionChoice.SelectedValue="LS_UP";
        Click(keypad);
        Click(ChangeInput);
        Check(KeyChoice.Text=="KEY_KP1" && (string)ActionChoice.SelectedValue=="CROSS","change");
        Click(keypad);
        Click(DeleteInput);
        Check(!bindings.ContainsKey("KEY_KP1") && bindings["KEY_SPACE"]=="CROSS" &&
            keypad.Background==FindResource("FreeFill") && !dirty && !presetDirty,"delete only one input");
        var extended=Config();
        extended["bindings"]!["KEY_HANGEUL"]="PS";
        extended["bindings"]!["WHEEL_LEFT"]="R3";
        LoadConfig(extended);
        Check(OtherButtons.Children.Count==1 && inputButtons["WHEEL_LEFT"].Background==space.Background,"extended inputs");
        Click((Button)OtherButtons.Children[0]);
        Click(DeleteInput);
        Check(!bindings.ContainsKey("KEY_HANGEUL") && OtherInputs.Visibility==Visibility.Collapsed,"delete other input");
        LoadConfig(Defaults());
        KeyChoice.Text="";ActionChoice.SelectedIndex=1;
        available = new JsonArray(new JsonObject {
            ["id"]="test-keyboard", ["name"]=new string('K', 200),
            ["roles"]=new JsonArray("keyboard"), ["active"]=new JsonArray("keyboard")
        });
        RefreshDevices("test-keyboard","test-pointer");
        Check(KeyboardStatus.Text == T("InUse").Trim() && PointerStatus.Text == T("Missing").Trim(), "USB states");
        available = new JsonArray();
        RefreshDevices("test-keyboard","test-pointer");
        Check(KeyboardStatus.Text == T("Missing").Trim() && (string)Keyboard.SelectedValue=="test-keyboard", "unplug keeps ID");
        PresetChoice.SelectedItem=builtIn;
        var profile=Config();
        LanguageChoice.SelectedValue = originalLanguage == "en" ? "ko" : "en";
        Check(ReferenceEquals(PresetChoice.SelectedItem, builtIn) && JsonNode.DeepEquals(profile, Config()) &&
            !presetDirty && dirty, "language preserves preset and devices");
        LanguageChoice.SelectedValue = originalLanguage;
        Check(selectedPreset==builtIn && dirty && !presetDirty && !SavePresetButton.IsEnabled,"select built-in");
        Check(Text(profile["keyboard"])=="test-keyboard" && Text(profile["pointer"])=="test-pointer" &&
            bindings["BTN_LEFT"]=="SQUARE" && bindings["KEY_SPACE"]=="R1","devices and bindings");
        Check((string)space.ToolTip=="KEY_SPACE → RB" && inputButtons["WHEEL_LEFT"].Background==keypad.Background,"preset layout");
        Check(Defaults().Select(k=>k.Key).ToHashSet().SetEquals(profile.Select(k=>k.Key)),"Pi schema");
        Check(FirstCount.IsChecked==true && ReturnMode.SelectedIndex==0 && !TimerSliders.IsEnabled,"direct mouse defaults");
        Check(!RestorePreset.IsEnabled && !RenamePreset.IsEnabled && !DeletePreset.IsEnabled,"default menu");
        var baseline=piBaseline;
        sliders["sx"].Value=4;
        Check(SavePresetButton.IsEnabled && UndoPresetButton.IsEnabled && !RestorePreset.IsEnabled,"edit default");
        Check(SaveCurrentPreset(false) && RestorePreset.IsEnabled && !SavePresetButton.IsEnabled &&
            !UndoPresetButton.IsEnabled && PresetStatus.Text.Contains(T("Override")),"save override");
        sliders["sx"].Value=4.5;
        Check(SaveCurrentPreset(false) && presets.Items.Single().Name==builtIn.Name &&
            selectedPreset!.Id==builtIn.Id && !presetDirty && dirty,"overwrite again");
        var path=Path.Combine(directory,$"{builtIn.Id:N}.json");
        Check(presets.Load().Count==0,"reload override");
        var saved=presets.Items.Single();
        RefreshPresetList();
        ApplyPreset(saved);
        Check(selectedPreset==saved && presets.HasOverride(saved) && sliders["sx"].Value==4.5 &&
            !RenamePreset.IsEnabled && !DeletePreset.IsEnabled,"reload selection");
        var other=presets.Save("전환 테스트",builtIn.Settings);
        RefreshPresetList();
        PresetChoice.SelectedItem=other;
        Check(selectedPreset==other && sliders["sx"].Value==3 && !RestorePreset.IsEnabled,"switch away");
        PresetChoice.SelectedItem=saved;
        Check(selectedPreset==saved && sliders["sx"].Value==4.5 && RestorePreset.IsEnabled,"switch back");
        presets.Delete(other);
        RefreshPresetList();
        try{presets.Delete(saved);throw new Exception("Deleted override");}catch(InvalidOperationException){}
        sliders["sx"].Value=6;
        using(File.OpenRead(path)){
            Check(!SaveCurrentPreset(false),"locked overwrite");
            RestorePresetDefault(saved);
            Check(selectedPreset==saved && presets.Items.Single()==saved && sliders["sx"].Value==6 &&
                presetDirty && SavePresetButton.IsEnabled && RestorePreset.IsEnabled,"locked restore keeps edits");
        }
        ApplyPreset(saved);
        Check(sliders["sx"].Value==4.5 && !presetDirty,"undo to last saved value");
        sliders["sx"].Value=6;
        RestorePresetDefault(saved);
        Check(!File.Exists(path) && !RestorePreset.IsEnabled && !presetDirty && !SavePresetButton.IsEnabled &&
            JsonNode.DeepEquals(profile,Config()) && piBaseline==baseline && dirty,"restore defaults with devices");
        Check(presets.Load().Count==0 && !presets.HasOverride(presets.Items.Single()),"reload after restore");
        File.WriteAllText(path,"{");
        Check(presets.Load().Count==1 && File.Exists(path) && presets.Items.Single()==builtIn,"broken override fallback");
        File.Delete(path);
        RefreshPresetList();
        ApplyPreset(builtIn);
        Tick.SelectedIndex=2;
        Check(Config()["tick_ms"]!.GetValue<int>()==8,"instant mode ignores timer");
        ReturnMode.SelectedIndex=1;
        Check(TimerSliders.IsEnabled && presetDirty,"timed return controls");
        try{Config();throw new Exception("Timed return accepted short delay");}catch(InvalidDataException){}
        var legacy=GamePreset.SettingsOf(profile);
        legacy.Remove("first_count");
        legacy.Remove("instant_return");
        var oldPreset=presets.Save("기존 설정",legacy);
        ApplyPreset(oldPreset);
        Check(FirstCount.IsChecked==false && ReturnMode.SelectedIndex==1 && !presetDirty,"legacy preset");
        Check(!Config()["instant_return"]!.GetValue<bool>() && !Config()["first_count"]!.GetValue<bool>(),"legacy roundtrip");
        ApplyPreset(builtIn);
        presets.Delete(oldPreset);
        try{presets.Delete(builtIn);throw new InvalidDataException("Deleted built-in");}catch(InvalidOperationException){}
        var copy=presets.Save("복제",builtIn.Settings);
        try{presets.Save(" 복제 ",builtIn.Settings);throw new Exception("Duplicate accepted");}catch(InvalidDataException){}
        try{presets.Save("수정",builtIn.Settings,builtIn);throw new Exception("Built-in renamed");}catch(InvalidOperationException){}
        var invalid=builtIn.Settings.DeepClone().AsObject();
        invalid["return_ms"]=4;
        try{presets.Save("오류",invalid);throw new Exception("Invalid timing accepted");}catch(InvalidDataException){}
        var renamed=presets.Save("테스트",copy.Settings,copy);
        Check(renamed.Id==copy.Id && presets.Match(renamed.Profile("",""))==renamed,"rename and match");
        RefreshPresetList();
        PresetChoice.SelectedItem=renamed;
        Check(!RestorePreset.IsEnabled && RenamePreset.IsEnabled && DeletePreset.IsEnabled,"user menu");
        sliders["sx"].Value=4.25;
        Stick.SelectedIndex=1;
        KeyChoice.Text="KEY_F";ActionChoice.SelectedValue="R2";Assign(this,new RoutedEventArgs());
        Check(presetDirty && SavePresetButton.IsEnabled,"edit");
        Received(new JsonObject{["profile"]=Config(),["revision"]=1L},keepPreset:true);
        Check(!dirty && presetDirty && selectedPreset==renamed,"Pi write retains PC edits");
        sliders["strength"].Value=97;
        Check(SaveCurrentPreset(false) && !presetDirty && dirty,"save without writing Pi");
        var corrupt=Path.Combine(directory,"broken.json");
        File.WriteAllText(corrupt,"{");
        Check(presets.Load().Count==1 && File.Exists(corrupt),"skip broken file");
        File.Delete(corrupt);
        RefreshPresetList();
        var user=presets.Items.Single(x=>!x.BuiltIn);
        Check(user.Id==copy.Id && !user.Settings.ContainsKey("keyboard") && !user.Settings.ContainsKey("pointer"),"storage");
        ApplyPreset(presets.Items.Single(x=>x.BuiltIn));
        Check(sliders["sx"].Value==3 && bindings["KEY_F"]=="CROSS","immutable built-in");
        ApplyPreset(user);
        Check(selectedPreset==user && sliders["sx"].Value==4.25 && sliders["strength"].Value==97 &&
            Stick.SelectedIndex==1 && bindings["KEY_F"]=="R2","roundtrip");
        presets.Delete(user);
        Check(presets.Load().Count==0 && presets.Items.Single().BuiltIn,"delete");
        RefreshPresetList();
        LoadConfig(Defaults());
        piBaseline=EditorProfile();
        UpdateChangeState();
        Revision.Text=T("Local");Notice.Text=T("Start");
        KeyChoice.Text="";ActionChoice.SelectedIndex=1;
    }
}
