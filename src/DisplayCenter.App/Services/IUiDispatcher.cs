using System.Windows.Threading;

namespace DisplayCenter.App.Services;

/// <summary>Hands work to the UI thread without waiting for it.</summary>
internal interface IUiDispatcher
{
    void Post(Action action);
}

internal sealed class WpfDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public void Post(Action action) => dispatcher.BeginInvoke(action);
}
