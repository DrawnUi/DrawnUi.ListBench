namespace ListBench;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState activationState)
    {
        return new Window(new LightNavigation.LightNavigationPage(new MainPage()))
        {
            Title = "List Benchmarks"
        };
    }
}
