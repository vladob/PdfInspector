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
            PdfTemplate template = existingTemplate ?? new PdfTemplate();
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
                TemplatePage page = template.GetPage(i);
                ProcessPage(page, i);
            }

            return template;
        }

        private void ProcessPage(TemplatePage page, int pageNumber)
        {
            PdfPage pdfPage = _pdfDocument.GetPage(pageNumber);
            iText.Kernel.Geom.Rectangle pageSize = pdfPage.GetPageSize();
            page.Width = pageSize.GetWidth();
            page.Height = pageSize.GetHeight();

            // --- 1. Setup Listeners ---
            CompositeEventListener composite = new();

            TextCaptureListener? textListener = null;
            if (Options.ExtractTexts)
            {
                textListener = new TextCaptureListener(pageNumber);
                composite.AddListener(textListener);
            }

            //PathCaptureListener? pathListener = null;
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
                PdfCanvasProcessor processor = new(composite);
                processor.ProcessPageContent(pdfPage);
            }

            // --- 3. Post-Processing & Hierarchy Building ---

            // A. Texts -> Add to Global "TextBounds" Section
            if (textListener != null && textListener.TextSpans.Count > 0)
            {
                Element textSection = GetOrCreateGlobalSystemSection(page.OwnerTemplate!, "[System] Retrieved: TextBounds");

                foreach (TextSpan? span in textListener.TextSpans.OrderByDescending(s => s.Rect.Top).ThenBy(s => s.Rect.Left))
                {
                    Element element = new()
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = span.Text, // Shorten if needed
                        Type = ElementType.Value,
                        Left = span.Rect.Left,
                        Top = span.Rect.Top,
                        Right = span.Rect.Right,
                        Bottom = span.Rect.Bottom,
                        Baseline = span.Baseline,
                        PageNumber = pageNumber // CRITICAL
                    };

                    AddElementToGlobalSection(element, textSection);
                }
            }

            // B. Paths -> Add to Global Shapes/Lines/ClosedAreas Sections
            if (pathListener != null && pathListener.Shapes.Count > 0)
            {
                // Note: PathShapeAnalyzer1 should return processed shapes
                List<CapturedShape> processedShapes = [.. PathShapeAnalyzer.Analyze(pathListener.Shapes, Options)
                                                          .OrderByDescending(s => s.Rect.Top).ThenBy(s => s.Rect.Left)];

                if (processedShapes.Count > 0)
                {
                    Element shapeSection = GetOrCreateGlobalSystemSection(page.OwnerTemplate!, "[System] Retrieved: Shapes");
                    Element linesSection = GetOrCreateGlobalSystemSection(page.OwnerTemplate!, "[System] Retrieved: Lines");
                    Element closedAreasSection = GetOrCreateGlobalSystemSection(page.OwnerTemplate!, "[System] Retrieved: Closed Areas");

                    // 3. Counters for unique naming
                    int lineHCount = 1;
                    int lineVCount = 1;
                    int rectCount = 1;
                    int areaCount = 1;

                    foreach (CapturedShape shape in processedShapes)
                    {
                        string baseName;
                        int counter;
                        switch (shape.Kind)
                        {
                            case ShapeKind.LineH:
                                baseName = "H-Line";
                                counter = lineHCount++;
                                break;
                            case ShapeKind.LineV:
                                baseName = "V-Line";
                                counter = lineVCount++;
                                break;
                            case ShapeKind.Rectangle:
                                baseName = "Rectangle";
                                counter = rectCount++;
                                break;
                            case ShapeKind.ClosedArea:
                                baseName = "Closed Area";
                                counter = areaCount++;
                                break;
                            default:
                                baseName = "Shape";
                                counter = 0;
                                break;
                        }

                        Element element = new()
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Name = baseName + (counter > 0 ? $" {counter}" : ""),
                            Type = shape.Kind switch
                            {
                                ShapeKind.LineH => ElementType.HorizontalLine,
                                ShapeKind.LineV => ElementType.VerticalLine,
                                ShapeKind.Rectangle => ElementType.Rectangle,
                                ShapeKind.ClosedArea => ElementType.ClosedArea,
                                _ => ElementType.Rectangle
                            },
                            Left = shape.Rect.Left,
                            Top = shape.Rect.Top,
                            Right = shape.Rect.Right,
                            Bottom = shape.Rect.Bottom,
                            PageNumber = pageNumber // CRITICAL
                        };

                        // Route to correct global section
                        if (shape.Kind == ShapeKind.LineH || shape.Kind == ShapeKind.LineV)
                        {
                            AddElementToGlobalSection(element, linesSection);
                        }
                        else if (shape.Kind == ShapeKind.ClosedArea)
                        {
                            AddElementToGlobalSection(element, closedAreasSection);
                        }
                        else
                        {
                            AddElementToGlobalSection(element, shapeSection);
                        }
                    }
                }
            }

            // C. Barcodes -> Remain on the Page object (Metadata)
            if (imageListener != null && Options.DecodeBarcodes && imageListener.Images.Count > 0)
            {
                ProcessBarcodesParallel(page, imageListener.ImagesWithBounds);
            }
        }

        private static Element GetOrCreateGlobalSystemSection(PdfTemplate template, string sectionName)
        {
            // Look in the new SystemElements list
            Element? section = template.SystemElements.FirstOrDefault(e => e.Name == sectionName);

            if (section == null)
            {
                section = new Element
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = sectionName,
                    Type = ElementType.Section,
                    IsSystemContainer = true,
                    PageNumber = 0 // 0 = Global / All Pages
                };
                template.SystemElements.Add(section);
            }
            return section;
        }

        private static void AddElementToGlobalSection(Element child, Element globalSection)
        {
            child.OwnerTemplate = globalSection.OwnerTemplate;
            child.ParentId = globalSection.Id;
            globalSection.Children.Add(child);
        }

        // --- HELPER: Create/Find System Section ---
        private static Element GetOrCreateSystemSection(TemplatePage page, string sectionName)
        {
            // Look in the page's root elements
            Element? existing = page.Elements.FirstOrDefault(e => e.Name == sectionName && e.Type == ElementType.Section);
            if (existing != null) return existing;

            Element section = new()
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

        private void ProcessBarcodesParallelOld(TemplatePage page, List<Bitmap> images)
        {
            Parallel.ForEach(images, bitmap =>
            {
                try
                {
                    using (bitmap)
                    {
                        List<DecodedBarcode> found = DecodeBitmap(bitmap);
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

        private void ProcessBarcodesParallel(TemplatePage page, List<(Bitmap Image, PdfRect Rect)> imagesWithBounds)
        {
            // 1. Get/Create Global "Barcodes" Layer
            Element barcodeSection;
            lock (page.OwnerTemplate!)
            {
                barcodeSection = GetOrCreateGlobalSystemSection(page.OwnerTemplate!, "[System] Retrieved: Barcodes");
            }

            Parallel.ForEach(imagesWithBounds, item =>
            {
                try
                {
                    using (item.Image)
                    {
                        // Pass bounds to decoder if needed, or just associate later
                        List<DecodedBarcode> found = DecodeBitmap(item.Image);

                        if (found.Count > 0)
                        {
                            lock (page.OwnerTemplate) // Safety for List.Add
                            {
                                foreach (var code in found)
                                {
                                    // CONVERT TO ELEMENT
                                    Element el = new()
                                    {
                                        Id = Guid.NewGuid().ToString("N"),
                                        Name = $"{code.BarcodeType}: {MakeShortName(code.CapturedText)}",
                                        Type = ElementType.Value, // Or add ElementType.Barcode
                                        PageNumber = page.Page,

                                        // Geometry from ImageCapture
                                        Left = item.Rect.Left,
                                        Top = item.Rect.Top,
                                        Right = item.Rect.Right,
                                        Bottom = item.Rect.Bottom,

                                        BarcodeData = code,

                                        // Store full data in Props or Tag
                                        // We might need a "Data" property on Element for raw objects, 
                                        // or just serialize it into the Props string.
                                    };

                                    // Add to Barcode Layer
                                    AddElementToGlobalSection(el, barcodeSection);

                                    // Also keep the raw record in page.Barcodes if you use it for export
                                    page.Barcodes.Add(code);
                                }
                            }
                        }
                    }
                }
                catch { /* Log */ }
            });
        }

        private static string MakeShortName(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "Value";
            string t = text.Trim().Replace("\r", " ").Replace("\n", " ");
            return t.Length <= 24 ? t : string.Concat(t.AsSpan(0, 24), "…");
        }

        private List<DecodedBarcode> DecodeBitmap(Bitmap bitmap)
        {
            List<DecodedBarcode> list = [];
            try
            {
                SKBitmap skBitmap;
                using (MemoryStream ms = new())
                {
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    skBitmap = SKBitmap.Decode(ms);
                }

                if (skBitmap == null) return list;

                using (skBitmap)
                using (SKBitmap img = skBitmap.Copy(SKColorType.Gray8))
                {
                    if (img == null) return list;

                    ImageView iv = new(img.GetPixels(), img.Info.Width, img.Info.Height, ImageFormat.Lum);
                    Barcode[] results = _zxingReader.From(iv);

                    foreach (Barcode res in results)
                    {
                        if (string.IsNullOrEmpty(res.Text)) continue;
                        DecodedBarcode decoded = BarcodeDecoder.ParseQrCodeData(res.Text);
                        if (decoded != null) list.Add(decoded);
                    }
                }
            }
            catch { /* Ignore */ }
            return list;
        }

        private void ExtractAcroFormFields(PdfTemplate template)
        {
            PdfAcroForm form = PdfFormCreator.GetAcroForm(_pdfDocument, false);
            if (form != null && (form.GetXfaForm() == null))
            {
                IDictionary<string, PdfFormField> fields = form.GetAllFormFields();
                foreach (KeyValuePair<string, PdfFormField> kvp in fields)
                {
                    string value = kvp.Value?.GetValueAsString() ?? "";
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