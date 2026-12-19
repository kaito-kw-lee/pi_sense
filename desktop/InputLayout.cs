using static PiSense.LocalizationService;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace PiSense;

public partial class MainWindow
{
    readonly Dictionary<string, Button> inputButtons = new();

    Button InputKey(Panel parent, string code, string label, double width, double height)
    {
        var button = new Button {
            Style = (Style)InputCard.FindResource("InputButton"), CommandParameter = code,
            Content = label, Width = width, Height = height
        };
        button.Click += InputClicked;
        parent.Children.Add(button);
        return button;
    }

    void BuildInputLayout()
    {
        // Coordinates and widths are in standard key units, including the gap.
        void Key(double x, double y, string name, string label, double w = 1, double h = 1)
        {
            var code = "KEY_" + name;
            var button = InputKey(KeyLayout, code, label, w * 40 - 4, h * 40 - 4);
            inputButtons.Add(code, button);
            if (label.Length >= 3 && w == 1) button.FontSize = 13;
            Canvas.SetLeft(button, x * 40 + 2);
            Canvas.SetTop(button, y * 40 + 2);
        }
        void Row(double x, double y, string letters)
        {
            foreach (var letter in letters) Key(x++, y, letter.ToString(), letter.ToString());
        }

        Key(0, 0, "ESC", "Esc");
        for (int i = 0; i < 12; i++) Key(2 + i + (i / 4) * .5, 0, $"F{i+1}", $"F{i+1}");
        Key(15.5, 0, "SYSRQ", "Prt");
        Key(16.5, 0, "SCROLLLOCK", "Scr");
        Key(17.5, 0, "PAUSE", "Pau");

        const double top = 1.3;
        Key(0, top, "GRAVE", "~");
        Row(1, top, "1234567890");
        Key(11, top, "MINUS", "-");
        Key(12, top, "EQUAL", "=");
        Key(13, top, "BACKSPACE", "Back", 2);

        Key(0, top+1, "TAB", "Tab", 1.5);
        Row(1.5, top+1, "QWERTYUIOP");
        Key(11.5, top+1, "LEFTBRACE", "[");
        Key(12.5, top+1, "RIGHTBRACE", "]");
        Key(13.5, top+1, "BACKSLASH", "\\", 1.5);

        Key(0, top+2, "CAPSLOCK", "Caps", 1.75);
        Row(1.75, top+2, "ASDFGHJKL");
        Key(10.75, top+2, "SEMICOLON", ";");
        Key(11.75, top+2, "APOSTROPHE", "'");
        Key(12.75, top+2, "ENTER", "Enter", 2.25);

        Key(0, top+3, "LEFTSHIFT", "Shift", 2.25);
        Row(2.25, top+3, "ZXCVBNM");
        Key(9.25, top+3, "COMMA", ",");
        Key(10.25, top+3, "DOT", ".");
        Key(11.25, top+3, "SLASH", "/");
        Key(12.25, top+3, "RIGHTSHIFT", "Shift", 2.75);

        Key(0, top+4, "LEFTCTRL", "Ctrl", 1.25);
        Key(1.25, top+4, "LEFTMETA", "Win", 1.25);
        Key(2.5, top+4, "LEFTALT", "Alt", 1.25);
        Key(3.75, top+4, "SPACE", "Space", 6.25);
        Key(10, top+4, "RIGHTALT", "Alt", 1.25);
        Key(11.25, top+4, "RIGHTMETA", "Win", 1.25);
        Key(12.5, top+4, "COMPOSE", "Menu", 1.25);
        Key(13.75, top+4, "RIGHTCTRL", "Ctrl", 1.25);

        Key(15.5, top, "INSERT", "Ins");
        Key(16.5, top, "HOME", "Hm");
        Key(17.5, top, "PAGEUP", "Pg↑");
        Key(15.5, top+1, "DELETE", "Del");
        Key(16.5, top+1, "END", "End");
        Key(17.5, top+1, "PAGEDOWN", "Pg↓");
        Key(16.5, top+3, "UP", "↑");
        Key(15.5, top+4, "LEFT", "←");
        Key(16.5, top+4, "DOWN", "↓");
        Key(17.5, top+4, "RIGHT", "→");

        Key(19, top, "NUMLOCK", "Num");
        Key(20, top, "KPSLASH", "/");
        Key(21, top, "KPASTERISK", "*");
        Key(22, top, "KPMINUS", "−");
        for (int i = 0; i < 9; i++) Key(19 + i%3, top+3 - i/3, $"KP{i+1}", (i+1).ToString());
        Key(22, top+1, "KPPLUS", "+", 1, 2);
        Key(22, top+3, "KPENTER", "↵", 1, 2);
        Key(19, top+4, "KP0", "0", 2);
        Key(21, top+4, "KPDOT", ".");

        void MouseKey(string code, string label, double x, double y, double w, double h)
        {
            var button = InputKey(MouseLayout, code, label, w, h);
            inputButtons.Add(code, button);
            Canvas.SetLeft(button, x);
            Canvas.SetTop(button, y);
        }
        MouseKey("BTN_LEFT", "L", 56, 23, 36, 70);
        MouseKey("BTN_RIGHT", "R", 134, 23, 36, 70);
        MouseKey("WHEEL_UP", "↑", 96, 10, 34, 28);
        MouseKey("BTN_MIDDLE", "M", 96, 42, 34, 32);
        MouseKey("WHEEL_DOWN", "↓", 96, 78, 34, 28);
        MouseKey("BTN_EXTRA", "5", 4, 39, 36, 30);
        MouseKey("BTN_SIDE", "4", 4, 73, 36, 30);
        void Extra(Panel panel, string code, string label)
        {
            var button = InputKey(panel, code, label, 88, 34);
            if (panel == WheelButtons) button.SetBinding(Button.ContentProperty, Current.Bind(label));
            button.Margin = new Thickness(0, 0, 6, 0);
            inputButtons.Add(code, button);
        }
        Extra(WheelButtons, "WHEEL_LEFT", "WheelLeft");
        Extra(WheelButtons, "WHEEL_RIGHT", "WheelRight");
        Extra(ExtraMouseButtons, "BTN_FORWARD", "Forward");
        Extra(ExtraMouseButtons, "BTN_BACK", "Back");
        Extra(ExtraMouseButtons, "BTN_TASK", "Task");

        InputMenu.CustomPopupPlacementCallback = (menu, target, _) => {
            double x = (target.Width - menu.Width) / 2;
            return [
                new CustomPopupPlacement(new Point(x, -menu.Height), PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(x, target.Height), PopupPrimaryAxis.Horizontal)
            ];
        };
        InputMenu.Opened += (_, _) => {
            Selector.SetIsSelected(InputMenu.PlacementTarget, true);
            ChangeInput.Focus();
        };
        PreviewKeyDown += MenuKeyDown;
        Scroll.ScrollChanged += (_, e) => { if (e.VerticalChange != 0) InputMenu.IsOpen = false; };
        LocationChanged += (_, _) => InputMenu.IsOpen = false;
        SizeChanged += (_, _) => InputMenu.IsOpen = false;
        Deactivated += (_, _) => InputMenu.IsOpen = false;
    }

    // Preserve profile IDs across app versions and translate only at the UI boundary.
    static string ActionLabel(string action) => action switch {
        "CROSS" => "A", "CIRCLE" => "B", "SQUARE" => "X", "TRIANGLE" => "Y",
        "L1" => "LB", "R1" => "RB", "L2" => "LT", "R2" => "RT",
        "L3" => "LS", "R3" => "RS", "CREATE" => "Select", "OPTIONS" => "Start",
        "PS" => "Home", "TOUCH" => "Extra 1", "MUTE" => "Extra 2",
        "LS_UP" => T("LSUp"), "LS_DOWN" => T("LSDown"),
        "LS_LEFT" => T("LSLeft"), "LS_RIGHT" => T("LSRight"),
        "RS_UP" => T("RSUp"), "RS_DOWN" => T("RSDown"),
        "RS_LEFT" => T("RSLeft"), "RS_RIGHT" => T("RSRight"),
        _ => action
    };

    static string MappingLabel(string code, string action) => $"{code} → {ActionLabel(action)}";

    void RefreshActions()
    {
        var selected = ActionChoice.SelectedValue as string ?? "CROSS";
        ActionChoice.ItemsSource = Actions.Select(id => new { Id = id, Label = ActionLabel(id) }).ToArray();
        ActionChoice.SelectedValue = selected;
    }

    void RenderBindings()
    {
        InputMenu.IsOpen = false;
        void Refresh(string code, Button button)
        {
            var action = bindings.GetValueOrDefault(code);
            button.Tag = action == null ? null : "Mapped";
            string label = action == null ? T("Unmapped", code) : MappingLabel(code, action);
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
        }
        foreach (var (code, button) in inputButtons) Refresh(code, button);
        OtherButtons.Children.Clear();
        foreach (var code in bindings.Keys.Except(inputButtons.Keys).Order()) {
            var button = InputKey(OtherButtons, code, code, double.NaN, 34);
            button.MaxWidth = 320;
            button.Margin = new Thickness(0, 0, 6, 6);
            Refresh(code, button);
        }
        OtherInputs.Visibility = OtherButtons.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void InputClicked(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var code = (string)button.CommandParameter;
        if (!bindings.TryGetValue(code, out var action)) {
            SelectInput(code);
            return;
        }
        MenuMapping.Text = MappingLabel(code, action);
        InputMenu.PlacementTarget = button;
        InputMenu.IsOpen = true;
    }

    void SelectInput(string code)
    {
        KeyChoice.Text = code;
        if (bindings.TryGetValue(code, out var action)) ActionChoice.SelectedValue = action;
        ActionChoice.Focus();
        MappingEditor.BringIntoView();
    }

    void ChangeMapping(object sender, RoutedEventArgs e)
    {
        var code = (string)((Button)InputMenu.PlacementTarget).CommandParameter;
        InputMenu.IsOpen = false;
        SelectInput(code);
    }

    void DeleteMapping(object sender, RoutedEventArgs e)
    {
        var code = (string)((Button)InputMenu.PlacementTarget).CommandParameter;
        InputMenu.IsOpen = false;
        if (!bindings.Remove(code)) return;
        RenderBindings();
        Edited(sender, e);
    }

    void CancelMapping(object sender, RoutedEventArgs e)
    {
        var target = InputMenu.PlacementTarget;
        InputMenu.IsOpen = false;
        target.Focus();
    }

    void MenuKeyDown(object sender, KeyEventArgs e)
    {
        if (!InputMenu.IsOpen || e.Key != Key.Escape) return;
        CancelMapping(sender, e);
        e.Handled = true;
    }

    void InputMenuClosed(object sender, EventArgs e)
    {
        Selector.SetIsSelected(InputMenu.PlacementTarget, false);
        InputMenu.PlacementTarget = null;
    }
}
