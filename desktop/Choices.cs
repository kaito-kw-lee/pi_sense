using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using static PiSense.LocalizationService;

namespace PiSense;

public partial class MainWindow
{
    string[] inputCodes = [];
    record InputOption(string Code, string Group, string Mark);

    void SetupChoices()
    {
        ComboBox[] choices = [LanguageChoice, Keyboard, Pointer, PresetChoice, ActionChoice, Stick, Curve];
        foreach (var box in choices)
        {
            box.Loaded += (_, _) => {
                if (box.Template.FindName("PART_Popup", box) is Popup popup)
                    FitPopup(popup, box);
            };
            box.DropDownOpened += (_, _) => {
                if (box.Template.FindName("PART_Popup", box) is Popup { Child: Border panel } popup)
                {
                    panel.MaxWidth = Math.Min(ActualWidth - 24, Math.Max(320, box.ActualWidth));
                    FitPopup(popup, box);
                }
            };
            box.PreviewMouseWheel += (_, e) => {
                if (box.IsDropDownOpen) return;
                e.Handled = true;
                if (box != LanguageChoice)
                    Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta);
            };
            box.PreviewKeyDown += (_, e) => {
                if (e.Key == Key.Tab) box.IsDropDownOpen = false;
            };
        }
        SourceField.Loaded += (_, _) => FitPopup(SearchPopup, SourceField);
        void Dismiss()
        {
            SearchToggle.IsChecked = false;
            foreach (var box in choices) box.IsDropDownOpen = false;
        }
        LocationChanged += (_, _) => Dismiss();
        SizeChanged += (_, _) => Dismiss();
        Deactivated += (_, _) => Dismiss();
        Scroll.ScrollChanged += (_, e) => {
            if (e.OriginalSource == Scroll && e.VerticalChange != 0) Dismiss();
        };
    }

    void FitPopup(Popup popup, FrameworkElement field)
    {
        if (popup.Placement == PlacementMode.Custom) return;
        popup.CustomPopupPlacementCallback = (size, target, _) => {
            var root = (FrameworkElement)Content;
            // Popup callback bounds are in screen pixels, layout uses WPF units.
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(field);
            var point = field.TranslatePoint(new Point(), root);
            var right = (root.ActualWidth - point.X) * dpi.DpiScaleX;
            var below = (root.ActualHeight - point.Y - field.ActualHeight) * dpi.DpiScaleY;
            double x = Math.Max(-point.X * dpi.DpiScaleX, Math.Min(-5 * dpi.DpiScaleX, right - size.Width));
            double y = size.Height <= below || below >= point.Y * dpi.DpiScaleY ? target.Height : -size.Height;
            return [new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal)];
        };
        popup.Placement = PlacementMode.Custom;
    }

    void SegmentChanged(object sender, SelectionChangedEventArgs e)
    {
        // Ctrl+click on a ListBox must never clear a required setting.
        var list = (ListBox)sender;
        if (list.SelectedIndex < 0 && e.RemovedItems.Count > 0)
        {
            list.SelectedItem = e.RemovedItems[0];
            return;
        }
        if (e.RemovedItems.Count > 0 && list.SelectedIndex >= 0) Edited(sender, e);
    }

    void SourceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Down or Key.F4) && e.SystemKey != Key.Down) return;
        SearchToggle.IsChecked = true;
        e.Handled = true;
    }

    void OpenSearch(object sender, EventArgs e)
    {
        FitPopup(SearchPopup, SourceField);
        if (Query.Text.Length == 0) RefreshSearch();
        else Query.Clear();
        Query.Focus();
    }

    void CloseSearch(object sender, EventArgs e) => SearchToggle.IsChecked = false;

    void FilterCodes(object sender, TextChangedEventArgs e) => RefreshSearch();

    void RefreshSearch()
    {
        string term = Query.Text.Trim();
        string selected = KeyChoice.Text.Trim();
        string keyboard = T("Keyboard"), mouse = T("Mouse"), other = T("Other");
        var results = inputCodes.Where(code => code.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Select(code => new InputOption(code,
                code.StartsWith("KEY_") ? keyboard :
                code.StartsWith("BTN_") || code.StartsWith("WHEEL_") ? mouse : other,
                code.Equals(selected, StringComparison.OrdinalIgnoreCase) ? "✓" : ""))
            .OrderBy(item => item.Group == keyboard ? 0 : item.Group == mouse ? 1 : 2).ToArray();
        var view = new ListCollectionView(results);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(InputOption.Group)));
        Matches.ItemsSource = view;
        Matches.SelectedItem = results.FirstOrDefault(item => item.Mark != "") ?? results.FirstOrDefault();
        if (SearchPopup.IsOpen && Matches.SelectedItem != null) Matches.ScrollIntoView(Matches.SelectedItem);
        EmptySearch.Visibility = results.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ChooseCode(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Matches, source) is ListBoxItem { Content: InputOption item })
        {
            e.Handled = true;
            AcceptCode(item);
        }
    }

    void AcceptCode(InputOption choice)
    {
        SearchToggle.IsChecked = false;
        SelectInput(choice.Code);
    }

    void SearchKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up:
            case Key.Down:
                if (Matches.Items.Count > 0)
                {
                    Matches.SelectedIndex = Math.Clamp(Matches.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Matches.Items.Count - 1);
                    Matches.ScrollIntoView(Matches.SelectedItem);
                }
                break;
            case Key.Enter:
                if (Matches.SelectedItem is InputOption choice) AcceptCode(choice);
                break;
            case Key.Tab:
            case Key.Escape:
                SearchToggle.IsChecked = false;
                KeyChoice.Focus();
                if (e.Key == Key.Tab)
                    KeyChoice.MoveFocus(new TraversalRequest((System.Windows.Input.Keyboard.Modifiers & ModifierKeys.Shift) != 0 ?
                        FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
                break;
            default: return;
        }
        e.Handled = true;
    }

    void SourceChanged(object sender, TextChangedEventArgs e) => HighlightSource();

    void HighlightSource()
    {
        string code = KeyChoice.Text.Trim().ToUpperInvariant();
        foreach (var (id, button) in inputButtons) Selector.SetIsSelected(button, id == code);
        foreach (Button button in OtherButtons.Children) Selector.SetIsSelected(button, Equals(button.CommandParameter, code));
    }

    void TargetChanged(object sender, SelectionChangedEventArgs e) => HighlightTarget();

    void HighlightTarget()
    {
        foreach (var button in Pad.Children.OfType<Button>())
            Selector.SetIsSelected(button, Equals(button.Tag, ActionChoice.SelectedValue));
    }
}
