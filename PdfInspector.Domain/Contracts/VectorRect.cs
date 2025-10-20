namespace PdfInspector.Domain;
public record VectorRect(float Left, float Bottom, float Right, float Top, bool Filled, bool Stroked, int Page);
