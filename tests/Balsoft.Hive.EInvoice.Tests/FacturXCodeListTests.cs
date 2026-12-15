using Balsoft.Hive.EInvoice.CodeLists;
using Balsoft.Hive.EInvoice.Validation;

namespace Balsoft.Hive.EInvoice.Tests;

/// <summary>Factur-X 1.10 and XRechnung 3.0.2 permit different codes; each profile is checked against its own lists.</summary>
public class FacturXCodeListTests
{
    private static bool HasRule(Invoice invoice, InvoiceProfile profile, string rule)
        => InvoiceValidator.Validate(invoice, profile).Issues.Any(i => i.RuleId == rule);

    public static TheoryData<InvoiceProfile, bool> Profiles() => new()
    {
        { InvoiceProfile.FacturXMinimum, true }, { InvoiceProfile.FacturXBasicWL, true }, { InvoiceProfile.FacturXBasic, true },
        { InvoiceProfile.EN16931, true }, { InvoiceProfile.FacturXExtended, true },
        { InvoiceProfile.XRechnung, false }, { InvoiceProfile.PeppolBis3, false },
    };

    [Theory]
    [MemberData(nameof(Profiles))]
    public void CodesNewInFacturX110AreAcceptedThereOnly(InvoiceProfile profile, bool facturX)
    {
        Assert.Equal(facturX, CodeList.IsElectronicAddressScheme("9960", profile));
        Assert.Equal(facturX, CodeList.IsIdentifierScheme("0251", profile));
        Assert.Equal(facturX, CodeList.IsCurrencyCode("STN", profile));
        Assert.Equal(facturX, CodeList.IsVatExemptionReasonCode("VATEX-ES-N1", profile));
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void CodesFacturX110DroppedAreRefusedThereOnly(InvoiceProfile profile, bool facturX)
    {
        Assert.Equal(!facturX, CodeList.IsElectronicAddressScheme("0219", profile));
        Assert.Equal(!facturX, CodeList.IsCurrencyCode("STD", profile));
        Assert.Equal(!facturX, CodeList.IsCountryCode("AN", profile));
    }

    [Fact]
    public void TheValidatorUsesTheListsOfTheProfile()
    {
        var inv = Samples.FullDetails();
        inv.Buyer.ElectronicAddress = new SchemedIdentifier("ADDRESS-1", "9960");
        Assert.True(HasRule(inv, InvoiceProfile.XRechnung, "BR-CL-25"));
        Assert.False(HasRule(inv, InvoiceProfile.EN16931, "BR-CL-25"));
        inv.Buyer.ElectronicAddress = new SchemedIdentifier("ADDRESS-1", "0219");
        Assert.False(HasRule(inv, InvoiceProfile.XRechnung, "BR-CL-25"));
        Assert.True(HasRule(inv, InvoiceProfile.EN16931, "BR-CL-25"));
    }

    [Theory]
    [InlineData("application/xml", true)]
    [InlineData("text/csv", true)]
    [InlineData("application/zip", false)]
    public void ExtendedPermitsMoreAttachmentTypes(string mime, bool extended)
    {
        Assert.Equal(extended, CodeList.IsMimeCode(mime, InvoiceProfile.FacturXExtended));
        Assert.Equal(mime == "text/csv", CodeList.IsMimeCode(mime, InvoiceProfile.EN16931));
    }

    [Theory]
    [InlineData(VatCategory.CanaryIslands, InvoiceProfile.EN16931, "BR-IG-05")]
    [InlineData(VatCategory.CeutaMelilla, InvoiceProfile.FacturXExtended, "BR-IP-05")]
    [InlineData(VatCategory.CanaryIslands, InvoiceProfile.XRechnung, "BR-AF-05")]
    [InlineData(VatCategory.CeutaMelilla, InvoiceProfile.XRechnung, "BR-AG-05")]
    public void TheSpanishTaxRulesCarryTheIdOfTheProfile(VatCategory category, InvoiceProfile profile, string rule)
    {
        var inv = Samples.Standard();
        inv.Lines[0].VatCategory = category;
        inv.Lines[0].VatRate = null;
        Assert.True(HasRule(inv, profile, rule));
    }

    [Fact]
    public void NegativePricesAreAllowedInExtendedOnly()
    {
        var inv = Samples.Standard();
        inv.Lines[0].NetPrice = -1m;
        inv.Lines[0].GrossPrice = -1m;
        foreach (string rule in new[] { "BR-27", "BR-28" })
        {
            Assert.False(HasRule(inv, InvoiceProfile.FacturXExtended, rule));
            Assert.True(HasRule(inv, InvoiceProfile.EN16931, rule));
            Assert.True(HasRule(inv, InvoiceProfile.XRechnung, rule));
        }
    }
}
