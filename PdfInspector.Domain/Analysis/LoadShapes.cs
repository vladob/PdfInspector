using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PdfInspector.Domain.Analysis
{
    public class LoadShapes
    {
        public int pageNumber = 0;
        public TemplateModel template;

        public LoadShapes(TemplateModel template, int pageNumber)
        {
            this.template = template;
            this.pageNumber = pageNumber;
        }

        public List<RectEntity> GetShapes(List<CapturedShape> shapes)
        {
            var pageItems = template.ForPage(pageNumber);

            // Create/reuse the three system sections
            var sysH = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.LineH, template.GetPage(pageNumber).Size);
            var sysV = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.LineV, template.GetPage(pageNumber).Size);
            var sysR = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.Rectangle, template.GetPage(pageNumber).Size);

            // Clear previous auto-generated items under those sections (only those!)
            SystemSectionManager.Clear(template, pageNumber, RetrievalKind.LineH);
            SystemSectionManager.Clear(template, pageNumber, RetrievalKind.LineV);
            SystemSectionManager.Clear(template, pageNumber, RetrievalKind.Rectangle);

            // Add entities under the appropriate section
            foreach (var sh in shapes)
            {
                var section = sh.Kind switch
                {
                    ShapeKind.LineH => sysH,
                    ShapeKind.LineV => sysV,
                    _ => sysR
                };

                var item = new RectEntity
                {
                    Left = sh.Bounds.Left,
                    Right = sh.Bounds.Right,
                    //                    Bottom = sh.Bounds.Bottom,
                    //                    Top = sh.Bounds.Top,
                    Bottom = sh.Bounds.Top,
                    Top = sh.Bounds.Bottom,
                    Type = sh.Kind switch
                    {
                        ShapeKind.LineH => RectType.HorizontalLine,
                        ShapeKind.LineV => RectType.VerticalLine,
                        _ => RectType.Rectangle
                    },
                    Name = sh.Kind.ToString(),
                    ParentId = section.Id,
                    Retrieval = sh.Kind switch
                    {
                        ShapeKind.LineH => RetrievalKind.LineH,
                        ShapeKind.LineV => RetrievalKind.LineV,
                        _ => RetrievalKind.Rectangle
                    },
                    Props = new RectProps(),
                    PageNumber = pageNumber
                };

                RoundToInt(item);
                pageItems.Add(item);
            }

            return pageItems;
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
