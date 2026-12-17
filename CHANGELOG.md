# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.4.0] - 2026-12-17

### Added
- `Invoice.StatedVatAmounts`: the VAT amount an ERP has already posted for a VAT category and rate (BT-117). It replaces
  the calculated amount in the breakdown and in BT-110, BT-112 and BT-115, so the e-invoice equals the posted invoice when
  the ERP rounds in another way. The pre-flight check reports `BR-CO-17` when a stated amount is 1.00 or more off the
  calculated one, which is where the official artefacts reject it, or belongs to no VAT category and rate of the invoice.

### Fixed
- UBL with several credit transfer accounts (BG-17) writes the due date of a credit note (BT-9) and the payment means text
  (BT-82) only in the first `cac:PaymentMeans`. Every account carried its own copy before, which breaks UBL-SR-45 and
  UBL-SR-46. CII is unchanged: it repeats the code and the text in each payment means, as CII-SR-467 and CII-SR-468 expect.
  New samples with four accounts and with a two-account credit note go through KoSIT and Mustang.

## [1.3.0] - 2026-12-15

ZUGFeRD 2.6 / Factur-X 1.10 (published 2026-12-08, valid from 2027-01-04). XRechnung 3.0.2 and Peppol are unchanged.

### Added
- EXTENDED: old and new prices beside the applied price (`OtherGrossPrices`, `OtherNetPrices`, BT-X-617, BT-X-618), the
  effective net price (BT-X-623, BT-X-624), amounts including VAT on prices, allowances, charges, logistics charges and the
  VAT breakdown (BT-X-619 to BT-X-622, BT-X-625 to BT-X-630), several preceding invoices per line, and the code list of an
  item attribute type (BT-X-11-1). Written and read.
- `CodeList` lookups that take an `InvoiceProfile`.

### Changed
- The Factur-X profiles and EN 16931 are checked against the Factur-X 1.10 code lists, XRechnung and Peppol against the
  KoSIT lists as before. New in 1.10 are EAS 9960, ICD 0249 to 0251, currency STN, country SS and 18 VATEX-ES codes; gone
  are EAS 0219 and 0220, currency STD and country AN.
- EXTENDED accepts negative net and gross prices, and JSON and XML attachments.
- BR-AF-05 and BR-AG-05 are reported as BR-IG-05 and BR-IP-05 for the Factur-X profiles, as 1.10 names them.
- Validated with Mustang 2.27.0.

### Fixed
- The reader takes the price without a type code as the applied price. An EXTENDED invoice that lists an old or new price
  first was read with that price.

## [1.2.3] - 2026-12-06

### Added
- Pre-flight warnings for what receivers' validators flag beyond the business rules (Valitool VD-Valitool-160, 175
  and 71): `HIVE-03` when a seller, buyer or tax representative VAT identifier fails its country's check digits,
  `HIVE-04` when a Leitweg-ID (BT-49 scheme 0204, or an XRechnung BT-10 shaped like one) fails its MOD 97-10 check
  digits, `HIVE-05` when the seller gives neither BT-30 nor BT-33. Warnings only; no invoice is refused.
- `VatIdentifier.HasValidCheckDigits` and `LeitwegId.IsValid` / `LooksLike`.
- The hybrid PDF log names a carrier font that is not embedded and cannot be embedded afterwards (Type 1, such as
  the standard Helvetica): the PDF/A check fails for it, and before this nothing said why.

### Changed
- The samples and the README example use a buyer VAT identifier and Leitweg-ID with valid check digits.

## [1.2.2] - 2026-11-27

### Fixed
- `fx:Version` in the XMP metadata of a hybrid PDF is `1.0` for every profile. The XRECHNUNG level wrote `3.0`, which is
  not in the HybridDocumentVersion code list (Factur-X 1.09.2 BR-HYBRID-09, Fatal; BR-HYBRID-10: SHOULD be 1.0).

## [1.2.1] - 2026-11-26

### Added
- Pre-flight warning `PEPPOL-EN16931-R008` (BT-72, BT-80) when an invoice has no delivery content: no actual delivery
  date, no deliver-to party, location or address and no delivery references. CII has to write the header delivery
  element, and validators refuse it when it is empty (Mustang PEPPOL-EN16931-R008, Valitool VD-Valitool-168: a Factur-X
  invoice always gives the actual delivery date; an invoicing period does not replace it). Reported for EN 16931,
  XRechnung and Factur-X BASIC WL, BASIC and EXTENDED; not for MINIMUM and Peppol BIS (UBL writes no empty element).
  The writers are unchanged and never invent a date: set `Invoice.Delivery.ActualDeliveryDate`, for example to the end
  of the invoicing period.

## [1.2.0] - 2026-11-23

### Added
- `Contact.Department`: BT-41 / BT-56 as a department. CII writes `DepartmentName` next to `PersonName`; UBL has one
  element, which takes the name, else the department. BR-DE-5 accepts either.
- Factur-X MINIMUM writes BT-23 when set. `Invoice.BusinessProcess` has a default, so MINIMUM output now carries it unless it is
  set to null.
- Tests measure the writers against the KoSIT XRechnung model and each Factur-X schema. `eng/get-validators.sh` fetches them.

- Factur-X EXTENDED, first part: `Invoice.Extended` (`InvoiceExtension`, `ExtendedParty`) with the sales agent, buyer and seller tax representative,
  product end user, buyer agent, ship to, ultimate ship to, ship from, invoicer, invoicee, payee and payer; document name, language, copy and test indicators,
  contractual due date; delivery terms and transport mode; quotation, delivery note and ultimate customer order references and the dates of the other references.
  `Party`, `Contact`, `InvoiceNote`, `PrecedingInvoiceReference` and `SupportingDocument` gain their EXTENDED terms. Other profiles ignore all of it and the pre-flight
  check warns. `CiiReader` reads it back for EXTENDED documents.
- Factur-X EXTENDED, second part: tax currency exchange, VAT basis details, invoicing period description, logistics service charges, payment terms with partial payment,
  penalty, discount and payee, charges on behalf of a third party, advance payments, and the extra allowance, charge and direct debit fields. Under EXTENDED the logistics
  charges count as document level charges and third party charges add to the amount due; `InvoiceCalculator.Calculate(invoice, profile)` applies this.
- Factur-X EXTENDED, third part: `InvoiceLine.Extended` (`InvoiceLineExtension`) with sub-lines and line status, product details, manufacturer, included items, line parties,
  references, delivery terms, quantities, stated line totals, and the extra attribute and classification fields. Under EXTENDED a line whose status reason is not DETAIL is left out of the totals.

- Under EXTENDED a line, document level allowance or charge and EXTENDED tax without their own exemption reason take it from `Invoice.VatExemptions` (BR-FXEXT-*-08rev).
- `HybridPdfOptions.SubsetFonts`: fonts embedded from the system keep only the glyphs the carrier shows. Glyph ids stay, so content
  streams, CIDs and widths are untouched; composite glyphs keep their components; names get a subset tag.
- `FontSubsetter`: `Subset(program, glyphIds)` for one TrueType program and `SubsetEmbeddedFonts(document)` for every TrueType font
  a PDF embeds in full. Glyphs are collected from pages, form XObjects, tiling patterns, soft mask groups, Type3 glyph procedures and
  annotation appearances.

### Changed
- `CiiReader` fills `Contact.Department` from `DepartmentName`, which used to land in `Contact.Name` when there was no
  `PersonName`.
- `CiiReader` takes BT-86 from `PayeeSpecifiedDebtorFinancialInstitution` when the Creditor element has none.

### Fixed
- Factur-X BASIC and BASIC WL no longer write BT-7, BT-82, BG-18, BT-114 and BT-45; BASIC no longer writes the line level base and
  percentage (BT-137, BT-138, BT-142, BT-143). The official profile lists do not have them. The pre-flight check warns
  (`PROFILE-NOT-WRITTEN`) for each value left out, and the amount due excludes the rounding amount.
- Factur-X MINIMUM no longer writes the buyer VAT identifier (BT-48), which its official list does not have.

## [1.1.0] - 2026-10-23

### Added
- `Invoice.ProjectName`: the project name CII writes into `SpecifiedProcuringProject/Name` next
  to the project reference (BT-11). Before, that mandatory element always said "Project
  reference". EN 16931 has no business term for the name, so UBL leaves it out and the invoice
  stays the same EN 16931 invoice in both syntaxes. Reading a CII document fills it unless the
  name is the placeholder.

### Fixed
- `ReadResult.TotalsDiscrepancies()` formats amounts with the invariant culture. On a machine
  with a German culture it said "stated 2616,80" instead of "stated 2616.80".

### Security
- `Balsoft.Hive.EInvoice.Pdf` references System.Security.Cryptography.Pkcs 8.0.2. PDFsharp
  6.2.4 brings 8.0.1, which is affected by CVE-2026-84008 and CVE-2026-70162 (denial of
  service, published 2026-10-13).

### Changed
- Documentation and package description name the exact versions the test suite validates
  against: XRechnung 3.0.2 (KoSIT validator 1.6.3, configuration 2026-08-31) and
  ZUGFeRD 2.5.2 / Factur-X 1.09.2 (Mustang 2.26). The output is unchanged; CI passed against
  these versions on 2026-10-11.

## [1.0.0] - 2026-09-23

First stable release. The API of 0.1.0-preview.1 is unchanged; hybrid PDFs now repair the
carrier defects found on a live AX 2009 installation, verified with veraPDF.

### Added
- `HybridPdfOptions.RemoveTrailingNotdef` (default on): removes glyph 0 at the end of text
  strings in two-byte Identity fonts, which some ERP print engines emit for line breaks and
  PDF/A forbids (ISO 19005-3, 6.2.11.8). Nothing visible changes.

### Fixed
- Font embedding picks the bold or italic font file from the font descriptor (ForceBold,
  Italic flags, weight, italic angle) when the font name carries no style, as with AX 2009,
  which names its bold font plain "Arial". Wrong glyph widths (6.2.11.5) no longer occur.
- An embedded CIDFontType2 gets an explicit `/CIDToGIDMap /Identity` (6.2.11.3.2).

## [0.1.0-preview.1] - 2026-09-23

First public preview, published as `Balsoft.Hive.EInvoice` and `Balsoft.Hive.EInvoice.Pdf`
(the `Hive.` package prefix on nuget.org is reserved by another publisher).

### Added
- EN 16931 invoice model named after the business terms (BT/BG), with documentation per term.
- `InvoiceCalculator`: line net amounts, document totals and VAT breakdown per EN 16931,
  rounding per VAT category, allowances and charges on line and document level, prepaid and
  rounding amounts.
- `CiiWriter`: UN/CEFACT CII D16B for XRechnung 3.0, EN 16931 and the Factur-X / ZUGFeRD 2.5
  profiles MINIMUM, BASIC WL, BASIC and EXTENDED. XRechnung Skonto syntax for cash discounts.
- `InvoiceValidator`: pre-flight check of the EN 16931, VAT category, code list and XRechnung
  (BR-DE) rules, with the official rule identifiers.
- `CodeList`: the EN 16931 code lists, extracted from the official validation artefact.
- `UblWriter`: UBL 2.1 Invoice and CreditNote for XRechnung, EN 16931 and Peppol BIS 3.0.
- `CiiReader`, `UblReader`, `InvoiceReader`: read CII and UBL back into the model, with the
  stated totals and `TotalsDiscrepancies()` against the EN 16931 calculation.
- `Balsoft.Hive.EInvoice.Pdf`: `HybridPdf.Create` builds PDF/A-3b hybrid invoices (Factur-X XMP,
  generated sRGB output intent, associated file, missing TrueType fonts embedded from the
  system); `HybridPdf.ExtractXml` and `HybridPdf.ReadInvoice` read them.
- Test suite: 17 samples accepted by KoSIT as CII and UBL (XRechnung, EN 16931), by Mustang
  in the Factur-X profiles, hybrid PDFs accepted by veraPDF, byte-exact round trips through
  the readers, and 31 negative cases proving the pre-flight reports KoSIT's rule ids.
