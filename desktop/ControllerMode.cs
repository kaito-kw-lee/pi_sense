using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace PiSense;

public partial class MainWindow
{
    string currentMode = "";
    string SelectedMode => DualOption.IsChecked == true ? "dualsense" : GenericOption.IsChecked == true ? "generic" : "";
    static string ModeLabel(string mode) => mode switch { "generic" => "Generic HID", "dualsense" => "DualSense", _ => "확인 중" };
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
        string removed = job["peer_removed"]?.GetValue<bool>() == true ? "스마트폰 등록 해제 완료 · " : "";
        return Text(job["state"]) switch
        {
            "accepted" => "모드 변경 요청 접수 · 준비 중",
            "preparing" => "등록 기기와 Bluetooth 상태 확인 중",
            "restarting" => removed + "Bluetooth 재시작 및 Pi 재연결 중",
            "rollback" => "모드 변경 실패 · 이전 설정 복구 중",
            "completed" => target + " 적용 완료",
            "rolled_back" => removed + "변경 실패로 이전 모드를 복구했습니다. " + Text(job["error"]),
            "rollback_failed" => removed + "복구 실패 · Pi에서 sudo pi-sense mode " + previous + " 실행 후 상태를 확인하세요. " + Text(job["error"]),
            _ => removed + "모드 변경 실패 · " + Text(job["error"])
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
        ActiveMode.Text = actual == "" ? "연결 대기" : "현재 적용 · " + ModeLabel(actual);
        ModeOptions.IsEnabled = supported && RadioReady(r) && !pairing && !active;
        ChangeMode.IsEnabled = ModeOptions.IsEnabled && SelectedMode != currentMode;
        ModeProgress.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (active) BtPair.IsEnabled = BtConnect.IsEnabled = BtDisconnect.IsEnabled = BtForget.IsEnabled = false;
        Write.IsEnabled = Restore.IsEnabled = pi != null && !busy && !uncertain && !active;
        ModeHint.Text = active ? JobMessage(job!) :
            bluetooth == null ? "Pi에 연결하면 모드를 변경할 수 있습니다." :
            !supported ? "Pi 서비스 업데이트 또는 모드 전환 서비스 확인이 필요합니다." :
            pairing ? "스마트폰 등록을 마치거나 취소한 뒤 모드를 변경하세요." :
            job != null && Text(job["state"]) != "completed" ? JobMessage(job) :
            !RadioReady(r) ? "Bluetooth 준비 상태를 확인하세요." :
            "모드를 변경하면 스마트폰을 다시 등록해야 합니다.";

        if (!active && !pairing && job != null && Text(r["peer"]) == "" && RadioReady(r) &&
            (Text(job["state"]) == "completed" || job["peer_removed"]?.GetValue<bool>() == true))
        {
            string old = DeviceLabel(Text(job["previous_mode"]));
            string next = DeviceLabel(actual);
            BtHelp.Text = $"Android에서 기존 {old} 등록을 삭제하세요. 준비되면 ‘새 스마트폰 등록’을 누르고 90초 안에 {next}를 선택한 뒤 인증번호를 확인하세요.";
            if (Text(job["state"]) == "completed")
                ModeHint.Text = $"{ModeLabel(actual)} 적용 완료 · 아래에서 스마트폰을 등록하세요.";
        }
    }

    bool ConfirmMode(JsonObject radio, string target)
    {
        string peer = Text(radio["peer"]);
        var cancel = new Button { Content = "취소", IsCancel = true, IsDefault = true };
        var apply = new Button { Content = peer == "" ? "모드 변경" : "등록 해제 및 모드 변경" };
        string message = peer == "" ? "" :
            $"등록된 스마트폰\n{Text(radio["name"])}   {peer}\n\nPi에서 이 기기의 연결을 끊고 등록을 해제합니다. 모드 복구 시에도 등록 정보는 복원되지 않습니다.\n\n";
        message += "Bluetooth 서비스를 재시작한 뒤 Windows 앱이 Pi에 다시 연결됩니다. 매핑과 프리셋은 유지됩니다.";
        if (peer != "") message += "\n\nAndroid에서도 기존 등록을 삭제한 뒤 스마트폰을 다시 등록하세요.";
        var dialog = new Window
        {
            Owner = this, Title = "컨트롤러 모드 변경", Width = 480, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = Background, FontFamily = FontFamily, FontSize = FontSize, ShowInTaskbar = false,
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
        ModeHint.Text = Notice.Text = "모드 변경 요청 중…";
        try
        {
            try
            {
                var reply = await client.Send("bluetooth/mode", new {
                    mode = target, current_mode = Text(radio["mode"]), peer = Text(radio["peer"]) == "" ? null : Text(radio["peer"]),
                    forget_peer = Text(radio["peer"]) != ""
                });
                if (reply["unchanged"]?.GetValue<bool>() == true) { Notice.Text = "이미 적용된 모드입니다."; return; }
                operation = Text(reply["operation_id"]);
                ModeHint.Text = Notice.Text = "변경 요청 접수 · Pi 재연결 및 적용 결과 확인 중";
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                // The response may have been lost after acceptance. Never replay the POST.
                ModeHint.Text = Notice.Text = "요청 응답을 받지 못했습니다. Pi의 적용 결과를 확인합니다.";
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
                    Online.Text = "○  Pi 재연결 중";
                    continue;
                }
                var job = status["mode_switch"];
                string id = Text(job?["operation_id"]);
                if (job == null || id == "" || Text(job["target_mode"]) != target ||
                    (operation == "" ? id == previousId : id != operation)) continue;
                operation = id;
                Online.Text = "●  " + client.Host;
                string state = Text(job["state"]);
                if (InProgress(state)) { ModeHint.Text = Notice.Text = JobMessage(job); continue; }
                if (state == "completed" && (Text(status["mode"]) != target || !RadioReady(status) ||
                    status["hid_ready"]?.GetValue<bool>() != true)) continue;
                RenderRadio(status);
                Mode.Text = ModeLabel(Text(status["mode"]));
                Notice.Text = JobMessage(job);
                if (state == "completed" || job["peer_removed"]?.GetValue<bool>() == true) BtHelp.BringIntoView();
                return;
            }
            throw new OperationCanceledException();
        }
        catch (OperationCanceledException)
        {
            RenderRadio(null);
            Notice.Text = $"전환 결과 확인 필요 · ‘연결 및 상태’에서 다시 연결하세요. 복구가 필요하면 Pi에서 sudo pi-sense status로 확인 후 sudo pi-sense mode {Text(radio["mode"])} 실행";
        }
        catch (Exception ex) { Notice.Text = "모드 변경 · " + ex.Message; }
        finally
        {
            ModeProgress.Visibility = Visibility.Collapsed;
            Enable(true);
            if (IsLoaded) timer.Start();
        }
    }
}
