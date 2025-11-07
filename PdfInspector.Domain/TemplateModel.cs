using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace PdfInspector.WinForms
{
    public class TemplateModel
    {
        public static TemplateModel? Current { get; private set; }
        public TemplateModel()
        {
            Current = this;
        }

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

        public RectEntity? FindById(string id)
        {
            return Pages.Values.SelectMany(p => p).FirstOrDefault(r => r.Id == id);
        }

        public IEnumerable<RectEntity> SystemSectionsForPage(int page)
            => ForPage(page).Where(e => e.IsSystemContainer);

        public IEnumerable<RectEntity> UserSectionsForPage(int page)
            => ForPage(page).Where(e => !e.IsSystemContainer);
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
        ClosedArea,
        MergedClosedArea
    }

    public enum Justify { Left, Center, Right }

    public enum RetrievalKind
    {
        None = 0,
        LineH,
        LineV,
        Rectangle,
        ClosedArea,
        TextBounds,
        ConsolidatedLines
    }
}
