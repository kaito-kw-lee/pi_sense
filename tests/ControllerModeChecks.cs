using static PiSense.LocalizationService;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;

namespace PiSense;

public partial class MainWindow
{
    internal void CheckControllerModes()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("Controller mode test: " + reason);
        }
        var original = Config();
        sliders["sx"].Value = 4.75;
        var edited = Config();
        var r = new JsonObject { ["mode"]="generic", ["powered"]=true, ["connectable"]=true };
        RenderRadio(r);
        Check(!ModeOptions.IsEnabled && !ChangeMode.IsEnabled, "old server");
        r["mode_switch_supported"] = true;
        RenderRadio(r);
        Check(GenericOption.IsChecked == true && !ChangeMode.IsEnabled, "current mode");
        DualOption.IsChecked = true;
        RenderRadio(r);
        Check(SelectedMode == "dualsense" && ChangeMode.IsEnabled, "selection survives polling");
        r["pairing"] = true;
        RenderRadio(r);
        Check(!ChangeMode.IsEnabled, "cannot switch while pairing");
        r["pairing"] = false;
        var job = new JsonObject { ["state"]="restarting", ["previous_mode"]="generic",
            ["target_mode"]="dualsense", ["peer_removed"]=true };
        r["mode_switch"] = job;
        RenderRadio(r);
        Check(!BtPair.IsEnabled && !ChangeMode.IsEnabled && ModeProgress.Visibility == Visibility.Visible, "restart");
        r["mode"] = "dualsense";
        job["state"] = "completed";
        RenderRadio(r);
        Check(BtPair.IsEnabled && (string)BtPair.Tag == "pair/start" && BtHelp.Text.Contains("Wireless Controller")
            && !ChangeMode.IsEnabled && SelectedMode == "dualsense", "manual registration");
        r["mode"] = "generic";
        job["state"] = "rolled_back";
        RenderRadio(r);
        Check(GenericOption.IsChecked == true && ModeHint.Text.Contains(T("RolledBack")) && BtPair.IsEnabled, "recovery");
        Check(JsonNode.DeepEquals(edited,Config()) && dirty && presetDirty, "preserve unsaved settings");
        RenderRadio(null);
        LoadConfig(original);
        Notice.Text = T("Start");
    }
}
