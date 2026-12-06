using System.Text.RegularExpressions;

namespace Balsoft.Hive.EInvoice;

/// <summary>
/// The Leitweg-ID of German public buyers (KoSIT "Formatspezifikation Leitweg-ID" 2.0.2): coarse address of 2 to 12
/// digits, optional fine address of up to 30 letters or digits, and two check digits, ISO 7064 MOD 97-10 over the
/// whole ID without hyphens.
/// </summary>
public static class LeitwegId
{
    private static readonly Regex Format = new(@"^\d{2,12}(-[0-9A-Z]{1,30})?-\d{2}$", RegexOptions.CultureInvariant);

    private static readonly Regex ThreeParts = new(@"^\d{2,12}-[0-9A-Za-z]{1,30}-\d{2}$", RegexOptions.CultureInvariant);

    /// <summary>True when <paramref name="value"/> has the Leitweg-ID format and right check digits.</summary>
    public static bool IsValid(string? value)
    {
        if (value is null) return false;
        string id = value.Trim().ToUpperInvariant();
        return Format.IsMatch(id) && VatIdentifier.Mod97(id.Replace("-", "")) == 1;
    }

    /// <summary>
    /// True when a free buyer reference has the shape of a Leitweg-ID with a fine address (digits-text-two digits),
    /// so a check-digit warning is unlikely to hit an order number.
    /// </summary>
    public static bool LooksLike(string? value) => value is not null && ThreeParts.IsMatch(value.Trim());
}
