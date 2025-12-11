using PdfInspector.Domain.Model;
using System.Drawing;


namespace PdfInspector.Domain
{
    public static class SystemSectionManager
    {
        private static string GetSystemName(RetrievalKind kind) => $"[System] Retrieved: {kind}";

        /// <summary>
        /// Get or create a GLOBAL system section (Layer) for the entire document.
        /// </summary>
        public static Element GetOrCreate(PdfTemplate template, RetrievalKind kind)
        {
            string name = GetSystemName(kind);

            // 1. Look in the Global SystemElements list
            Element? section = template.SystemElements
                .FirstOrDefault(e => e.IsSystemContainer && e.Name == name);

            if (section is null)
            {
                // Create the container. 
                // Note: Dimensions (Left/Top/Right/Bottom) are less relevant for a global container 
                // unless you want to use them for bounding box calculations later.
                section = new Element
                {
                    Name = name,
                    Type = ElementType.Section,
                    IsSystemContainer = true,
                    // Global containers don't really have a "PageNumber"
                    PageNumber = 0,
                    Props = new ElementProps()
                };

                template.SystemElements.Add(section);
            }

            // We do NOT clear automatically here anymore, because this method 
            // might be called 10 times (once per page) during extraction.
            // Clearing should be done explicitly at the start of extraction if needed.

            return section;
        }

        public static void Clear(PdfTemplate template, RetrievalKind kind)
        {
            string name = GetSystemName(kind);
            Element? sys = template.SystemElements.FirstOrDefault(e => e.Name == name);
            sys?.Children.Clear();
        }
    }
}