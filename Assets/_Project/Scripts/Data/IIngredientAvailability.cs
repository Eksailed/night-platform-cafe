namespace NightPlatform.Data
{
    public interface IIngredientAvailability
    {
        bool IsUnlocked(string ingredientId);
        bool IsIceUnlocked { get; }
        bool IsPastryUnlocked { get; }
    }
}
