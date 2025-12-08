using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System.Collections.Generic;
using iText.Kernel.Geom; // For iText Vector/Line

namespace PdfInspector.Core.Parsing
{
    public class TextCaptureListener(int pageNumber) : IEventListener
    {
        public List<TextSpan> TextSpans { get; } = [];
        private readonly int _pageNumber = pageNumber;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_TEXT) return;

            TextRenderInfo renderInfo = (TextRenderInfo)data;

            // 1. Get the Text
            string text = renderInfo.GetText();
            if (string.IsNullOrWhiteSpace(text)) return;

            // 2. Get Geometry (Baseline & Bounds)
            Rectangle ascentLineRect = renderInfo.GetAscentLine().GetBoundingRectangle();

            PdfRect rect = new(
                ascentLineRect.GetLeft(),
                ascentLineRect.GetTop(),
                ascentLineRect.GetRight(),
                renderInfo.GetDescentLine().GetBoundingRectangle().GetBottom()
            );

            // Get Color (Fill color is usually the text color)
            iText.Kernel.Colors.Color fillColor = renderInfo.GetFillColor();

            // 4. Add to results
            TextSpans.Add(new TextSpan(
                text,
                rect,
                renderInfo.GetFont().GetFontProgram().GetFontNames().GetFontName(),
                (float)renderInfo.GetFontSize(),
                renderInfo.GetBaseline().GetBoundingRectangle().GetBottom(), // Precise BaselineY
                new PathStyle(1.0f, "None", fillColor?.ToString() ?? "#000000"),
                _pageNumber
            ));
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            return [EventType.RENDER_TEXT];
        }
    }
}