using static PiSense.LocalizationService;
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
        Unsaved.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        ProfileLabel.SetResourceReference(TextBlock.ForegroundProperty, dirty ? "Pending" : "Accent");
        PresetStatus.SetResourceReference(TextBlock.ForegroundProperty, dirty || presetDirty ? "Pending" : "Accent");
        ProfileLabel.Text = (selectedPreset is { BuiltIn: true } && ProfileName.Text == selectedPreset.Name ? selectedPreset.DisplayName : ProfileName.Text) + (dirty ? "  •" : "");
        CustomLabel.Visibility = selectedPreset == null ? Visibility.Visible : Visibility.Collapsed;
        bool hasOverride = presets.HasOverride(selectedPreset);
        SavePresetButton.IsEnabled = UndoPresetButton.IsEnabled = selectedPreset != null && presetDirty;
        ManagePreset.IsEnabled = selectedPreset != null;
        RenamePreset.IsEnabled = DeletePreset.IsEnabled = selectedPreset is { BuiltIn: false };
        RestorePreset.IsEnabled = hasOverride;
        PresetStatus.Text = (selectedPreset?.Group ?? T("Custom")) +
            (hasOverride ? T("Override") : "") +
            (presetDirty ? (selectedPreset != null ? T("Changed") : T("CanSave")) : "") +
            (dirty ? T("Pending") : "");
    }

    void ApplyPreset(GamePreset preset)
    {
        LoadConfig(preset.Profile((string?)Keyboard.SelectedValue ?? "", (string?)Pointer.SelectedValue ?? ""));
        ShowNotice(() => dirty ? T("PresetLoaded") : T("Unchanged"));
    }

    bool CanSwitchPreset()
    {
        if (!presetDirty) return true;
        var answer = MessageBox.Show(this,
            T("SaveQuestion"),
            T("Switch"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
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
        var ok = new Button { Content = T("OK"), IsDefault = true };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };
        var dialog = new Window
        {
            Owner = this, Title = title, SizeToContent = SizeToContent.Height, Width = 410,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Background = Background, Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize,
            Content = new StackPanel
            {
                Margin = new Thickness(22),
                Children = {
                    new TextBlock { Text = T("PresetName") }, input,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { cancel, ok } }
                }
            }
        };
        ok.Click += (_, _) => {
            var name = input.Text.Trim();
            if (name.Length == 0 || presets.Items.Any(p => StringComparer.OrdinalIgnoreCase.Equals(name, p.Name)))
            {
                MessageBox.Show(dialog, name.Length == 0 ? T("EnterName") : T("Taken"), title);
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
            var name = original?.Name ?? AskPresetName(T("SavePreset"), ProfileName.Text);
            if (name == null) return false;
            var saved = presets.Save(name, settings, original);
            RefreshPresetList();
            TrackPreset(saved);
            if (original == null || string.IsNullOrWhiteSpace(ProfileName.Text)) ProfileName.Text = saved.Name;
            UpdateChangeState();
            ShowNotice(() => T("SavedPreset") + (dirty ? T("NotWritten") : ""));
            return true;
        }
        catch (Exception ex) { ShowNotice(() => ex.Message); return false; }
    }

    void NewPresetClick(object sender, RoutedEventArgs e) => SaveCurrentPreset(true);
    void SavePresetClick(object sender, RoutedEventArgs e) => SaveCurrentPreset(false);
    void UndoPresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset != null && MessageBox.Show(this, T("RevertQuestion"),
            T("Undo"), MessageBoxButton.YesNo) == MessageBoxResult.Yes) ApplyPreset(selectedPreset);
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
            T("ResetQuestion", preset.DisplayName),
            T("Reset"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        RestorePresetDefault(preset);
    }

    void RestorePresetDefault(GamePreset preset)
    {
        try
        {
            var restored = presets.RestoreDefault(preset);
            RefreshPresetList();
            ApplyPreset(restored);
            ShowNotice(() => T("ResetDone") + (dirty ? T("ApplyHint") : ""));
        }
        catch (Exception ex) { ShowNotice(() => ex.Message); }
    }

    void CopyPresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset == null || !CanSwitchPreset()) return;
        var name = AskPresetName(T("DuplicateTitle"), selectedPreset.DisplayName + T("Copy"));
        if (name == null) return;
        try
        {
            var copy = presets.Save(name, selectedPreset.Settings);
            RefreshPresetList();
            ApplyPreset(copy);
        }
        catch (Exception ex) { ShowNotice(() => ex.Message); }
    }

    void RenamePresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset is not { BuiltIn: false } preset) return;
        var name = AskPresetName(T("RenameTitle"), preset.Name);
        if (name == null) return;
        try
        {
            var renamed = presets.Save(name, preset.Settings, preset);
            RefreshPresetList();
            TrackPreset(renamed);
            if (ProfileName.Text == preset.Name) ProfileName.Text = renamed.Name;
            UpdateChangeState();
            ShowNotice(() => T("Renamed"));
        }
        catch (Exception ex) { ShowNotice(() => ex.Message); }
    }

    void DeletePresetClick(object sender, RoutedEventArgs e)
    {
        if (selectedPreset is not { BuiltIn: false } preset ||
            MessageBox.Show(this, T("DeleteQuestion", preset.Name),
                T("DeleteTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            presets.Delete(preset);
            RefreshPresetList();
            TrackPreset(null, keepBaseline: true);
            UpdateChangeState();
            ShowNotice(() => T("Deleted"));
        }
        catch (Exception ex) { ShowNotice(() => ex.Message); }
    }
}
