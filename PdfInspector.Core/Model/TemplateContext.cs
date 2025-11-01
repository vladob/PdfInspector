using PdfInspector.WinForms;

namespace PdfInspector.Core.Model
{
    /// <summary>
    /// Provides current template context accessible from converters and models.
    /// </summary>
    public static class TemplateContext
    {
        public static TemplateModel? CurrentTemplate { get; set; }
        public static int CurrentPage { get; set; }
    }
}
