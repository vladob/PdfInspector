namespace PdfInspector.Domain;
public record TextSpan(string Text, float Left, float Bottom, float Right, float Top, int Page);
