using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PiSense;

public partial class MainWindow
{
    readonly PresetService presets;
    GamePreset? selectedPreset;
    JsonObject? piBaseline;
    JsonObject? presetBaseline;
    bool selectingPreset, presetDirty;

    void RefreshPresetList()
    {
        var view = new ListCollectionView(presets.Items.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GamePreset.Group)));
        selectingPreset = true;
        PresetChoice.ItemsSource = view;
        PresetChoice.SelectedItem = selectedPreset;
        selectingPreset = false;
    }

    void TrackPreset(GamePreset? preset, bool keepBaseline = false)
    {
        selectedPreset = preset;
        if (!keepBaseline) presetBaseline = preset?.Settings ?? GamePreset.SettingsOf(EditorProfile());
        selectingPreset = true;
        PresetChoice.SelectedItem = preset;
        selectingPreset = false;
    }

    void UpdateChangeState()
    {
        var profile = EditorProfile();
        dirty = piBaseline != null && !JsonNode.DeepEquals(profile, piBaseline);
        presetDirty = !JsonNode.DeepEquals(GamePreset.SettingsOf(profile), presetBaseline);
        ProfileLabel.Text = ProfileName.Text + (dirty ? "  •" : "");
        CustomLabel.Visibility = selectedPreset == null ? Visibility.Visible : Visibility.Collapsed;
        bool hasOverride = presets.HasOverride(selectedPreset);
        SavePresetButton.IsEnabled = UndoPresetButton.IsEnabled = selectedPreset != null && presetDirty;
        ManagePreset.IsEnabled = selectedPreset != null;
        RenamePreset.IsEnabled = DeletePreset.IsEnabled = selectedPreset is { BuiltIn: false };
        RestorePreset.IsEnabled = hasOverride;
        PresetStatus.Text = (selectedPreset?.Group ?? "사용자 설정") +
            (hasOverride ? " · 사용자 수정됨" : "") +
            (presetDirty ? (selectedPreset != null ? " · 변경사항 있음" : " · 새로 저장 가능") : "") +
            (dirty ? " · Pi 미기록" : "");
    }

    void ApplyPreset(GamePreset preset)
    {
        LoadConfig(preset.Profile((string?)Keyboard.SelectedValue ?? "", (string?)Pointer.SelectedValue ?? ""));
        Notice.Text = dirty ? "프리셋을 불러왔습니다. 적용하려면 ‘Pi에 기록’을 누르세요." : "기존 설정과 일치합니다.";
    }

    bool CanSwitchPreset()
    {
        if (!presetDirty) return true;
        var answer = MessageBox.Show(this,
            "변경한 매핑과 감도를 PC에 저장할까요?\n예 — 저장 후 전환\n아니요 — 변경을 버리고 전환\n취소 — 계속 편집",
            "게임 프리셋 전환", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && SaveCurrentPreset(false));
    }

    void PresetSelected(object sender, SelectionChangedEventArgs e)
    {
        if (selectingPreset || PresetChoice.SelectedItem is not GamePreset next || next == selectedPreset) return;
        if (CanSwitchPreset()) ApplyPreset(next);
        else PresetChoice.SelectedItem = selectedPreset;
    }

    string? AskPresetName(string title, string initial)
    {
        var input = new TextBox { Text = initial.Length <= 64 ? initial : initial[..64], MaxLength = 64, Margin = new Thickness(0, 8, 0, 16) };
        var ok = new Button { Content = "확인", IsDefault = true };
        var cancel = new Button { Content = "취소", IsCancel = true };
        var dialog = new Window
        {
            Owner = this, Title = title, SizeToContent = SizeToContent.Height, Width = 410,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Background = Background, FontFamily = FontFamily, FontSize = FontSize,
            Content = new StackPanel
            {
                Margin = new Thickness(22),
                Children = {
                    new TextBlock { Text = "프리셋 이름" }, input,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { cancel, ok } }
                }
            }
        };
        ok.Click += (_, _) => {
            var name = input.Text.Trim();
            if (name.Length == 0 || presets.Items.Any(p => StringComparer.OrdinalIgnoreCase.Equals(name, p.Name)))
            {
                MessageBox.Show(dialog, name.Length == 0 ? "프리셋 이름을 입력하세요." : "이미 사용 중인 이름입니다.", title);
                input.Focus();
                return;
            }
            dialog.DialogResult = true;
        };
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    bool SaveCurrentPreset(bool saveAs)
    {
        try
        {
            var settings = GamePreset.SettingsOf(EditorProfile());
            var original = saveAs ? null : selectedPreset;
            var name = original?.Name ?? AskPresetName("새 프리셋 저장", ProfileName.Text);
            if (name == null) return false;
            var saved = presets.Save(name, settings, original);
            RefreshPresetList();
            TrackPreset(saved);
            if (original == null || string.IsNullOrWhiteSpace(ProfileName.Text)) ProfileName.Text = saved.Name;
            UpdateChangeState();
            Notice.Text = "프리셋을 PC에 저장했습니다." + (dirty ? " Pi에는 아직 기록되지 않았습니다." : "");
            return true;
        }
        catch (Exception ex) { Notice.Text = ex.Message; return false; }
    }

    void NewPresetClick(object sender, RoutedEventArgs e) => SaveCurrentPreset(true);
    void SavePresetClick(object sender, RoutedEventArgs e) => SaveCurrentPreset(false);
    void UndoPresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset != null && MessageBox.Show(this, "선택한 프리셋의 매핑과 감도로 되돌릴까요?",
            "변경 취소", MessageBoxButton.YesNo) == MessageBoxResult.Yes) ApplyPreset(selectedPreset);
    }

    void ManagePresetClick(object sender, RoutedEventArgs e)
    {
        ManagePreset.ContextMenu.PlacementTarget = ManagePreset;
        ManagePreset.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        ManagePreset.ContextMenu.IsOpen = true;
    }

    void RestorePresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset is not { } preset || !presets.HasOverride(preset)) return;
        if (MessageBox.Show(this,
            $"‘{preset.Name}’ 프리셋을 기본값으로 복원하시겠습니까?\n\n저장한 수정 설정과 현재 편집 중인 변경사항이 삭제되고 최초 제공 설정으로 돌아갑니다.",
            "기본값 복원", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        RestorePresetDefault(preset);
    }

    void RestorePresetDefault(GamePreset preset)
    {
        try
        {
            var restored = presets.RestoreDefault(preset);
            RefreshPresetList();
            ApplyPreset(restored);
            Notice.Text = "프리셋을 기본값으로 복원했습니다." + (dirty ? " 적용하려면 ‘Pi에 기록’을 누르세요." : "");
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    void CopyPresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset == null || !CanSwitchPreset()) return;
        var name = AskPresetName("저장된 프리셋 복제", selectedPreset.Name + " - 복사본");
        if (name == null) return;
        try
        {
            var copy = presets.Save(name, selectedPreset.Settings);
            RefreshPresetList();
            ApplyPreset(copy);
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    void RenamePresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset is not { BuiltIn: false } preset) return;
        var name = AskPresetName("프리셋 이름 변경", preset.Name);
        if (name == null) return;
        try
        {
            var renamed = presets.Save(name, preset.Settings, preset);
            RefreshPresetList();
            TrackPreset(renamed);
            if (ProfileName.Text == preset.Name) ProfileName.Text = renamed.Name;
            UpdateChangeState();
            Notice.Text = "PC 프리셋 이름을 변경했습니다.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    void DeletePresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset is not { BuiltIn: false } preset ||
            MessageBox.Show(this, $"‘{preset.Name}’ 프리셋을 PC에서 삭제할까요? 현재 편집 내용은 유지됩니다.",
                "프리셋 삭제", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            presets.Delete(preset);
            RefreshPresetList();
            TrackPreset(null, keepBaseline: true);
            UpdateChangeState();
            Notice.Text = "PC에서 프리셋을 삭제했습니다. Pi 설정은 유지됩니다.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
}
