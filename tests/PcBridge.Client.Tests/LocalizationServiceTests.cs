using PcBridge.Client.Localization;
using System.Collections;
using System.Globalization;
using System.Resources;

namespace PcBridge.Client.Tests;

public sealed class LocalizationServiceTests
{
    [Fact]
    public void Korean_and_English_resources_have_the_same_keys_and_format_placeholders()
    {
        var manager = new ResourceManager(
            "PcBridge.Client.Resources.Strings",
            typeof(LocalizationService).Assembly);
        var korean = Read(manager, CultureInfo.GetCultureInfo("ko-KR"));
        var english = Read(manager, CultureInfo.GetCultureInfo("en-US"));

        Assert.NotEmpty(korean);
        Assert.Equal(korean.Keys.Order(), english.Keys.Order());
        foreach (var key in korean.Keys)
        {
            Assert.Equal(
                Placeholders(korean[key]),
                Placeholders(english[key]));
        }
    }

    [Fact]
    public void Changing_language_updates_lookup_and_notifies_all_bound_indexers()
    {
        var service = new LocalizationService("ko-KR");
        var changes = new List<string?>();
        service.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        Assert.Equal("연결된 PC", service["ConnectedPcs"]);

        service.SetCulture("en-US");

        Assert.Equal("Connected PCs", service["ConnectedPcs"]);
        Assert.Equal("en-US", service.CultureName);
        Assert.Contains("Item[]", changes);
        Assert.Contains(nameof(LocalizationService.CultureName), changes);
    }

    [Theory]
    [InlineData("ko-KR", "ko-KR")]
    [InlineData("en-US", "en-US")]
    [InlineData("de-DE", "en-US")]
    [InlineData(null, "en-US")]
    public void Unsupported_language_is_normalized_without_throwing(string? requested, string expected)
    {
        Assert.Equal(expected, LocalizationService.NormalizeCultureName(requested));
    }

    private static Dictionary<string, string> Read(ResourceManager manager, CultureInfo culture)
    {
        var resourceSet = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"Missing resources for {culture.Name}");
        return resourceSet.Cast<DictionaryEntry>().ToDictionary(
            item => (string)item.Key,
            item => (string)item.Value!);
    }

    private static string[] Placeholders(string value) =>
        System.Text.RegularExpressions.Regex.Matches(value, "\\{[0-9]+(?:[^}]*)?\\}")
            .Select(match => match.Value)
            .Order()
            .ToArray();
}
