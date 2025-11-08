
using PdfInspector.Domain.Model;

namespace PdfInspector.Domain
{
    public class LineConsolidator
    {
        // distance tolerance (in points)
        private const float JoinTolerance = 1.0f;
        private const float CollinearityTolerance = 0.0f; // Y or X diff allowed
        public int pageNumber = 0;
        public TemplateModel template;

        public LineConsolidator(TemplateModel template, int pageNumber)
        {
            this.template = template;
            this.pageNumber = pageNumber;
        }

        public List<RectEntity> ConsolidateLines()
        {
            var pageItems = template.ForPage(pageNumber);

            var result = new List<RectEntity>();

            var horizontals = pageItems
                .Where(r => r.Type == RectType.HorizontalLine)
                .OrderByDescending(r => r.Top)
                .ThenBy(r => r.Left)
                .ToList();

            var verticals = pageItems
                .Where(r => r.Type == RectType.VerticalLine)
                .OrderBy(r => r.Left)
                .ThenByDescending(r => r.Top)
                .ToList();

            result.AddRange(MergeAligned(horizontals, isHorizontal: true, pageNumber));
            result.AddRange(MergeAligned(verticals, isHorizontal: false, pageNumber));

            // create or reuse the system section
            var sysMerged = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.ConsolidatedLines, template.GetPage(pageNumber).Size);
            SystemSectionManager.Clear(template, pageNumber, RetrievalKind.ConsolidatedLines);

            foreach (var item in result)
            {
                item.ParentId = sysMerged.Id;
                item.Retrieval = RetrievalKind.ConsolidatedLines;
                pageItems.Add(item);
            }

            pageItems.RemoveAll(i =>
                i.Retrieval == RetrievalKind.LineH ||
                i.Retrieval == RetrievalKind.LineV);

            return result;
        }

        private IEnumerable<RectEntity> MergeAligned(List<RectEntity> lines, bool isHorizontal, int pageNumber)
        {
            var merged = new List<RectEntity>();
            if (lines.Count == 0)
                return merged;

            var current = CloneLine(lines[0]);

            for (int i = 1; i < lines.Count; i++)
            {
                var next = lines[i];

                if (CanMerge(current, next, isHorizontal))
                {
                    current = MergeTwo(current, next, isHorizontal);
                }
                else
                {
                    current.Name = current.Type.ToString() + (merged.Count + 1).ToString("000");
                    merged.Add(current);
                    current = CloneLine(next);
                }
            }
            current.Name = current.Type.ToString() + (merged.Count + 1).ToString("000");
            merged.Add(current);
            return merged;
        }

        private bool CanMerge(RectEntity a, RectEntity b, bool isHorizontal)
        {
            if (isHorizontal)
            {
                bool sameY = Math.Abs(a.Top - b.Top) <= CollinearityTolerance;
                //bool touching = b.Left - a.Right <= JoinTolerance && b.Left >= a.Left;
                var t1 = b.Left - a.Right;
                // bool touching = Math.Abs(b.Left - a.Right) <= JoinTolerance;
                bool touching = t1 <= JoinTolerance;
                return sameY && touching;
            }
            else
            {
                bool sameX = Math.Abs(a.Left - b.Left) <= CollinearityTolerance;
                //bool touching = a.Bottom - b.Top <= JoinTolerance && b.Top <= a.Bottom;
                var t1 = a.Bottom - b.Top;
                bool touching = t1 <= JoinTolerance;
                return sameX && touching;
            }
        }

        private RectEntity MergeTwo(RectEntity a, RectEntity b, bool isHorizontal)
        {
            var merged = CloneLine(a);
            if (isHorizontal)
            {
                merged.Right = Math.Max(a.Right, b.Right);
                merged.Left = Math.Min(a.Left, b.Left);
            }
            else
            {
                //merged.Top = Math.Min(a.Top, b.Top);
                //merged.Bottom = Math.Max(a.Bottom, b.Bottom);
                merged.Top = Math.Max(a.Top, b.Top);
                merged.Bottom = Math.Min(a.Bottom, b.Bottom);
            }
            //merged.Name = $"{a.Name}+{b.Name}";
            return merged;
        }

        private RectEntity CloneLine(RectEntity src)
        {
            return new RectEntity
            {
                PageNumber = src.PageNumber,
                Type = src.Type,
                Left = src.Left,
                Right = src.Right,
                Top = src.Top,
                Bottom = src.Bottom,
                Name = src.Name,
                Retrieval = src.Retrieval,
                Props = new RectProps()
            };
        }
    }
}
