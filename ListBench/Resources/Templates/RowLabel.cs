namespace ListBench.Resources.Templates;

/// <summary>
/// The labels of the CollectionView rows. On Android they draw without the font padding a TextView adds by default
/// (MauiProgram), so a row is as tall as the drawn rows of DrawnUI and the Flutter twin: 72 points plus an 8-point gap.
/// </summary>
public class RowLabel : Label
{
}
