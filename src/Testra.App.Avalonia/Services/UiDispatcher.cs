using Avalonia.Threading;

namespace Testra.App.Avalonia.Services;

public interface IUiDispatcher
{
    Task RunAsync(Action action);
}

public sealed class UiDispatcher : IUiDispatcher
{
    public Task RunAsync(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return Dispatcher.UIThread.InvokeAsync(action).GetTask();
    }
}
