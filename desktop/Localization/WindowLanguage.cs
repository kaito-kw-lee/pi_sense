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

    string ShowNotice(Func<string> message, string color = "Ink")
    {
        noticeMessage = message;
        Notice.SetResourceReference(TextBlock.ForegroundProperty, color);
        return Notice.Text = message();
    }

    void ApplyFont()
    {
        Language = XmlLanguage.GetLanguage(Current.Code);
        FontFamily = new FontFamily(Current.Code switch {
            "ko" => "Inter, Noto Sans CJK KR, Malgun Gothic, Segoe UI",
            "zh-CN" => "Inter, Noto Sans CJK SC, Microsoft YaHei UI, Microsoft YaHei, Segoe UI",
            "ja" => "Inter, Noto Sans CJK JP, Yu Gothic UI, Meiryo, Segoe UI",
            _ => "Inter, Segoe UI"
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
        Notice.Text = AppSettings.Save(settingsPath, code, DarkMode.IsChecked == true) ? noticeMessage() : T("SaveFailed");
    }
}
