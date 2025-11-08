using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PdfInspector.Domain.Analysis
{
    public class LoadTexts
    {
        public int pageNumber = 0;
        public TemplateModel template;

        public LoadTexts(TemplateModel template, int pageNumber)
        {
            this.template = template;
            this.pageNumber = pageNumber;
        }

        public List<RectEntity> GetTexts(List<TextSpan> spans)
        {
            var pageItems = template.ForPage(pageNumber);

            // Create/reuse the system sections
            var sysText = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.TextBounds, template.GetPage(pageNumber).Size);

            // Clear previous auto-generated items under those sections (only those!)
            SystemSectionManager.Clear(template, pageNumber, RetrievalKind.TextBounds);

            // Add entities under the appropriate section
            foreach (var t in spans)
            {
                // tiny filter to skip noise
                float w = Math.Abs(t.Right - t.Left);
                float h = Math.Abs(t.Top - t.Bottom);
                if (w < 2 || h < 2) continue; // tweak thresholds as you like

                var r = new RectEntity
                {
                    Left = t.Left,
                    Right = t.Right,
                    Top = t.Top,
                    Bottom = t.Bottom,
                    // Use a short display name; you can keep full text in Props later if needed
                    Name = MakeShortName(t.Text),
                    Type = RectType.Value,           // or Placeholder – your choice
                    ParentId = sysText.Id,                 // you can auto-assign later
                    Props = new RectProps(),
                    PageNumber = pageNumber
                };

                RoundToInt(r);               // optional: snap to “grid” as you prefer
                //EnsureUniqueNameScoped(pageItems, r);
                pageItems.Add(r);
            }

            return pageItems;
        }

        private static string MakeShortName(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "Value";
            var t = text.Trim().Replace("\r", " ").Replace("\n", " ");
            return t.Length <= 24 ? t : string.Concat(t.AsSpan(0, 24), "…");
        }

        private static void RoundToInt(RectEntity r)
        {
            r.Left = (float)Math.Round(r.Left);
            r.Right = (float)Math.Round(r.Right);
            r.Top = (float)Math.Round(r.Top);
            r.Bottom = (float)Math.Round(r.Bottom);
        }
    }
}
