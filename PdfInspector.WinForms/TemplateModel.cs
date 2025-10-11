using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace PdfInspector.WinForms
{
    public class TemplateModel
    {
        // 1-based page index -> list of entities
        public int MinimalHeightNewItem { get; set; } = 8;
        public int MinimalWidthNewItem { get; set; } = 8;
        public Dictionary<int, List<RectEntity>> Pages { get; set; } = new();

        public List<RectEntity> ForPage(int page)
        {
            if (!Pages.TryGetValue(page, out var list))
            {
                list = new List<RectEntity>();
                Pages[page] = list;
            }
            return list;
        }
    }

    public enum RectType
    {
        // Parent “containers”
        Section,
        Table,

        // Children of Section
        Placeholder,
        Value,
        MultilineValue,

        // Children of Table
        ColumnHeader,
        Column,
        MultilineColumn
    }

    public enum Justify { Left, Center, Right }

    public class RectProps
    {
        [DisplayName("Justification")] public Justify? Justification { get; set; }
        [DisplayName("Regex")] public string? Regex { get; set; }
        [DisplayName("Parse Type")] public string? ParseType { get; set; } // date|number|string|percent
        [DisplayName("Column Index")] public int? ColumnIndex { get; set; }

        // Value / MultilineValue only
        [DisplayName("Anchored To Placeholder (Id or Name)")]
        public string? AnchoredTo { get; set; }

        // Text line alignment aid
        [DisplayName("Baseline (PDF pts)")]
        public float? Baseline { get; set; }
    }

    public class RectEntity
    {
        // Geometry in PDF points (origin bottom-left)
        public float Left { get; set; }
        public float Top { get; set; }
        public float Right { get; set; }
        public float Bottom { get; set; }

        // Identity & metadata
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");

        [DisplayName("Name")]
        public string Name { get; set; } = "NewRect";

        [DisplayName("Type")]
        public RectType Type { get; set; } = RectType.Section;

        // Hierarchy
        [DisplayName("Parent Id")] public string? ParentId { get; set; } // Section/Table parent
        [JsonIgnore] public float Width => Right - Left;
        [JsonIgnore] public float Height => Top - Bottom;

        // RectEntity (add below ParentId)
        [System.ComponentModel.DisplayName("Parent Section")]
        [System.ComponentModel.ReadOnly(true)]
        [System.Text.Json.Serialization.JsonIgnore]
        public string? ParentName { get; set; }

        [System.ComponentModel.Browsable(false)]
        [System.Text.Json.Serialization.JsonIgnore]
        public bool BrandNew { get; set; } = true;

        public RectProps Props { get; set; } = new RectProps();

        // Helpers
        public bool Contains(RectEntity child) =>
            child.Left >= Left && child.Right <= Right &&
            child.Bottom >= Bottom && child.Top <= Top;
    }
}
