using System.IO;
using System.Text.Json.Nodes;
using System.Windows;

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
        RefreshDevices("test-keyboard","test-pointer");
        PresetChoice.SelectedItem=builtIn;
        var profile=Config();
        Check(selectedPreset==builtIn && dirty && !presetDirty && !SavePresetButton.IsEnabled,"select built-in");
        Check(Text(profile["keyboard"])=="test-keyboard" && Text(profile["pointer"])=="test-pointer" &&
            bindings["BTN_LEFT"]=="SQUARE" && bindings["KEY_SPACE"]=="R1","devices and bindings");
        Check(Defaults().Select(k=>k.Key).ToHashSet().SetEquals(profile.Select(k=>k.Key)),"Pi schema");
        Check(FirstCount.IsChecked==true && ReturnMode.SelectedIndex==0 && !TimerSliders.IsEnabled,"direct mouse defaults");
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
        try{presets.Save("수정",builtIn.Settings,builtIn);throw new Exception("Built-in overwritten");}catch(InvalidOperationException){}
        var invalid=builtIn.Settings.DeepClone().AsObject();
        invalid["return_ms"]=4;
        try{presets.Save("오류",invalid);throw new Exception("Invalid timing accepted");}catch(InvalidDataException){}
        var renamed=presets.Save("테스트",copy.Settings,copy);
        Check(renamed.Id==copy.Id && presets.Match(renamed.Profile("",""))==renamed,"rename and match");
        RefreshPresetList();
        PresetChoice.SelectedItem=renamed;
        sliders["sx"].Value=4.25;
        Stick.SelectedIndex=1;
        KeyChoice.Text="KEY_F";ActionChoice.SelectedItem="R2";Assign(this,new RoutedEventArgs());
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
        Revision.Text="연결 대기 중";Notice.Text="편집하려면 Pi에 연결하거나 프로필을 선택하세요.";
        KeyChoice.Text="";ActionChoice.SelectedIndex=1;
    }
}
