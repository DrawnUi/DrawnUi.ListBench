using DrawnUi.Extensions;
using LightNavigation;

namespace ListBench.Pages;

/// <summary>
/// A page of the bench. LightNavigation tells it when it leaves the navigation stack for good (<see cref="OnRemoved"/>),
/// not when another page only covers it: then it is disposed with everything it shows, its canvas included (GPU
/// context, cached rows, surfaces). MAUI never disposes a page or its canvas by itself.
/// </summary>
public class BenchPage : ContentPage, INavigationAware, IDisposable
{
    public bool IsDisposed { get; private set; }

    public void OnRemoved() => Dispose();

    public void Dispose()
    {
        if (IsDisposed)
            return;
        IsDisposed = true;
        OnDisposing();
        MainThread.BeginInvokeOnMainThread(() =>
        {
            BindingContext = null;
            Handler?.DisconnectHandler();
            Content?.DisposeControlAndChildren();
            Content = null;
        });
    }

    /// <summary>Releases what the page itself holds beyond its content (view model, subscriptions).</summary>
    protected virtual void OnDisposing()
    {
    }

    public void OnTopmost()
    {
    }

    public void OnCovered()
    {
    }

    public void OnPopping()
    {
    }

    public void OnPushing()
    {
    }
}
