using iText.Commons.Datastructures;
using iText.Forms;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;
using PdfInspector.Core.Parsing;
using PdfInspector.Domain.Model;
using System.Data.SqlTypes;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Formatters;
using System.Text;
using System.Xml.Linq;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using ZXing.Windows.Compatibility;


namespace PdfInspector.Core.Extraction
{
    /// <summary>
    /// iText7-based extractor (9.x-friendly). Text via RENDER_TEXT.
    /// Vector rectangles will be derived from path shapes using your PathCaptureListener.
    /// </summary>
    public sealed class IText7Extractor : IPdfGeometryExtractor
    {
        /*
        /// <summary>
        /// Capture vector paths (stroke/fill) with PathCaptureListener.
        /// Coordinates are in PDF points, page space.
        /// </summary>
        public static List<PathShape> NotUsed_GetPaths(string pdfPath, int? page = null)
        {
            var shapes = new List<PathShape>();

            using var reader = new PdfReader(pdfPath);
            using var pdf = new PdfDocument(reader);

            if (page.HasValue)
            {
                int p = page.Value; // 1-based
                var listener = new PathCaptureListener();
                var proc = new PdfCanvasProcessor(listener);
                proc.ProcessPageContent(pdf.GetPage(p));

                shapes.AddRange(listener.Shapes);
            }
            else
            {
                int total = pdf.GetNumberOfPages();
                for (int p = 1; p <= total; p++)
                {
                    var listener = new PathCaptureListener();
                    var proc = new PdfCanvasProcessor(listener);
                    proc.ProcessPageContent(pdf.GetPage(p));
                    shapes.AddRange(listener.Shapes);
                }
            }

            // Make sure the Page number is set (if your listener didn’t already do it)
            for (int i = 0; i < shapes.Count; i++)
            {
                if (shapes[i].Page == 0)
                {
                    // If you need to tag page numbers, you can do so in the listener itself.
                    // Left here as a reminder: set Page inside PathCaptureListener during capture.
                }
            }

            return shapes;
        }
*/        
        public IReadOnlyList<TextSpan> GetTextSpans(string pdfPath, int? page = null)
        {
            var result = new List<TextSpan>();

            //var props = new ReaderProperties().SetPassword(Encoding.UTF8.GetBytes("password"));
            //using var pdf = new PdfDocument(new PdfReader(pdfPath, props));

            using var pdf = new PdfDocument(new PdfReader(pdfPath));
            var processor = new PdfCanvasProcessor(new TextListener(result));
            PdfCatalog catalog = pdf.GetCatalog();
            var pdfdInfo = pdf.GetDocumentInfo();
            var x  = pdf.GetFingerPrint();
            var y = pdf.GetNumberOfPdfObjects();
            var z = catalog.GetPdfObject().GetIndirectReference();
            var w = pdf.GetOutlines(false);
            var v = pdf.GetStructTreeRoot();
            //var u = pdf.GetTagStructureContext();
            var metadata = pdf.GetXmpMetadata();

            Dictionary<int, string> pdfObjects = new Dictionary<int, string>();

            for(int i = 1; i <= pdf.GetNumberOfPdfObjects(); i++)
            {
                var obj = pdf.GetPdfObject(i);
                if (obj != null)
                {
                    pdfObjects[i] = obj.ToString();
                    if (obj.IsStream())
                    {
                        if (obj.ToString().Contains("/Subtype /Image"))
                        {
                            var qrdata2 = GetQrCodeData(obj as PdfStream);
                        }
                    }
                }
            }

            var isdocstreem = GetEmbeddedIsdoc(pdfPath);

            var acroFormData = GetAcroForm(pdf);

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

        public IReadOnlyList<VectorRect> GetRectangles(string pdfPath, int? page = null)
        {
            // Use your existing path pipeline to collect shapes.
            var shapes = PdfPathExtractor.Extract(pdfPath);

            // TODO: when you implement DetectRectangles, map to VectorRect here:
            // var rects = PdfPathExtractor.DetectRectangles(shapes)
            //     .Select(r => new VectorRect(r.Left, r.Bottom, r.Right, r.Top, r.Filled, r.Stroked, r.Page))
            //     .ToList();

            return new List<VectorRect>(); // placeholder until detection is implemented
        }

        public byte[] GetEmbeddedIsdoc(string pdfPath)
        {
            using var pdf = new PdfDocument(new PdfReader(pdfPath));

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
                    string xmlText = DetectAndDecode(bytes);
                    var xdoc = XDocument.Parse(xmlText, LoadOptions.PreserveWhitespace);
                    return bytes!;
                }
            }
            return null;
        }

        //        public string GetQrCodeData(PdfDocument pdfDoc, int objectId) //, string debugPath)
        public string GetQrCodeData(PdfStream imageStream)
        {
            string result = string.Empty;
            if (imageStream != null)
            {
                var image = new PdfImageXObject(imageStream);
                using (var stream = new MemoryStream(image.GetImageBytes()))
                {
                    using (Bitmap bitmap = (Bitmap)new Bitmap(stream))
                    {
                        result = GetQrCodeData(bitmap);
                    }
                }
            }
            return result;
        }

        public string GetQrCodeData(Bitmap image) //, string debugPath)
        {
            string resultText = string.Empty;
            if (image != null)
            {
/*
                //image.Save("f:\\Projects\\DecodePdf\\Debug\\Test_Original.png", ImageFormat.Png);

                // --- SOLUTION: LAUNDER THE IMAGE WITH A NEW BORDER ---

                // 1. Define a border size
                int border = 20; // 20 pixels is usually more than enough

                // 2. Create a new, larger bitmap, filled with white.
                //    We also enforce the 32bppArgb format for maximum compatibility.
                Bitmap borderedImage = new Bitmap(
                    image.Width + border * 2,
                    image.Height + border * 2,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb
                );

                // 3. Draw the original image onto the center of the new white canvas
                using (Graphics g = Graphics.FromImage(borderedImage))
                {
                    g.Clear(Color.White); // Fill with white
                    g.DrawImage(image, new Rectangle(border, border, image.Width, image.Height));
                }

                // Save for debugging, you'll see the new border
                //borderedImage.Save("f:\\Projects\\DecodePdf\\Debug\\Test_Bordered.png", ImageFormat.Png);
*/

                using (image)
                {
                    var barcodeReader = new BarcodeReader
                    {
                        AutoRotate = true,
                        Options =
                            {
                                TryHarder = true,     // Spend more time on the image
                                TryInverted = true,   // You already had this, it's good
                                // Be specific, if you only want QR codes
                                PossibleFormats = new[] { BarcodeFormat.QR_CODE }
                            }
                    };

                    var result = barcodeReader.Decode(image);

                    if (result != null)
                    {
                        PayBySquareDecoder decoder = new PayBySquareDecoder();
                        var qrCodeData = decoder.Decode(result.Text);
                        // Do something with the decoded QR code data

                        resultText = result.Text; // Return the data
                    }
                }
            }
            return resultText;
        }


        private Bitmap CloneTo32bppArgbOld(Bitmap bmpIn)
        {
            // Create a new bitmap with the good, standard format
            Bitmap bmpOut = new Bitmap(bmpIn.Width, bmpIn.Height, PixelFormat.Format32bppArgb);

            // Draw the problematic bitmap onto the new one
            using (Graphics g = Graphics.FromImage(bmpOut))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;

                g.DrawImage(bmpIn, 0, 0, bmpIn.Width, bmpIn.Height);
            }
            return bmpOut;
        }

        private static string DetectAndDecode(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes);

            try { return Encoding.UTF8.GetString(bytes); }
            catch { return Encoding.GetEncoding(1250).GetString(bytes); }
        }

        public string GetAcroForm(PdfDocument pdfDoc)
        {
            var form = PdfAcroForm.GetAcroForm(pdfDoc, false);
            if (form != null)
            {
                var fields = form.GetAllFormFields();

                // You can get data by field name
                // string invoiceNumber = fields.GetValue("InvoiceNumberField");

                // Or loop through all fields
                foreach (var field in fields.Values)
                {
                    string fieldName = field.GetFieldName().ToString();
                    string fieldValue = field.GetValueAsString();
                }
            }
            return string.Empty;
        }

        // ---------------- internal listener for text ----------------

        private sealed class TextListener : IEventListener
        {
            private readonly List<TextSpan> _out;

            public TextListener(List<TextSpan> sink) => _out = sink;

            public void EventOccurred(IEventData data, EventType type)
            {
                if (type != EventType.RENDER_TEXT) return;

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
    }
}
