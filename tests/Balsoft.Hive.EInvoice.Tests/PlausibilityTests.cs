using Balsoft.Hive.EInvoice.Validation;

namespace Balsoft.Hive.EInvoice.Tests;

/// <summary>Check digits and legal details that receivers' validators (Valitool) warn about and the business rules do not cover.</summary>
public sealed class PlausibilityTests
{
    // Valid examples published by python-stdnum and the national tax offices.
    [Theory]
    [InlineData("DE136695976")]
    [InlineData("DE452983132")]
    [InlineData("ATU13585627")]
    [InlineData("BE0403019261")]
    [InlineData("BE403019261")]
    [InlineData("NL004495445B01")]
    [InlineData("FR40303265045")]
    [InlineData("FRK7399859412")]
    [InlineData("IT00743110157")]
    [InlineData("LU15027442")]
    [InlineData("DK13585628")]
    [InlineData("PL8567346215")]
    [InlineData("CHE-109.322.551 MWST")]
    [InlineData("CHE109322551")]
    [InlineData("de 136 695 976")]
    public void ValidVatIdentifiersPass(string vat) => Assert.True(VatIdentifier.HasValidCheckDigits(vat));

    [Theory]
    [InlineData("DE123456789")]
    [InlineData("DE136695977")]
    [InlineData("ATU13585628")]
    [InlineData("BE0403019262")]
    [InlineData("NL004495446B01")]
    [InlineData("FR41303265045")]
    [InlineData("IT00743110158")]
    [InlineData("LU15027443")]
    [InlineData("DK13585629")]
    [InlineData("PL8567346216")]
    [InlineData("CHE-109.322.552 MWST")]
    [InlineData("DE12345678")]
    [InlineData("ATX13585627")]
    public void WrongCheckDigitsOrShapesFail(string vat) => Assert.False(VatIdentifier.HasValidCheckDigits(vat));

    [Theory]
    [InlineData("ESA00000000")]
    [InlineData("SE556036079301")]
    [InlineData("GB123456789")]
    [InlineData("XX1234")]
    public void CountriesWithoutAKnownAlgorithmAreNotJudged(string vat) => Assert.Null(VatIdentifier.HasValidCheckDigits(vat));

    [Theory]
    [InlineData("04011000-12345-03", true)]
    [InlineData("04011000-1234512345-06", true)]
    [InlineData("04011000-12345-34", false)]
    [InlineData("04011000-12345-67", false)]
    [InlineData("04011000-ab-12", false)]
    public void LeitwegIdCheckDigits(string id, bool valid) => Assert.Equal(valid, LeitwegId.IsValid(id));

    [Theory]
    [InlineData("04011000-12345-67", true)]
    [InlineData("991-33333TEST-33", true)]
    [InlineData("PO 4711", false)]
    [InlineData("4500012345", false)]
    [InlineData("2026-01", false)]
    public void OnlyThreePartReferencesLookLikeALeitwegId(string reference, bool looksLike) => Assert.Equal(looksLike, LeitwegId.LooksLike(reference));

    private static IEnumerable<string> Rules(Invoice inv, InvoiceProfile profile = InvoiceProfile.XRechnung)
        => InvoiceValidator.Validate(inv, profile).Warnings.Select(w => w.RuleId + " " + w.BusinessTerm);

    private static Invoice Clean()
    {
        var inv = Samples.Standard();
        inv.Seller.LegalRegistrationIdentifier = new SchemedIdentifier("HRB 12345");
        inv.Seller.AdditionalLegalInformation = "Sitz Köln, Amtsgericht Köln HRB 12345, Geschäftsführer Max Muster";
        return inv;
    }

    [Fact]
    public void TheSampleHasNoPlausibilityWarnings() => Assert.DoesNotContain(Rules(Clean()), r => r.StartsWith("HIVE-0") && r[6] >= '3');

    [Fact]
    public void AWrongSellerBuyerOrRepresentativeVatIdIsAWarningNotAnError()
    {
        var inv = Clean();
        inv.Seller.VatIdentifier = "DE123456789";
        inv.Buyer.VatIdentifier = "ATU13585628";
        inv.SellerTaxRepresentative = new TaxRepresentative { Name = "Rep GmbH", VatIdentifier = "DE136695977", Address = new PostalAddress { CountryCode = "DE" } };
        var result = InvoiceValidator.Validate(inv, InvoiceProfile.XRechnung);
        Assert.DoesNotContain(result.Errors, e => e.RuleId == "HIVE-03");
        Assert.Contains("HIVE-03 BT-31", Rules(inv));
        Assert.Contains("HIVE-03 BT-48", Rules(inv));
        Assert.Contains("HIVE-03 BT-63", Rules(inv));
    }

    [Fact]
    public void AWrongLeitwegIdIsAWarningOnBt10AndOnAScheme0204Address()
    {
        var inv = Clean();
        inv.BuyerReference = "04011000-12345-67";
        inv.Buyer.ElectronicAddress = new SchemedIdentifier("04011000-12345-67", "0204");
        Assert.Contains("HIVE-04 BT-10", Rules(inv));
        Assert.Contains("HIVE-04 BT-49", Rules(inv));
    }

    [Fact]
    public void AFreeBuyerReferenceIsNotCheckedAsALeitwegId()
    {
        var inv = Clean();
        inv.BuyerReference = "PO 4711";
        Assert.DoesNotContain(Rules(inv), r => r.StartsWith("HIVE-04"));
    }

    [Fact]
    public void BuyerReferenceIsOnlyCheckedForXRechnung()
    {
        var inv = Clean();
        inv.BuyerReference = "04011000-12345-67";
        Assert.DoesNotContain(Rules(inv, InvoiceProfile.EN16931), r => r.StartsWith("HIVE-04"));
    }

    [Fact]
    public void ASellerWithoutRegisterAndLegalDetailsIsWarned()
    {
        var inv = Clean();
        inv.Seller.LegalRegistrationIdentifier = null;
        inv.Seller.AdditionalLegalInformation = null;
        Assert.Contains("HIVE-05 BT-30, BT-33", Rules(inv, InvoiceProfile.EN16931));
    }

    [Fact]
    public void OneOfRegisterOrLegalDetailsIsEnough()
    {
        var inv = Clean();
        inv.Seller.LegalRegistrationIdentifier = null;
        Assert.DoesNotContain(Rules(inv), r => r.StartsWith("HIVE-05"));
    }
}
