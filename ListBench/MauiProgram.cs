using LightNavigation;
using Microsoft.Extensions.Logging;

namespace ListBench;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseLightNavigation() // pages hear when they leave the stack for good (OnRemoved) and dispose
            .UseDrawnUi(new DrawnUiStartupSettings
            {
                // Listen to hardware keys on desktop (Windows / Mac Catalyst).
                UseDesktopKeyboard = true,

                // Desktop runs in a phone-sized window so the layout matches mobile.
                // Drop this to get a normal resizable desktop window.
                DesktopWindow = new()
                {
                    Width = 375,
                    Height = 750,
                    //IsFixedSize = true
                }
            })
            .ConfigureFonts(fonts =>
            {
                // Same aliases the DrawnUI Fiddle registers, so exported snippets
                // find the fonts they were written against.
                fonts.AddFont("OpenSans-Regular.ttf", "FontText");
                fonts.AddFont("OpenSans-Semibold.ttf", "FontTextTitle");
            });

#if ANDROID
        // CollectionView row labels without the TextView font padding: rows as tall as the drawn ones (RowLabel)
        Microsoft.Maui.Handlers.LabelHandler.Mapper.AppendToMapping("RowLabelFontPadding", (handler, view) =>
        {
            if (view is ListBench.Resources.Templates.RowLabel)
                handler.PlatformView.SetIncludeFontPadding(false);
        });
#endif

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
