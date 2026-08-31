using PcBridge.Client.Localization;
using PcBridge.Client.Services;

namespace PcBridge.Client.ViewModels;

public sealed class PayloadPreparationViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private bool _isVisible;
    private bool _isIndeterminate = true;
    private string _title;
    private string _currentItem = string.Empty;
    private int _percent;
    private string _bytesText;
    private string _fileCountText;
    private string _recipientText = string.Empty;

    public PayloadPreparationViewModel(ILocalizationService? localization = null)
    {
        _localization = localization ?? LocalizationService.Current;
        _title = _localization["InspectingItems"];
        _bytesText = _localization["CalculatingSize"];
        _fileCountText = _localization["InspectingFiles"];
    }

    public bool IsVisible { get => _isVisible; private set => SetProperty(ref _isVisible, value); }
    public bool IsIndeterminate { get => _isIndeterminate; private set => SetProperty(ref _isIndeterminate, value); }
    public string Title { get => _title; private set => SetProperty(ref _title, value); }
    public string CurrentItem { get => _currentItem; private set => SetProperty(ref _currentItem, value); }
    public int Percent { get => _percent; private set => SetProperty(ref _percent, value); }
    public string BytesText { get => _bytesText; private set => SetProperty(ref _bytesText, value); }
    public string FileCountText { get => _fileCountText; private set => SetProperty(ref _fileCountText, value); }
    public string RecipientText { get => _recipientText; private set => SetProperty(ref _recipientText, value); }

    public void Begin(int recipientIndex, int recipientCount)
    {
        Title = _localization["InspectingItems"];
        CurrentItem = _localization["CalculatingFilesAndSize"];
        Percent = 0;
        BytesText = _localization["CalculatingSize"];
        FileCountText = _localization["InspectingFiles"];
        RecipientText = _localization.Format("RecipientProgressFormat", recipientIndex, recipientCount);
        IsIndeterminate = true;
        IsVisible = true;
    }

    public void Update(PayloadPreparationProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        Title = progress.Stage switch
        {
            PayloadPreparationStage.Scanning => _localization["InspectingItems"],
            PayloadPreparationStage.Compressing => _localization["CompressingZip"],
            PayloadPreparationStage.Verifying => _localization["VerifyingIntegrity"],
            PayloadPreparationStage.Completed => _localization["TransferRequestReady"],
            _ => Title
        };
        CurrentItem = string.IsNullOrWhiteSpace(progress.CurrentItem)
            ? _localization["PreparingFiles"]
            : progress.CurrentItem;
        Percent = progress.Percent;
        BytesText = progress.TotalBytes > 0
            ? $"{PayloadPreparer.FormatBytes(progress.ProcessedBytes)} / {PayloadPreparer.FormatBytes(progress.TotalBytes)}"
            : _localization["CalculatingSize"];
        FileCountText = progress.TotalFileCount > 0
            ? _localization.Format("CompletedFilesFormat", progress.CompletedFileCount, progress.TotalFileCount)
            : _localization["InspectingFiles"];
        IsIndeterminate = progress.Stage == PayloadPreparationStage.Scanning;
    }

    public void Finish() => IsVisible = false;

    public void RefreshLocalization()
    {
        if (!IsVisible)
        {
            Title = _localization["InspectingItems"];
            BytesText = _localization["CalculatingSize"];
            FileCountText = _localization["InspectingFiles"];
        }
    }
}
