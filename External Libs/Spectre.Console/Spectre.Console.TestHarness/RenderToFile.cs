using Spectre.Console;

namespace Spectre.Console.TestHarness;

/// <summary>Renders a table and markup through a real console writing to a file, as a redirected CLI run does.</summary>
public static class RenderToFile
{
    public static string Run(string path)
    {
        using (var writer = new StreamWriter(path))
        {
            var console = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Ansi = AnsiSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
                Out = new AnsiConsoleOutput(writer)
            });
            console.Profile.Width = 60;
            var table = new Table().AddColumn("Name").AddColumn("Type");
            table.AddRow("Blue Keycard", "KeyItem");
            console.Write(table);
            console.MarkupLine("[red]done[/] [[1/1]]");
        }

        var text = File.ReadAllText(path);
        Require(text.Contains("Blue Keycard") && text.Contains("KeyItem") && text.Contains("Name"), "The table is missing: " + text);
        Require(text.Contains("done [1/1]"), "Markup was not applied: " + text);
        Require(!text.Contains('\u001b'), "Escape codes were written to a non-ANSI target.");
        return "a table and markup were written to a file without escape codes";
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
