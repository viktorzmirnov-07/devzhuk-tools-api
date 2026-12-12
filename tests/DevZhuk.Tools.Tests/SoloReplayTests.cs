using DevZhuk.Tools.Domain.PlanningPoker;
using Xunit;

namespace DevZhuk.Tools.Tests;

public sealed class SoloReplayTests
{
    // Recorded against the TypeScript games. The first turn is ignored but still advances the RNG.
    [Theory]
    [InlineData(1u, "lttttttuttltt", 20)]
    [InlineData(uint.MaxValue, "lttttttuttltt", 10)]
    [InlineData(1u, "lttttttuttlttultttttt", 30)]
    [InlineData(42u, "ttttttttttt", 10)]
    [InlineData(1u, "lttttttutldtt", 10)]
    public void SnakeReplaysTurnsAndCollectsOnlyRealChips(uint seed, string moves, int expected) =>
        Assert.Equal(expected, SoloReplay.Score("snake", seed, moves));

    [Theory]
    [InlineData(1u, "tddttdtddtttx", 5)]
    [InlineData(1u, "xxxxxxxxxx", 25)]
    [InlineData(42u, "llltxrurrrrxldxrrxlllxurxrx", 122)] // One row and the seventh-piece stud.
    [InlineData(3477u, "lllxuullxxuurxrrrxuurrrrx", 418)] // Six L-shaped pieces clear two rows at once.
    [InlineData(0xdeadbeefu, "llltxrurrrrxldxrrxlllxurxrxuxdtxxxxxx", 42)]
    public void BlocksReplaysRotationsGravityAndLineClears(uint seed, string moves, int expected) =>
        Assert.Equal(expected, SoloReplay.Score("blocks", seed, moves));

    [Theory]
    [InlineData(null, "t")]
    [InlineData("tic-tac-toe", "t")]
    [InlineData("snake", null)]
    [InlineData("blocks", "")]
    [InlineData("blocks", "x?")]
    [InlineData("snake", "ttttttx")]
    [InlineData("snake", "tttttttttttu")] // Wall collision.
    [InlineData("snake", "lttttttutldttt")] // Self collision.
    [InlineData("blocks", "xxxxxxxxxxx")] // Blocked spawn.
    public void RejectsUnknownInputsAndPlayAfterGameOver(string? game, string? moves) =>
        Assert.Null(SoloReplay.Score(game, 1, moves));

    [Fact]
    public void RejectsZeroSeedsAndOversizedRunsBeforeSimulation()
    {
        Assert.Null(SoloReplay.Score("blocks", 0, "x"));
        Assert.Null(SoloReplay.Score("snake", 1, new string('r', 32769)));
        Assert.Equal(0, SoloReplay.Score("blocks", 1, new string('u', 32768)));
    }
}
