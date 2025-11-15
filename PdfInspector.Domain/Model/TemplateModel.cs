using System.Text.Json.Serialization;

namespace PdfInspector.Domain.Model
{
    public class TemplatePage
    {
        public int PageNumber { get; set; }
        //public float Width { get; set; }
        //public float Height { get; set; }

        public System.Drawing.SizeF Size;
        public List<RectEntity> Rectangles { get; set; } = new();

        [JsonPropertyName("barcodes")]
        public List<Barcode> Barcodes { get; set; } = new List<Barcode>();

    }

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
        public Dictionary<int, TemplatePage> Pages { get; set; } = new();

        public TemplatePage GetPage(int page)
        {
            if (!Pages.TryGetValue(page, out var templatePage))
            {
                templatePage = new TemplatePage { PageNumber = page };
                Pages[page] = templatePage;
            }
            return templatePage;
        }

        public List<RectEntity> ForPage(int page)
        {
            if (!Pages.TryGetValue(page, out var templatePage))
            {
                templatePage = new TemplatePage { PageNumber = page };
                Pages[page] = templatePage;
            }
            return templatePage.Rectangles;
        }

        public RectEntity? FindById(string id)
        {
            return Pages.Values.SelectMany(p => p.Rectangles).FirstOrDefault(r => r.Id == id);
        }

        public IEnumerable<RectEntity> SystemSectionsForPage(int page)
            => ForPage(page).Where(e => e.IsSystemContainer);

        public IEnumerable<RectEntity> UserSectionsForPage(int page)
            => ForPage(page).Where(e => !e.IsSystemContainer);

        [JsonPropertyName("acroFormFields")]
        public IDictionary<string, string> AcroFormFields { get; set; } = new Dictionary<string, string>();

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
