using DevZhuk.Tools.Domain.PlanningPoker;
using Xunit;

namespace DevZhuk.Tools.Tests;

public sealed class AppearanceTests
{
    [Theory]
    [InlineData("regular", "turtleneck", "ponytail", "none", "mahogany", "ice", "auburn")]
    [InlineData("guest", "henley", "fade", "chinstrap", "sand", "graphite", "petrol")]
    public void ExpandedWardrobeSurvivesRejoin(string model, string cut, string hair, string beard,
        string skin, string color, string tint)
    {
        var look = new PokerAppearance(model, "pom-beanie", "hexagonal", beard, skin, color, cut, hair, tint);
        Assert.True(look.IsValid());
        Assert.Equal(look, look.FitToModel());
        Assert.False((look with { Model = model == "guest" ? "regular" : "guest" }).IsValid());
        Assert.False((look with { Hat = "unknown" }).IsValid());
    }

    [Fact]
    public void SixFieldLooksStillReceiveTheirOriginalDefaults()
    {
        var look = new PokerAppearance("guest", "cap", "none", "none", "umber", "plum");
        Assert.True(look.IsValid());
        Assert.Equal(look with { Hair = "crop", Garment = "hoodie", HairColor = "espresso" }, look.FitToModel());
    }
}
