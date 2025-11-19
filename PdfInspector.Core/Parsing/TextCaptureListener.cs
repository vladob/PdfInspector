using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System.Collections.Generic;
using iText.Kernel.Geom; // For iText Vector/Line

namespace PdfInspector.Core.Parsing
{
    public class TextCaptureListener : IEventListener
    {
        public List<TextSpan> TextSpans { get; } = new List<TextSpan>();
        private readonly int _pageNumber;

        // We pass the page number in so the TextSpan knows where it lives
        public TextCaptureListener(int pageNumber)
        {
            _pageNumber = pageNumber;
        }

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_TEXT) return;

            TextRenderInfo renderInfo = (TextRenderInfo)data;

            // 1. Get the Text
            string text = renderInfo.GetText();
            if (string.IsNullOrWhiteSpace(text)) return;

            // 2. Get Geometry (Baseline & Bounds)
            LineSegment baseline = renderInfo.GetDescentLine();
            Vector startPoint = baseline.GetStartPoint();
            LineSegment ascentLine = renderInfo.GetAscentLine();

            float x = (float)startPoint.Get(0);
            float yBottom = (float)startPoint.Get(1); // This is the BaselineY

            // Approximate height (Ascent - Descent)
            float height = (float)(ascentLine.GetStartPoint().Get(1) - yBottom);

            // Approximate width (End X - Start X)
            float width = (float)(baseline.GetEndPoint().Get(0) - x);

            // Create your PdfRect (assuming Left, Top, Width, Height or similar)
            // Note: PDF coordinates are usually Bottom-Left origin. 
            // If your PdfRect expects Top-Left, you might need to adjust Y later, 
            // but for raw extraction, keeping PDF coordinates is usually safest.
            var rect = new PdfRect(x, yBottom + height, width, height);
            // (Using yBottom + height as Top, assuming your PdfRect might want Top)

            // 3. Get Style
            string fontName = renderInfo.GetFont().GetFontProgram().GetFontNames().GetFontName();
            float fontSize = (float)renderInfo.GetFontSize();

            // Get Color (Fill color is usually the text color)
            var fillColor = renderInfo.GetFillColor();
            string colorHex = "#000000"; // Default
            if (fillColor != null)
            {
                // Simple conversion to hex (implementation depends on color space)
                // For now, we can just store it as a string representation
                colorHex = fillColor.ToString();
            }

            var style = new PathStyle(1.0f, "None", colorHex);

            // 4. Add to results
            TextSpans.Add(new TextSpan(
                text,
                rect,
                fontName,
                fontSize,
                yBottom, // Precise BaselineY
                style,
                _pageNumber
            ));
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            return new List<EventType> { EventType.RENDER_TEXT };
        }
    }
}