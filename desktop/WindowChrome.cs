using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Media;

namespace PiSense;

// Windows 11 reports non-client mouse input for the Snap Layouts target.
// Keep that input and ordinary WPF keyboard/pointer input on the same visuals.
public sealed class CaptionButton : Button
{
    bool nativeHover, nativePressed;
    DispatcherTimer? tipDelay;
    ToolTip? nativeTip;

    internal void SetCaptionState(bool hover, bool pressed = false)
    {
        if (nativeHover == hover && nativePressed == pressed) return;
        nativeHover = hover;
        nativePressed = pressed;
        UpdateCaptionState();

        // Non-client hover bypasses WPF's tooltip service. Keep the hint
        // beside the caption buttons so it cannot cover the Snap flyout.
        tipDelay?.Stop();
        if (nativeTip != null) nativeTip.IsOpen = false;
        if (hover && !pressed)
        {
            tipDelay ??= new DispatcherTimer(TimeSpan.FromMilliseconds(ToolTipService.GetInitialShowDelay(this)),
                DispatcherPriority.Background, ShowNativeTip, Dispatcher);
            tipDelay.Start();
        }
    }

    void ShowNativeTip(object? sender, EventArgs e)
    {
        tipDelay!.Stop();
        if (!IsVisible || !nativeHover || nativePressed) return;
        nativeTip ??= new ToolTip { PlacementTarget = Parent as UIElement, Placement = PlacementMode.Left };
        nativeTip.Content = ToolTip;
        nativeTip.IsOpen = true;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        UpdateCaptionState();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsMouseOverProperty || e.Property == IsPressedProperty)
            UpdateCaptionState();
    }

    void UpdateCaptionState()
    {
        var state = nativePressed || IsPressed ? "Down" : nativeHover || IsMouseOver ? "Hover" : "Idle";
        VisualStateManager.GoToState(this, state, SystemParameters.ClientAreaAnimation);
    }
}

public partial class MainWindow
{
    void MinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    void MaximizeClick(object sender, RoutedEventArgs e) => ToggleMaximize();
    void CloseClick(object sender, RoutedEventArgs e) => Close();

    void ToggleMaximize()
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Install after WindowChrome. Only this HWND needs the additional hit test.
        var source = (HwndSource)PresentationSource.FromVisual(this);
        source.AddHook(CaptionMessage);
        StateChanged += (_, _) => MaximizeButton.SetCaptionState(false);
        Closed += (_, _) => {
            MaximizeButton.SetCaptionState(false);
            source.RemoveHook(CaptionMessage);
        };
    }

    const int WmNcCalcSize = 0x83, WmNcHitTest = 0x84, HtMaxButton = 9;
    const int WmNcMouseMove = 0xA0, WmNcMouseLeave = 0x2A2, WmNcLeftDown = 0xA1, WmNcLeftDoubleClick = 0xA3;
    const int WmMouseMove = 0x200, WmLeftUp = 0x202, WmCaptureChanged = 0x215, WmCancelMode = 0x1F;
    bool trackingMaximize, pressingMaximize;

    static Point MessagePoint(nint value) => new((short)value, (short)(value >> 16));

    nint CaptionMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // The normal maximized resize frame extends beyond the work area.
        // Limit only the visible client rectangle, leaving window placement to Windows.
        if (msg == WmNcCalcSize && IsZoomed(hwnd))
        {
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var rect = Marshal.PtrToStructure<NativeRect>(lParam);
            if (GetMonitorInfo(MonitorFromRect(ref rect, 2), ref monitor))
            {
                rect.Left = Math.Max(rect.Left, monitor.Work.Left);
                rect.Top = Math.Max(rect.Top, monitor.Work.Top);
                rect.Right = Math.Min(rect.Right, monitor.Work.Right);
                rect.Bottom = Math.Min(rect.Bottom, monitor.Work.Bottom);
                if (rect.Right > rect.Left && rect.Bottom > rect.Top)
                {
                    Marshal.StructureToPtr(rect, lParam, false);
                    handled = true;
                    return 0;
                }
            }
        }

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return 0;
        switch (msg)
        {
            case WmNcHitTest when MaximizeButton.IsVisible && MaximizeButton.IsEnabled:
                var point = MaximizeButton.PointFromScreen(MessagePoint(lParam));
                if (new Rect(MaximizeButton.RenderSize).Contains(point))
                {
                    handled = true;
                    return HtMaxButton;
                }
                break;
            case WmNcMouseMove when !pressingMaximize:
                bool over = wParam == HtMaxButton;
                if (over && !trackingMaximize)
                {
                    const int leaveNonClient = 0x12;
                    var track = new MouseTracking { Size = Marshal.SizeOf<MouseTracking>(), Flags = leaveNonClient, Handle = hwnd };
                    trackingMaximize = TrackMouseEvent(ref track);
                }
                MaximizeButton.SetCaptionState(over);
                // Keep default processing for Windows 11's Snap flyout.
                break;
            case WmNcMouseLeave:
                trackingMaximize = false;
                if (!pressingMaximize) MaximizeButton.SetCaptionState(false);
                break;
            case WmNcLeftDown or WmNcLeftDoubleClick when wParam == HtMaxButton:
                SetCapture(hwnd);
                pressingMaximize = GetCapture() == hwnd;
                MaximizeButton.SetCaptionState(true, pressingMaximize);
                handled = true;
                break;
            case WmMouseMove or WmLeftUp when pressingMaximize:
                // Captured mouse coordinates are client pixels, unlike WM_NCHITTEST.
                var dpi = VisualTreeHelper.GetDpi(this);
                var pixel = MessagePoint(lParam);
                var local = TranslatePoint(new Point(pixel.X / dpi.DpiScaleX, pixel.Y / dpi.DpiScaleY), MaximizeButton);
                bool inside = new Rect(MaximizeButton.RenderSize).Contains(local);
                handled = true;
                if (msg == WmLeftUp)
                {
                    EndMaximizePress();
                    if (inside) ToggleMaximize();
                }
                else MaximizeButton.SetCaptionState(inside, inside);
                break;
            case WmCancelMode or WmCaptureChanged when pressingMaximize:
                EndMaximizePress();
                break;
        }
        return 0;

        void EndMaximizePress()
        {
            pressingMaximize = false;
            MaximizeButton.SetCaptionState(false);
            if (GetCapture() == hwnd) ReleaseCapture();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseTracking { public int Size, Flags; public nint Handle; public int Time; }

    [DllImport("user32.dll")] static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] static extern nint MonitorFromRect(ref NativeRect rect, int flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref MouseTracking tracking);
    [DllImport("user32.dll")] static extern nint SetCapture(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetCapture();
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
}
