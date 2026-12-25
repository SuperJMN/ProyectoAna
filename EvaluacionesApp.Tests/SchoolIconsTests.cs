using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace EvaluacionesApp.Tests;

public class SchoolIconsTests
{
    [Fact]
    public void Every_icon_used_in_the_application_has_a_drawing()
    {
        var source = Path.Combine(TestsFolder(), "..", "EvaluacionesApp.Desktop");
        var drawings = Regex.Matches(File.ReadAllText(Path.Combine(source, "Icons", "SchoolIcons.axaml")), "x:Key=\"SchoolIcon\\.([a-z-]+)\"")
            .Select(match => match.Groups[1].Value)
            .ToHashSet();
        var used = Directory.EnumerateFiles(Path.Combine(source, "Features"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs") || file.EndsWith(".axaml"))
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "school:([a-z-]+)"))
            .Select(match => match.Groups[1].Value)
            .ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Except(drawings));
    }

    static string TestsFolder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
