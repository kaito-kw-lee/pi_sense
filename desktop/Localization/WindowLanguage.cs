using System.Text.Json.Nodes;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using static PiSense.LocalizationService;

namespace PiSense;

public partial class MainWindow
{
    readonly string settingsPath;
    JsonObject? lastStatus;
    string revisionSource = "";
    Func<string> noticeMessage = () => T("Start");

    string ShowNotice(Func<string> message)
    {
        noticeMessage = message;
        return Notice.Text = message();
    }

    void ApplyFont()
    {
        Language = XmlLanguage.GetLanguage(Current.Code);
        FontFamily = new FontFamily(Current.Code switch {
            "ko" => "Malgun Gothic, Segoe UI",
            "zh-CN" => "Microsoft YaHei UI, Microsoft YaHei, Segoe UI",
            "ja" => "Yu Gothic UI, Meiryo, Segoe UI",
            _ => "Segoe UI"
        });
    }

    void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageChoice.SelectedValue is not string code || code == Current.Code) return;
        Current.Select(code);
        ApplyFont();
        RefreshDevices((string?)Keyboard.SelectedValue ?? "", (string?)Pointer.SelectedValue ?? "");
        RefreshPresetList();
        RefreshActions();
        RenderBindings();
        UpdateChangeState();
        if (bluetooth != null || pi != null) RenderRadio(bluetooth);
        if (lastStatus != null) ShowStatus(lastStatus);
        if (pi != null)
        {
            Online.Text = errors >= 2 ? T("Checking") : "●  " + pi.Host;
            Revision.Text = T("Revision") + revision + revisionSource;
        }
        Notice.Text = AppSettings.Save(settingsPath, code) ? noticeMessage() : T("SaveFailed");
    }
}
