using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Balsoft.Hive.EInvoice.Cii;
using static Balsoft.Hive.EInvoice.Reading.ReaderHelpers;

namespace Balsoft.Hive.EInvoice.Reading;

/// <summary>
/// Reads a UN/CEFACT CII document (XRechnung, ZUGFeRD / Factur-X, EN 16931) into an
/// <see cref="Invoice"/>, with the EXTENDED terms in <see cref="Invoice.Extended"/> for a document of that profile.
/// </summary>
public static class CiiReader
{
    private static readonly XNamespace Rsm = CiiWriter.Rsm;
    private static readonly XNamespace Ram = CiiWriter.Ram;
    private static readonly XNamespace Udt = CiiWriter.Udt;
    private static readonly XNamespace Qdt = CiiWriter.Qdt;

    /// <summary>Reads CII XML.</summary>
    public static ReadResult Read(byte[] xml) => Read(new MemoryStream(xml));

    /// <summary>Reads CII XML.</summary>
    public static ReadResult Read(Stream xml) => Read(XDocument.Load(xml, LoadOptions.PreserveWhitespace));

    /// <summary>Reads a parsed CII document.</summary>
    public static ReadResult Read(XDocument doc)
    {
        var root = doc.Root ?? throw new FormatException("Empty document.");
        if (root.Name != Rsm + "CrossIndustryInvoice") throw new FormatException("Not a CII CrossIndustryInvoice document.");

        var inv = new Invoice { BusinessProcess = null };
        var context = root.Element(Rsm + "ExchangedDocumentContext");
        inv.BusinessProcess = context?.Element(Ram + "BusinessProcessSpecifiedDocumentContextParameter")?.Element(Ram + "ID").Value();
        string spec = context?.Element(Ram + "GuidelineSpecifiedDocumentContextParameter")?.Element(Ram + "ID").Value() ?? "";

        var exchanged = root.Element(Rsm + "ExchangedDocument");
        inv.Number = exchanged?.Element(Ram + "ID").Value() ?? "";
        inv.TypeCode = TypeCode(exchanged?.Element(Ram + "TypeCode").Value());
        inv.IssueDate = DateTimeOf(exchanged?.Element(Ram + "IssueDateTime")) ?? default;
        foreach (var note in exchanged?.Elements(Ram + "IncludedNote") ?? Enumerable.Empty<XElement>())
        {
            if (note.Element(Ram + "Content").Value() is { } text)
                inv.Notes.Add(new InvoiceNote(text, note.Element(Ram + "SubjectCode").Value()) { ContentCode = note.Element(Ram + "ContentCode").Value() });
        }

        bool extendedProfile = InvoiceProfileExtensions.TryFromSpecificationIdentifier(spec, out var specProfile) && specProfile == InvoiceProfile.FacturXExtended;
        var transaction = root.Element(Rsm + "SupplyChainTradeTransaction");
        foreach (var line in transaction?.Elements(Ram + "IncludedSupplyChainTradeLineItem") ?? Enumerable.Empty<XElement>())
            inv.Lines.Add(Line(line, extendedProfile));

        Agreement(inv, transaction?.Element(Ram + "ApplicableHeaderTradeAgreement"));
        Delivery(inv, transaction?.Element(Ram + "ApplicableHeaderTradeDelivery"));
        var stated = Settlement(inv, transaction?.Element(Ram + "ApplicableHeaderTradeSettlement"));

        if (InvoiceProfileExtensions.TryFromSpecificationIdentifier(spec, out var read) && read == InvoiceProfile.FacturXExtended)
            inv.Extended = Extension(context, exchanged, transaction);

        InvoiceProfile? profile = InvoiceProfileExtensions.TryFromSpecificationIdentifier(spec, out var p) ? p : null;
        return new ReadResult(inv, InvoiceSyntax.Cii, spec, profile, stated);
    }

    private static InvoiceExtension Extension(XElement? context, XElement? exchanged, XElement? transaction)
    {
        var a = transaction?.Element(Ram + "ApplicableHeaderTradeAgreement");
        var d = transaction?.Element(Ram + "ApplicableHeaderTradeDelivery");
        var s = transaction?.Element(Ram + "ApplicableHeaderTradeSettlement");
        var x = new InvoiceExtension
        {
            IsTest = Indicator(context?.Element(Ram + "TestIndicator")),
            DocumentName = exchanged?.Element(Ram + "Name").Value(),
            IsCopy = Indicator(exchanged?.Element(Ram + "CopyIndicator")),
            LanguageCode = exchanged?.Element(Ram + "LanguageID").Value(),
            ContractualDueDate = DateTimeOf(exchanged?.Element(Ram + "EffectiveSpecifiedPeriod")?.Element(Ram + "CompleteDateTime")),
            SalesAgent = ExtendedPartyOf(a?.Element(Ram + "SalesAgentTradeParty")),
            BuyerTaxRepresentative = ExtendedPartyOf(a?.Element(Ram + "BuyerTaxRepresentativeTradeParty")),
            SellerTaxRepresentative = ExtendedPartyOf(a?.Element(Ram + "SellerTaxRepresentativeTradeParty")),
            ProductEndUser = ExtendedPartyOf(a?.Element(Ram + "ProductEndUserTradeParty")),
            BuyerAgent = ExtendedPartyOf(a?.Element(Ram + "BuyerAgentTradeParty")),
            ShipTo = ExtendedPartyOf(d?.Element(Ram + "ShipToTradeParty")),
            UltimateShipTo = ExtendedPartyOf(d?.Element(Ram + "UltimateShipToTradeParty")),
            ShipFrom = ExtendedPartyOf(d?.Element(Ram + "ShipFromTradeParty")),
            InvoiceIssuerReference = s?.Element(Ram + "InvoiceIssuerReference").Value(),
            Invoicer = ExtendedPartyOf(s?.Element(Ram + "InvoicerTradeParty")),
            Invoicee = ExtendedPartyOf(s?.Element(Ram + "InvoiceeTradeParty")),
            Payee = ExtendedPartyOf(s?.Element(Ram + "PayeeTradeParty")),
            Payer = ExtendedPartyOf(s?.Element(Ram + "PayerTradeParty")),
            SalesOrderDate = ReferenceDate(a?.Element(Ram + "SellerOrderReferencedDocument")),
            PurchaseOrderDate = ReferenceDate(a?.Element(Ram + "BuyerOrderReferencedDocument")),
            Quotation = Reference(a?.Element(Ram + "QuotationReferencedDocument")),
            ContractDate = ReferenceDate(a?.Element(Ram + "ContractReferencedDocument")),
            ContractTypeCode = a?.Element(Ram + "ContractReferencedDocument")?.Element(Ram + "ReferenceTypeCode").Value(),
            DespatchAdviceDate = ReferenceDate(d?.Element(Ram + "DespatchAdviceReferencedDocument")),
            ReceivingAdviceDate = ReferenceDate(d?.Element(Ram + "ReceivingAdviceReferencedDocument")),
            DeliveryNote = Reference(d?.Element(Ram + "DeliveryNoteReferencedDocument")),
        };
        foreach (var r in a?.Elements(Ram + "AdditionalReferencedDocument") ?? Enumerable.Empty<XElement>())
        {
            string? type = r.Element(Ram + "TypeCode").Value();
            if (type == "50") x.TenderOrLotDate = ReferenceDate(r);
            else if (type == "130") x.InvoicedObjectDate = ReferenceDate(r);
        }
        SettlementExtension(x, s);
        foreach (var r in a?.Elements(Ram + "UltimateCustomerOrderReferencedDocument") ?? Enumerable.Empty<XElement>())
            x.UltimateCustomerOrders.Add(Reference(r)!);
        x.DeliveryTerms = DeliveryTermsOf(a?.Element(Ram + "ApplicableTradeDeliveryTerms"));
        foreach (var movement in d?.Element(Ram + "RelatedSupplyChainConsignment")?.Elements(Ram + "SpecifiedLogisticsTransportMovement") ?? Enumerable.Empty<XElement>())
            if (movement.Element(Ram + "ModeCode").Value() is { } mode) x.TransportModeCodes.Add(mode);
        return x;
    }

    private static void SettlementExtension(InvoiceExtension x, XElement? s)
    {
        if (s is null) return;
        if (s.Element(Ram + "TaxApplicableTradeCurrencyExchange") is { } exchange)
        {
            x.TaxCurrencyExchange = new CurrencyExchange
            {
                SourceCurrencyCode = exchange.Element(Ram + "SourceCurrencyCode").Value() ?? "",
                TargetCurrencyCode = exchange.Element(Ram + "TargetCurrencyCode").Value() ?? "",
                ConversionRate = exchange.Element(Ram + "ConversionRate").Decimal() ?? 0m,
                Date = DateTimeOf(exchange.Element(Ram + "ConversionRateDateTime")),
            };
        }
        x.WriteVatBasisDetails = s.Elements(Ram + "ApplicableTradeTax").Any(t => t.Element(Ram + "LineTotalBasisAmount") is not null);
        foreach (var t in s.Elements(Ram + "ApplicableTradeTax").Where(t => t.Element(Ram + "GrandTotalAmount") is not null))
            x.VatBasesIncludingTax.Add(ExtendedTaxOf(t));
        x.InvoicingPeriodDescription = s.Element(Ram + "BillingSpecifiedPeriod")?.Element(Ram + "Description").Value();
        foreach (var charge in s.Elements(Ram + "SpecifiedLogisticsServiceCharge"))
        {
            var logistics = new LogisticsCharge { Description = charge.Element(Ram + "Description").Value() ?? "", Amount = charge.Element(Ram + "AppliedAmount").Decimal() ?? 0m };
            logistics.Taxes.AddRange(charge.Elements(Ram + "AppliedTradeTax").Select(ExtendedTaxOf));
            x.LogisticsCharges.Add(logistics);
        }
        var terms = s.Elements(Ram + "SpecifiedTradePaymentTerms").ToList();
        bool extendedTerms = terms.Count > 1 || terms.Any(t => t.Element(Ram + "PartialPaymentAmount") is not null || t.Element(Ram + "ApplicableTradePaymentPenaltyTerms") is not null
            || t.Element(Ram + "ApplicableTradePaymentDiscountTerms") is not null || t.Element(Ram + "PayeeTradeParty") is not null);
        if (extendedTerms)
            x.PaymentTerms.AddRange(terms.Select(t => new ExtendedPaymentTerm
            {
                Description = t.Element(Ram + "Description")?.Value,
                DueDate = DateTimeOf(t.Element(Ram + "DueDateDateTime")),
                MandateReference = t.Element(Ram + "DirectDebitMandateID").Value(),
                PartialPaymentAmount = t.Element(Ram + "PartialPaymentAmount").Decimal(),
                Penalty = PaymentAdjustmentOf(t.Element(Ram + "ApplicableTradePaymentPenaltyTerms"), "ActualPenaltyAmount"),
                Discount = PaymentAdjustmentOf(t.Element(Ram + "ApplicableTradePaymentDiscountTerms"), "ActualDiscountAmount"),
                Payee = ExtendedPartyOf(t.Element(Ram + "PayeeTradeParty")),
            }));
        foreach (var adjustment in s.Elements(Ram + "SpecifiedFinancialAdjustment"))
            x.FinancialAdjustments.Add(new FinancialAdjustment { Reason = adjustment.Element(Ram + "Reason").Value() ?? "", Amount = adjustment.Element(Ram + "ActualAmount").Decimal() ?? 0m });
        x.BuyerAccountingTypeCode = s.Element(Ram + "ReceivableSpecifiedTradeAccountingAccount")?.Element(Ram + "TypeCode").Value();
        foreach (var payment in s.Elements(Ram + "SpecifiedAdvancePayment"))
        {
            var document = payment.Element(Ram + "InvoiceSpecifiedReferencedDocument");
            var advance = new AdvancePayment
            {
                PaidAmount = payment.Element(Ram + "PaidAmount").Decimal() ?? 0m,
                ReceivedDate = DateTimeOf(payment.Element(Ram + "FormattedReceivedDateTime")),
                InvoiceNumber = document?.Element(Ram + "IssuerAssignedID").Value(),
                InvoiceTypeCode = document?.Element(Ram + "TypeCode").Value(),
                InvoiceDate = ReferenceDate(document),
            };
            advance.Taxes.AddRange(payment.Elements(Ram + "IncludedTradeTax").Select(ExtendedTaxOf));
            x.AdvancePayments.Add(advance);
        }
    }

    private static ExtendedTax ExtendedTaxOf(XElement tax) => new()
    {
        CalculatedAmount = tax.Element(Ram + "CalculatedAmount").Decimal(),
        Category = Category(tax.Element(Ram + "CategoryCode").Value()),
        Rate = tax.Element(Ram + "RateApplicablePercent").Decimal(),
        ExemptionReason = tax.Element(Ram + "ExemptionReason").Value(),
        ExemptionReasonCode = tax.Element(Ram + "ExemptionReasonCode").Value(),
        AmountIncludingTax = tax.Element(Ram + "GrandTotalAmount").Decimal(),
    };

    private static PaymentAdjustment? PaymentAdjustmentOf(XElement? e, string amountElement)
    {
        if (e is null) return null;
        return new PaymentAdjustment
        {
            BasisDate = DateTimeOf(e.Element(Ram + "BasisDateTime")),
            Period = e.Element(Ram + "BasisPeriodMeasure").Decimal(),
            PeriodUnitCode = e.Element(Ram + "BasisPeriodMeasure").Attr("unitCode"),
            BaseAmount = e.Element(Ram + "BasisAmount").Decimal(),
            Percentage = e.Element(Ram + "CalculationPercent").Decimal(),
            Amount = e.Element(Ram + amountElement).Decimal(),
        };
    }

    private static bool? Indicator(XElement? e)
        => e?.Element(Udt + "Indicator").Value() is { } value ? Truthy(value) : null;

    private static DateTime? ReferenceDate(XElement? document)
        => DateTimeOf(document?.Element(Ram + "FormattedIssueDateTime"));

    private static ExtendedDocumentReference? Reference(XElement? document)
        => document is null ? null : new ExtendedDocumentReference { Number = document.Element(Ram + "IssuerAssignedID").Value() ?? "", Date = ReferenceDate(document) };

    private static Contact ContactOf(XElement c) => new()
    {
        Name = c.Element(Ram + "PersonName").Value(),
        Department = c.Element(Ram + "DepartmentName").Value(),
        TypeCode = c.Element(Ram + "TypeCode").Value(),
        Phone = c.Element(Ram + "TelephoneUniversalCommunication")?.Element(Ram + "CompleteNumber").Value(),
        Fax = c.Element(Ram + "FaxUniversalCommunication")?.Element(Ram + "CompleteNumber").Value(),
        Email = c.Element(Ram + "EmailURIUniversalCommunication")?.Element(Ram + "URIID").Value(),
    };

    private static ExtendedParty? ExtendedPartyOf(XElement? e)
    {
        if (e is null) return null;
        var legal = e.Element(Ram + "SpecifiedLegalOrganization");
        var party = new ExtendedParty
        {
            Identifier = e.Element(Ram + "ID").Value(),
            Name = e.Element(Ram + "Name").Value() ?? "",
            RoleCode = e.Element(Ram + "RoleCode").Value(),
            Description = e.Element(Ram + "Description").Value(),
            LegalRegistrationIdentifier = Id(legal?.Element(Ram + "ID")),
            TradingName = legal?.Element(Ram + "TradingBusinessName").Value(),
            LegalAddress = legal?.Element(Ram + "PostalTradeAddress") is { } la ? Address(la) : null,
            Address = e.Element(Ram + "PostalTradeAddress") is { } pa ? Address(pa) : null,
            ElectronicAddress = Id(e.Element(Ram + "URIUniversalCommunication")?.Element(Ram + "URIID")),
            VatIdentifier = e.Elements(Ram + "SpecifiedTaxRegistration").Select(t => t.Element(Ram + "ID")).FirstOrDefault(t => t.Attr("schemeID") == "VA").Value(),
            TaxRegistrationIdentifier = e.Elements(Ram + "SpecifiedTaxRegistration").Select(t => t.Element(Ram + "ID")).FirstOrDefault(t => t.Attr("schemeID") == "FC").Value(),
        };
        foreach (var id in e.Elements(Ram + "GlobalID")) party.GlobalIdentifiers.Add(Id(id)!);
        foreach (var c in e.Elements(Ram + "DefinedTradeContact")) party.Contacts.Add(ContactOf(c));
        return party;
    }

    private static DateTime? DateTimeOf(XElement? container)
        => Date(container?.Element(Udt + "DateTimeString").Value() ?? container?.Element(Udt + "DateString").Value()
                ?? container?.Element(Qdt + "DateTimeString").Value());

    private static InvoiceLine Line(XElement item, bool extendedProfile)
    {
        var line = new InvoiceLine();
        if (extendedProfile) line.Extended = LineExtension(item);
        var doc = item.Element(Ram + "AssociatedDocumentLineDocument");
        line.Id = doc?.Element(Ram + "LineID").Value() ?? "";
        line.Note = doc?.Element(Ram + "IncludedNote")?.Element(Ram + "Content").Value();

        var product = item.Element(Ram + "SpecifiedTradeProduct");
        line.Item.StandardIdentifier = Id(product?.Element(Ram + "GlobalID"));
        line.Item.SellersIdentifier = product?.Element(Ram + "SellerAssignedID").Value();
        line.Item.BuyersIdentifier = product?.Element(Ram + "BuyerAssignedID").Value();
        line.Item.Name = product?.Element(Ram + "Name").Value() ?? "";
        line.Item.Description = product?.Element(Ram + "Description").Value();
        foreach (var c in product?.Elements(Ram + "ApplicableProductCharacteristic") ?? Enumerable.Empty<XElement>())
            line.Item.Attributes.Add(new ItemAttribute { TypeCode = c.Element(Ram + "TypeCode").Value(), TypeCodeListId = c.Element(Ram + "TypeCode").Attr("listID"), ValueMeasure = c.Element(Ram + "ValueMeasure").Decimal(), ValueMeasureUnitCode = c.Element(Ram + "ValueMeasure").Attr("unitCode"), Name = c.Element(Ram + "Description").Value() ?? "", Value = c.Element(Ram + "Value").Value() ?? "" });
        foreach (var c in product?.Elements(Ram + "DesignatedProductClassification") ?? Enumerable.Empty<XElement>())
        {
            var code = c.Element(Ram + "ClassCode");
            line.Item.Classifications.Add(new ItemClassification { ClassName = c.Element(Ram + "ClassName").Value(), Code = code.Value() ?? "", Scheme = code.Attr("listID") ?? "", SchemeVersion = code.Attr("listVersionID") });
        }
        line.Item.OriginCountryCode = product?.Element(Ram + "OriginTradeCountry")?.Element(Ram + "ID").Value();

        var agreement = item.Element(Ram + "SpecifiedLineTradeAgreement");
        line.OrderLineReference = agreement?.Element(Ram + "BuyerOrderReferencedDocument")?.Element(Ram + "LineID").Value();
        var gross = AppliedPrice(agreement, "GrossPriceProductTradePrice");
        if (gross is not null)
        {
            line.GrossPrice = gross.Element(Ram + "ChargeAmount").Decimal();
            line.PriceDiscount = gross.Element(Ram + "AppliedTradeAllowanceCharge")?.Element(Ram + "ActualAmount").Decimal();
        }
        var net = AppliedPrice(agreement, "NetPriceProductTradePrice");
        line.NetPrice = net?.Element(Ram + "ChargeAmount").Decimal() ?? 0m;
        var basis = net?.Element(Ram + "BasisQuantity") ?? gross?.Element(Ram + "BasisQuantity");
        if (basis is not null)
        {
            line.PriceBaseQuantity = basis.Decimal();
            line.PriceBaseQuantityUnitCode = basis.Attr("unitCode");
        }

        var billed = item.Element(Ram + "SpecifiedLineTradeDelivery")?.Element(Ram + "BilledQuantity");
        line.Quantity = billed.Decimal() ?? 0m;
        line.UnitCode = billed.Attr("unitCode") ?? UnitCode.One;
        if (line.PriceBaseQuantityUnitCode == line.UnitCode) line.PriceBaseQuantityUnitCode = null;

        var settlement = item.Element(Ram + "SpecifiedLineTradeSettlement");
        var tax = settlement?.Element(Ram + "ApplicableTradeTax");
        line.VatCategory = Category(tax?.Element(Ram + "CategoryCode").Value());
        line.VatRate = tax?.Element(Ram + "RateApplicablePercent").Decimal();
        line.Period = Period(settlement?.Element(Ram + "BillingSpecifiedPeriod"));
        foreach (var ac in settlement?.Elements(Ram + "SpecifiedTradeAllowanceCharge") ?? Enumerable.Empty<XElement>())
            line.AllowancesAndCharges.Add(AllowanceCharge(ac));
        foreach (var r in settlement?.Elements(Ram + "AdditionalReferencedDocument") ?? Enumerable.Empty<XElement>())
        {
            if (r.Element(Ram + "TypeCode").Value() == "130")
                line.ObjectIdentifier = new SchemedIdentifier(r.Element(Ram + "IssuerAssignedID").Value() ?? "", r.Element(Ram + "ReferenceTypeCode").Value());
        }
        line.BuyerAccountingReference = settlement?.Element(Ram + "ReceivableSpecifiedTradeAccountingAccount")?.Element(Ram + "ID").Value();
        return line;
    }

    private static LineDocumentReference? LineReference(XElement? e)
        => e is null ? null : new LineDocumentReference { Number = e.Element(Ram + "IssuerAssignedID").Value(), LineId = e.Element(Ram + "LineID").Value(), Date = ReferenceDate(e) };

    private static DeliveryTerms? DeliveryTermsOf(XElement? terms)
    {
        if (terms is null) return null;
        var location = terms.Element(Ram + "RelevantTradeLocation");
        return new DeliveryTerms
        {
            Code = terms.Element(Ram + "DeliveryTypeCode").Value() ?? "",
            LocationCountryCode = location?.Element(Ram + "CountryID").Value(),
            LocationName = location?.Element(Ram + "Name").Value(),
        };
    }

    private static InvoiceLineExtension LineExtension(XElement item)
    {
        var doc = item.Element(Ram + "AssociatedDocumentLineDocument");
        var note = doc?.Element(Ram + "IncludedNote");
        var product = item.Element(Ram + "SpecifiedTradeProduct");
        var agreement = item.Element(Ram + "SpecifiedLineTradeAgreement");
        var order = agreement?.Element(Ram + "BuyerOrderReferencedDocument");
        var net = AppliedPrice(agreement, "NetPriceProductTradePrice");
        var gross = AppliedPrice(agreement, "GrossPriceProductTradePrice");
        var effective = agreement?.Element(Ram + "EffectiveNetProductTradePrice");
        var delivery = item.Element(Ram + "SpecifiedLineTradeDelivery");
        var settlement = item.Element(Ram + "SpecifiedLineTradeSettlement");
        var tax = settlement?.Element(Ram + "ApplicableTradeTax");
        var sum = settlement?.Element(Ram + "SpecifiedTradeSettlementLineMonetarySummation");
        var precedingLines = settlement?.Elements(Ram + "InvoiceReferencedDocument").ToList() ?? new();
        var preceding = precedingLines.FirstOrDefault();
        var vatTotals = sum?.Elements(Ram + "TaxTotalAmount").ToList() ?? new();
        var x = new InvoiceLineExtension
        {
            ParentLineId = doc?.Element(Ram + "ParentLineID").Value(),
            LineStatusCode = doc?.Element(Ram + "LineStatusCode").Value(),
            LineStatusReasonCode = doc?.Element(Ram + "LineStatusReasonCode").Value(),
            NoteContentCode = note?.Element(Ram + "ContentCode").Value(),
            NoteSubjectCode = note?.Element(Ram + "SubjectCode").Value(),
            ItemIdentifier = product?.Element(Ram + "ID").Value(),
            IndustryAssignedIdentifier = product?.Element(Ram + "IndustryAssignedID").Value(),
            ModelIdentifier = product?.Element(Ram + "ModelID").Value(),
            BrandName = product?.Element(Ram + "BrandName").Value(),
            ModelName = product?.Element(Ram + "ModelName").Value(),
            Manufacturer = ExtendedPartyOf(product?.Element(Ram + "ManufacturerTradeParty")),
            DeliveryTerms = DeliveryTermsOf(agreement?.Element(Ram + "ApplicableTradeDeliveryTerms")),
            SalesOrder = LineReference(agreement?.Element(Ram + "SellerOrderReferencedDocument")),
            PurchaseOrderNumber = order?.Element(Ram + "IssuerAssignedID").Value(),
            PurchaseOrderDate = ReferenceDate(order),
            Quotation = LineReference(agreement?.Element(Ram + "QuotationReferencedDocument")),
            Contract = LineReference(agreement?.Element(Ram + "ContractReferencedDocument")),
            NetPriceIncludedTax = net?.Element(Ram + "IncludedTradeTax") is { } included ? ExtendedTaxOf(included) : null,
            GrossPriceIncludingTax = gross?.Element(Ram + "IncludedTradeTax")?.Element(Ram + "GrandTotalAmount").Decimal(),
            EffectiveNetPrice = effective?.Element(Ram + "ChargeAmount").Decimal(),
            EffectiveNetPriceBaseQuantity = effective?.Element(Ram + "BasisQuantity").Decimal(),
            EffectiveNetPriceBaseQuantityUnitCode = effective?.Element(Ram + "BasisQuantity").Attr("unitCode"),
            ItemSeller = ExtendedPartyOf(agreement?.Element(Ram + "ItemSellerTradeParty")),
            ChargeFreeQuantity = delivery?.Element(Ram + "ChargeFreeQuantity").Decimal(),
            ChargeFreeQuantityUnitCode = delivery?.Element(Ram + "ChargeFreeQuantity").Attr("unitCode"),
            PackageQuantity = delivery?.Element(Ram + "PackageQuantity").Decimal(),
            PackageQuantityUnitCode = delivery?.Element(Ram + "PackageQuantity").Attr("unitCode"),
            PerPackageUnitQuantity = delivery?.Element(Ram + "PerPackageUnitQuantity").Decimal(),
            PerPackageUnitCode = delivery?.Element(Ram + "PerPackageUnitQuantity").Attr("unitCode"),
            ShipTo = ExtendedPartyOf(delivery?.Element(Ram + "ShipToTradeParty")),
            UltimateShipTo = ExtendedPartyOf(delivery?.Element(Ram + "UltimateShipToTradeParty")),
            DeliveryDate = DateTimeOf(delivery?.Element(Ram + "ActualDeliverySupplyChainEvent")?.Element(Ram + "OccurrenceDateTime")),
            DespatchAdvice = LineReference(delivery?.Element(Ram + "DespatchAdviceReferencedDocument")),
            ReceivingAdvice = LineReference(delivery?.Element(Ram + "ReceivingAdviceReferencedDocument")),
            DeliveryNote = LineReference(delivery?.Element(Ram + "DeliveryNoteReferencedDocument")),
            VatAmount = tax?.Element(Ram + "CalculatedAmount").Decimal(),
            VatExemptionReason = tax?.Element(Ram + "ExemptionReason").Value(),
            VatExemptionReasonCode = tax?.Element(Ram + "ExemptionReasonCode").Value(),
            VatPointDateCode = tax?.Element(Ram + "DueDateTypeCode").Value(),
            ChargeTotal = sum?.Element(Ram + "ChargeTotalAmount").Decimal(),
            AllowanceTotal = sum?.Element(Ram + "AllowanceTotalAmount").Decimal(),
            VatTotal = vatTotals.ElementAtOrDefault(0).Decimal(),
            VatTotalCurrency = vatTotals.ElementAtOrDefault(0).Attr("currencyID"),
            VatTotalInTaxCurrency = vatTotals.ElementAtOrDefault(1).Decimal(),
            VatTotalInTaxCurrencyCode = vatTotals.ElementAtOrDefault(1).Attr("currencyID"),
            GrandTotal = sum?.Element(Ram + "GrandTotalAmount").Decimal(),
            AllowanceChargeTotal = sum?.Element(Ram + "TotalAllowanceChargeAmount").Decimal(),
            PrecedingInvoice = LineReference(preceding),
            PrecedingInvoiceTypeCode = preceding?.Element(Ram + "TypeCode").Value(),
            AccountingTypeCode = settlement?.Element(Ram + "ReceivableSpecifiedTradeAccountingAccount")?.Element(Ram + "TypeCode").Value(),
        };
        foreach (var batch in product?.Elements(Ram + "BatchID") ?? Enumerable.Empty<XElement>())
            if (batch.Value() is { } value) x.BatchIdentifiers.Add(value);
        foreach (var instance in product?.Elements(Ram + "IndividualTradeProductInstance") ?? Enumerable.Empty<XElement>())
            x.ProductInstances.Add(new ProductInstance { BatchIdentifier = instance.Element(Ram + "BatchID").Value(), SerialNumber = instance.Element(Ram + "SupplierAssignedSerialID").Value() });
        foreach (var p in product?.Elements(Ram + "IncludedReferencedProduct") ?? Enumerable.Empty<XElement>())
        {
            var includedProduct = new IncludedProduct
            {
                Identifier = p.Element(Ram + "ID").Value(),
                SellersIdentifier = p.Element(Ram + "SellerAssignedID").Value(),
                BuyersIdentifier = p.Element(Ram + "BuyerAssignedID").Value(),
                IndustryAssignedIdentifier = p.Element(Ram + "IndustryAssignedID").Value(),
                Name = p.Element(Ram + "Name").Value() ?? "",
                Description = p.Element(Ram + "Description").Value(),
                Quantity = p.Element(Ram + "UnitQuantity").Decimal(),
                QuantityUnitCode = p.Element(Ram + "UnitQuantity").Attr("unitCode"),
            };
            foreach (var id in p.Elements(Ram + "GlobalID")) includedProduct.GlobalIdentifiers.Add(Id(id)!);
            x.IncludedProducts.Add(includedProduct);
        }
        foreach (var r in agreement?.Elements(Ram + "AdditionalReferencedDocument") ?? Enumerable.Empty<XElement>())
        {
            var attachment = r.Element(Ram + "AttachmentBinaryObject");
            x.SupportingDocuments.Add(new LineSupportingDocument
            {
                Number = r.Element(Ram + "IssuerAssignedID").Value() ?? "",
                ExternalLocation = r.Element(Ram + "URIID").Value(),
                LineId = r.Element(Ram + "LineID").Value(),
                TypeCode = r.Element(Ram + "TypeCode").Value() ?? "",
                Description = r.Element(Ram + "Name").Value(),
                Content = attachment.Value() is { } b64 ? Convert.FromBase64String(b64) : null,
                MimeCode = attachment.Attr("mimeCode"),
                FileName = attachment.Attr("filename"),
                ReferenceTypeCode = r.Element(Ram + "ReferenceTypeCode").Value(),
                Date = ReferenceDate(r),
            });
        }
        foreach (var ac in gross?.Elements(Ram + "AppliedTradeAllowanceCharge") ?? Enumerable.Empty<XElement>())
            if (ac.Element(Ram + "CalculationPercent") is not null || ac.Element(Ram + "BasisAmount") is not null || ac.Element(Ram + "Reason") is not null || ac.Element(Ram + "ReasonCode") is not null
                || ac.Element(Ram + "CategoryTradeTax") is not null
                || Truthy(ac.Element(Ram + "ChargeIndicator")?.Element(Udt + "Indicator").Value()))
                x.GrossPriceAllowancesAndCharges.Add(AllowanceCharge(ac));
        foreach (var r in agreement?.Elements(Ram + "UltimateCustomerOrderReferencedDocument") ?? Enumerable.Empty<XElement>())
            x.UltimateCustomerOrders.Add(LineReference(r)!);
        x.OtherGrossPrices.AddRange(TypedPrices(agreement, "GrossPriceProductTradePrice"));
        x.OtherNetPrices.AddRange(TypedPrices(agreement, "NetPriceProductTradePrice"));
        foreach (var r in precedingLines.Skip(1))
            x.FurtherPrecedingInvoices.Add(new LinePrecedingInvoice { Reference = LineReference(r)!, TypeCode = r.Element(Ram + "TypeCode").Value() });
        return x;
    }

    /// <summary>The price without a type code; EXTENDED can list old and new prices around it (BR-FXEXT-13, BR-FXEXT-14).</summary>
    private static XElement? AppliedPrice(XElement? agreement, string element)
        => agreement?.Elements(Ram + element).FirstOrDefault(p => p.Element(Ram + "TypeCode") is null);

    private static IEnumerable<TypedPrice> TypedPrices(XElement? agreement, string element)
    {
        foreach (var e in agreement?.Elements(Ram + element) ?? Enumerable.Empty<XElement>())
        {
            if (e.Element(Ram + "TypeCode") is not { } type) continue;
            var price = new TypedPrice
            {
                TypeCode = type.Value() ?? "",
                Amount = e.Element(Ram + "ChargeAmount").Decimal() ?? 0m,
                BaseQuantity = e.Element(Ram + "BasisQuantity").Decimal(),
                BaseQuantityUnitCode = e.Element(Ram + "BasisQuantity").Attr("unitCode"),
                IncludedTax = e.Element(Ram + "IncludedTradeTax") is { } tax ? ExtendedTaxOf(tax) : null,
            };
            price.AllowancesAndCharges.AddRange(e.Elements(Ram + "AppliedTradeAllowanceCharge").Select(AllowanceCharge));
            yield return price;
        }
    }

    private static Period? Period(XElement? e)
    {
        if (e is null) return null;
        return new Period(DateTimeOf(e.Element(Ram + "StartDateTime")), DateTimeOf(e.Element(Ram + "EndDateTime")));
    }

    private static AllowanceCharge AllowanceCharge(XElement e)
    {
        var tax = e.Element(Ram + "CategoryTradeTax");
        return new AllowanceCharge
        {
            IsCharge = Truthy(e.Element(Ram + "ChargeIndicator")?.Element(Udt + "Indicator").Value()),
            Percentage = e.Element(Ram + "CalculationPercent").Decimal(),
            BaseAmount = e.Element(Ram + "BasisAmount").Decimal(),
            Amount = e.Element(Ram + "ActualAmount").Decimal(),
            ReasonCode = e.Element(Ram + "ReasonCode").Value(),
            ReasonCodeListId = e.Element(Ram + "ReasonCode").Attr("listID"),
            Reason = e.Element(Ram + "Reason").Value(),
            VatCategory = Category(tax?.Element(Ram + "CategoryCode").Value()),
            VatRate = tax?.Element(Ram + "RateApplicablePercent").Decimal(),
            SequenceNumber = e.Element(Ram + "SequenceNumeric").Decimal(),
            BaseQuantity = e.Element(Ram + "BasisQuantity").Decimal(),
            BaseQuantityUnitCode = e.Element(Ram + "BasisQuantity").Attr("unitCode"),
            ExemptionReason = tax?.Element(Ram + "ExemptionReason").Value(),
            ExemptionReasonCode = tax?.Element(Ram + "ExemptionReasonCode").Value(),
            AmountIncludingTax = tax?.Element(Ram + "GrandTotalAmount").Decimal(),
        };
    }

    private static void Agreement(Invoice inv, XElement? a)
    {
        if (a is null) return;
        inv.BuyerReference = a.Element(Ram + "BuyerReference").Value();
        inv.Seller = Party(a.Element(Ram + "SellerTradeParty"));
        inv.Buyer = Party(a.Element(Ram + "BuyerTradeParty"));
        if (a.Element(Ram + "SellerTaxRepresentativeTradeParty") is { } rep)
        {
            inv.SellerTaxRepresentative = new TaxRepresentative
            {
                Name = rep.Element(Ram + "Name").Value() ?? "",
                Address = Address(rep.Element(Ram + "PostalTradeAddress")),
                VatIdentifier = rep.Elements(Ram + "SpecifiedTaxRegistration").Select(t => t.Element(Ram + "ID"))
                    .FirstOrDefault(i => i.Attr("schemeID") == "VA").Value() ?? "",
            };
        }
        inv.SalesOrderReference = a.Element(Ram + "SellerOrderReferencedDocument")?.Element(Ram + "IssuerAssignedID").Value();
        inv.PurchaseOrderReference = a.Element(Ram + "BuyerOrderReferencedDocument")?.Element(Ram + "IssuerAssignedID").Value();
        inv.ContractReference = a.Element(Ram + "ContractReferencedDocument")?.Element(Ram + "IssuerAssignedID").Value();
        foreach (var r in a.Elements(Ram + "AdditionalReferencedDocument"))
        {
            string? id = r.Element(Ram + "IssuerAssignedID").Value();
            switch (r.Element(Ram + "TypeCode").Value())
            {
                case "50":
                    inv.TenderOrLotReference = id;
                    break;
                case "130":
                    inv.InvoicedObjectIdentifier = new SchemedIdentifier(id ?? "", r.Element(Ram + "ReferenceTypeCode").Value());
                    break;
                default:
                    var att = r.Element(Ram + "AttachmentBinaryObject");
                    inv.SupportingDocuments.Add(new SupportingDocument
                    {
                        Reference = id ?? "",
                        ExternalLocation = r.Element(Ram + "URIID").Value(),
                        Description = r.Element(Ram + "Name").Value(),
                        Content = att.Value() is { } b64 ? Convert.FromBase64String(b64) : null,
                        MimeCode = att.Attr("mimeCode"),
                        FileName = att.Attr("filename"),
                        IssueDate = ReferenceDate(r),
                    });
                    break;
            }
        }
        var project = a.Element(Ram + "SpecifiedProcuringProject");
        inv.ProjectReference = project?.Element(Ram + "ID").Value();
        string? projectName = project?.Element(Ram + "Name").Value();
        inv.ProjectName = projectName == CiiWriter.DefaultProjectName ? null : projectName;
    }

    private static Party Party(XElement? e)
    {
        var p = new Party();
        if (e is null) return p;
        foreach (var id in e.Elements(Ram + "ID")) p.Identifiers.Add(new SchemedIdentifier(id.Value() ?? ""));
        foreach (var id in e.Elements(Ram + "GlobalID")) p.Identifiers.Add(new SchemedIdentifier(id.Value() ?? "", id.Attr("schemeID")));
        p.Name = e.Element(Ram + "Name").Value() ?? "";
        p.AdditionalLegalInformation = e.Element(Ram + "Description").Value();
        var legal = e.Element(Ram + "SpecifiedLegalOrganization");
        p.LegalRegistrationIdentifier = Id(legal?.Element(Ram + "ID"));
        p.TradingName = legal?.Element(Ram + "TradingBusinessName").Value();
        p.RoleCode = e.Element(Ram + "RoleCode").Value();
        if (legal?.Element(Ram + "PostalTradeAddress") is { } legalAddress) p.LegalAddress = Address(legalAddress);
        var contacts = e.Elements(Ram + "DefinedTradeContact").Select(ContactOf).ToList();
        p.Contact = contacts.FirstOrDefault();
        p.AdditionalContacts.AddRange(contacts.Skip(1));
        p.Address = Address(e.Element(Ram + "PostalTradeAddress"));
        p.ElectronicAddress = Id(e.Element(Ram + "URIUniversalCommunication")?.Element(Ram + "URIID"));
        foreach (var t in e.Elements(Ram + "SpecifiedTaxRegistration").Select(t => t.Element(Ram + "ID")))
        {
            if (t.Attr("schemeID") == "VA") p.VatIdentifier = t.Value();
            else if (t.Attr("schemeID") == "FC") p.TaxRegistrationIdentifier = t.Value();
        }
        return p;
    }

    private static PostalAddress Address(XElement? e) => new()
    {
        PostCode = e?.Element(Ram + "PostcodeCode").Value(),
        Line1 = e?.Element(Ram + "LineOne").Value(),
        Line2 = e?.Element(Ram + "LineTwo").Value(),
        Line3 = e?.Element(Ram + "LineThree").Value(),
        City = e?.Element(Ram + "CityName").Value(),
        CountryCode = e?.Element(Ram + "CountryID").Value() ?? "",
        CountrySubdivision = e?.Element(Ram + "CountrySubDivisionName").Value(),
    };

    private static void Delivery(Invoice inv, XElement? d)
    {
        if (d is null) return;
        var shipTo = d.Element(Ram + "ShipToTradeParty");
        var date = DateTimeOf(d.Element(Ram + "ActualDeliverySupplyChainEvent")?.Element(Ram + "OccurrenceDateTime"));
        if (shipTo is not null || date is not null)
        {
            var info = new DeliveryInformation { ActualDeliveryDate = date };
            if (shipTo is not null)
            {
                info.PartyName = shipTo.Element(Ram + "Name").Value();
                info.LocationIdentifier = Id(shipTo.Element(Ram + "GlobalID")) ?? Id(shipTo.Element(Ram + "ID"));
                if (shipTo.Element(Ram + "PostalTradeAddress") is { } addr) info.Address = Address(addr);
            }
            inv.Delivery = info;
        }
        inv.DespatchAdviceReference = d.Element(Ram + "DespatchAdviceReferencedDocument")?.Element(Ram + "IssuerAssignedID").Value();
        inv.ReceivingAdviceReference = d.Element(Ram + "ReceivingAdviceReferencedDocument")?.Element(Ram + "IssuerAssignedID").Value();
    }

    private static StatedTotals Settlement(Invoice inv, XElement? s)
    {
        var stated = new StatedTotals();
        if (s is null) return stated;

        if (s.Element(Ram + "CreditorReferenceID").Value() is { } creditor) EnsureDirectDebit(inv).CreditorIdentifier = creditor;
        if (s.Element(Ram + "PaymentReference").Value() is { } reference) EnsurePayment(inv).RemittanceInformation = reference;
        inv.TaxCurrency = s.Element(Ram + "TaxCurrencyCode").Value();
        inv.Currency = s.Element(Ram + "InvoiceCurrencyCode").Value() ?? "EUR";

        if (s.Element(Ram + "PayeeTradeParty") is { } payee)
        {
            inv.Payee = new Payee
            {
                Name = payee.Element(Ram + "Name").Value() ?? "",
                Identifier = Id(payee.Element(Ram + "GlobalID")) ?? Id(payee.Element(Ram + "ID")),
                LegalRegistrationIdentifier = Id(payee.Element(Ram + "SpecifiedLegalOrganization")?.Element(Ram + "ID")),
            };
        }

        foreach (var means in s.Elements(Ram + "SpecifiedTradeSettlementPaymentMeans"))
        {
            var pay = EnsurePayment(inv);
            pay.MeansCode = means.Element(Ram + "TypeCode").Value() ?? pay.MeansCode;
            pay.MeansText = means.Element(Ram + "Information").Value() ?? pay.MeansText;
            if (means.Element(Ram + "ApplicableTradeSettlementFinancialCard") is { } card)
                pay.Card = new PaymentCard { PrimaryAccountNumber = card.Element(Ram + "ID").Value() ?? "", HolderName = card.Element(Ram + "CardholderName").Value() };
            if (means.Element(Ram + "PayerPartyDebtorFinancialAccount")?.Element(Ram + "AccountName").Value() is { } debtorName)
                EnsureDirectDebit(inv).DebitedAccountName = debtorName;
            if (means.Element(Ram + "PayerSpecifiedDebtorFinancialInstitution")?.Element(Ram + "BICID").Value() is { } debtorBic)
                EnsureDirectDebit(inv).DebitedServiceProviderIdentifier = debtorBic;
            if (means.Element(Ram + "PayerPartyDebtorFinancialAccount")?.Element(Ram + "IBANID").Value() is { } debtor)
                EnsureDirectDebit(inv).DebitedAccountIdentifier = debtor;
            if (means.Element(Ram + "PayeePartyCreditorFinancialAccount") is { } account)
            {
                pay.CreditTransfers.Add(new CreditTransferAccount
                {
                    AccountIdentifier = account.Element(Ram + "IBANID").Value() ?? account.Element(Ram + "ProprietaryID").Value() ?? "",
                    AccountName = account.Element(Ram + "AccountName").Value(),
                    ServiceProviderIdentifier = means.Element(Ram + "PayeeSpecifiedCreditorFinancialInstitution")?.Element(Ram + "BICID").Value()
                        ?? means.Element(Ram + "PayeeSpecifiedDebtorFinancialInstitution")?.Element(Ram + "BICID").Value(),
                });
            }
        }

        foreach (var tax in s.Elements(Ram + "ApplicableTradeTax"))
        {
            var category = Category(tax.Element(Ram + "CategoryCode").Value());
            string? reason = tax.Element(Ram + "ExemptionReason").Value();
            string? code = tax.Element(Ram + "ExemptionReasonCode").Value();
            if ((reason is not null || code is not null) && inv.VatExemptions.All(x => x.Category != category))
                inv.VatExemptions.Add(new VatExemption { Category = category, Reason = reason, ReasonCode = code });
            inv.TaxPointDate ??= Date(tax.Element(Ram + "TaxPointDate")?.Element(Udt + "DateString").Value());
            inv.TaxPointDateCode ??= tax.Element(Ram + "DueDateTypeCode").Value();
        }

        inv.InvoicingPeriod = Period(s.Element(Ram + "BillingSpecifiedPeriod"));
        foreach (var ac in s.Elements(Ram + "SpecifiedTradeAllowanceCharge"))
            inv.AllowancesAndCharges.Add(AllowanceCharge(ac));

        foreach (var terms in s.Elements(Ram + "SpecifiedTradePaymentTerms"))
        {
            if (terms.Element(Ram + "Description") is { } description && !string.IsNullOrWhiteSpace(description.Value))
                ApplyPaymentTerms(inv, description.Value);
            inv.DueDate ??= DateTimeOf(terms.Element(Ram + "DueDateDateTime"));
            if (terms.Element(Ram + "DirectDebitMandateID").Value() is { } mandate) EnsureDirectDebit(inv).MandateReference = mandate;
        }

        var sum = s.Element(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation");
        stated.LineNetTotal = sum?.Element(Ram + "LineTotalAmount").Decimal();
        stated.ChargeTotal = sum?.Element(Ram + "ChargeTotalAmount").Decimal();
        stated.AllowanceTotal = sum?.Element(Ram + "AllowanceTotalAmount").Decimal();
        stated.TaxExclusiveAmount = sum?.Element(Ram + "TaxBasisTotalAmount").Decimal();
        foreach (var t in sum?.Elements(Ram + "TaxTotalAmount") ?? Enumerable.Empty<XElement>())
        {
            if (t.Attr("currencyID") is { } cur && inv.TaxCurrency is not null && cur == inv.TaxCurrency && cur != inv.Currency)
                inv.VatTotalInTaxCurrency = t.Decimal();
            else
                stated.VatTotal = t.Decimal();
        }
        inv.RoundingAmount = sum?.Element(Ram + "RoundingAmount").Decimal();
        stated.TaxInclusiveAmount = sum?.Element(Ram + "GrandTotalAmount").Decimal();
        inv.PrepaidAmount = sum?.Element(Ram + "TotalPrepaidAmount").Decimal();
        stated.AmountDue = sum?.Element(Ram + "DuePayableAmount").Decimal();

        foreach (var r in s.Elements(Ram + "InvoiceReferencedDocument"))
        {
            inv.PrecedingInvoices.Add(new PrecedingInvoiceReference
            {
                Number = r.Element(Ram + "IssuerAssignedID").Value() ?? "",
                IssueDate = Date(r.Element(Ram + "FormattedIssueDateTime")?.Element(Qdt + "DateTimeString").Value()),
                TypeCode = r.Element(Ram + "TypeCode").Value(),
            });
        }
        inv.BuyerAccountingReference = s.Element(Ram + "ReceivableSpecifiedTradeAccountingAccount")?.Element(Ram + "ID").Value();
        return stated;
    }
}
