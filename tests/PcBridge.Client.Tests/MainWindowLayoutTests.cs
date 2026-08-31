using System.Xml.Linq;
using System.Windows.Media.Imaging;

namespace PcBridge.Client.Tests;

public sealed class MainWindowLayoutTests
{
    [Fact]
    public void Main_window_uses_responsive_content_and_keeps_connection_roles_in_a_collapsed_detail()
    {
        var source = File.ReadAllText(FindSourceFile());
        var document = XDocument.Parse(source);

        Assert.DoesNotContain(document.Descendants().Attributes("Width"), attribute =>
            attribute.Value is "390" or "930");
        Assert.DoesNotContain("USB 잠금", source, StringComparison.Ordinal);
        Assert.Contains("{loc:Loc RegisterThisPc}", source, StringComparison.Ordinal);
        var connectionDetails = document.Descendants().Single(element =>
            element.Name.LocalName == "Expander" &&
            element.Attribute("AutomationProperties.AutomationId")?.Value == "AdvancedConnectionManagement");
        Assert.Equal("False", connectionDetails.Attribute("IsExpanded")?.Value);
        Assert.Contains("ConnectPc", connectionDetails.Attribute("Header")?.Value, StringComparison.Ordinal);
        Assert.Contains("CreateMyConnectionSpace", connectionDetails.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_has_keyboard_reachable_Korean_and_English_language_choices()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var picker = document.Descendants().Single(element =>
            element.Attribute("AutomationProperties.AutomationId")?.Value == "LanguagePicker");
        var choices = picker.Descendants().Where(element => element.Name.LocalName == "RadioButton").ToArray();

        Assert.Equal(2, choices.Length);
        Assert.All(choices, choice => Assert.True(
            double.Parse(choice.Attribute("MinHeight")?.Value ?? "0") >= 40));
        Assert.Contains(choices, choice =>
            choice.Attribute("CommandParameter")?.Value == "ko-KR" &&
            choice.Attribute("Command")?.Value?.Contains("SelectLanguageCommand", StringComparison.Ordinal) == true);
        Assert.Contains(choices, choice =>
            choice.Attribute("CommandParameter")?.Value == "en-US" &&
            choice.Attribute("Command")?.Value?.Contains("SelectLanguageCommand", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Settings_exposes_a_keyboard_reachable_privacy_safe_diagnostic_export()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var export = document.Descendants().Single(element =>
            element.Name.LocalName == "Button" &&
            element.Attribute("AutomationProperties.AutomationId")?.Value == "ExportDiagnostics");

        Assert.Equal("ExportDiagnostics_Click", export.Attribute("Click")?.Value);
        Assert.True(double.Parse(export.Attribute("MinHeight")?.Value ?? "0") >= 40);
        Assert.Contains("ExportDiagnostics", export.Attribute("Content")?.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Main_window_uses_the_approved_fixed_size_and_shows_bundle_and_feedback_context()
    {
        var source = File.ReadAllText(FindSourceFile());
        var window = XDocument.Parse(source).Root ?? throw new InvalidDataException("Window root is missing.");

        Assert.Equal("1045", window.Attribute("Width")?.Value);
        Assert.Equal("849", window.Attribute("Height")?.Value);
        Assert.Equal("1045", window.Attribute("MinWidth")?.Value);
        Assert.Equal("849", window.Attribute("MinHeight")?.Value);
        Assert.Equal("1045", window.Attribute("MaxWidth")?.Value);
        Assert.Equal("849", window.Attribute("MaxHeight")?.Value);
        Assert.Equal("NoResize", window.Attribute("ResizeMode")?.Value);
        Assert.DoesNotContain("최대화 또는 복원", source, StringComparison.Ordinal);
        Assert.Contains("BundleSummaryText", source, StringComparison.Ordinal);
        Assert.Contains("{loc:Loc DeveloperFeedback}", source, StringComparison.Ordinal);
        Assert.Contains("ddoddoeom@gmail.com", source, StringComparison.Ordinal);
        Assert.Contains("VersionDisplayText", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Header_logo_uses_a_high_resolution_source_with_quality_downscaling()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var logoImages = document
            .Descendants()
            .Where(element =>
                element.Name.LocalName == "Image" &&
                element.Attribute("Source")?.Value.Contains("/Assets/PCBridge", StringComparison.Ordinal) == true)
            .ToArray();

        Assert.Equal(3, logoImages.Length);
        foreach (var logo in logoImages)
        {
            var renderedWidth = double.Parse(logo.Attribute("Width")?.Value ?? "0");
            var sourceName = Path.GetFileName(logo.Attribute("Source")?.Value)
                ?? throw new InvalidDataException("Header logo source is missing.");
            var sourcePath = Path.Combine(
                Path.GetDirectoryName(FindSourceFile())!,
                "Assets",
                sourceName);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(sourcePath, UriKind.Absolute);
            bitmap.EndInit();

            Assert.True(
                bitmap.PixelWidth >= renderedWidth * 4,
                $"Header logo source was only {bitmap.PixelWidth}px for a {renderedWidth}px render.");
            Assert.Equal(
                "HighQuality",
                logo.Attributes().SingleOrDefault(attribute =>
                    attribute.Name.LocalName.EndsWith(".BitmapScalingMode", StringComparison.Ordinal))?.Value);
        }
    }

    [Fact]
    public void Transfer_progress_bindings_are_explicitly_one_way()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var progressBindings = document
            .Descendants()
            .Where(element => element.Name.LocalName == "ProgressBar")
            .Select(element => element.Attribute("Value")?.Value)
            .Where(value => value?.Contains("Binding Percent", StringComparison.Ordinal) == true)
            .Cast<string>()
            .ToArray();

        Assert.NotEmpty(progressBindings);
        Assert.All(progressBindings, binding =>
            Assert.Contains("Mode=OneWay", binding, StringComparison.Ordinal));
    }

    [Fact]
    public void Portable_icons_use_a_windows_10_compatible_fallback_font_resource()
    {
        var window = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var theme = XDocument.Parse(File.ReadAllText(FindThemeSourceFile()));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var iconFont = theme
            .Descendants()
            .Single(element =>
                element.Name.LocalName == "FontFamily" &&
                element.Attribute(xaml + "Key")?.Value == "IconFontFamily")
            .Value;

        Assert.Contains("Segoe MDL2 Assets", iconFont, StringComparison.Ordinal);
        Assert.DoesNotContain(window.Descendants().Attributes("FontFamily"), attribute =>
            string.Equals(attribute.Value, "Segoe Fluent Icons", StringComparison.Ordinal));
        Assert.Contains(window.Descendants().Attributes("FontFamily"), attribute =>
            attribute.Value.Contains("IconFontFamily", StringComparison.Ordinal));
    }

    [Fact]
    public void Settings_contains_one_accessible_five_by_two_theme_swatch_picker()
    {
        var source = File.ReadAllText(FindSourceFile());
        var document = XDocument.Parse(source);
        var theme = XDocument.Parse(File.ReadAllText(FindThemeSourceFile()));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var picker = document.Descendants().Single(element =>
            element.Attribute("AutomationProperties.AutomationId")?.Value == "ThemeColorPicker");
        var swatchStyle = theme.Descendants().Single(element =>
            element.Name.LocalName == "Style" &&
            element.Attribute(xaml + "Key")?.Value == "ThemeSwatchRadioButton");

        Assert.Equal("{Binding ThemeOptions}", picker.Attribute("ItemsSource")?.Value);
        var radio = Assert.Single(picker.Descendants(), element => element.Name.LocalName == "RadioButton");
        Assert.Contains("DisplayName", radio.Attribute("Content")?.Value, StringComparison.Ordinal);
        Assert.Contains(picker.Descendants(), element =>
            element.Name.LocalName == "UniformGrid" &&
            element.Attribute("Columns")?.Value == "5" &&
            element.Attribute("Rows")?.Value == "2");
        Assert.Contains(swatchStyle.Descendants(), element =>
            element.Name.LocalName == "Ellipse" &&
            element.Attribute(xaml + "Name")?.Value == "Swatch" &&
            double.Parse(element.Attribute("Width")?.Value ?? "999") <= 24);
        Assert.Contains(swatchStyle.Elements(), element =>
            element.Name.LocalName == "Setter" &&
            element.Attribute("Property")?.Value == "MinHeight" &&
            double.Parse(element.Attribute("Value")?.Value ?? "999") <= 40);
        Assert.Contains("{loc:Loc ThemeColor}", source, StringComparison.Ordinal);
        Assert.Contains("SelectThemeCommand", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ColorDialog", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Quick_send_uses_multi_select_cards_and_explicit_bulk_actions()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var deviceList = document.Descendants().Single(element =>
            element.Attribute("AutomationProperties.AutomationId")?.Value == "QuickSendDeviceList");

        var checkBox = Assert.Single(deviceList.Descendants(), element => element.Name.LocalName == "CheckBox");
        Assert.Contains("IsSelected", checkBox.Attribute("IsChecked")?.Value, StringComparison.Ordinal);
        Assert.Contains("CanSelect", checkBox.Attribute("IsEnabled")?.Value, StringComparison.Ordinal);
        Assert.Null(checkBox.Attribute("GroupName"));
        Assert.DoesNotContain(deviceList.Descendants(), element => element.Name.LocalName == "RadioButton");
        Assert.DoesNotContain(deviceList.Descendants(), element => element.Name.LocalName == "ToggleButton");
        Assert.DoesNotContain(deviceList.Descendants().Attributes(), attribute =>
            attribute.Value.Contains("SelectedRelation.SpaceName", StringComparison.Ordinal));

        Assert.Contains(document.Descendants(), element =>
            element.Name.LocalName == "Button" &&
            element.Attribute("Content")?.Value == "{loc:Loc SelectAll}" &&
            element.Attribute("Command")?.Value?.Contains("SelectAllDestinationsCommand", StringComparison.Ordinal) == true);
        Assert.Contains(document.Descendants(), element =>
            element.Name.LocalName == "Button" &&
            element.Attribute("Content")?.Value == "{loc:Loc ClearAll}" &&
            element.Attribute("Command")?.Value?.Contains("ClearDestinationSelectionCommand", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Quick_send_columns_share_one_header_height_so_both_panel_strokes_align()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var leftHeading = document.Descendants().Single(element =>
            element.Name.LocalName == "TextBlock" && element.Attribute("Text")?.Value == "{loc:Loc SelectReceivingPcs}");
        var rightHeading = document.Descendants().Single(element =>
            element.Name.LocalName == "TextBlock" && element.Attribute("Text")?.Value == "{loc:Loc SendFilesOrFolders}");
        var leftColumn = FindAncestorGridWithRows(leftHeading);
        var rightColumn = FindAncestorGridWithRows(rightHeading);
        var leftHeaderRow = leftColumn.Elements().Single(element => element.Name.LocalName == "Grid.RowDefinitions")
            .Elements().First();
        var rightHeaderRow = rightColumn.Elements().Single(element => element.Name.LocalName == "Grid.RowDefinitions")
            .Elements().First();
        var sharedGroup = leftHeaderRow.Attribute("SharedSizeGroup")?.Value;

        Assert.False(string.IsNullOrWhiteSpace(sharedGroup));
        Assert.Equal(sharedGroup, rightHeaderRow.Attribute("SharedSizeGroup")?.Value);
        Assert.Contains(leftColumn.Ancestors(), element =>
            element.Name.LocalName == "Grid" &&
            element.Attribute("Grid.IsSharedSizeScope")?.Value == "True");
        Assert.Equal("Center", rightHeading.Parent?.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("Center", rightHeading.Attribute("VerticalAlignment")?.Value);
    }

    [Fact]
    public void Sidebar_selection_uses_a_real_four_sided_border_inside_the_tab_bounds()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var style = document.Descendants().Single(element =>
            element.Name.LocalName == "Style" &&
            element.Attribute(xaml + "Key")?.Value == "SidebarTabItemStyle");
        var tabOutline = style.Descendants().Single(element =>
            element.Name.LocalName == "Border" &&
            element.Attribute(xaml + "Name")?.Value == "TabOutline");
        var selectedTrigger = style.Descendants().Single(element =>
            element.Name.LocalName == "Trigger" &&
            element.Attribute("Property")?.Value == "IsSelected");
        var focusTrigger = style.Descendants().Single(element =>
            element.Name.LocalName == "Trigger" &&
            element.Attribute("Property")?.Value == "IsKeyboardFocused");

        Assert.Contains(style.Elements(), element =>
            element.Name.LocalName == "Setter" &&
            element.Attribute("Property")?.Value == "FocusVisualStyle" &&
            element.Attribute("Value")?.Value == "{x:Null}");
        Assert.Equal("2,7,2,7", tabOutline.Attribute("Margin")?.Value);
        Assert.Equal("Transparent", tabOutline.Attribute("Background")?.Value);
        Assert.Equal("Transparent", tabOutline.Attribute("BorderBrush")?.Value);
        Assert.Equal("2", tabOutline.Attribute("BorderThickness")?.Value);
        Assert.Equal("11,0", tabOutline.Attribute("Padding")?.Value);
        Assert.DoesNotContain(style.Descendants(), element =>
            element.Attribute(xaml + "Name")?.Value == "TabSurface");
        Assert.Contains(selectedTrigger.Elements(), element =>
            element.Attribute("TargetName")?.Value == "TabOutline" &&
            element.Attribute("Property")?.Value == "BorderBrush" &&
            element.Attribute("Value")?.Value?.Contains("AccentBrush", StringComparison.Ordinal) == true);
        Assert.Contains(selectedTrigger.Elements(), element =>
            element.Attribute("TargetName")?.Value == "TabOutline" &&
            element.Attribute("Property")?.Value == "Background" &&
            element.Attribute("Value")?.Value?.Contains("AccentSoftBrush", StringComparison.Ordinal) == true);
        Assert.Contains(focusTrigger.Elements(), element =>
            element.Attribute("TargetName")?.Value == "TabOutline" &&
            element.Attribute("Property")?.Value == "BorderBrush" &&
            element.Attribute("Value")?.Value?.Contains("AccentBrush", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Header_actions_and_window_controls_own_high_contrast_pointer_states()
    {
        var theme = XDocument.Parse(File.ReadAllText(FindThemeSourceFile()));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var headerButton = FindStyle(theme, xaml, "HeaderButton");
        var headerPressed = FindTrigger(headerButton, "IsPressed");
        AssertTriggerSetsBrush(headerPressed, "Background", "HeaderBrush");
        Assert.DoesNotContain(headerPressed.Descendants(), element =>
            element.Name.LocalName == "Setter" && element.Attribute("Property")?.Value == "Opacity");

        var windowControl = FindStyle(theme, xaml, "WindowControlButton");
        Assert.Contains(windowControl.Descendants(), element => element.Name.LocalName == "ControlTemplate");
        AssertTriggerSetsBrush(FindTrigger(windowControl, "IsMouseOver"), "Background", "HeaderControlHoverBrush");
        AssertTriggerSetsBrush(FindTrigger(windowControl, "IsPressed"), "Background", "HeaderControlPressedBrush");
        Assert.DoesNotContain(windowControl.Descendants(), element =>
            element.Name.LocalName == "Setter" && element.Attribute("Property")?.Value == "Opacity");
    }

    [Fact]
    public void Visible_window_copy_does_not_expose_direct_mode_wording()
    {
        var source = File.ReadAllText(FindSourceFile());

        Assert.DoesNotContain("직접", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_pairing_requests_use_the_outer_scroller_and_hide_empty_sections()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var pairingList = document.Descendants().Single(element =>
            element.Attribute("AutomationProperties.AutomationId")?.Value == "PairingRequestList");
        var template = pairingList.Elements().Single(element => element.Name.LocalName == "ListBox.Template");

        Assert.DoesNotContain(template.Descendants(), element => element.Name.LocalName == "ScrollViewer");
        Assert.Contains(template.Descendants(), element => element.Name.LocalName == "ItemsPresenter");

        var emptyAware = document.Descendants().Where(element =>
            element.Attribute(xaml + "Name")?.Value is "JoinedSpacesSection" or "PairingRequestsSection").ToArray();
        Assert.Equal(2, emptyAware.Length);
        Assert.All(emptyAware, section => Assert.Contains(section.Descendants(), element =>
            element.Name.LocalName == "DataTrigger" &&
            element.Attribute("Value")?.Value == "0" &&
            element.Attribute("Binding")?.Value?.Contains(".Count", StringComparison.Ordinal) == true));

        var source = File.ReadAllText(FindSourceFile());
        Assert.Contains("{loc:Loc VerifyPairingCode}", source, StringComparison.Ordinal);
        Assert.Contains("{loc:Loc ApproveAfterVerification}", source, StringComparison.Ordinal);
        Assert.Contains("{loc:Loc SecuritySummary}", source, StringComparison.Ordinal);
        Assert.DoesNotContain("PeerJS Cloud는", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Pairing_verification_summary_is_visible_to_hosts_and_guests()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));
        var summary = Assert.Single(document.Descendants(), element =>
            element.Attribute("Text")?.Value == "{Binding ActivePairingSummary}");

        Assert.DoesNotContain(summary.Ancestors(), ancestor =>
            ancestor.Elements().Where(element =>
                element.Name.LocalName.EndsWith(".Style", StringComparison.Ordinal)).Descendants().Any(element =>
                element.Name.LocalName == "DataTrigger" &&
                element.Attribute("Binding")?.Value == "{Binding HasOwnedSpace}"));
    }

    [Fact]
    public void Mutable_action_buttons_bind_to_explicit_immediate_availability_state()
    {
        var document = XDocument.Parse(File.ReadAllText(FindSourceFile()));

        AssertButtonAvailability(document, "{loc:Loc CreateMyConnectionSpace}", "CanCreateOwnedSpace");
        AssertButtonAvailability(document, "{loc:Loc CreateGuestInviteCode}", "CanCreatePairingRequest");
        AssertButtonAvailability(document, "{loc:Loc JoinConnectionSpace}", "CanJoinPairing");
        AssertButtonAvailability(document, "{loc:Loc ApproveAfterVerification}", "HasSelectedPairing");

        var incomingButtons = document.Descendants()
            .Where(element => element.Name.LocalName == "Button" &&
                element.Attribute("Command")?.Value?.Contains("TransferCommand", StringComparison.Ordinal) == true)
            .ToArray();
        Assert.Contains(incomingButtons, button =>
            button.Attribute("Content")?.Value == "{loc:Loc Reject}" &&
            button.Attribute("IsEnabled")?.Value?.Contains("CanReject", StringComparison.Ordinal) == true);
        Assert.Contains(incomingButtons, button =>
            button.Attribute("Content")?.Value?.Contains("AcceptText", StringComparison.Ordinal) == true &&
            button.Attribute("IsEnabled")?.Value?.Contains("CanAccept", StringComparison.Ordinal) == true);
    }

    private static void AssertButtonAvailability(XDocument document, string content, string propertyName)
    {
        var button = document.Descendants().Single(element =>
            element.Name.LocalName == "Button" && element.Attribute("Content")?.Value == content);
        Assert.Contains(propertyName, button.Attribute("IsEnabled")?.Value ?? string.Empty, StringComparison.Ordinal);
    }

    private static XElement FindStyle(XDocument document, XNamespace xaml, string key) =>
        document.Descendants().Single(element =>
            element.Name.LocalName == "Style" && element.Attribute(xaml + "Key")?.Value == key);

    private static XElement FindAncestorGridWithRows(XElement element) =>
        element.Ancestors().First(ancestor =>
            ancestor.Name.LocalName == "Grid" &&
            ancestor.Elements().Any(child => child.Name.LocalName == "Grid.RowDefinitions"));

    private static XElement FindTrigger(XElement style, string property) =>
        style.Descendants().Single(element =>
            element.Name.LocalName == "Trigger" && element.Attribute("Property")?.Value == property);

    private static void AssertTriggerSetsBrush(XElement trigger, string property, string resourceKey)
    {
        Assert.Contains(trigger.Descendants(), element =>
            element.Name.LocalName == "Setter" &&
            element.Attribute("Property")?.Value == property &&
            element.Attribute("Value")?.Value?.Contains(resourceKey, StringComparison.Ordinal) == true);
    }

    private static string FindSourceFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "PcBridge.Client", "MainWindow.xaml");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("MainWindow.xaml 원본을 찾을 수 없습니다.");
    }

    private static string FindThemeSourceFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "PcBridge.Client", "Styles", "Theme.xaml");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("Theme.xaml 원본을 찾을 수 없습니다.");
    }
}
