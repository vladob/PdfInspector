using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace PdfInspector.Core.Parsing
{
    public class ImageCaptureListener : IEventListener
    {
        // This list holds the raw Bitmaps found on the page
        public List<Bitmap> Images { get; } = new List<Bitmap>();

        public float MaxImageWidth { get; set; } = 5000;
        public float MaxImageHeight { get; set; } = 5000;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_IMAGE) return;

            ImageRenderInfo renderInfo = (ImageRenderInfo)data;
            PdfImageXObject imageObject = renderInfo.GetImage();
            if (imageObject == null) return;

            // 1. Capture the Main Image
            CaptureImageFromObject(imageObject);

            // 2. Check for SMask (The "Hidden" QR Code)
            var maskStream = imageObject.GetPdfObject().GetAsStream(PdfName.SMask);
            if (maskStream != null)
            {
                try
                {
                    var maskImage = new PdfImageXObject(maskStream);
                    CaptureImageFromObject(maskImage);
                }
                catch
                {
                    // Not a valid image mask, ignore
                }
            }
        }

        private void CaptureImageFromObject(PdfImageXObject imageObject)
        {
            try
            {
                byte[] bytes = imageObject.GetImageBytes();
                if (bytes == null) return;

                // Create a Bitmap from bytes (and copy it to detach from the stream)
                using (var ms = new MemoryStream(bytes))
                {
                    var bmp = new Bitmap(ms);
                    Images.Add(new Bitmap(bmp)); // Add a copy
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Image capture failed: {ex.Message}");
            }
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            return new List<EventType> { EventType.RENDER_IMAGE };
        }
    }
}