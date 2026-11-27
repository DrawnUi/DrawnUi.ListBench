// From the HorusStudio Material Design Controls sample benchmark (Seba Cabrera), github.com/HorusSoftwareUY/Maui.MaterialDesignControls
namespace ListBench.Models;

public class BenchmarkItem
{
    public int Index { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public int Score { get; set; }
    public string ScoreText { get; set; } = string.Empty;
    public string FormattedDate { get; set; } = string.Empty;
    public string TagsDisplay { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public Color ScoreColor { get; set; } = Colors.Gray;
    public Color StatusColor { get; set; } = Colors.Gray;
    public string StatusLabel { get; set; } = string.Empty;

    // Rich row template
    public string Initials { get; set; } = string.Empty;
    public Color AvatarColor { get; set; } = Colors.Gray;
    public string Tag1 { get; set; } = string.Empty;
    public string Tag2 { get; set; } = string.Empty;

    // Uneven rows: a bio of 1 to 4 lines, picked by index so every runtime sees the same text
    private static readonly string[] BioPool =
    {
        "Ships features.",
        "Owns the release pipeline and keeps the build green across every platform we support.",
        "Leads the mobile guild. Mentors new hires, reviews most pull requests and writes the internal style guide for the apps.",
        "Data person. Builds dashboards, cleans pipelines, answers the questions nobody else can, and still finds time to run the monthly knowledge-sharing session for the whole department.",
        "Remote since 2019.",
        "Designs the onboarding flow and tests every screen with real users before it ships.",
    };
    public string Bio => BioPool[Index % BioPool.Length];
}
