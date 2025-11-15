using PdfInspector.Domain.Model;
using System.Drawing;


namespace PdfInspector.Domain
{
    public static class SystemSectionManager
    {
        private static string GetSystemName(RetrievalKind kind)
            => $"[System] Retrieved: {kind}";

        /// <summary>
        /// Get or create a system section on a specific page.
        /// </summary>
        public static Element GetOrCreate(PdfTemplate template, int pageNumber, RetrievalKind kind, SizeF pageSize)
        {
            var items = template.ForPage(pageNumber); // <-- work with the page list
            var name = GetSystemName(kind);

            var section = items
                .OfType<Element>()
                .FirstOrDefault(e => e.IsSystemContainer && e.Name == name);

            if (section is null)
            {
                section = new Element
                {
                    Name = name,
                    Type = ElementType.Section,
                    IsSystemContainer = true,
                    Left = 0,
                    Bottom = 0,
                    Right = pageSize.Width,
                    Top = pageSize.Height,
                    Props = new ElementProps()
                };
                items.Add(section); // <-- add to the page list
            }
            Clear(template, pageNumber, kind);
            return section;
        }

        /// <summary>
        /// Remove all children previously placed under the given system section (on a specific page).
        /// </summary>
        public static void Clear(PdfTemplate template, int pageNumber, RetrievalKind kind)
        {
            var items = template.ForPage(pageNumber); // <-- page list
            var name = GetSystemName(kind);

            var sys = items
                .OfType<Element>()
                .FirstOrDefault(e => e.IsSystemContainer && e.Name == name);

            if (sys is null) return;

            // Remove only children of this system section (keep the container itself)
            items.RemoveAll(e => e is Element re &&
                                 !re.IsSystemContainer &&
                                 re.ParentId == sys.Id);
        }
/*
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
*/
    }
}
