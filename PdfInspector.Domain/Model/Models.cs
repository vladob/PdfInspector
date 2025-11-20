using PdfInspector.Domain.Converters;
using System.ComponentModel;
using System.Drawing;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain.Model
{
    using RectF = System.Drawing.RectangleF;

    public record VectorRect(float Left, float Bottom, float Right, float Top, bool Filled, bool Stroked, int Page);

    public interface IPdfGeometryExtractor
    {
        IReadOnlyList<TextSpan> CaptureTextSpans(int? page = null);
        IReadOnlyList<VectorRect> GetRectangles(int? page = null);
    }

    public record TextSpanOld(string Text, float Left, float Bottom, float Right, float Top, int Page);

    /// <summary>
    /// Represents a raw chunk of text extracted from the PDF stream.
    /// </summary>
    public record TextSpan(
        string Text,
        PdfRect Rect,        // Use your existing PdfRect class (Left, Top, Width, Height)
        string FontName,
        float FontSize,
        float Baseline,     // CRITICAL: Used for precise line merging
        PathStyle Style,     // Reusing PathStyle for color info
        int PageNumber       // Kept for context
    );

    public enum ShapeKind
    {
        LineH,
        LineV,
        Rectangle,
        Polyline,
        Undefined
    }

    public record CapturedShapeOld(
        int Page,
        ShapeKind Kind,
        RectF Bounds,
        bool? Visible,
        float LineWidth,
        List<PathSegment> Segments
    );

    public record CapturedShape(
        ShapeKind Kind,
        List<PathSegment> Segments,
        PdfRect Rect,   // Bounding Box
        PathStyle Style // Colors, Thickness, Fill status
    );

    public class PdfRect(float left, float top, float right, float bottom)
    {
        public float Left { get; set; } = left;
        public float Top { get; set; } = top;
        public float Right { get; set; } = right;
        public float Bottom { get; set; } = bottom;

        public float Width => Right - Left;

        public float Height => Top - Bottom;
    }

    public enum PathOperation
    {
        MoveTo,     // m
        LineTo,     // l
        CurveTo,    // c (cubic Bezier)
        ClosePath,  // h
        Rect,       // re
        Unknown
    }

    public record PathSegmentOld(
        PathOperation Op,
        float X1, float Y1,
        float? X2 = null,
        float? Y2 = null,
        float? X3 = null,
        float? Y3 = null,
        bool? Fill = null,
        float? H = null,
        float? W = null,
        float? LineWidth = null,
        bool? Stroke = null,
        float? X = null,
        float? Y = null
    );

    public record PathSegment(
        PathOperation Op,
        List<PointF> Points
    );



    public record PathStyleOld(
        float LineWidth,
        bool? Stroke,
        bool? Fill,
        float[] DashArray,
        float DashPhase
    );

    public record PathStyle(
        float LineWidth,
        string StrokeColor, // e.g. "#000000"
        string FillColor    // e.g. "None" or "#FFFFFF"
    );

    public class PathShape
    {
        public int Page { get; init; }
        public List<PathSegment> Segments { get; } = [];
        //public PathStyle Style { get; init; } = new PathStyle(1f, true, false, [], 0f);
        public PathStyle Style { get; init; } = new PathStyle(1f, "#000000", "None");
    }

    public record DetectedRect(
        int Page, 
        float Left, 
        float Top, 
        float Right, 
        float Bottom, 
        float LineWidth
    );

    public class Element
    {
        [JsonIgnore]
        public PdfTemplate? OwnerTemplate { get; set; } 

        [Category("Misc"), JsonPropertyName("name")] public string Name { get; set; } = "";

        [Category("Misc"), JsonPropertyName("type")] public ElementType Type { get; set; }

        // geometry (PDF units)
        [Category("Location / size"), JsonPropertyName("left")] public float Left { get; set; }

        [Category("Location / size"), JsonPropertyName("top")] public float Top { get; set; }

        [Category("Location / size"), JsonPropertyName("right")] public float Right { get; set; }

        [Category("Location / size"), JsonPropertyName("bottom")] public float Bottom { get; set; }


        [Category("Location / size"), JsonPropertyName("baseline")]
        public float? Baseline { get; set; }

        [Browsable(false), JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
        
        [Category("Hierarchy"), DisplayName("ParentId"), Description("Parent container id for this element."), JsonPropertyName("parentId")]
        public string? ParentId { get; set; }

        [Browsable(false),JsonIgnore]
        public int PageNumber { get; set; }   // 1-based page index

        // Shown read-only as name
        [Category("Misc"), DisplayName("ParentName"), ReadOnly(true), JsonIgnore]
        public string? ParentName { get; set; }

        [JsonPropertyName("elements")]
        public List<Element> Children { get; set; } = [];

        [Category("Hierarchy"),DisplayName("Parent"), Description("Parent container for this element."), TypeConverter(typeof(ParentSelectorConverter)), JsonIgnore]
        public string Parent
        {
            get => string.IsNullOrEmpty(ParentName) ? "(none)" : ParentName!;
            set
            {
                //PdfTemplate? tpl = PdfTemplate.Current;
                if (OwnerTemplate == null) return;

                if (string.IsNullOrWhiteSpace(value) || value == "(none)")
                {
                    ParentId = null;
                    ParentName = null;
                    return;
                }

                List<Element> pageList = OwnerTemplate.ForPage(PageNumber);
                Element? parent = pageList.FirstOrDefault(p =>
                    p.Name == value && p.Type is ElementType.Section or ElementType.Table);

                if (parent != null)
                {
                    ParentId = parent.Id;
                    ParentName = parent.Name;
                }
                else
                {
                    ParentId = null;
                    ParentName = null;
                }
            }
        }

        // Read-only convenience
        [Category("Location & size"), ReadOnly(true), JsonIgnore]
        public float Width => Math.Abs(Right - Left);

        [Category("Location & size"), ReadOnly(true), JsonIgnore]
        public float Height => Math.Abs(Top - Bottom);

        // Props section
        [DisplayName("Props"), JsonPropertyName("props")]
        public ElementProps Props { get; set; } = new();
/*
        [JsonPropertyName("elements")]
        public List<Element> Elements { get; set; } = [];
*/
        [JsonIgnore]
        public bool IsSystemContainer { get; set; } = false;
        public RetrievalKind? Retrieval { get; set; } // optional metadata

        [Browsable(false), JsonIgnore]
        public bool BrandNew { get; set; } = true;

        public override string ToString() => $"{Type} '{Name}' (Page {PageNumber}) [{Left}, {Bottom}, {Right}, {Top}]";

        // Helpers
        public bool Contains(Element child) => child.Left >= Left && child.Right <= Right && child.Bottom >= Bottom && child.Top <= Top;
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]   // <= add this
    public class ElementProps
    {
        [Browsable(false), JsonIgnore] 
        public Element? Owner { get; set; }

        [Category("Props"), JsonPropertyName("columnIndex")] 
        public int? ColumnIndex { get; set; }
        
        [Category("Props"), JsonPropertyName("justification")]
        public string? Justification { get; set; } 

        [Category("Props"), JsonPropertyName("parseType")] 
        public string? ParseType { get; set; }

        [Category("Props"), JsonPropertyName("regex")] 
        public string? Regex { get; set; }

        // Anchors: store Ids internally but show names via TypeConverter
        [Category("Anchors"), DisplayName("Right of"),TypeConverter(typeof(AnchorConverter)), JsonPropertyName("anchorRightOfId")]
        public string? AnchorRightOfId { get; set; }

        [Category("Anchors"), DisplayName("Left of"),TypeConverter(typeof(AnchorConverter)), JsonPropertyName("anchorLeftOfId")]
        public string? AnchorLeftOfId { get; set; }

        [Category("Anchors"), DisplayName("Above of"),TypeConverter(typeof(AnchorConverter)), JsonPropertyName("anchorAboveOfId")]
        public string? AnchorAboveOfId { get; set; }

        [Category("Anchors"), DisplayName("Below of"),TypeConverter(typeof(AnchorConverter)), JsonPropertyName("anchorBelowOfId")]
        public string? AnchorBelowOfId { get; set; }
    }

    public class NormalizedVLine(string id, double left, double right, double bottom, double top)
    {
        public string OriginalId { get; } = id;         //public double X { get; }
        public double Left { get; } = left; public double Right { get; } = right; public double Bottom { get; } = bottom; public double Top { get; } = top;
        public bool Used { get; set; } = false;
    }

    public class NormalizedHLine(string id, double top, double bottom, double left, double right)
    {
        public string OriginalId { get; } = id;         //public double Y { get; }
        public double Top { get; } = top; public double Bottom { get; } = bottom; public double Left { get; } = left; public double Right { get; } = right;
        public bool Used { get; set; } = false;
    }

    /// <summary>
    /// Holds the decoded data from a PAY by Square QR code.
    /// </summary>
    public record PayBySquareData
    {
        public string? InvoiceID { get; init; }
        public string? NumberOfPayments { get; init; }
        public string? PaymentType { get; init; }
        public string? Amount { get; init; }
        public string? CurrencyCode { get; init; }
        public string? DueDate { get; init; }
        public string? VariableSymbol { get; init; }
        public string? ConstantSymbol { get; init; }
        public string? SpecificSymbol { get; init; }
        public string? PaymentNote { get; init; }
        public string? NumberOfAccounts { get; init; }
        public string? IBAN { get; init; }
        public string? BIC { get; init; }
    }

    /// <summary>
    /// Holds the decoded data from a QR Faktura (SID* or SQF*) string.
    /// </summary>
    public record QrFakturaData
    {
        /// <summary>
        /// Specification Identifier (e.g., "SID" for Czech, "SQF" for Slovak).
        /// </summary>
        public string? SID { get; init; }

        /// <summary>
        /// Specification version (e.g., "1.0").
        /// </summary>
        public string? Version { get; init; }

        /// <summary>
        /// Jednoznačný identifikátor dokladu (Invoice ID).
        /// </summary>
        public string? ID { get; init; }

        /// <summary>
        /// Dátum vystavenia dokladu (Date of Issue).
        /// </summary>
        public string? DD { get; init; }

        /// <summary>
        /// Celková čiastka k úhrade (Total Amount Due).
        /// </summary>
        public string? AM { get; init; }

        /// <summary>
        /// Textový popis fakturácie (Message/Description).
        /// </summary>
        public string? MSG { get; init; }

        /// <summary>
        /// Číslo objednávky (Order Number).
        /// </summary>
        public string? ON { get; init; }

        /// <summary>
        /// Variabilný symbol (Variable Symbol).
        /// </summary>
        public string? VS { get; init; }

        /// <summary>
        /// DIČ vystavovateľa (Issuer's Tax ID).
        /// </summary>
        public string? VII { get; init; }

        /// <summary>
        /// IČO vystavovateľa (Issuer's Business ID).
        /// </summary>
        public string? INI { get; init; }

        /// <summary>
        /// DIČ príjemcu (Recipient's Tax ID).
        /// </summary>
        public string? VIR { get; init; }

        /// <summary>
        /// IČO príjemcu (Recipient's Business ID).
        /// </summary>
        public string? INR { get; init; }

        /// <summary>
        /// Dátum uskutočnenia zdaniteľného plnenia (Date of Taxable Supply).
        /// </summary>
        public string? DUZP { get; init; }

        /// <summary>
        /// Datum povinnosti přiznat daň (Date of Tax Liability - from CZ spec).
        /// </summary>
        public string? DPPD { get; init; }

        /// <summary>
        /// Dátum splatnosti (Due Date).
        /// </summary>
        public string? DT { get; init; }

        /// <summary>
        /// Čiastka základu dane v základnej daňovej sadzbe (Base amount for main tax rate).
        /// </summary>
        public string? TB0 { get; init; }

        /// <summary>
        /// Čiastka dane v základnej daňovej sadzbe (Tax amount for main tax rate).
        /// </summary>
        public string? T0 { get; init; }

        /// <summary>
        /// Mena (Currency Code, e.g., "EUR" or "CZK").
        /// </summary>
        public string? CC { get; init; }

        /// <summary>
        /// Software, který doklad vytvořil (Creating Software ID - from CZ spec).
        /// </summary>
        public string? XSW { get; init; }

        /// <summary>
        /// A dictionary to hold any other fields not explicitly defined in the record.
        /// </summary>
        public IReadOnlyDictionary<string, string>? ExtraFields { get; init; }
    }

    /// <summary>
    /// Holds the decoded data from a Slovenian UPN QR code.
    /// </summary>
    public record UpnQrData
    {
        public string? PayerName { get; init; }
        public string? PayerAddress { get; init; }
        public string? PayerCity { get; init; }
        public string? Amount { get; init; }
        public string? Purpose { get; init; }
        public string? DueDate { get; init; }
        public string? PayeeIBAN { get; init; }
        public string? PayeeReference { get; init; }
        public string? PayeeName { get; init; }
        public string? PayeeAddress { get; init; }
        public string? PayeeCity { get; init; }
    }

    /// <summary>
    /// Represents a single scanned barcode, its raw text, 
    /// and its decoded, structured data.
    /// </summary>
    /// <summary>
    /// Represents a single scanned barcode.
    /// </summary>
    [JsonConverter(typeof(DecodedBarcodeConverter))] // <--- ADD THIS LINE
    public record DecodedBarcode
    {
        [JsonPropertyName("barcodetype")]
        public required string BarcodeType { get; init; }

        [JsonPropertyName("capturedText")]
        public required string CapturedText { get; init; }

        [JsonPropertyName("decoded")]
        public object? Decoded { get; init; }
    }

    public record ExtractionOptions
    {
        // --- Features (What to Extract) ---
        public bool ExtractAcroForm { get; set; } = true;
        public bool ExtractEmbeddedFiles { get; set; } = true; // ISDOC, etc.

        public bool ExtractTexts { get; set; } = true;
        public bool ExtractPaths { get; set; } = true;
        public bool ExtractImages { get; set; } = true; // Required for Barcodes
        public bool DecodeBarcodes { get; set; } = true;

        // --- Post-Processing (Optimization) ---
        public bool RemoveDuplicatePaths { get; set; } = true;
        public bool TreatThinRectanglesAsLines { get; set; } = true;
        public bool MergeCollinearLines { get; set; } = true;
        public bool FindClosedAreas { get; set; } = true;

        // --- Thresholds & Settings ---
        public float CollinearityTolerance { get; set; } = 1.0f; // Combined X/Y
        public float TextMergeGap { get; set; } = 3.5f; // Gap between letters to merge words

        // Max image size to process (avoids OOM on huge background images)
        public int MaxImagePixelWidth { get; set; } = 4000;
        public int MaxImagePixelHeight { get; set; } = 4000;

        // --- Other Settings ---

        public float MinimumRectangleWidth { get; set; } = 2.0f; // Minimum length to consider a line
        public float MinimumRectangleHeight { get; set; } = 2.0f; // Minimum height to consider a line

        public int IgnoreShapesWithMoreSegmentsThen { get; set; } = 5;
    }

    public record DebugPoints
    {
        public string kind = "";
        public int PathDataHash = 0;
        public int SubPathHash = 0;
        public int SegmentHash = 0;
        public int PointHash = 0;
        public float PointX = 0;
        public float PointY = 0;
    }
}
