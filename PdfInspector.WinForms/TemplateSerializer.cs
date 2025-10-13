using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PdfInspector.WinForms
{
    // === DTOs for Preferred (hierarchical) format ===

    public sealed class TemplatePreferredDto
    {
        public int MinimalHeightNewItem { get; set; }
        public int MinimalWidthNewItem { get; set; }

        // Pages: "1": [ SectionDto, SectionDto, ... ]
        public Dictionary<string, List<SectionDto>> Pages { get; set; } = new();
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
        public RectType Type { get; set; }   // enum as string via JsonStringEnumConverter
        public string? ParentId { get; set; }
        public RectProps Props { get; set; } = new();
    }

    public static class TemplateSerializer
    {
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() } // <— Type as strings
        };

        // ----- SAVE (TemplateModel -> Preferred hierarchical) -----
        public static string ToPreferredJson(TemplateModel model)
        {
            var dto = new TemplatePreferredDto
            {
                MinimalHeightNewItem = model.MinimalHeightNewItem,
                MinimalWidthNewItem = model.MinimalWidthNewItem,
                Pages = new Dictionary<string, List<SectionDto>>()
            };

            foreach (var kv in model.Pages)
            {
                var pageIndexStr = kv.Key.ToString();
                var rects = kv.Value;

                // Sections on this page
                var sections = rects.Where(r => r.Type == RectType.Section).ToList();

                // Build SectionDto with children
                var sectionDtos = new List<SectionDto>();
                foreach (var s in sections)
                {
                    var sec = new SectionDto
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
                    var kids = rects.Where(r => r.Type != RectType.Section && r.ParentId == s.Id)
                                    .OrderBy(r => r.Type).ThenBy(r => r.Name);
                    foreach (var k in kids)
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

                    sectionDtos.Add(sec);
                }

                // If you want to preserve orphans, uncomment to add a synthetic "(Orphans)" section:
                // var orphans = rects.Where(r => r.Type != RectType.Section && r.ParentId == null).ToList();
                // if (orphans.Count > 0) { ... create SectionDto Name="(Orphans)" ... }

                dto.Pages[pageIndexStr] = sectionDtos;
            }

            return JsonSerializer.Serialize(dto, JsonOpts);
        }

        // ----- LOAD (Preferred hierarchical -> TemplateModel) -----
        public static TemplateModel FromPreferredJson(string json)
        {
            var dto = JsonSerializer.Deserialize<TemplatePreferredDto>(json, JsonOpts)
                      ?? new TemplatePreferredDto();

            var model = new TemplateModel
            {
                MinimalHeightNewItem = dto.MinimalHeightNewItem,
                MinimalWidthNewItem = dto.MinimalWidthNewItem
            };

            foreach (var kv in dto.Pages)
            {
                if (!int.TryParse(kv.Key, out var page)) continue;
                var sections = kv.Value ?? new List<SectionDto>();

                var list = model.ForPage(page);

                // Sections first
                foreach (var s in sections)
                {
                    var sec = new RectEntity
                    {
                        Left = s.Left,
                        Top = s.Top,
                        Right = s.Right,
                        Bottom = s.Bottom,
                        Id = string.IsNullOrWhiteSpace(s.Id) ? Guid.NewGuid().ToString("N") : s.Id,
                        Name = s.Name,
                        Type = RectType.Section,
                        ParentId = null,
                        Props = s.Props
                    };
                    list.Add(sec);
                }

                // Then children of sections
                foreach (var s in sections)
                {
                    foreach (var k in s.Elements ?? Enumerable.Empty<ElementDto>())
                    {
                        var child = new RectEntity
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

        // ----- AUTO LOAD: detect Current vs Preferred -----
        public static TemplateModel LoadAuto(string json)
        {
            // Heuristic: if any section object contains "Elements" array → Preferred
            if (json.IndexOf("\"Elements\"", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return FromPreferredJson(json);
            }
            // otherwise assume the current flat format and just deserialize as-is
            // You already have your current flat TemplateModel serialized with ints; keep a fallback:
            try
            {
                var flat = JsonSerializer.Deserialize<TemplateModel>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
                return flat ?? new TemplateModel();
            }
            catch
            {
                // Final fallback
                return new TemplateModel();
            }
        }
    }
}
