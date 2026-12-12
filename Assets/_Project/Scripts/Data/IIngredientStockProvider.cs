namespace NightPlatform.Data
{
    /// <summary>
    /// Read-only stock query contract shared by Economy (IngredientStockService)
    /// and UI views (CraftStationView, ShopOverlayView).
    /// </summary>
    public interface IIngredientStockProvider
    {
        bool IsInfiniteStock(string ingredientId);
        int GetStock(string ingredientId);
        int GetMaxStock(string ingredientId);
        bool HasStock(string ingredientId);
        bool IsLowStock(string ingredientId);
    }
}
