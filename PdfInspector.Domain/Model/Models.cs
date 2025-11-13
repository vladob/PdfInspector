using System.ComponentModel;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain.Model
{
    using RectF = System.Drawing.RectangleF;

    public record VectorRect(float Left, float Bottom, float Right, float Top, bool Filled, bool Stroked, int Page);

    public interface IPdfGeometryExtractor
    {
        IReadOnlyList<TextSpan> GetTextSpans(string pdfPath, int? page = null);
        IReadOnlyList<VectorRect> GetRectangles(string pdfPath, int? page = null);
    }

    public record TextSpan(string Text, float Left, float Bottom, float Right, float Top, int Page);

    public enum ShapeKind
    {
        LineH,
        LineV,
        Rectangle,
        Polyline,
        Undefined
    }

    public record CapturedShape(
        int Page,
        ShapeKind Kind,
        RectF Bounds,
        bool? Visible,
        float LineWidth,
        List<PathSegment> Segments
    );

    public class PdfRect
    {
        public float Left { get; set; }
        public float Top { get; set; }
        public float Right { get; set; }
        public float Bottom { get; set; }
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
    public record PathSegment(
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

    public record PathStyle(
        float LineWidth,
        bool? Stroke,
        bool? Fill,
        float[] DashArray,
        float DashPhase
    );

    public class PathShape
    {
        public int Page { get; init; }
        public List<PathSegment> Segments { get; } = new();
        public PathStyle Style { get; init; } = new PathStyle(1f, true, false, Array.Empty<float>(), 0f);
    }

    public record DetectedRect(
        int Page, 
        float Left, 
        float Top, 
        float Right, 
        float Bottom, 
        float LineWidth
    );

    public class RectEntity
    {

        [Browsable(false)]
        public int PageNumber { get; set; }   // 1-based page index

        // geometry (PDF units)
        [Category("Location & size")] public float Top { get; set; }
        [Category("Location & size")] public float Left { get; set; }
        [Category("Location & size")] public float Bottom { get; set; }
        [Category("Location & size")] public float Right { get; set; }
        [Browsable(false)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
        [Category("Misc")] public string Name { get; set; } = "";
        [Category("Misc")] public RectType Type { get; set; }

        [Category("Hierarchy")]
        [DisplayName("ParentId")]
        [Description("Parent container id for this element.")]
        public string? ParentId { get; set; }


        // Shown read-only as name
        [Category("Misc"), DisplayName("ParentName"), ReadOnly(true)]
        public string? ParentName { get; set; }

        [Category("Hierarchy")]
        [DisplayName("Parent")]
        [Description("Parent container for this element.")]
        [TypeConverter(typeof(ParentSelectorConverter))]
        public string Parent
        {
            get => string.IsNullOrEmpty(ParentName) ? "(none)" : ParentName!;
            set
            {
                var tpl = TemplateModel.Current;
                if (tpl == null) return;

                if (string.IsNullOrWhiteSpace(value) || value == "(none)")
                {
                    ParentId = null;
                    ParentName = null;
                    return;
                }

                var pageList = tpl.ForPage(PageNumber);
                var parent = pageList.FirstOrDefault(p =>
                    p.Name == value && p.Type is RectType.Section or RectType.Table);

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
        [Category("Location & size"), ReadOnly(true)]
        public float Width => Math.Abs(Right - Left);

        [Category("Location & size"), ReadOnly(true)]
        public float Height => Math.Abs(Top - Bottom);

        [Category("Location & size")]
        public float? Baseline { get; set; }

        // Props section
        [DisplayName("Props")]
        public RectProps Props { get; set; } = new();

        [Browsable(false), JsonIgnore] public bool BrandNew { get; set; } = true;

        public bool IsSystemContainer { get; set; } = false;
        public RetrievalKind? Retrieval { get; set; } // optional metadata

        public override string ToString() =>
            $"{Type} '{Name}' (Page {PageNumber}) [{Left}, {Bottom}, {Right}, {Top}]";


        // Helpers
        public bool Contains(RectEntity child) =>
            child.Left >= Left && child.Right <= Right &&
            child.Bottom >= Bottom && child.Top <= Top;


    }

    [TypeConverter(typeof(ExpandableObjectConverter))]   // <= add this
    public class RectProps
    {
        [Browsable(false), JsonIgnore] public RectEntity? Owner { get; set; }

        [Category("Props")] public int? ColumnIndex { get; set; }
        [Category("Props")] public string? Justification { get; set; }   // string or your enum
        [Category("Props")] public string? ParseType { get; set; }       // string or your enum
        [Category("Props")] public string? Regex { get; set; }

        // Anchors: store Ids internally but show names via TypeConverter
        [Category("Anchors"), DisplayName("Right of"),
         TypeConverter(typeof(AnchorConverter))]
        public string? AnchorRightOfId { get; set; }

        [Category("Anchors"), DisplayName("Left of"),
         TypeConverter(typeof(AnchorConverter))]
        public string? AnchorLeftOfId { get; set; }

        [Category("Anchors"), DisplayName("Above of"),
         TypeConverter(typeof(AnchorConverter))]
        public string? AnchorAboveOfId { get; set; }

        [Category("Anchors"), DisplayName("Below of"),
         TypeConverter(typeof(AnchorConverter))]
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

}
