using Microsoft.UI.Dispatching;

namespace Testra.App.WinUI.Services;

public interface IUiDispatcher
{
    Task RunAsync(Action action);
}

public sealed class UiDispatcher : IUiDispatcher
{
    private DispatcherQueue? _queue;

    public void Attach(DispatcherQueue queue) => _queue = queue;

    public Task RunAsync(Action action)
    {
        if (_queue is null || _queue.HasThreadAccess)
        {
            action();
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource();
        _queue.TryEnqueue(() =>
        {
            try
            {
                action();
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }
}
