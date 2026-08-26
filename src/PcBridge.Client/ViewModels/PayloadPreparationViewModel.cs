using PcBridge.Client.Services;

namespace PcBridge.Client.ViewModels;

public sealed class PayloadPreparationViewModel : ObservableObject
{
    private bool _isVisible;
    private bool _isIndeterminate = true;
    private string _title = "보낼 항목 확인 중";
    private string _currentItem = string.Empty;
    private int _percent;
    private string _bytesText = "용량 계산 중";
    private string _fileCountText = "파일 확인 중";
    private string _recipientText = string.Empty;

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
        Title = "보낼 항목 확인 중";
        CurrentItem = "파일 목록과 용량을 계산하고 있습니다.";
        Percent = 0;
        BytesText = "용량 계산 중";
        FileCountText = "파일 확인 중";
        RecipientText = $"받는 PC {recipientIndex:N0}/{recipientCount:N0}";
        IsIndeterminate = true;
        IsVisible = true;
    }

    public void Update(PayloadPreparationProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        Title = progress.Stage switch
        {
            PayloadPreparationStage.Scanning => "보낼 항목 확인 중",
            PayloadPreparationStage.Compressing => "ZIP 압축 중",
            PayloadPreparationStage.Verifying => "무결성 확인 중",
            PayloadPreparationStage.Completed => "전송 요청 준비 완료",
            _ => Title
        };
        CurrentItem = string.IsNullOrWhiteSpace(progress.CurrentItem)
            ? "파일을 준비하고 있습니다."
            : progress.CurrentItem;
        Percent = progress.Percent;
        BytesText = progress.TotalBytes > 0
            ? $"{PayloadPreparer.FormatBytes(progress.ProcessedBytes)} / {PayloadPreparer.FormatBytes(progress.TotalBytes)}"
            : "용량 계산 중";
        FileCountText = progress.TotalFileCount > 0
            ? $"{progress.CompletedFileCount:N0}/{progress.TotalFileCount:N0}개 완료"
            : "파일 확인 중";
        IsIndeterminate = progress.Stage == PayloadPreparationStage.Scanning;
    }

    public void Finish() => IsVisible = false;
}
