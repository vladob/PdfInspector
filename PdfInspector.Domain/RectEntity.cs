using PdfInspector.Domain;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain
{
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
                    p.Name == value && (p.Type is RectType.Section or RectType.Table));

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
}