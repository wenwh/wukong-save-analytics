using System.IO;
using System.Windows;

namespace Wukong.Desktop;

internal record ReleaseNote(string Title, List<string> Changes);

public partial class ReleaseNotesWindow : Window
{
    public ReleaseNotesWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        CurrentVersion.Text = $"当前版本 v{AppVersion.Current}";
        Versions.ItemsSource = ReadNotes();
    }

    private static List<ReleaseNote> ReadNotes()
    {
        using var stream = typeof(ReleaseNotesWindow).Assembly.GetManifestResourceStream("Wukong.Desktop.CHANGELOG.md")!;
        using var reader = new StreamReader(stream);
        List<ReleaseNote> releases = [];
        ReleaseNote? release = null;
        while (reader.ReadLine() is string line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                release = new ReleaseNote(line[3..], []);
                releases.Add(release);
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal))
                release?.Changes.Add(line[2..]);
        }
        return releases;
    }

    private void CloseNotes(object sender, RoutedEventArgs e) => Close();
}
