using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;

namespace PiSense;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Current { get; } = new();
    static readonly ResourceManager Resources = new("PiSense.Localization.Strings", typeof(LocalizationService).Assembly);
    CultureInfo culture = CultureInfo.GetCultureInfo("en");

    private LocalizationService() { }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Code => culture.Name;
    public string this[string key] => Resources.GetString(key, culture) ?? key;

    internal void Select(string? code)
    {
        culture = CultureInfo.GetCultureInfo(code is "ko" or "ja" or "zh-CN" ? code : "en");
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
    }

    internal Binding Bind(string key) => new($"[{key}]") { Source = this, Mode = BindingMode.OneWay };

    internal static string T(string key, params object?[] args) =>
        args.Length == 0 ? Current[key] : string.Format(Current.culture, Current[key], args);
}

public sealed class TranslateExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider provider) =>
        LocalizationService.Current.Bind(key).ProvideValue(provider);
}
