using iText.Bouncycastle;
using iText.Commons.Datastructures;
using iText.Forms;
using iText.Forms.Fields;
using iText.Forms.Xfa;
using iText.Kernel;
using iText.IO;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;
using iText.StyledXmlParser.Jsoup.Nodes;
using PdfInspector.Core.Parsing;
using PdfInspector.Domain.Model;
using SevenZip.Compression.LZMA;
using SkiaSharp;
using System.Data.SqlTypes;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Formatters;
using System.Text;
using System.Xml.Linq;
using ZXingCpp;



namespace PdfInspector.Core.Extraction
{
    /// <summary>
    /// iText7-based extractor (9.x-friendly). Text via RENDER_TEXT.
    /// Vector rectangles will be derived from path shapes using your PathCaptureListener.
    /// </summary>
    public sealed class IText7Extractor : IPdfGeometryExtractor, IDisposable
    {
        //        List<InspectorBarcode> barcodesFound = new List<InspectorBarcode>();

        public readonly PdfDocument pdf;
        private readonly PdfReader pdfReader;

        public IText7Extractor(string pdfPath)
        {
            pdfReader = new PdfReader(pdfPath);
            pdf = new PdfDocument(pdfReader);
        }

        public void Dispose()
        {
            // This safely closes the document and reader
            pdf.Close();
            // You can also add GC.SuppressFinalize(this);
        }

        public IReadOnlyList<TextSpan> CaptureTextSpans(int? page = null)
        {
            var result = new List<TextSpan>();
            var processor = new PdfCanvasProcessor(new TextCaptureListener(result));
            if (page is int one)
            {
                processor.ProcessPageContent(pdf.GetPage(one));
            }
            else
            {
                for (int p = 1; p <= pdf.GetNumberOfPages(); p++)
                    processor.ProcessPageContent(pdf.GetPage(p));
            }
            return result;
        }

        public IReadOnlyList<VectorRect> GetRectangles(int? page = null)
        {
            var shapes = PdfPathExtractor.Extract(pdf);
            return new List<VectorRect>(); // placeholder until detection is implemented
        }

        public XDocument? GetEmbeddedIsdoc()
        {
            var tree = pdf.GetCatalog().GetNameTree(PdfName.EmbeddedFiles);
            var entries = tree?.GetNames();
            if (entries == null || entries.Count == 0)
                return null;

            foreach (var kv in entries)
            {
                // kv is KeyValuePair<PdfString, PdfObject>
                PdfObject val = kv.Value;

                // Resolve to a FileSpec dictionary (can be direct or indirect)
                PdfDictionary? fs = val as PdfDictionary
                                    ?? (val is PdfIndirectReference ir ? ir.GetRefersTo() as PdfDictionary : null);
                if (fs == null) continue;

                // File name (UF preferred, else F)
                string fileName = fs.GetAsString(PdfName.UF)?.ToString()
                               ?? fs.GetAsString(PdfName.F)?.ToString()
                               ?? string.Empty;

                // Embedded file stream (EF/F or EF/UF)
                var ef = fs.GetAsDictionary(PdfName.EF);
                var stream = ef?.GetAsStream(PdfName.F) ?? ef?.GetAsStream(PdfName.UF);
                byte[]? bytes = stream?.GetBytes();

                // MIME (Subtype) if present on the stream
                string mime = stream?.GetAsName(PdfName.Subtype)?.ToString() ?? string.Empty;

                // Accept ISDOC/XML
                if ((bytes?.Length ?? 0) > 0 &&
                    (fileName.EndsWith(".isdoc", StringComparison.OrdinalIgnoreCase)
                     || fileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                     || mime.Contains("xml", StringComparison.OrdinalIgnoreCase)))
                {
                    string xmlText = DetectAndDecodeString(bytes);
                    var xdoc = XDocument.Parse(xmlText, LoadOptions.PreserveWhitespace);
                    return xdoc;
                }
            }
            return null;
        }

        public IDictionary<string, string> GetAcroFormFields()
        {
            var form = PdfFormCreator.GetAcroForm(pdf, false);
            if (form != null)
            {
                return form.GetAllFormFields().ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value.GetValueAsString()
                );
            }
            return new Dictionary<string, string>();
        }

        public void ExtractAllBarcodesFromPage(PdfTemplate template, int pageNo)
        {
            var barcodeReader = new ZXingCpp.BarcodeReader() { Formats = BarcodeFormats.Any, TryInvert = true };

            var currentPage = template.GetPage(pageNo); // Get the correct page from the template
            var listener = new ImageCaptureListener(); // Create a new listener for this page
            var processor = new PdfCanvasProcessor(listener);

            // Process the page content
            processor.ProcessPageContent(pdf.GetPage(pageNo));

            if (listener.Images.Count == 0) return; // No images on this page

            Debug.WriteLine($"Found {listener.Images.Count} images on page {pageNo}");

            foreach (var bitmap in listener.Images)
            {
                using (bitmap) // Ensure bitmap is disposed
                {
                    SKBitmap skBitmap;
                    using (var pngStream = new MemoryStream())
                    {
                        bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                        pngStream.Position = 0;
                        skBitmap = SKBitmap.Decode(pngStream);
                    }

                    if (skBitmap == null) continue;

                    using (skBitmap)
                    {
                        using (var img = skBitmap.Copy(SKColorType.Gray8))
                        {
                            if (img == null) continue;

                            var iv = new ImageView(img.GetPixels(), img.Info.Width, img.Info.Height, ZXingCpp.ImageFormat.Lum);
                            var barcodes = barcodeReader.From(iv); // Scan for codes

                            if (barcodes != null && barcodes.Length > 0)
                            {
                                foreach (var barcode in barcodes)
                                {
                                    if (string.IsNullOrEmpty(barcode.Text)) continue;
                                    InspectorBarcode? decoded = BarcodeDecoder.ParseQrCodeData(barcode.Text);
                                    if (decoded != null)
                                    {
                                        currentPage.Barcodes.Add(decoded);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        public void ExtractAllBarcodes(PdfTemplate template)
        {
            var barcodeReader = new ZXingCpp.BarcodeReader() { Formats = BarcodeFormats.Any, TryInvert = true };

            // Loop by PAGE, not by object
            for (int i = 1; i <= pdf.GetNumberOfPages(); i++)
            {
                var currentPage = template.GetPage(i);
                var listener = new ImageCaptureListener(); // Create a new listener for this page
                var processor = new PdfCanvasProcessor(listener);

                // Process the page content
                processor.ProcessPageContent(pdf.GetPage(i));

                if (listener.Images.Count == 0) continue; // No images on this page

                Debug.WriteLine($"Found {listener.Images.Count} total image/mask objects on page {i}");

                // Now, loop through all images *and* masks found on this page
                foreach (var bitmap in listener.Images)
                {
                    // --- This is your existing, optimized ZXingCpp pipeline ---
                    // It will scan both 'imageBitmap' and 'maskBitmap'

                    // Pass the bitmap to the helper
                    var foundBarcodes = DecodeBitmap(bitmap, barcodeReader);

                    if (foundBarcodes.Count > 0)
                    {
                        Debug.WriteLine($"*** Found {foundBarcodes.Count} barcodes on page {i} ***");

                        // Add the decoded barcode(s) to the *current page*
                        currentPage.Barcodes.AddRange(foundBarcodes);
                    }
                }
            }
        }

        /// <summary>
        /// This is your existing ZXing/SkiaSharp logic, as a helper.
        /// </summary>
        private List<InspectorBarcode> DecodeBitmap(Bitmap bitmap, ZXingCpp.BarcodeReader barcodeReader)
        {
            var barcodesFound = new List<InspectorBarcode>();
            if (bitmap == null) return barcodesFound;

            using (bitmap) // The bitmap is disposed of here
            {
                bitmap.Save("f:\\Projects\\DecodePdf\\Debug\\Debug.png", System.Drawing.Imaging.ImageFormat.Png);
                SKBitmap skBitmap;
                using (var pngStream = new MemoryStream())
                {
                    bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                    pngStream.Position = 0;
                    skBitmap = SKBitmap.Decode(pngStream);
                }

                if (skBitmap == null) return barcodesFound;

                using (skBitmap)
                using (var img = skBitmap.Copy(SKColorType.Gray8))
                {
                    if (img == null) return barcodesFound;

                    var iv = new ImageView(img.GetPixels(), img.Info.Width, img.Info.Height, ZXingCpp.ImageFormat.Lum);
                    var barcodes = barcodeReader.From(iv);

                    if (barcodes != null && barcodes.Length > 0)
                    {
                        foreach (var barcode in barcodes)
                        {
                            if (string.IsNullOrEmpty(barcode.Text)) continue;
                            InspectorBarcode? decoded = BarcodeDecoder.ParseQrCodeData(barcode.Text);
                            if (decoded != null)
                            {
                                barcodesFound.Add(decoded);
                            }
                        }
                    }
                }
            }
            return barcodesFound;
        }

        public List<InspectorBarcode> GetQrCodesData(int? page = null)
        {
            var barcodeReader = new ZXingCpp.BarcodeReader() { Formats = BarcodeFormats.Any, TryInvert = true };
            var barcodesFound = new List<InspectorBarcode>();

            for (int i = 1; i <= pdf.GetNumberOfPdfObjects(); i++)
            {
                var imageStream = pdf.GetPdfObject(i);
                if (imageStream != null && imageStream.IsStream() && imageStream.ToString().Contains("/Subtype /Image"))
                {
                    var dbg1 = imageStream.GetObjectType(); // Ensure it's loaded
                    var dbg2 = imageStream.GetIndirectReference(); // Ensure it's loaded

                    var image = new PdfImageXObject(imageStream as PdfStream);
                    using (var stream = new MemoryStream(image.GetImageBytes()))
                    {
                        using (Bitmap bitmap = (Bitmap)new Bitmap(stream))
                        {
                            if (bitmap != null)
                            {
                                bitmap.Save("f:\\Projects\\DecodePdf\\Debug\\DebugObjects.png", System.Drawing.Imaging.ImageFormat.Png); // Debug line to save the image

                                InspectorBarcode? decoded = null;
                                SKBitmap skBitmap;
                                using (var pngStream = new MemoryStream())
                                {
                                    bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                                    pngStream.Position = 0; // Rewind the stream
                                    skBitmap = SKBitmap.Decode(pngStream);
                                }

                                if (skBitmap != null)
                                {
                                    using (var img = skBitmap.Copy(SKColorType.Gray8))
                                    {
                                        if (img != null)
                                        {
                                            var iv = new ImageView(img.GetPixels(), img.Info.Width, img.Info.Height, ZXingCpp.ImageFormat.Lum);
                                            var barcodeText = barcodeReader.From(iv);
                                            if (barcodeText != null && barcodeText.Length > 0)
                                                decoded = BarcodeDecoder.ParseQrCodeData(barcodeText[0].Text);
                                        }
                                    }
                                }
                                if (decoded != null)
                                    barcodesFound.Add(decoded);
                            }
                        }
                    }
                }
            }
            return barcodesFound;
        }

        /// <summary>
        /// Converts an iText PdfImageXObject into a System.Drawing.Bitmap.
        /// </summary>
        private Bitmap? ConvertPdfImageToBitmap(PdfImageXObject image)
        {
            try
            {
                byte[] imageBytes = image.GetImageBytes();
                if (imageBytes == null) return null;

                using (var stream = new MemoryStream(imageBytes))
                {
                    // Create a copy to avoid stream-closed errors
                    var bitmap = new Bitmap(stream);
                    return new Bitmap(bitmap);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to convert PDF image to bitmap: {ex.Message}");
                return null;
            }
        }



        private static string DetectAndDecodeString(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes);

            try { return Encoding.UTF8.GetString(bytes); }
            catch { return Encoding.GetEncoding(1250).GetString(bytes); }
        }

        /// <summary>
        /// This is your existing ZXing/SkiaSharp logic, now as a helper.
        /// It takes a Bitmap and returns any barcodes found in it.
        /// </summary>

        // ---------------- internal listener for text ----------------
/*
        private sealed class TextListener : IEventListener
        {
            private readonly List<TextSpan> _out;

            public TextListener(List<TextSpan> sink) => _out = sink;

            public void EventOccurred(IEventData data, EventType type)
            {
                if (type != EventType.RENDER_TEXT)
                {
                    return;
                }
                var tri = (TextRenderInfo)data;

                var asc = tri.GetAscentLine().GetBoundingRectangle();
                var desc = tri.GetDescentLine().GetBoundingRectangle();

                float left = (float)System.Math.Min(asc.GetX(), desc.GetX());
                float bottom = (float)System.Math.Min(asc.GetY(), desc.GetY());
                float right = (float)System.Math.Max(asc.GetRight(), desc.GetRight());
                float top = (float)System.Math.Max(asc.GetTop(), desc.GetTop());

                // Note: iText7 doesn't expose page number here; your PathCaptureListener
                // tracks page externally. If you need page per span, process per page and pass it in.
                // For now we set Page = 0 to mean "unknown / current".
                _out.Add(new TextSpan(tri.GetText(), left, bottom, right, top, 0));
            }

            public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_TEXT };
        }
*/
    }
}
