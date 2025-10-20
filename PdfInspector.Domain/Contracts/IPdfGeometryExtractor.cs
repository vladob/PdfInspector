namespace PdfInspector.Domain;
public interface IPdfGeometryExtractor
{
    IReadOnlyList<TextSpan> GetTextSpans(string pdfPath, int? page = null);
    IReadOnlyList<VectorRect> GetRectangles(string pdfPath, int? page = null);
}
