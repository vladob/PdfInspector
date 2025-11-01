using PdfInspector.Core.Model;
using PdfInspector.WinForms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace PdfInspector.Core.Extraction
{
    public static class SystemSectionManager
    {
        private static string GetSystemName(RetrievalKind kind)
            => $"[System] Retrieved: {kind}";

        /// <summary>
        /// Get or create a system section on a specific page.
        /// </summary>
        public static RectEntity GetOrCreate(TemplateModel template, int pageNumber, RetrievalKind kind, SizeF pageSize)
        {
            var items = template.ForPage(pageNumber); // <-- work with the page list
            var name = GetSystemName(kind);

            var section = items
                .OfType<RectEntity>()
                .FirstOrDefault(e => e.IsSystemContainer && e.Name == name);

            if (section is null)
            {
                section = new RectEntity
                {
                    Name = name,
                    Type = RectType.Section,
                    IsSystemContainer = true,
                    Left = 0,
                    Bottom = 0,
                    Right = pageSize.Width,
                    Top = pageSize.Height,
                    Props = new RectProps()
                };
                items.Add(section); // <-- add to the page list
            }

            var w = 0;

            return section;
        }

        /// <summary>
        /// Remove all children previously placed under the given system section (on a specific page).
        /// </summary>
        public static void Clear(TemplateModel template, int pageNumber, RetrievalKind kind)
        {
            var items = template.ForPage(pageNumber); // <-- page list
            var name = GetSystemName(kind);

            var sys = items
                .OfType<RectEntity>()
                .FirstOrDefault(e => e.IsSystemContainer && e.Name == name);

            if (sys is null) return;

            // Remove only children of this system section (keep the container itself)
            items.RemoveAll(e => e is RectEntity re &&
                                 !re.IsSystemContainer &&
                                 re.ParentId == sys.Id);
        }
    }
}
