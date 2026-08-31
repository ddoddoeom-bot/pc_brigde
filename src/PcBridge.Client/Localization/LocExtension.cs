using System.Windows.Markup;
using WpfBinding = System.Windows.Data.Binding;
using WpfBindingMode = System.Windows.Data.BindingMode;

namespace PcBridge.Client.Localization;

[MarkupExtensionReturnType(typeof(object))]
public sealed class LocExtension(string key) : MarkupExtension
{
    public string Key { get; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new WpfBinding($"[{Key}]")
        {
            Source = LocalizationService.Current,
            Mode = WpfBindingMode.OneWay
        }.ProvideValue(serviceProvider);
}
