using Microsoft.VisualBasic.FileIO;
using PdfInspector.Domain.Model;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain
{
    [JsonSourceGenerationOptions(
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    )]
    [JsonSerializable(typeof(PdfTemplate))]
    [JsonSerializable(typeof(TemplatePage))]
    [JsonSerializable(typeof(Element))]
    [JsonSerializable(typeof(ElementType))]
    [JsonSerializable(typeof(ExtractionType))]
    [JsonSerializable(typeof(FieldType))]
    [JsonSerializable(typeof(TemplateType))]
    [JsonSerializable(typeof(InspectorBarcode))] // Changed from InspectorBarcode to match your Models.cs
    [JsonSerializable(typeof(QrFakturaData))]
    [JsonSerializable(typeof(PayBySquareData))]
    [JsonSerializable(typeof(UpnQrData))]
    [JsonSerializable(typeof(ElementProps))]
    [JsonSerializable(typeof(IDictionary<string, string>))]

    public sealed class TemplatePreferredDto
    {
        public int MinimalHeightNewItem { get; set; }
        public int MinimalWidthNewItem { get; set; }
        public IDictionary<string, string> AcroFormFields { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, PageDto> Pages { get; set; } = new();
    }

    public sealed class PageDto
    {
        public float Width { get; set; }
        public float Height { get; set; }
        public List<InspectorBarcode> Barcodes { get; set; } = new(); // Changed to Barcode
        public List<SectionDto> Sections { get; set; } = new();
    }

    public sealed class SectionDto : RectBaseDto
    {
        public List<ElementDto> Elements { get; set; } = new();
    }

    public sealed class ElementDto : RectBaseDto { }

    public abstract class RectBaseDto
    {
        public float Left { get; set; }
        public float Top { get; set; }
        public float Right { get; set; }
        public float Bottom { get; set; }
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public ElementType Type { get; set; }
        public string? ParentId { get; set; }
        public ElementProps Props { get; set; } = new();
    }

    public static class TemplateSerializer
    {
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() }
        };

        // ----- SAVE (TemplateModel -> Preferred hierarchical) -----
        public static string ToPreferredJson(PdfTemplate model)
        {
            TemplatePreferredDto dto = new TemplatePreferredDto
            {
                MinimalHeightNewItem = model.MinimalHeightNewItem,
                MinimalWidthNewItem = model.MinimalWidthNewItem,
                AcroFormFields = model.AcroFormFields,
                Pages = new Dictionary<string, PageDto>()
            };

            foreach (KeyValuePair<int, TemplatePage> kv in model.Pages)
            {
                string pageIndexStr = kv.Key.ToString();
                TemplatePage templatePage = kv.Value;
                List<Element> rects = templatePage.Elements;

                PageDto pageDto = new PageDto
                {
                    Width = templatePage.Width,
                    Height = templatePage.Height,
                    Barcodes = templatePage.Barcodes,
                    Sections = new List<SectionDto>()
                };

                // Sections on this page
                List<Element> sections = rects.Where(r => r.Type == ElementType.Section).ToList();

                foreach (Element? s in sections)
                {
                    SectionDto sec = new SectionDto
                    {
                        Left = s.Left,
                        Top = s.Top,
                        Right = s.Right,
                        Bottom = s.Bottom,
                        Id = s.Id,
                        Name = s.Name,
                        Type = s.Type,
                        ParentId = null,
                        Props = s.Props
                    };

                    // Children = all non-section rects with ParentId == this section
                    IOrderedEnumerable<Element> kids = rects.Where(r => r.Type != ElementType.Section && r.ParentId == s.Id)
                                    .OrderBy(r => r.Type).ThenBy(r => r.Name);

                    foreach (Element? k in kids)
                    {
                        sec.Elements.Add(new ElementDto
                        {
                            Left = k.Left,
                            Top = k.Top,
                            Right = k.Right,
                            Bottom = k.Bottom,
                            Id = k.Id,
                            Name = k.Name,
                            Type = k.Type,
                            ParentId = s.Id,
                            Props = k.Props
                        });
                    }

                    // --- FIX: Add the populated section to the PageDto list ---
                    pageDto.Sections.Add(sec);
                }

                dto.Pages[pageIndexStr] = pageDto;
            }

            return JsonSerializer.Serialize(dto, JsonOpts);
        }

        // ----- LOAD (Preferred hierarchical -> TemplateModel) -----
        public static PdfTemplate FromPreferredJson(string json)
        {
            TemplatePreferredDto dto = JsonSerializer.Deserialize<TemplatePreferredDto>(json, JsonOpts)
                      ?? new TemplatePreferredDto();

            PdfTemplate model = new PdfTemplate
            {
                MinimalHeightNewItem = dto.MinimalHeightNewItem,
                MinimalWidthNewItem = dto.MinimalWidthNewItem,
                AcroFormFields = dto.AcroFormFields
            };

            foreach (KeyValuePair<string, PageDto> kv in dto.Pages)
            {
                if (!int.TryParse(kv.Key, out int page)) continue;
                PageDto pageDto = kv.Value;
                List<SectionDto> sections = pageDto.Sections ?? new List<SectionDto>();

                TemplatePage templatePage = model.GetPage(page); // Ensure this method exists in your PdfTemplate
                templatePage.Width = pageDto.Width;
                templatePage.Height = pageDto.Height;
                templatePage.Barcodes = pageDto.Barcodes;

                List<Element> list = templatePage.Elements;

                // Sections first
                foreach (SectionDto s in sections)
                {
                    Element sec = new Element
                    {
                        Left = s.Left,
                        Top = s.Top,
                        Right = s.Right,
                        Bottom = s.Bottom,
                        Id = string.IsNullOrWhiteSpace(s.Id) ? Guid.NewGuid().ToString("N") : s.Id,
                        Name = s.Name,
                        Type = ElementType.Section,
                        ParentId = null,
                        Props = s.Props
                    };
                    list.Add(sec);
                }

                // Then children of sections
                foreach (SectionDto s in sections)
                {
                    foreach (ElementDto k in s.Elements ?? Enumerable.Empty<ElementDto>())
                    {
                        Element child = new Element
                        {
                            Left = k.Left,
                            Top = k.Top,
                            Right = k.Right,
                            Bottom = k.Bottom,
                            Id = string.IsNullOrWhiteSpace(k.Id) ? Guid.NewGuid().ToString("N") : k.Id,
                            Name = k.Name,
                            Type = k.Type,
                            ParentId = s.Id,
                            Props = k.Props
                        };
                        list.Add(child);
                    }
                }
            }
            return model;
        }

        public static PdfTemplate LoadAuto(string json)
        {
            // Heuristic: check for new hierarchy keywords
            if (json.IndexOf("\"acroFormFields\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                json.IndexOf("\"barcodes\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                json.IndexOf("\"sections\"", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return FromPreferredJson(json);
            }
            try
            {
                PdfTemplate? flat = JsonSerializer.Deserialize<PdfTemplate>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
                return flat ?? new PdfTemplate();
            }
            catch
            {
                return new PdfTemplate();
            }
        }
    }
}