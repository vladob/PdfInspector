using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace PdfInspector.Core.Extraction
{
    /// <summary>
    /// An iText 7 event listener that captures all images rendered on a page
    /// and converts them to System.Drawing.Bitmap objects.
    /// </summary>
    public class ImageCaptureListener : IEventListener
    {
        public int imageMaxWidth = 4000;
        public int imageMaxHeight = 4000;

        public List<Bitmap> Images { get; } = new List<Bitmap>();

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_IMAGE)
            {
                // We only care about images
                return;
            }

            ImageRenderInfo renderInfo = (ImageRenderInfo)data;
            PdfImageXObject imageObject = renderInfo.GetImage();
            if (imageObject == null) return;

            // Example threshold: 2500px. Adjust based on your needs.
            if (imageObject.GetWidth() > imageMaxWidth || imageObject.GetHeight() > imageMaxHeight)
            {
                // System.Diagnostics.Debug.WriteLine($"Skipping large image: {width}x{height}");
                return;
            }

            // --- 1. Process the Main Image ---
            try
            {
                byte[] imageBytes = imageObject.GetImageBytes();
                if (imageBytes != null)
                {
                    using (var ms = new MemoryStream(imageBytes))
                    {
                        var bitmap = new Bitmap(ms);
                        Images.Add(new Bitmap(bitmap)); // Add a copy
                        bitmap.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to parse main image: {ex.Message}");
            }

            // --- 2. Process the SMask (Your Discovery) ---
            PdfStream maskStream = imageObject.GetPdfObject().GetAsStream(PdfName.SMask);
            if (maskStream != null)
            {
                try
                {
                    // Check if the mask is a valid image
                    var maskXObject = new PdfImageXObject(maskStream);
                    byte[] maskBytes = maskXObject.GetImageBytes();

                    if (maskBytes != null)
                    {
                        using (var ms = new MemoryStream(maskBytes))
                        {
                            var maskBitmap = new Bitmap(ms);
                            Images.Add(new Bitmap(maskBitmap)); // Add a copy
                            maskBitmap.Dispose();
                        }
                        Debug.WriteLine("Successfully extracted SMask as image.");
                    }
                }
                catch (Exception ex)
                {
                    // It's a mask, but not an image. Ignore.
                    Debug.WriteLine($"Failed to parse SMask as image: {ex.Message}");
                }
            }
        }

        public ICollection<EventType> GetSupportedEvents() { return new List<EventType> { EventType.RENDER_IMAGE }; }
    }
}