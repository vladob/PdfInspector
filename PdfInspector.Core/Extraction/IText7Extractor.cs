using iText.Bouncycastle;
using iText.Commons.Datastructures;
using iText.Forms;
using iText.Forms.Fields;
using iText.Forms.Xfa;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;
using iText.StyledXmlParser.Jsoup.Nodes;
using PdfInspector.Core.Parsing;
using PdfInspector.Domain.Model;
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
    public sealed class IText7Extractor : IPdfGeometryExtractor
    {
        public IDictionary<string, string> GetFormFields(string pdfPath)
        {
            using var pdf = new PdfDocument(new PdfReader(pdfPath));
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



        public IReadOnlyList<TextSpan> GetTextSpans(string pdfPath, int? page = null)
        {
            var result = new List<TextSpan>();
            PdfReader pdfReader = new(pdfPath);
            PdfDocument pdfDocument = new(pdfReader);
            using var pdf = new PdfDocument(new PdfReader(pdfPath));
            var processor = new PdfCanvasProcessor(new TextListener(result));
            PdfCatalog catalog = pdf.GetCatalog();
            var collection = catalog.GetCollection();
            var acroForm = catalog.GetPdfObject().GetAsDictionary(PdfName.AcroForm);

            var metadata2 = pdf.GetXmpMetadata();

            var tree = pdf.GetCatalog().GetNameTree(PdfName.EmbeddedFiles);
            var entries = tree?.GetNames();

            //Dictionary<int, string> pdfObjects = new Dictionary<int, string>();

            for(int i = 1; i <= pdf.GetNumberOfPdfObjects(); i++)
            {
                var obj = pdf.GetPdfObject(i);
                if (obj != null)
                {
                    //pdfObjects[i] = obj.ToString();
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
            //var acroFormData = GetAcroForm(pdf);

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

        public List<InspectorBarcode> GetQrCodesData(string pdfPath, int? page = null)
        {
            var barcodesFound = new List<InspectorBarcode>();
            using var pdf = new PdfDocument(new PdfReader(pdfPath));

            for (int i = 1; i <= pdf.GetNumberOfPdfObjects(); i++)
            {
                var imageStream = pdf.GetPdfObject(i);
                if (imageStream != null)
                {
                    //pdfObjects[i] = obj.ToString();
                    if (imageStream.IsStream())
                    {
                        if (imageStream.ToString().Contains("/Subtype /Image"))
                        {
                            if (imageStream != null)
                            {
                                var image = new PdfImageXObject(imageStream as PdfStream);
                                using (var stream = new MemoryStream(image.GetImageBytes()))
                                {
                                    using (Bitmap bitmap = (Bitmap)new Bitmap(stream))
                                    {
                                        barcodesFound = GetQrCodesData(bitmap);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return barcodesFound;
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
            if (image == null)
            {
                return string.Empty;
            }

            // --- This block is the fix ---
            // 1. Save the System.Drawing.Bitmap to a MemoryStream
            SKBitmap skBitmap;
            using (var stream = new MemoryStream())
            {
                // Save in a standard format, e.g., Png
                image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                stream.Position = 0; // Rewind the stream

                // 2. Decode the stream using SkiaSharp
                skBitmap = SKBitmap.Decode(stream);
            }
            // --- End of fix ---

            if (skBitmap == null)
            {
                // SKBitmap.Decode failed
                return string.Empty;
            }

            // Now, use the skBitmap to follow the ZXingCpp demo
            using (skBitmap)
            {
                // 3. Convert to 8-bit Grayscale as recommended by the demo
                //    This prepares it for the ImageFormat.Lum
                using (var img = skBitmap.Copy(SKColorType.Gray8))
                {
                    if (img == null) return string.Empty; // Copy failed

                    // 4. Create the ImageView for ZXingCpp
                    var iv = new ImageView(img.GetPixels(), img.Info.Width, img.Info.Height, ZXingCpp.ImageFormat.Lum);

                    // 5. Set up the BarcodeReader
                    var barcodeReader = new ZXingCpp.BarcodeReader()
                    {
                        Formats = BarcodeFormats.Any,
                        TryInvert = true
                    };

                    // 6. Read the barcodes. 'From' returns a List<Barcode>.
                    var results = barcodeReader.From(iv);

                    PayBySquareData? payData;
                    QrFakturaData? fakturaData;

                    if (results != null && results.Length > 0)
                    {
                        Debug.Print($"Found {results.Length} barcodes.");
                        string? qrText = results[0].Text;

                        // --- 1. Check for QR Faktura (Czech) ---
                        if (qrText.StartsWith("SID*"))
                        {
                            Console.WriteLine("Format identified: QR Faktura (CZ)");

                            var decoder = new QrFakturaDecoder();
                            fakturaData = decoder.Decode(qrText);

                            Console.WriteLine($"Successfully decoded QR Faktura. Invoice ID: {fakturaData.ID}");
                        }
                        // --- 2. Check for "bysquare" (Slovak) ---
                        else if (qrText.StartsWith("000"))
                        {
                            Console.WriteLine("Format identified: bysquare (PAY or variant)");

                            try
                            {
                                var decoder = new PayBySquareDecoder();
                                payData = decoder.Decode(qrText);

                                Console.WriteLine($"Successfully decoded bysquare. IBAN: {payData.IBAN}");
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"Failed to decode bysquare string: {ex.Message}");
                            }
                        }
                        // --- 3. Fallback ---
                        else
                        {
                            Console.WriteLine("QR code scanned, but format is not recognized.");
                        }
                    }
                }
            }
            return resultText;
        }

        public List<InspectorBarcode> GetQrCodesData(Bitmap image)
        {
            var barcodesFound = new List<InspectorBarcode>();
            if (image == null)
            {
                return barcodesFound;
            }

            // 1. Save the System.Drawing.Bitmap to a MemoryStream
            SKBitmap skBitmap;
            using (var stream = new MemoryStream())
            {
                image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                stream.Position = 0;
                skBitmap = SKBitmap.Decode(stream);
            }

            if (skBitmap == null)
            {
                return barcodesFound;
            }

            using (skBitmap)
            {
                using (var img = skBitmap.Copy(SKColorType.Gray8))
                {
                    if (img == null) return barcodesFound;

                    var iv = new ImageView(img.GetPixels(), img.Info.Width, img.Info.Height, ZXingCpp.ImageFormat.Lum);
                    var barcodeReader = new ZXingCpp.BarcodeReader()
                    {
                        Formats = BarcodeFormats.Any,
                        TryInvert = true
                    };

                    // 6. Read the barcodes. 'From' returns a List<Barcode>.
                    var results = barcodeReader.From(iv);

                    if (results != null && results.Length > 0)
                    {
                        Debug.Print($"Found {results.Length} barcodes.");

                        // --- LOOP THROUGH ALL RESULTS ---
                        foreach (var result in results)
                        {
                            string qrText = result.Text;
                            if (string.IsNullOrEmpty(qrText)) continue;

                            // --- 1. Check for QR Faktura (Czech) ---
                            if (qrText.StartsWith("SID*"))
                            {
                                var decoder = new QrFakturaDecoder();
                                var fakturaData = decoder.Decode(qrText);
                                barcodesFound.Add(new InspectorBarcode
                                {
                                    BarcodeType = "QrFaktura",
                                    CapturedText = qrText,
                                    Decoded = fakturaData
                                });
                                Console.WriteLine($"Successfully decoded QR Faktura. Invoice ID: {fakturaData.ID}");
                            }
                            // --- 2. Check for "bysquare" (Slovak) ---
                            else if (qrText.StartsWith("000"))
                            {
                                try
                                {
                                    var decoder = new PayBySquareDecoder();
                                    var payData = decoder.Decode(qrText);
                                    barcodesFound.Add(new InspectorBarcode
                                    {
                                        BarcodeType = "PayBySquare",
                                        CapturedText = qrText,
                                        Decoded = payData
                                    });
                                    Console.WriteLine($"Successfully decoded bysquare. IBAN: {payData.IBAN}");
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"Failed to decode bysquare string: {ex.Message}");
                                    barcodesFound.Add(new InspectorBarcode { BarcodeType = "PayBySquare (Error)", CapturedText = qrText, Decoded = null });
                                }
                            }
                            // --- 3. Check for UPN QR (Slovenian) ---
                            else if (qrText.StartsWith("UPNQR"))
                            {
                                var decoder = new UpnQrDecoder();
                                var upnData = decoder.Decode(qrText);
                                barcodesFound.Add(new InspectorBarcode
                                {
                                    BarcodeType = "UpnQr",
                                    CapturedText = qrText,
                                    Decoded = upnData
                                });
                                Console.WriteLine($"Successfully decoded UPN QR. Payee: {upnData.PayeeName}");
                            }
                            // --- 4. Fallback (Unknown) ---
                            else
                            {
                                barcodesFound.Add(new InspectorBarcode
                                {
                                    BarcodeType = "Unknown",
                                    CapturedText = qrText,
                                    Decoded = null
                                });
                                Console.WriteLine("QR code scanned, but format is not recognized.");
                            }
                        }
                    }
                }
            }
            return barcodesFound;
        }

        public class UpnQrDecoder
        {
            public UpnQrData Decode(string qrText)
            {
                try
                {
                    var lines = qrText.Split(new[] { '\n' }, StringSplitOptions.None);

                    // Helper to safely get a line
                    string? GetLine(int index) => (lines.Length > index) ? lines[index] : null;

                    return new UpnQrData
                    {
                        // Based on the fixed-line format you provided
                        PayerName = GetLine(5),
                        PayerAddress = GetLine(6),
                        PayerCity = GetLine(7),
                        Amount = GetLine(8),
                        Purpose = GetLine(11),
                        DueDate = GetLine(12),
                        PayeeIBAN = GetLine(13),
                        PayeeReference = GetLine(14),
                        PayeeName = GetLine(15),
                        PayeeAddress = GetLine(16),
                        PayeeCity = GetLine(17)
                    };
                }
                catch (Exception)
                {
                    // Handle or log the parsing error
                    return new UpnQrData(); // Return empty object
                }
            }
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
