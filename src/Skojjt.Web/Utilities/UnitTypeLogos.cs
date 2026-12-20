namespace Skojjt.Web.Utilities;

/// <summary>
/// Maps Scoutnet unit_type_id values to the troop type logos in wwwroot/img/troop-types.
/// </summary>
public static class UnitTypeLogos
{
    // Mappning från unit_type_id till logotypens filnamn. Endast typer med en logotyp finns med.
    private static readonly Dictionary<int, string> LogoNames = new()
    {
        [1] = "baver",       // Bäverscouter
        [2] = "sparare",     // Spårarscouter
        [3] = "upptackare",  // Upptäckarscouter
        [4] = "aventyrare",  // Äventyrarscouter
        [5] = "utmanare",    // Utmanarscouter
        [6] = "rover",       // Roverscouter
        [8] = "familjescout" // Familjescouter
    };

    /// <summary>
    /// Returns the thumbnail logo URL for the unit type, or null if the type has no logo.
    /// </summary>
    public static string? GetThumbnailUrl(int? unitTypeId)
    {
        if (unitTypeId.HasValue && LogoNames.TryGetValue(unitTypeId.Value, out var name))
        {
            return $"/img/troop-types/thumbs/{name}-logo.webp";
        }
        return null;
    }
}
