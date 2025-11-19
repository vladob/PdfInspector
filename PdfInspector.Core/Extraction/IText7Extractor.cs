using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using PdfInspector.Core.Parsing;
using PdfInspector.Domain.Model;
using SkiaSharp;
using System.Diagnostics;
using System.Drawing;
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
            List<TextSpan> result = new();

            if (page != null)
            {
                TextCaptureListener listener = new((int)page);
                PdfCanvasProcessor processor = new(listener);
                processor.ProcessPageContent(pdf.GetPage((int)page));
                result = listener.TextSpans;
            }
            else
            {
                for (int p = 1; p <= pdf.GetNumberOfPages(); p++)
                {
                    TextCaptureListener listener = new(p);
                    PdfCanvasProcessor processor = new(listener);
                    processor.ProcessPageContent(pdf.GetPage(p));
                    result.AddRange(listener.TextSpans);
                }
            }
            
            return result;
        }

        public IReadOnlyList<VectorRect> GetRectangles(int? page = null)
        {
            //List<PathShape> shapes = PdfPathExtractor.Extract(pdf);
            return []; // placeholder until detection is implemented
        }

        public XDocument? GetEmbeddedIsdoc()
        {
            PdfNameTree tree = pdf.GetCatalog().GetNameTree(PdfName.EmbeddedFiles);
            IDictionary<PdfString, PdfObject>? entries = tree?.GetNames();
            if (entries == null || entries.Count == 0)
                return null;

            foreach (KeyValuePair<PdfString, PdfObject> kv in entries)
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
                PdfDictionary? ef = fs.GetAsDictionary(PdfName.EF);
                PdfStream? stream = ef?.GetAsStream(PdfName.F) ?? ef?.GetAsStream(PdfName.UF);
                byte[]? bytes = stream?.GetBytes();

                // MIME (Subtype) if present on the stream
                string mime = stream?.GetAsName(PdfName.Subtype)?.ToString() ?? string.Empty;

                // Accept ISDOC/XML
                if (bytes != null) { 
                    if ((bytes?.Length ?? 0) > 0 &&
                        (fileName.EndsWith(".isdoc", StringComparison.OrdinalIgnoreCase)
                         || fileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                         || mime.Contains("xml", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (bytes != null) // null check just to supress warning
                        {
                            string xmlText = DetectAndDecodeString(bytes);
                            XDocument xdoc = XDocument.Parse(xmlText, LoadOptions.PreserveWhitespace);
                            return xdoc;
                        }
                    }
                }
            }
            return null;
        }

        public IDictionary<string, string> GetAcroFormFields()
        {
            PdfAcroForm form = PdfFormCreator.GetAcroForm(pdf, false);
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
            BarcodeReader barcodeReader = new() { Formats = BarcodeFormats.Any, TryInvert = true };

            TemplatePage currentPage = template.GetPage(pageNo); // Get the correct page from the template
            ImageCaptureListener listener = new(); // Create a new listener for this page
            PdfCanvasProcessor processor = new(listener);

            // Process the page content
            processor.ProcessPageContent(pdf.GetPage(pageNo));

            if (listener.Images.Count == 0) return; // No images on this page

            //Debug.WriteLine($"Found {listener.Images.Count} images on page {pageNo}");

            foreach (Bitmap bitmap in listener.Images)
            {
                using (bitmap) // Ensure bitmap is disposed
                {
                    SKBitmap skBitmap;
                    using (MemoryStream pngStream = new())
                    {
                        bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                        pngStream.Position = 0;
                        skBitmap = SKBitmap.Decode(pngStream);
                    }

                    if (skBitmap == null) continue;

                    using (skBitmap)
                    {
                        using SKBitmap img = skBitmap.Copy(SKColorType.Gray8);
                        if (img == null) continue;

                        ImageView iv = new(img.GetPixels(), img.Info.Width, img.Info.Height, ZXingCpp.ImageFormat.Lum);
                        Barcode[] barcodes = barcodeReader.From(iv); // Scan for codes

                        if (barcodes != null && barcodes.Length > 0)
                        {
                            foreach (Barcode barcode in barcodes)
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

        private static string DetectAndDecodeString(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes);

            try { return Encoding.UTF8.GetString(bytes); }
            catch { return Encoding.GetEncoding(1250).GetString(bytes); }
        }
    }
}
