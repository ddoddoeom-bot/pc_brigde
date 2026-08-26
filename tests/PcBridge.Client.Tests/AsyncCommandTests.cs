using System.Windows.Input;
using System.Windows.Threading;
using PcBridge.Client.ViewModels;

namespace PcBridge.Client.Tests;

public sealed class AsyncCommandTests
{
    [Fact]
    public void Wpf_requery_notifies_async_command_subscribers_without_a_focus_change()
    {
        var completed = new ManualResetEventSlim();
        Exception? threadFailure = null;
        var notified = false;
        var thread = new Thread(() =>
        {
            try
            {
                var command = new AsyncCommand(_ => Task.CompletedTask, _ => { });
                command.CanExecuteChanged += (_, _) => notified = true;

                CommandManager.InvalidateRequerySuggested();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle,
                    new Action(() => Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Send)));
                Dispatcher.Run();
            }
            catch (Exception exception)
            {
                threadFailure = exception;
            }
            finally
            {
                completed.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(completed.Wait(TimeSpan.FromSeconds(5)), "WPF 명령 재평가가 제한 시간 안에 끝나지 않았습니다.");
        Assert.Null(threadFailure);
        Assert.True(notified);
    }
}
