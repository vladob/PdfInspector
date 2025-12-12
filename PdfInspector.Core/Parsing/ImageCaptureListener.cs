using iText.Kernel.Geom; // For Matrix
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;
using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace PdfInspector.Core.Parsing
{
    public class ImageCaptureListener : IEventListener
    {
        // OLD list (keep for backward compatibility if needed, or remove)
        public List<Bitmap> Images { get; } = [];

        // NEW list: Tuple of (Bitmap, Location)
        public List<(Bitmap Image, PdfRect Rect)> ImagesWithBounds { get; } = [];

        public float MaxImageWidth { get; set; } = 5000;
        public float MaxImageHeight { get; set; } = 5000;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_IMAGE) return;

            ImageRenderInfo renderInfo = (ImageRenderInfo)data;
            PdfImageXObject imageObject = renderInfo.GetImage();
            if (imageObject == null) return;

            // --- Capture Geometry (CTM) ---
            Matrix ctm = renderInfo.GetImageCtm();

            // Calculate Bounds assuming standard axis-aligned scaling/translation.
            // CTM maps the unit square (0,0)->(1,1) to the image location on the page.
            float x = ctm.Get(Matrix.I31); // Translation X
            float y = ctm.Get(Matrix.I32); // Translation Y
            float w = ctm.Get(Matrix.I11); // Scale X (Width)
            float h = ctm.Get(Matrix.I22); // Scale Y (Height)

            // Note: PDF Coordinates usually have Y=0 at the bottom.
            // Our PdfRect expects (Left, Top, Right, Bottom).
            // Top is usually y + h, Bottom is y.
            PdfRect bounds = new(x, y + h, x + w, y);

            // 1. Capture the Main Image
            CaptureImageFromObject(imageObject, bounds);

            // 2. Check for SMask (Hidden QR Code mask)
            // Note: SMask usually shares the same bounds as the parent image.
            PdfStream maskStream = imageObject.GetPdfObject().GetAsStream(PdfName.SMask);
            if (maskStream != null)
            {
                try
                {
                    PdfImageXObject maskImage = new(maskStream);
                    CaptureImageFromObject(maskImage, bounds);
                }
                catch
                {
                    // Ignore invalid masks
                }
            }
        }

        private void CaptureImageFromObject(PdfImageXObject imageObject, PdfRect bounds)
        {
            try
            {
                byte[] bytes = imageObject.GetImageBytes();
                if (bytes == null) return;

                using MemoryStream ms = new(bytes);
                using Bitmap sourceBmp = new(ms);

                // Create a clean copy to detach from the stream
                Bitmap bmp = new(sourceBmp);

                // Add to Old List
                Images.Add(bmp);

                // Add to New List
                ImagesWithBounds.Add((bmp, bounds));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Image capture failed: {ex.Message}");
            }
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            return [EventType.RENDER_IMAGE];
        }
    }
}