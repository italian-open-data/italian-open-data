using ItalianOpenData.Util;

namespace ItalianOpenData.Tests;

public class CommandLineTests
{
    private static (IReadOnlyList<CommandStep> Steps, string? Problem) Parse(string line) => CommandLine.Parse(line.Split(' '));

    [Fact]
    public void The_program_knows_the_command_of_the_update()
    {
        // An option it does not know would stop every update at once.
        var script = File.ReadAllText(Path.Combine(ItalianOpenData.Loading.RepoPaths.FindRoot(AppContext.BaseDirectory)!, ".github/scripts/update-index.sh"));
        var words = script[(script.IndexOf("steps=(", StringComparison.Ordinal) + 7)..].Split(')', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var (steps, problem) = CommandLine.Parse([.. words, "--run", "1", "--commit", "abc", "--pause-after", "20", "--skip", "0"]);
        Assert.Null(problem);
        Assert.Equal(["survey", "discover", "apply", "transit", "national", "services", "check", "check", "run"], steps.Select(s => s.Command));
        Assert.True(steps[0].Options.ContainsKey("pages"));
    }

    [Fact]
    public void One_command_has_its_arguments_and_options()
    {
        var (steps, problem) = Parse("national waste votes-europe --max-age 7");
        Assert.Null(problem);
        var step = Assert.Single(steps);
        Assert.Equal(("national", "national"), (step.Command, step.Work));
        Assert.Equal(["waste", "votes-europe"], step.Positional);
        Assert.Equal("7", step.Options["max-age"]);
    }

    [Fact]
    public void Commands_joined_have_each_their_options_and_share_those_of_the_whole_line()
    {
        var (steps, problem) = Parse("survey --max-age 30 --budget 45 then apply then run --max-age 7 --run 12 --database then");
        Assert.Null(problem);
        Assert.Equal(["survey", "apply", "run"], steps.Select(s => s.Command));
        Assert.Equal("check", steps[2].Work); // its part of the links
        Assert.Equal(["30", null, "7"], steps.Select(s => s.Options.GetValueOrDefault("max-age")));
        Assert.Equal(["45", null, null], steps.Select(s => s.Options.GetValueOrDefault("budget")));
        Assert.All(steps, s => Assert.Equal(("12", "then"), (s.Options["run"], s.Options["database"]))); // the value of an option is only that
    }

    [Theory]
    [InlineData("survey then", "'then' joins two commands")]
    [InlineData("then survey", "'then' joins two commands")]
    [InlineData("survey then --budget 4", "'then' joins two commands")]
    [InlineData("survey then compare a b", "'compare' cannot be joined with other commands")]
    [InlineData("run then survey", "'run' ends with the site: nothing can come after it")]
    [InlineData("survey --budget", "option --budget needs a value")]
    [InlineData("survey --speed 9", "unknown option --speed")]
    public void What_makes_no_sense_is_refused(string line, string problem) => Assert.Equal(problem, Parse(line).Problem);
}
