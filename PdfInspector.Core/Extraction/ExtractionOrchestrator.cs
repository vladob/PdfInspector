using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using PdfInspector.Core.Analysis; // Ensure this namespace exists for PathShapeAnalyzer
using PdfInspector.Core.Parsing;
using PdfInspector.Domain;
using PdfInspector.Domain.Model;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ZXingCpp;

namespace PdfInspector.Core.Extraction
{
    public class ExtractionOrchestrator : IDisposable
    {
        private readonly string _pdfPath;
        private readonly PdfDocument _pdfDocument;
        private readonly PdfReader _pdfReader;

        private readonly BarcodeReader _zxingReader = new()
        {
            Formats = BarcodeFormats.Any,
            TryInvert = true
        };

        public ExtractionOptions Options { get; }

        public ExtractionOrchestrator(string pdfPath, ExtractionOptions? options = null)
        {
            _pdfPath = pdfPath;
            Options = options ?? new ExtractionOptions();

            _pdfReader = new PdfReader(_pdfPath);
            _pdfDocument = new PdfDocument(_pdfReader);
        }

        public PdfTemplate CaptureAll(PdfTemplate? existingTemplate = null)
        {
            return CaptureRange(existingTemplate, 1, _pdfDocument.GetNumberOfPages());
        }

        public PdfTemplate CaptureRange(PdfTemplate? existingTemplate, int fromPage, int toPage)
        {
            var template = existingTemplate ?? new PdfTemplate();
            int start = Math.Max(1, fromPage);
            int end = Math.Min(_pdfDocument.GetNumberOfPages(), toPage);

            // 1. Document Level Extraction
            if (Options.ExtractAcroForm && template.AcroFormFields.Count == 0)
            {
                ExtractAcroFormFields(template);
            }

            // 2. Page Loop
            for (int i = start; i <= end; i++)
            {
                // Ensure the page exists and has the Owner link set
                var page = template.GetPage(i);
                ProcessPage(page, i);
            }

            return template;
        }

        private void ProcessPage(TemplatePage page, int pageNumber)
        {
            var pdfPage = _pdfDocument.GetPage(pageNumber);
            var pageSize = pdfPage.GetPageSize();
            page.Width = pageSize.GetWidth();
            page.Height = pageSize.GetHeight();

            // --- 1. Setup Listeners ---
            var composite = new CompositeEventListener();

            TextCaptureListener? textListener = null;
            if (Options.ExtractTexts)
            {
                textListener = new TextCaptureListener(pageNumber);
                composite.AddListener(textListener);
            }

            PathCaptureListener? pathListener = null;
            if (Options.ExtractPaths)
            {
                pathListener = new PathCaptureListener(Options);
                composite.AddListener(pathListener);
            }

            ImageCaptureListener? imageListener = null;
            if (Options.ExtractImages || Options.DecodeBarcodes)
            {
                imageListener = new ImageCaptureListener
                {
                    MaxImageWidth = Options.MaxImagePixelWidth,
                    MaxImageHeight = Options.MaxImagePixelHeight
                };
                composite.AddListener(imageListener);
            }

            // --- 2. Execute Parsing (Single Pass) ---
            if (composite.GetSupportedEvents().Count > 0)
            {
                var processor = new PdfCanvasProcessor(composite);
                processor.ProcessPageContent(pdfPage);
            }

            // --- 3. Post-Processing & Hierarchy Building ---

            // A. Texts -> Group into "[System] Retrieved: TextBounds"
            if (textListener != null && textListener.TextSpans.Count > 0)
            {
                // Get/Create the container section
                var textSection = GetOrCreateSystemSection(page, "[System] Retrieved: TextBounds");

                foreach (var span in textListener.TextSpans.OrderByDescending(s => s.Rect.Top).ThenBy(s => s.Rect.Left))
                {
                    var element = new Element
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = span.Text,
                        Type = ElementType.Value,
                        Left = span.Rect.Left,
                        Top = span.Rect.Top,
                        Right = span.Rect.Right,
                        Bottom = span.Rect.Bottom,
                        Baseline = span.Baseline
                        // PageNumber/Owner/ParentId handled by helper
                    };

                    // Add hierarchically
                    AddElementToPage(page, element, textSection);
                }
            }

            // B. Paths -> Group into "[System] Retrieved: Shapes"
            if (pathListener != null && pathListener.Shapes.Count > 0)
            {
                List<CapturedShape> processedShapes = [.. PathShapeAnalyzer.Analyze(pathListener.Shapes, Options).OrderByDescending(s => s.Rect.Top).ThenBy(s => s.Rect.Left)];


                if (processedShapes.Count > 0)
                {
                    var shapeSection = GetOrCreateSystemSection(page, "[System] Retrieved: Shapes");

                    foreach (var shape in processedShapes)
                    {
                        var element = new Element
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Name = shape.Kind.ToString(),
                            Type = shape.Kind switch
                            {
                                ShapeKind.LineH => ElementType.HorizontalLine,
                                ShapeKind.LineV => ElementType.VerticalLine,
                                ShapeKind.Rectangle => ElementType.Rectangle,
                                _ => ElementType.Rectangle // Fallback default
                            },
                            Left = shape.Rect.Left,
                            Top = shape.Rect.Top,
                            Right = shape.Rect.Right,
                            Bottom = shape.Rect.Bottom
                        };

                        AddElementToPage(page, element, shapeSection);
                    }
                }
            }

            // C. Barcodes (Parallel) -> Add directly to Page.Barcodes
            if (imageListener != null && Options.DecodeBarcodes && imageListener.Images.Count > 0)
            {
                ProcessBarcodesParallel(page, imageListener.Images);
            }
        }

        // --- HELPER: Create/Find System Section ---
        private static Element GetOrCreateSystemSection(TemplatePage page, string sectionName)
        {
            // Look in the page's root elements
            var existing = page.Elements.FirstOrDefault(e => e.Name == sectionName && e.Type == ElementType.Section);
            if (existing != null) return existing;

            var section = new Element
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = sectionName,
                Type = ElementType.Section,
                // Locked to full page
                Left = 0,
                Top = page.Height,
                Right = page.Width,
                Bottom = 0,
                // Optional: Mark as locked/system in props
            };

            // Add to root of page
            AddElementToPage(page, section, null);
            return section;
        }

        // --- HELPER: Hierarchical Addition ---
        private static void AddElementToPage(TemplatePage page, Element child, Element? parentSection)
        {
            child.PageNumber = page.Page;
            child.OwnerTemplate = page.OwnerTemplate;

            if (parentSection != null)
            {
                // HIERARCHY: Add to the parent's Children list
                parentSection.Children.Add(child);
                child.ParentId = parentSection.Id;
            }
            else
            {
                // ROOT: Add to the page's Elements list
                page.Elements.Add(child);
                child.ParentId = null;
            }
        }

        private void ProcessBarcodesParallel(TemplatePage page, List<Bitmap> images)
        {
            Parallel.ForEach(images, bitmap =>
            {
                try
                {
                    using (bitmap)
                    {
                        var found = DecodeBitmap(bitmap);
                        if (found.Count > 0)
                        {
                            lock (page.Barcodes)
                            {
                                page.Barcodes.AddRange(found);
                            }
                        }
                    }
                }
                catch { /* Log/Ignore */ }
            });
        }

        private List<DecodedBarcode> DecodeBitmap(Bitmap bitmap)
        {
            var list = new List<DecodedBarcode>();
            try
            {
                SKBitmap skBitmap;
                using (var ms = new MemoryStream())
                {
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    skBitmap = SKBitmap.Decode(ms);
                }

                if (skBitmap == null) return list;

                using (skBitmap)
                using (var img = skBitmap.Copy(SKColorType.Gray8))
                {
                    if (img == null) return list;

                    var iv = new ImageView(img.GetPixels(), img.Info.Width, img.Info.Height, ImageFormat.Lum);
                    var results = _zxingReader.From(iv);

                    foreach (var res in results)
                    {
                        if (string.IsNullOrEmpty(res.Text)) continue;
                        var decoded = BarcodeDecoder.ParseQrCodeData(res.Text);
                        if (decoded != null) list.Add(decoded);
                    }
                }
            }
            catch { /* Ignore */ }
            return list;
        }

        private void ExtractAcroFormFields(PdfTemplate template)
        {
            var form = PdfFormCreator.GetAcroForm(_pdfDocument, false);
            if (form != null && (form.GetXfaForm() == null))
            {
                var fields = form.GetAllFormFields();
                foreach (var kvp in fields)
                {
                    var value = kvp.Value?.GetValueAsString() ?? "";
                    if (!template.AcroFormFields.ContainsKey(kvp.Key))
                    {
                        template.AcroFormFields[kvp.Key] = value;
                    }
                }
            }
        }

        void IDisposable.Dispose()
        {
            _pdfDocument.Close();
            _pdfReader.Close();

            // Tell the Garbage Collector that this object is already cleaned up
            GC.SuppressFinalize(this);
        }
    }
}