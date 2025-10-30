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
        MultilineColumn,

        // Shapes
        VerticalLine,
        HorizontalLine,
        Rectangle,
        ClosedArea


    }

    public enum Justify { Left, Center, Right }

}
