using ListBench.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");

await Super.UseDrawnUi(builder)
    .WithBaseUrl(builder.HostEnvironment.BaseAddress)
    .WithOptions(o => o.UseDesktopKeyboard = true)
    // Roboto, the faces Flutter draws with on Android, served with the page (a browser has no system fonts): the regular
    // face is every label's default, labels name "RobotoMedium" or "RobotoBold", as the Rust twin.
    .ConfigureStyles(styles => styles.AddStyle(new Style
    {
        ApplyToDerivedTypes = true,
        TargetType = typeof(SkiaLabel),
        Setters = { new Setter { Property = SkiaLabel.FontFamilyProperty, Value = "Roboto" } },
    }))
    .ConfigureFonts(fonts =>
    {
        fonts.AddFont("roboto-regular.ttf", "Roboto");
        fonts.AddFont("roboto-medium.ttf", "RobotoMedium");
        fonts.AddFont("roboto-bold.ttf", "RobotoBold");
    })
    .BuildAndRunAsync();
