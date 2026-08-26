using PcBridge.Client.Services;
using PcBridge.Client.ViewModels;

namespace PcBridge.Client.Tests;

public sealed class PayloadPreparationViewModelTests
{
    [Fact]
    public void Compression_progress_exposes_stage_file_bytes_percent_and_file_count()
    {
        var viewModel = new PayloadPreparationViewModel();
        viewModel.Begin(recipientIndex: 1, recipientCount: 2);

        viewModel.Update(new PayloadPreparationProgress(
            PayloadPreparationStage.Compressing,
            "강의자료/1주차/영상.mp4",
            25 * 1024 * 1024,
            100 * 1024 * 1024,
            1,
            4));

        Assert.True(viewModel.IsVisible);
        Assert.False(viewModel.IsIndeterminate);
        Assert.Equal("ZIP 압축 중", viewModel.Title);
        Assert.Equal("강의자료/1주차/영상.mp4", viewModel.CurrentItem);
        Assert.Equal(25, viewModel.Percent);
        Assert.Equal("25 MB / 100 MB", viewModel.BytesText);
        Assert.Equal("1/4개 완료", viewModel.FileCountText);
        Assert.Equal("받는 PC 1/2", viewModel.RecipientText);
    }

    [Fact]
    public void Scanning_is_indeterminate_and_finish_hides_the_preparation_panel()
    {
        var viewModel = new PayloadPreparationViewModel();
        viewModel.Begin(recipientIndex: 1, recipientCount: 1);

        viewModel.Update(new PayloadPreparationProgress(
            PayloadPreparationStage.Scanning,
            "강의자료",
            0,
            0,
            0,
            0));

        Assert.True(viewModel.IsIndeterminate);
        Assert.Equal("보낼 항목 확인 중", viewModel.Title);

        viewModel.Finish();

        Assert.False(viewModel.IsVisible);
    }
}
