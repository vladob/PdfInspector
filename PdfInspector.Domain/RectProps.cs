using PdfInspector.Domain;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain
{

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
}