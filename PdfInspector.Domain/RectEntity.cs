using PdfInspector.WinForms;
using System.ComponentModel;
using System.Text.Json.Serialization;

public class RectEntity
{
    // geometry (PDF units)
    [Category("Location & size")] public float Top { get; set; }
    [Category("Location & size")] public float Left { get; set; }
    [Category("Location & size")] public float Bottom { get; set; }
    [Category("Location & size")] public float Right { get; set; }

    [Browsable(false)] public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [Category("Misc")] public string Name { get; set; } = "";

    [Category("Misc")] public RectType Type { get; set; }

    [Browsable(false)] public string? ParentId { get; set; }

    // Shown read-only as name
    [Category("Misc"), DisplayName("Parent"), ReadOnly(true)]
    public string? ParentName { get; set; }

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

    // Helpers
    public bool Contains(RectEntity child) =>
        child.Left >= Left && child.Right <= Right &&
        child.Bottom >= Bottom && child.Top <= Top;
}
