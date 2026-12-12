namespace DevZhuk.Tools.Domain.PlanningPoker;

public sealed record PokerAppearance(string Model, string Hat, string Glasses, string Beard, string Skin, string Outfit,
    string? Garment = null, string? Hair = null, string? HairColor = null)
{
    private const string DefaultHairColor = "espresso";
    public static readonly PokerAppearance Default = new("regular", "beanie", "round", "none", "honey", "teal", "tee", "waves", DefaultHairColor);

    private bool GarmentFits() => Model == "guest"
        ? Garment is "hoodie" or "polo" or "overshirt" or "bomber" or "henley"
        : Garment is "tee" or "blouse" or "cardigan" or "blazer" or "turtleneck";

    private bool HairFits() => Model == "guest"
        ? Hair is "crop" or "side-part" or "curls" or "quiff" or "fade"
        : Hair is "waves" or "bob" or "bun" or "pixie" or "ponytail";

    public bool IsValid() =>
        Model is "regular" or "guest" &&
        (Garment is null || GarmentFits()) && (Hair is null || HairFits()) &&
        HairColor is null or DefaultHairColor or "chestnut" or "honey-blond" or "copper" or "silver" or "black"
            or "platinum" or "auburn" or "lilac" or "petrol" &&
        Hat is "none" or "beanie" or "cap" or "bucket" or "beret" or "fedora" or "headphones" or "visor" or "flat-cap" or "pom-beanie" &&
        Glasses is "none" or "round" or "square" or "aviator" or "cat-eye" or "browline" or "sunglasses" or "hexagonal" &&
        (Beard == "none" || (Model == "guest" && Beard is "moustache" or "full" or "goatee" or "handlebar" or "stubble" or "short-boxed" or "chinstrap")) &&
        Skin is "porcelain" or "honey" or "umber" or "espresso" or "olive" or "bronze" or "sand" or "mahogany" &&
        Outfit is "teal" or "denim" or "plum" or "ochre" or "brick" or "sage" or "midnight" or "ivory" or "burgundy" or "slate"
            or "cobalt" or "spruce" or "coral" or "lavender" or "ice" or "graphite";

    // Six-field looks predate the separate wardrobes. Keep each player's other choices.
    public PokerAppearance FitToModel()
    {
        var garment = GarmentFits() ? Garment : Model == "guest" ? "hoodie" : "tee";
        var hair = HairFits() ? Hair : Model == "guest" ? "crop" : "waves";
        var beard = Model == "guest" ? Beard : "none";
        return garment == Garment && hair == Hair && beard == Beard && HairColor is not null
            ? this : this with { Garment = garment, Hair = hair, Beard = beard, HairColor = HairColor ?? DefaultHairColor };
    }
}
