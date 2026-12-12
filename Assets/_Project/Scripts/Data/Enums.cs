namespace NightPlatform.Data
{
    public enum IngredientCategory
    {
        Base = 0,
        Liquid = 1,
        AddIn = 2,
        Pastry = 3
    }

    public enum PatienceType
    {
        Rushed = 0,
        Standard = 1,
        Relaxed = 2
    }

    public enum WeatherType
    {
        Clear = 0,
        Rain = 1,
        Fog = 2,
        Snowstorm = 3
    }

    public enum SatisfactionTier
    {
        Mismatch = 0,
        Good = 1,
        Ideal = 2
    }

    public enum UpgradeType
    {
        Ingredient = 0,
        Equipment = 1,
        Decor = 2,
        Music = 3
    }

    public enum CustomerMood
    {
        Neutral = 0,
        Tired = 1,
        Happy = 2,
        Thoughtful = 3
    }

    public enum NightEventType
    {
        None = 0,
        DelayedExpress = 1,
        RushHour = 2,
        QuietSnowfall = 3
    }

    public enum GrindSetting
    {
        Coarse = 0,
        Medium = 1,
        Fine = 2
    }

    public enum LatteArtPattern
    {
        None = 0,
        Heart = 1,
        Leaf = 2,
        Tulip = 3
    }
}
