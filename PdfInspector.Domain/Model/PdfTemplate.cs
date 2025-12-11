using System.Drawing;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain.Model
{
    public class PdfTemplate
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "Unnamed Template";

        [JsonPropertyName("type")]
        public TemplateType Type { get; set; }

        // These hold "All Text", "All Lines", "All Rectangles" across the whole document.
        [JsonPropertyName("systemElements")]
        public List<Element> SystemElements { get; set; } = [];

        [JsonPropertyName("acroFormFields")]
        public IDictionary<string, string> AcroFormFields { get; set; } = new Dictionary<string, string>();

        [JsonPropertyName("pages")]
        public Dictionary<int, TemplatePage> Pages { get; set; } = [];

        //[JsonIgnore]
        //public static PdfTemplate? Current { get; private set; }
        
        /*
        [JsonIgnore]
        public int MinimalHeightNewItem { get; set; } = 8;
        [JsonIgnore]
        public int MinimalWidthNewItem { get; set; } = 8;
        */
        public PdfTemplate()
        {
            Name = "Unnamed Template";
        }
/*
        public PdfTemplate(string name)
        {
            Name = name;
        }
*/
        public TemplatePage GetPage(int page)
        {
            if (!Pages.TryGetValue(page, out TemplatePage? templatePage))
            {
                templatePage = new TemplatePage { Page = page, OwnerTemplate = this };
                Pages[page] = templatePage;
            }
            return templatePage;
        }

        public List<Element> ForPage(int page)
        {
            if (!Pages.TryGetValue(page, out TemplatePage? templatePage))
            {
                templatePage = new TemplatePage { Page = page, OwnerTemplate = this };
                Pages[page] = templatePage;
            }
            return templatePage.Elements;
        }

        public Element? FindById(string id)
        {
            return Pages.Values.SelectMany(p => p.Elements).FirstOrDefault(r => r.Id == id);
        }
        /*
                public IEnumerable<Element> SystemSectionsForPage(int page)
                    => ForPage(page).Where(e => e.IsSystemContainer);

                public IEnumerable<Element> UserSectionsForPage(int page)
                    => ForPage(page).Where(e => !e.IsSystemContainer);
        */
    }

    public class TemplatePage
    {
        [JsonPropertyName("page")]
        public int Page { get; set; }

        [JsonPropertyName("width")]
        public float Width { get; set; }

        [JsonPropertyName("height")]
        public float Height { get; set; }

        [JsonIgnore]
        public SizeF Size
        {
            get => new(Width, Height);
            set
            {
                Width = value.Width;
                Height = value.Height;
            }
        }

        [JsonPropertyName("elements")]
        public List<Element> Elements { get; set; } = [];

        [JsonPropertyName("barcodes")]
        public List<DecodedBarcode> Barcodes { get; set; } = [];

        [JsonIgnore]
        public PdfTemplate? OwnerTemplate { get; set; }

    }

    public enum ElementType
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

        // Raw Data & Shapes
        Text,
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

    public enum TemplateType
    {
        Static,
        Dynamic
    }

    public enum ExtractionType
    {
        Text,
        Barcode,
        Image
    }
}
