using static PiSense.LocalizationService;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace PiSense;

public partial class MainWindow
{
    string currentMode = "";
    string SelectedMode => DualOption.IsChecked == true ? "dualsense" : GenericOption.IsChecked == true ? "generic" : "";
    static string ModeLabel(string mode) => mode switch { "generic" => "Generic HID", "dualsense" => "DualSense", _ => T("CheckingMode") };
    static string DeviceLabel(string mode) => mode == "generic" ? "Pi Sense" : "Wireless Controller";
    static bool InProgress(string state) => state is "accepted" or "preparing" or "restarting" or "rollback";
    static bool RadioReady(JsonObject r) => r["powered"]?.GetValue<bool>() == true &&
        r["connectable"]?.GetValue<bool>() == true && Text(r["error"]) == "" && Text(r["mode"]) is "generic" or "dualsense";

    void ModeSelected(object sender, RoutedEventArgs e) =>
        ChangeMode.IsEnabled = ModeOptions.IsEnabled && SelectedMode != currentMode;

    static string JobMessage(JsonNode job)
    {
        string target = ModeLabel(Text(job["target_mode"]));
        string previous = Text(job["previous_mode"]);
        string removed = job["peer_removed"]?.GetValue<bool>() == true ? T("Removed") : "";
        return Text(job["state"]) switch
        {
            "accepted" => T("Accepted"),
            "preparing" => T("Preparing"),
            "restarting" => removed + T("Restarting"),
            "rollback" => T("Rollback"),
            "completed" => target + T("Completed"),
            "rolled_back" => removed + T("RolledBack") + Text(job["error"]),
            "rollback_failed" => removed + T("Recovery") + previous + T("CheckAfter") + Text(job["error"]),
            _ => removed + T("ModeFailed") + Text(job["error"])
        };
    }

    void RenderControllerMode(JsonObject r)
    {
        string actual = Text(r["mode"]);
        if (actual != currentMode)
        {
            currentMode = actual;
            GenericOption.IsChecked = actual == "generic";
            DualOption.IsChecked = actual == "dualsense";
        }
        var job = r["mode_switch"];
        bool active = InProgress(Text(job?["state"]));
        bool supported = r["mode_switch_supported"]?.GetValue<bool>() == true;
        bool pairing = r["pairing"]?.GetValue<bool>() == true;
        ActiveMode.Text = actual == "" ? T("AwaitConnection") : T("Active") + ModeLabel(actual);
        ModeOptions.IsEnabled = supported && RadioReady(r) && !pairing && !active;
        ChangeMode.IsEnabled = ModeOptions.IsEnabled && SelectedMode != currentMode;
        ModeProgress.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (active) BtPair.IsEnabled = BtConnect.IsEnabled = BtDisconnect.IsEnabled = BtForget.IsEnabled = false;
        Write.IsEnabled = Restore.IsEnabled = pi != null && !busy && !uncertain && !active;
        ModeHint.Text = active ? JobMessage(job!) :
            bluetooth == null ? T("ModeConnect") :
            !supported ? T("UpdatePi") :
            pairing ? T("FinishPair") :
            job != null && Text(job["state"]) != "completed" ? JobMessage(job) :
            !RadioReady(r) ? T("CheckRadio") :
            T("ModeWarning");

        if (!active && !pairing && job != null && Text(r["peer"]) == "" && RadioReady(r) &&
            (Text(job["state"]) == "completed" || job["peer_removed"]?.GetValue<bool>() == true))
        {
            string old = DeviceLabel(Text(job["previous_mode"]));
            string next = DeviceLabel(actual);
            BtHelp.Text = T("RemoveOld", old, next);
            if (Text(job["state"]) == "completed")
                ModeHint.Text = T("ModeDone", ModeLabel(actual));
        }
    }

    bool ConfirmMode(JsonObject radio, string target)
    {
        string peer = Text(radio["peer"]);
        var cancel = new Button { Content = T("Cancel"), IsCancel = true, IsDefault = true };
        var apply = new Button { Content = peer == "" ? T("ChangeMode") : T("ForgetChange") };
        string message = peer == "" ? "" :
            T("ForgetWarning", Text(radio["name"]), peer);
        message += T("RestartWarning");
        if (peer != "") message += T("ForgetAndroid");
        var dialog = new Window
        {
            Owner = this, Title = T("ModeTitle"), Width = 480, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = Background, Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize, ShowInTaskbar = false,
            Content = new StackPanel { Margin = new Thickness(24), Children = {
                new TextBlock { Text = ModeLabel(currentMode) + "   →   " + ModeLabel(target), Style = (Style)FindResource("Title") },
                new TextBlock { Text = message, Margin = new Thickness(0,8,0,20) },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, apply } }
            }}
        };
        cancel.Click += (_,_) => dialog.DialogResult = false;
        apply.Click += (_,_) => dialog.DialogResult = true;
        dialog.Loaded += (_,_) => cancel.Focus();
        return dialog.ShowDialog() == true;
    }

    async void ChangeModeClick(object sender, RoutedEventArgs e)
    {
        if (busy || sendingBt || pi == null || bluetooth == null || !ChangeMode.IsEnabled) return;
        var radio = bluetooth;
        var client = pi;
        string target = SelectedMode;
        string previousId = Text(radio["mode_switch"]?["operation_id"]);
        string operation = "";
        sendingBt = true;
        try { if (!ConfirmMode(radio, target)) return; }
        finally { sendingBt = false; }

        Enable(false);
        timer.Stop();
        ModeProgress.Visibility = Visibility.Visible;
        ModeHint.Text = ShowNotice(() => T("Requesting"));
        try
        {
            try
            {
                var reply = await client.Send("bluetooth/mode", new {
                    mode = target, current_mode = Text(radio["mode"]), peer = Text(radio["peer"]) == "" ? null : Text(radio["peer"]),
                    forget_peer = Text(radio["peer"]) != ""
                });
                if (reply["unchanged"]?.GetValue<bool>() == true) { ShowNotice(() => T("Already")); return; }
                operation = Text(reply["operation_id"]);
                ModeHint.Text = ShowNotice(() => T("RequestAccepted"));
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                // The response may have been lost after acceptance. Never replay the POST.
                ModeHint.Text = ShowNotice(() => T("NoReply"));
            }

            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            while (!deadline.IsCancellationRequested)
            {
                await Task.Delay(2000, deadline.Token);
                JsonObject status;
                try
                {
                    using var attempt = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                    attempt.CancelAfter(2000);
                    status = await client.Send("bluetooth/status", cancellation: attempt.Token);
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
                {
                    Online.Text = T("Reconnecting");
                    continue;
                }
                var job = status["mode_switch"];
                string id = Text(job?["operation_id"]);
                if (job == null || id == "" || Text(job["target_mode"]) != target ||
                    (operation == "" ? id == previousId : id != operation)) continue;
                operation = id;
                Online.Text = "●  " + client.Host;
                string state = Text(job["state"]);
                if (InProgress(state)) { ModeHint.Text = ShowNotice(() => JobMessage(job)); continue; }
                if (state == "completed" && (Text(status["mode"]) != target || !RadioReady(status) ||
                    status["hid_ready"]?.GetValue<bool>() != true)) continue;
                RenderRadio(status);
                Mode.Text = ModeLabel(Text(status["mode"]));
                ShowNotice(() => JobMessage(job));
                if (state == "completed" || job["peer_removed"]?.GetValue<bool>() == true) BtHelp.BringIntoView();
                return;
            }
            throw new OperationCanceledException();
        }
        catch (OperationCanceledException)
        {
            RenderRadio(null);
            ShowNotice(() => T("CheckResult", Text(radio["mode"])));
        }
        catch (Exception ex) { ShowNotice(() => T("ModeError") + ex.Message); }
        finally
        {
            ModeProgress.Visibility = Visibility.Collapsed;
            Enable(true);
            if (IsLoaded) timer.Start();
        }
    }
}
