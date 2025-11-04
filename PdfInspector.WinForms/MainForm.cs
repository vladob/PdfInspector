// using iText.Kernel.Pdf;
// using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Geom;
using iText.Layout.Renderer;
using PdfInspector.Core.Analysis;
using PdfInspector.Core.Extraction;
using PdfInspector.Core.Model;
using PdfInspector.Core.Parsing;
using PdfInspector.Domain;
using PdfiumViewer;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.ToolTip;
using PdfDocument = PdfiumViewer.PdfDocument;

namespace PdfInspector.WinForms
{
    public partial class MainForm : Form
    {
        private readonly IPdfGeometryExtractor _extractor = new IText7Extractor();
        private string currentPdfPath;
        private PdfRenderer renderer;
        private OverlayControl overlay;
        private PdfDocument? doc;
        private TemplateModel template = new();

        private string? _lastSelectedId;

        private List<RectEntity> _childrenBacking = new();
        private List<PathShape> _preloadedShapes = new();

        private int lastselectedChiledrenIndex = -1;

        public enum ShapeVisibility
        {
            Visible,
            Hidden,
            All
        };
        public enum ShapeRetrievalMode
        {
            Rectangles,
            Lines,
            All
        };
        public record ShapePreloadOptions
        {
            public bool CaptureThinBoxesAsLines { get; set; } = true;
            public bool ConsolidateCollinearSegments { get; set; } = true;
            public ShapeVisibility Visibility { get; set; } = ShapeVisibility.Visible;
            public ShapeRetrievalMode Retrieval { get; set; } = ShapeRetrievalMode.All;
        }
        ShapePreloadOptions opts;

        private static float F(float? v) => v.GetValueOrDefault();
        private static bool B(bool? v) => v.GetValueOrDefault();
        private static bool Visible(PathSegment s) => (B(s.Stroke) && F(s.LineWidth) > 0f) || B(s.Fill);

        public MainForm()
        {
            InitializeComponent();
            InitializeAditionalComponents();
            KeyPreview = true;
        }

        private void InitializeAditionalComponents()
        {
            opts = new ShapePreloadOptions
            {
                CaptureThinBoxesAsLines = true,
                ConsolidateCollinearSegments = true,
                Visibility = ShapeVisibility.Visible, // Visible | Hidden | All
                Retrieval = ShapeRetrievalMode.All    // Rectangles | Lines | All
            };

            renderer = new PdfRenderer
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Gray,
                Page = 0,
                ZoomMode = PdfViewerZoomMode.FitBest,
                Margin = Padding.Empty

            };

            overlay = new OverlayControl(renderer)
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };

            split.Panel1.Controls.Add(renderer);
            renderer.Controls.Add(overlay);
            overlay.BringToFront();

            renderer.Scroll += (_, __) => overlay.Invalidate(); // keep overlay in sync, maybe unnecesary since we parent it
            renderer.Resize += (_, __) => overlay.Invalidate();
            renderer.MouseWheel += (_, __) => overlay.Invalidate(); // some builds only fire Wheel
            renderer.Layout += (_, __) => overlay.Invalidate();

            overlay.SelectionChanged += OnOverlay_SelectionChanged;
            overlay.TemplateChanged += OnOverlay_TemplateChanged;

            rbSections.CheckedChanged += (_, __) => { if (rbSections.Checked) overlay.SetMode(OverlayControl.EditorMode.Sections); };
            rbElements.CheckedChanged += (_, __) => { if (rbElements.Checked) overlay.SetMode(OverlayControl.EditorMode.Elements); };

            btnFirst.Click += (_, __) => SetPage(0);
            btnPrev.Click += (_, __) => { if (doc != null) SetPage(Math.Max(0, renderer.Page - 1)); };
            btnNext.Click += (_, __) => { if (doc != null) SetPage(Math.Min(doc.PageCount - 1, renderer.Page + 1)); };
            btnLast.Click += (_, __) => { if (doc != null) SetPage(doc.PageCount - 1); };
            tbPage.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && doc != null && int.TryParse(tbPage.Text, out var p))
                    SetPage(Math.Clamp(p - 1, 0, doc.PageCount - 1));
            };

            miExit = new ToolStripMenuItem("E&xit", null, (_, __) => Close());

            AnchorServices.GetCurrentPageItems = () => overlay.GetAllOnCurrentPage();
        }

        private void OnProperty_ValueChanged(object s, PropertyValueChangedEventArgs e)
        {
            // If ParentId changed, update ParentName
            if (props.SelectedObject is RectEntity r && !string.IsNullOrEmpty(r.ParentId))
            {
                r.ParentName = overlay.GetSectionById(r.ParentId!)?.Name;
            }
            else if (props.SelectedObject is RectEntity r2) r2.ParentName = null;
            overlay.Invalidate();
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
        }

        private void OnOverlay_SelectionChanged(RectEntity? sel)
        {
            _lastSelectedId = sel?.Id;

            if (sel != null)
            {
                sel.Props.Owner = sel;  // <-- critical for AnchorConverter

                sel.ParentName = !string.IsNullOrEmpty(sel.ParentId)
                    ? overlay.GetSectionById(sel.ParentId!)?.Name
                    : null;
                props.SelectedObject = sel;
                if (sel.Type == RectType.Section)
                {
                    RebuildChildrenList();
                }



                //SelectChild(e => e.Id == sel.Id);
                //.Where(x => x.ParentId == sel.Id);
            }
        }

        private void OnOverlay_TemplateChanged()
        {
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
        }

        private void OnNode_MouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node?.Tag is RectEntity r)
            {
                SelectItemInList(r);
            }
        }

        private void OnChildren_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (lastselectedChiledrenIndex != lstChildren.SelectedIndex)
            {
                int i = lstChildren.SelectedIndex;
                lastselectedChiledrenIndex = i;
                if (i >= 0 && i < _childrenBacking.Count)
                    SelectItemInList(_childrenBacking[i]);
                //Debug.Print(i.ToString());

                lstChildren.SelectedIndex = i;
            }
        }

        private void OnOrphanChk_Changed(object sender, EventArgs e)
        {
            overlay.AllowOrphanElements = orphanChk.Checked;
            if (!orphanChk.Checked && overlay.Mode == OverlayControl.EditorMode.Elements)
                overlay.SetMode(OverlayControl.EditorMode.Elements);
        }

        private void OnFitCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (fitCombo.SelectedIndex)
            {
                case 0: renderer.ZoomMode = PdfViewerZoomMode.FitHeight; break;
                case 1: renderer.ZoomMode = PdfViewerZoomMode.FitWidth; break;
                default: renderer.ZoomMode = PdfViewerZoomMode.FitHeight; break;
            }
            UpdateZoomUi();
        }

        private void OnThemeCombo_Changed(object sender, EventArgs e)
        {
            overlay.CurrentTheme = Enum.Parse<OverlayControl.Theme>((string)themeCombo.SelectedItem!);
            overlay.Invalidate();
        }

        private void OpenPdfMenu_Click(object sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog { Filter = "PDF files|*.pdf" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            fitCombo.SelectedIndex = 0; // FitHeight

            doc?.Dispose();
            doc = PdfDocument.Load(ofd.FileName);
            currentPdfPath = ofd.FileName;
            renderer.Load(doc);
            renderer.Page = 0;
            overlay.SetDocument(doc);

            // Start fresh unless user loads a template
            template = new TemplateModel();
            overlay.SetTemplate(template);

            RefreshPageUi();
            RebuildOutlineTree(selectId: (props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            RebuildChildrenList();
            UpdateUiEnabled(true);     // enable toolbar now that a PDF is loaded
            overlay.Focus();
        }

        private void LoadTplMenu_Click(object sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog { Filter = "Template JSON|*.json" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            var json = System.IO.File.ReadAllText(ofd.FileName);
            template = TemplateSerializer.LoadAuto(json);   // NEW: loads Preferred or Current

            overlay.SetTemplate(template);
            //RefreshSectionPicker();
            RebuildOutlineTree(selectId: (props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            RebuildChildrenList();
            overlay.Focus();
        }

        private void SaveTplMenu_Click(object sender, EventArgs e)
        {
            using var sfd = new SaveFileDialog { Filter = "Template JSON|*.json", FileName = "template.json" };
            if (sfd.ShowDialog() != DialogResult.OK) return;

            // NEW: save hierarchical + enum names
            var json = TemplateSerializer.ToPreferredJson(template);
            System.IO.File.WriteAllText(sfd.FileName, json);
        }

        private void OnNumericZoomPct_ValueChanged(object sender, EventArgs e)
        {
            renderer.Zoom = (double)numericZoomPct.Value / 100.0;
            //renderer.Invalidate();
            overlay.Bounds = renderer.DisplayRectangle;
            overlay.Invalidate();
        }

        private void cmdPreloadFromPdf_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(currentPdfPath) || !System.IO.File.Exists(currentPdfPath))
            {
                //                MessageBox.Show(this, "Open a PDF first.", "PDFInspector", MessageBoxButtons.OK, MessageBoxIcon.Information);
                UiHelpers.ShowMessageBoxCentered(this, $"Open a PDF first.", "PDFInspector");

                return;
            }

            int page = renderer.Page + 1;  // PdfRenderer is 0-based, your TemplateModel uses 1-based
            SizeF pageSize = doc.PageSizes[renderer.Page];
            var sysTxt = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.TextBounds, pageSize);

            //int page = renderer.Page + 1;  // PdfRenderer is 0-based, your TemplateModel uses 1-based
            //            bool includeText = true;         // decide via UI later
            //            bool includeRects = false;        // rectangles when you implement DetectRectangles

            int added = PreloadFromPdf(currentPdfPath, page, sysTxt.Id);

            // reflect the new data immediately
            overlay.SetTemplate(template);

            // show everything after preload (including orphans)
            overlay.ActiveSectionId = null;

            // refresh panes now
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as RectEntity)?.Id, ensureVisible: true);

            if (_childrenBacking.Count > 0)
            {
                lstChildren.SelectedIndex = 0;   // triggers your existing handlers -> overlay draw + props
            }
            //renderer.PerformLayout();
            //overlay.Invalidate();
            //overlay.Update();
            //            MessageBox.Show(this, $"Preloaded {added} items from page {page}.", "PDFInspector", MessageBoxButtons.OK, MessageBoxIcon.Information);
            UiHelpers.ShowMessageBoxCentered(this, $"Preloaded {added} items from page {page}.", "PDFInspector");
        }

        private void CloseApp(object sender, EventArgs e)
        {
            Close();
        }

        private async void MenuItemPreloadShapesFromPdf_Click(object sender, EventArgs e)
        {
            int currentPageOneBased = (renderer?.Page ?? 0) + 1;
            int page = currentPageOneBased;
            var pageItems = template.ForPage(page);

            SizeF pageSize = doc.PageSizes[page - 1];

            // Create/reuse the three system sections
            var sysH = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.LineH, pageSize);
            var sysV = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.LineV, pageSize);
            var sysR = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.Rectangle, pageSize);

            // Clear previous auto-generated items under those sections (only those!)
            SystemSectionManager.Clear(template, page, RetrievalKind.LineH);
            SystemSectionManager.Clear(template, page, RetrievalKind.LineV);
            SystemSectionManager.Clear(template, page, RetrievalKind.Rectangle);


            var shapes = PathCaptureProcessor.CaptureAll(currentPdfPath, currentPageOneBased);

            //template.Pages.Clear(); 

            // visibility filter
            IEnumerable<CapturedShape> FilterByVisibility(IEnumerable<CapturedShape> s) => opts.Visibility switch
            {
                ShapeVisibility.Visible => s.Where(x => B(x.Visible)),
                ShapeVisibility.Hidden => s.Where(x => !B(x.Visible)),
                _ => s
            };

            // retrieval filter
            IEnumerable<CapturedShape> FilterByRetrieval(IEnumerable<CapturedShape> s) => opts.Retrieval switch
            {
                ShapeRetrievalMode.Rectangles => s.Where(x => x.Kind == ShapeKind.Rectangle),
                ShapeRetrievalMode.Lines => s.Where(x => x.Kind is ShapeKind.LineH or ShapeKind.LineV),
                _ => s
            };





            //var ready = FilterByRetrieval(FilterByVisibility(shapes)).ToList();

            // Add entities under the appropriate section
            foreach (var sh in shapes)
            {
                var section = sh.Kind switch
                {
                    ShapeKind.LineH => sysH,
                    ShapeKind.LineV => sysV,
                    _ => sysR
                };

                var item = new RectEntity
                {
                    Left = sh.Bounds.Left,
                    Right = sh.Bounds.Right,
                    //                    Bottom = sh.Bounds.Bottom,
                    //                    Top = sh.Bounds.Top,
                    Bottom = sh.Bounds.Top,
                    Top = sh.Bounds.Bottom,
                    Type = sh.Kind switch
                    {
                        ShapeKind.LineH => RectType.HorizontalLine,
                        ShapeKind.LineV => RectType.VerticalLine,
                        _ => RectType.Rectangle
                    },
                    Name = sh.Kind.ToString(),
                    ParentId = section.Id,
                    Retrieval = sh.Kind switch
                    {
                        ShapeKind.LineH => RetrievalKind.LineH,
                        ShapeKind.LineV => RetrievalKind.LineV,
                        _ => RetrievalKind.Rectangle
                    },
                    Props = new RectProps(),
                    PageNumber = page
                };

                RoundToInt(item);
                pageItems.Add(item);
            }

            /*
            // assign bounds from the real page size
            sysH.Left = sysV.Left = sysR.Left = 0;
            sysH.Bottom = sysV.Bottom = sysR.Bottom = 0;
            sysH.Right = sysV.Right = sysR.Right = (int)doc.PageSizes[page - 1].Width;
            sysH.Top = sysV.Top = sysR.Top = (int)doc.PageSizes[page - 1].Height;
            */


            /*
            foreach (var sh in ready)
            {
                var newItem = new RectEntity
                {
                    Left = sh.Bounds.Left,
                    Right = sh.Bounds.Right,
                    Bottom = sh.Bounds.Top + sh.Bounds.Height,   // if your coords are bottom-up, adjust accordingly
                    Top = sh.Bounds.Top,                      // else, use direct mapping if already screen space
                    Type = sh.Kind switch
                    {
                        ShapeKind.LineH => RectType.HorizontalLine,
                        ShapeKind.LineV => RectType.VerticalLine,
                        ShapeKind.Rectangle => RectType.Rectangle,
                        _ => RectType.ClosedArea
                    },
                    Props = new RectProps()
                };
                RoundToInt(newItem); // your existing snap helper
                template.ForPage(currentPageOneBased).Add(newItem);
            }
            */

            overlay.SetTemplate(template);
            RebuildChildrenList();
            RebuildOutlineTree(selectId: null, ensureVisible: true);

            // TODO later: consolidation pass for collinear lines if opts.ConsolidateCollinearSegments

        }

        private async void MenuItemPreloadShapesFromPdf_ClickOld(object sender, EventArgs e)
        {

            if (string.IsNullOrWhiteSpace(currentPdfPath))
            {
                MessageBox.Show("Open a PDF first.", "PdfInspector");
                return;
            }

            // PdfiumViewer is 0-based; iText7 expects 1-based
            int currentPageOneBased = (renderer?.Page ?? 0) + 1;

            try
            {
                // Current page only — fast and simple
                Cursor = Cursors.WaitCursor;
                var shapes = await Task.Run(() => IText7Extractor.GetPaths(currentPdfPath, currentPageOneBased));

                // After: var shapes = await Task.Run(() => IText7Extractor.GetPaths(currentPdfPath, currentPageOneBased));

                // var segments 

                var segments = shapes.SelectMany(
                    (shape, pathIndex) => shape.Segments.Select(s => new FlatSegment
                    {
                        ParentSegment = pathIndex,
                        Op = s.Op,
                        X1 = s.X1,
                        Y1 = s.Y1,
                        X2 = s.X2,
                        Y2 = s.Y2,
                        X3 = s.X3,
                        Y3 = s.Y3,

                        LineWidth = shape.Style.LineWidth,
                        Stroke = (shape.Style.Stroke == true),
                        Fill = (shape.Style.Fill == true),
                        DashArrayCount = shape.Style.DashArray.Length,
                        DashPhase = shape.Style.DashPhase
                    })
                ).ToList();


                var analyzed = PdfInspector.Core.Analysis.PathShapeAnalyzer.Analyze(shapes);
                analyzed = PathShapeAnalyzer.InferRectanglesFromLinesGrid(analyzed);

                int rc = analyzed.Count(s => s.Kind == SimpleShapeKind.Rectangle);
                int lc = analyzed.Count(s => s.Kind == SimpleShapeKind.Line);
                int pc = analyzed.Count(s => s.Kind == SimpleShapeKind.Polyline);
                int cc = analyzed.Count(s => s.Kind == SimpleShapeKind.Curvy);

                Debug.WriteLine($"[Analyze] Rectangles={rc}, Lines={lc}, Polylines={pc}, Curvy={cc}");

                var detectedRects = PathShapeAnalyzer.ExtractDetectedRects(analyzed);
                Debug.WriteLine($"[Analyze] DetectedRects: {detectedRects.Count}");
                /*
                // Count kinds
                int rc1 = analyzed.Count(s => s.Kind == PdfInspector.Core.Analysis.SimpleShapeKind.Rectangle);
                int lc1 = analyzed.Count(s => s.Kind == PdfInspector.Core.Analysis.SimpleShapeKind.Line);
                int pc1 = analyzed.Count(s => s.Kind == PdfInspector.Core.Analysis.SimpleShapeKind.Polyline);
                int cc1 = analyzed.Count(s => s.Kind == PdfInspector.Core.Analysis.SimpleShapeKind.Curvy);

                Debug.WriteLine($"[Analyze] Rectangles={rc1}, Lines={lc1}, Polylines={pc1}, Curvy={cc1}");
                */
                // Optional: show rectangles in lstChildren (Tag=SimpleShape)
                lstChildren.BeginUpdate();
                lstChildren.Items.Clear();
                foreach (var s in analyzed.OrderByDescending(x => x.Kind).ThenBy(x => x.Bounds.Top))
                {
                    var label = s.Kind switch
                    {
                        PdfInspector.Core.Analysis.SimpleShapeKind.Rectangle =>
                            $"Rect p{s.Page} • {s.Bounds.Width:0.#}×{s.Bounds.Height:0.#}",
                        PdfInspector.Core.Analysis.SimpleShapeKind.Line =>
                            $"Line p{s.Page} • {s.Bounds.Width:0.#}×{s.Bounds.Height:0.#}",
                        PdfInspector.Core.Analysis.SimpleShapeKind.Polyline =>
                            $"Poly p{s.Page} • {s.Bounds.Width:0.#}×{s.Bounds.Height:0.#}",
                        PdfInspector.Core.Analysis.SimpleShapeKind.Curvy =>
                            $"Curvy p{s.Page} • {s.Bounds.Width:0.#}×{s.Bounds.Height:0.#}",
                        _ => $"Shape p{s.Page}"
                    };
                    lstChildren.Items.Add(new ListViewItem(label) { Tag = s });
                }
                lstChildren.EndUpdate();

                // If you want rectangles as your existing DetectedRect list:
                var detectedRects1 = PdfInspector.Core.Analysis.PathShapeAnalyzer.ExtractDetectedRects(analyzed);
                Debug.WriteLine($"[Analyze] DetectedRects: {detectedRects1.Count}");



                _preloadedShapes = shapes;

                // Quick diagnostics
                int segCount = 0;
                foreach (var s in shapes) segCount += s.Segments.Count;

                Debug.WriteLine($"[PathCapture] Page {currentPageOneBased}: {shapes.Count} shapes, {segCount} segments total.");
                for (int i = 0; i < Math.Min(shapes.Count, 5); i++)
                {
                    var s = shapes[i];
                    var st = s.Style;
                    Debug.WriteLine($"  Shape #{i} — Segs={s.Segments.Count}, Stroke={st.Stroke}, Fill={st.Fill}, LW={st.LineWidth}");
                    if (s.Segments.Count > 0)
                    {
                        var g0 = s.Segments[0];
                        Debug.WriteLine($"    First seg: {g0.Op} ({g0.X1:0.##},{g0.Y1:0.##})");
                    }
                }

                // (Optional) show them in lstChildren and set Tag = PathShape
                if (lstChildren != null)
                {
                    lstChildren.BeginUpdate();
                    lstChildren.Items.Clear();

                    foreach (var s in shapes)
                    {
                        var label = $"p{s.Page} • {s.Segments.Count} segs •" +
                                    ((s.Style.Fill == true) ? " Fill" : "") +
                                    ((s.Style.Stroke == true) ? " Stroke" : "");
                        var item = new ListViewItem(label) { Tag = s };
                        lstChildren.Items.Add(item);
                    }

                    lstChildren.EndUpdate();
                }

                MessageBox.Show(
                    $"Captured {shapes.Count} shape(s) with {segCount} segment(s) on page {currentPageOneBased}.\n" +
                    $"See Output window for details.",
                    "Preload shapes from PDF");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Path capture failed:\n" + ex.Message, "PdfInspector");
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }


        private void UpdateUiEnabled(bool pdfLoaded)
        {
            // Menu: allow Open always; others only when PDF is loaded (your choice)
            miOpenPdf.Enabled = true;
            miLoadTpl.Enabled = pdfLoaded;
            miSaveTpl.Enabled = pdfLoaded;

            // Toolbar groups
            rbSections.Enabled = pdfLoaded;
            rbElements.Enabled = pdfLoaded;
            //sectionPicker.Enabled = pdfLoaded;   // will still be disabled if no sections exist
            btnFirst.Enabled = pdfLoaded && doc != null && renderer.Page > 0;
            btnPrev.Enabled = pdfLoaded && doc != null && renderer.Page > 0;
            btnNext.Enabled = pdfLoaded && doc != null && renderer.Page < (doc?.PageCount ?? 1) - 1;
            btnLast.Enabled = pdfLoaded && doc != null && renderer.Page < (doc?.PageCount ?? 1) - 1;
            tbPage.Enabled = pdfLoaded;
            fitCombo.Enabled = pdfLoaded;

            overlay.SetMode(OverlayControl.EditorMode.Sections);
            // themeCombo etc. can always be enabled (pure UI), or tie them too if you prefer
        }

        private void SetPage(int zeroBased)
        {
            if (doc == null) return;
            zeroBased = Math.Clamp(zeroBased, 0, doc.PageCount - 1);
            renderer.Page = zeroBased;
            RefreshPageUi();
            RebuildOutlineTree(selectId: (props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            RebuildChildrenList();

            overlay.Invalidate();
        }

        private void RefreshPageUi()
        {
            if (doc == null)
            {
                tbPage.Text = "1"; lblTotal.Text = "of 0";
                btnFirst.Enabled = btnPrev.Enabled = btnNext.Enabled = btnLast.Enabled = false;
                return;
            }
            tbPage.Text = (renderer.Page + 1).ToString();
            lblTotal.Text = $"of {doc.PageCount}";
            btnFirst.Enabled = btnPrev.Enabled = renderer.Page > 0;
            btnNext.Enabled = btnLast.Enabled = renderer.Page < doc.PageCount - 1;
            UpdateZoomUi();
        }

        private void UpdateZoomUi()
        {
            if (numericZoomPct == null) return;


            /*
            tbZoomPct.Text = renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth => "FitWidth",
                PdfViewerZoomMode.FitHeight => "FitHeight",
                _ => "FitBest"
            };
            */
        }

        private void RebuildChildrenList()
        {
            if (lstChildren == null) return;
            lstChildren.BeginUpdate();
            lstChildren.Items.Clear();
            _childrenBacking.Clear();

            var sel = props.SelectedObject as RectEntity;
            if (sel != null && sel.Type == RectType.Section)
            {
                var all = overlay.GetAllOnCurrentPage();
                //var kids = all.Where(x => x.ParentId == sel.Id).OrderBy(x => x.Type).ThenBy(x => x.Name);
                var kids = all.Where(x => x.ParentId == sel.Id).OrderByDescending(x => x.Top).ThenBy(x => x.Left).ToList();

                foreach (var k in kids)
                {
                    _childrenBacking.Add(k);
                    lstChildren.Items.Add($"{k.Type}: {k.Name}");
                }
            }
            else
            {
                // Show ORPHANS when no section is selected (your point #3)
                var pageAll = overlay.GetAllOnCurrentPage();
                var orphans = pageAll.Where(x => x.Type != RectType.Section && x.ParentId == null)
                                     .OrderByDescending(x => x.Top).ThenBy(x => x.Left).ToList();

                if (orphans.Count == 0)
                {
                    lstChildren.Items.Add("(Select a Section to see its children)");
                }
                else
                {
                    foreach (var k in orphans)
                    {
                        _childrenBacking.Add(k);
                        lstChildren.Items.Add($"{k.Type}: {k.Name}");
                    }
                }
            }

            lstChildren.EndUpdate();
        }

        private void SelectItemInList(RectEntity r)
        {
            // Ensure we’re in Elements mode so dimming/selection behaves as intended
            if (!rbElements.Checked)
            {
                rbElements.Checked = true; // triggers SetMode(Elements) via handler
            }

            // Select on canvas and (if element) activate its parent section
            overlay.SelectById(r.Id, ensureActiveSectionForElements: true);

            // Update property grid and section picker UI
            props.SelectedObject = r;
            //RefreshSectionPicker();   // reflects possibly changed ActiveSection
            overlay.Invalidate();
        }

        private void RebuildOutlineTree(string? selectId = null, bool ensureVisible = false)
        {
            if (treeOutline == null) return;

            // Capture state before rebuild
            var expanded = CaptureExpandedNodeKeys(treeOutline);
            var prevSelectedId = selectId ?? (treeOutline.SelectedNode?.Tag as RectEntity)?.Id;
            var prevTopKey = treeOutline.TopNode?.Name;

            treeOutline.BeginUpdate();
            treeOutline.Nodes.Clear();

            var all = overlay.GetAllOnCurrentPage();

            // Sections (top-level)
            var sections = all.Where(x => x.Type == RectType.Section)
                              .OrderByDescending(x => x.Top).ThenBy(x => x.Left)
                              .ToList();

            foreach (var s in sections)
            {
                var secNode = new TreeNode($"{s.Type}: {s.Name}") { Tag = s, Name = NodeKeyFor(s) };

                // Children in that section (placeholders/values/columns/etc.)
                var kids = all.Where(x => x.ParentId == s.Id)
                              .OrderByDescending(x => x.Top).ThenBy(x => x.Left);
                foreach (var k in kids)
                    secNode.Nodes.Add(new TreeNode($"{k.Type}: {k.Name}") { Tag = k, Name = NodeKeyFor(k) });

                treeOutline.Nodes.Add(secNode);
            }

            // Orphans (optional group)
            var orphans = all.Where(x => x.Type != RectType.Section && x.ParentId == null)
                             .OrderBy(x => x.Type).ThenBy(x => x.Name)
                             .ToList();
            if (orphans.Count > 0)
            {
                var root = new TreeNode("Ungrouped") { Name = OrphansNodeKey };
                foreach (var k in orphans)
                    root.Nodes.Add(new TreeNode($"{k.Type}: {k.Name}") { Tag = k, Name = NodeKeyFor(k) });
                treeOutline.Nodes.Add(root);
            }

            // Restore expand/collapse
            RestoreExpandedNodeKeys(treeOutline, expanded);

            // Ensure parent expanded if selected node would be hidden in a collapsed branch
            TreeNode? nodeToSelect = null;
            if (!string.IsNullOrEmpty(prevSelectedId))
            {
                nodeToSelect = FindNode(treeOutline, n => (n.Tag as RectEntity)?.Id == prevSelectedId);
                if (nodeToSelect != null)
                {
                    // Expand ancestors so it's visible
                    var p = nodeToSelect.Parent;
                    while (p != null) { p.Expand(); p = p.Parent; }
                    SelectChild(e => e.Id == prevSelectedId);
                }
            }

            // Select node
            if (nodeToSelect != null)
            {
                treeOutline.SelectedNode = nodeToSelect;
                if (ensureVisible) nodeToSelect.EnsureVisible();
            }
            else
            {
                // Try to restore scroll/TopNode if selection not found
                if (!string.IsNullOrEmpty(prevTopKey))
                {
                    var top = FindNode(treeOutline, n => n.Name == prevTopKey);
                    if (top != null) treeOutline.TopNode = top;
                }
            }

            treeOutline.EndUpdate();
        }

        // --- Outline state helpers ---
        private static string NodeKeyFor(RectEntity r) => $"{r.Type}:{r.Id}";
        private const string OrphansNodeKey = "OrphansRoot";

        private HashSet<string> CaptureExpandedNodeKeys(TreeView tv)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Walk(TreeNode n)
            {
                if (n.IsExpanded && !string.IsNullOrEmpty(n.Name))
                    set.Add(n.Name);
                foreach (TreeNode c in n.Nodes) Walk(c);
            }
            foreach (TreeNode n in tv.Nodes) Walk(n);
            return set;
        }

        private void RestoreExpandedNodeKeys(TreeView tv, HashSet<string> keys)
        {
            void Walk(TreeNode n)
            {
                if (!string.IsNullOrEmpty(n.Name) && keys.Contains(n.Name)) n.Expand();
                foreach (TreeNode c in n.Nodes) Walk(c);
            }
            foreach (TreeNode n in tv.Nodes) Walk(n);
        }

        // Find a node by a predicate (by Id, etc.)
        private TreeNode? FindNode(TreeView tv, Func<TreeNode, bool> match)
        {
            TreeNode? found = null;
            bool DFS(TreeNode n)
            {
                if (match(n)) { found = n; return true; }
                foreach (TreeNode c in n.Nodes)
                    if (DFS(c)) return true;
                return false;
            }
            foreach (TreeNode n in tv.Nodes) if (DFS(n)) break;
            return found;
        }

        private int FindChildIndex(Func<RectEntity, bool> match)
        {
            for (int i = 0; i < _childrenBacking.Count; i++)
                if (match(_childrenBacking[i])) return i;
            return -1;
        }

        private bool SelectChild(Func<RectEntity, bool> match, bool ensureVisible = true)
        {
            int i = FindChildIndex(match);
            if (i >= 0)
            {
                lastselectedChiledrenIndex = i;
                lstChildren.SelectedIndex = i;                // fires your selection handler
            }
            return true;
        }

        //        private int PreloadFromPdf(string pdfPath, int page, bool includeText, bool includeRects)
        private int PreloadFromPdf(string pdfPath, int page, string parentId)
        {
            var list = template.ForPage(page);  // page list to populate

            int before = list.Count;

            // ---- TEXT SPANS --------------------------------------------------------
            //if (includeText)
            {
                // Request ONLY this page so we can label rects correctly
                var spans = _extractor.GetTextSpans(pdfPath, page);

                foreach (var t in spans)
                {
                    // tiny filter to skip noise
                    float w = Math.Abs(t.Right - t.Left);
                    float h = Math.Abs(t.Top - t.Bottom);
                    if (w < 2 || h < 2) continue; // tweak thresholds as you like

                    var r = new RectEntity
                    {
                        Left = t.Left,
                        Right = t.Right,
                        Top = t.Top,
                        Bottom = t.Bottom,
                        // Use a short display name; you can keep full text in Props later if needed
                        Name = MakeShortName(t.Text),
                        Type = RectType.Value,           // or Placeholder – your choice
                        ParentId = parentId,                 // you can auto-assign later
                        Props = new RectProps(),
                        PageNumber = page
                    };

                    RoundToInt(r);               // optional: snap to “grid” as you prefer
                    EnsureUniqueNameScoped(list, r);
                    list.Add(r);
                }
            }

            // ---- VECTOR RECTANGLES (when you implement them) -----------------------
            /*
                        if (includeRects)
                        {
                            var rects = _extractor.GetRectangles(pdfPath, page);
                            foreach (var v in rects)
                            {
                                float w = Math.Abs(v.Right - v.Left);
                                float h = Math.Abs(v.Top - v.Bottom);
                                if (w < 2 || h < 2) continue;

                                var r = new RectEntity
                                {
                                    Left = v.Left,
                                    Right = v.Right,
                                    Top = v.Top,
                                    Bottom = v.Bottom,
                                    Name = "Box",
                                    Type = RectType.Section,     // or Table / Section depending on your heuristics
                                    ParentId = null,
                                    Props = new RectProps(),
                                    PageNumber = page
                                };

                                RoundToInt(r);
                                EnsureUniqueNameScoped(list, r);
                                list.Add(r);
                            }
                        }
            */
            // Update overlay template (if you reassign _template elsewhere)
            overlay.SetTemplate(template);

            return list.Count - before;
        }

        private static string MakeShortName(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "Value";
            var t = text.Trim().Replace("\r", " ").Replace("\n", " ");
            return t.Length <= 24 ? t : t.Substring(0, 24) + "…";
        }

        private static void RoundToInt(RectEntity r)
        {
            r.Left = (float)Math.Round(r.Left);
            r.Right = (float)Math.Round(r.Right);
            r.Top = (float)Math.Round(r.Top);
            r.Bottom = (float)Math.Round(r.Bottom);
        }

        // Scoped uniqueness: Sections by section-scope; Elements by sibling scope
        private static void EnsureUniqueNameScoped(List<RectEntity> pageList, RectEntity r)
        {
            // Section names unique among sections
            if (r.Type == RectType.Section)
            {
                string baseName = string.IsNullOrWhiteSpace(r.Name) ? "Section" : r.Name.Trim();
                string cand = baseName; int i = 1;
                while (pageList.Any(x => !ReferenceEquals(x, r) && x.Type == RectType.Section &&
                                         string.Equals(x.Name, cand, StringComparison.OrdinalIgnoreCase)))
                    cand = $"{baseName}_{++i}";
                r.Name = cand;
                return;
            }

            // Elements: unique within same ParentId
            string baseName2 = string.IsNullOrWhiteSpace(r.Name) ? r.Type.ToString() : r.Name.Trim();
            string scope = r.ParentId ?? "__PAGE__ORPHANS__";
            string cand2 = baseName2; int j = 1;

            while (pageList.Any(x => !ReferenceEquals(x, r) &&
                                     (x.ParentId ?? "__PAGE__ORPHANS__") == scope &&
                                     string.Equals(x.Name, cand2, StringComparison.OrdinalIgnoreCase)))
                cand2 = $"{baseName2}_{++j}";

            r.Name = cand2;
        }

        private void MergecollinearLines_Click(object sender, EventArgs e)
        {
            var page = (renderer?.Page ?? 0) + 1;
            var pageItems = template.ForPage(page);

            // source lines = only natural horizontal and vertical lines
            var linesToMerge = pageItems
                .Where(r => r.Retrieval == RetrievalKind.LineH || r.Retrieval == RetrievalKind.LineV)
                .ToList();

            var merged = LineConsolidator.ConsolidateLines(linesToMerge, page);

            // create or reuse the system section
            var sysMerged = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.ConsolidatedLines, doc.PageSizes[page - 1]);
            //sysMerged.IsSystemContainer = true;
            SystemSectionManager.Clear(template, page, RetrievalKind.ConsolidatedLines);

            // add merged lines
            foreach (var item in merged)
            {
                item.ParentId = sysMerged.Id;
                item.Retrieval = RetrievalKind.ConsolidatedLines;
                pageItems.Add(item);
            }



            pageItems.RemoveAll(i =>
                i.Retrieval == RetrievalKind.LineH ||
                i.Retrieval == RetrievalKind.LineV);

            RectangleFinder rf = new RectangleFinder();

            var closed = rf.FindRectangles(merged);

            // 2. Merge them into composite rectangles
            List<RectEntity> mergedrectangles = rf.MergeRectangles(closed);

            // create or reuse system section
            var sysAreas = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.ClosedArea, doc.PageSizes[page - 1]);
            SystemSectionManager.Clear(template, page, RetrievalKind.ClosedArea);

            // add closed areas
            foreach (var item in closed)
            {
                item.ParentId = sysAreas.Id;
                pageItems.Add(item);
            }

            foreach (var item in mergedrectangles)
            {
                item.ParentId = sysAreas.Id;
                pageItems.Add(item);
            }


            overlay.SetTemplate(template);
            RebuildChildrenList();
            RebuildOutlineTree(selectId: null, ensureVisible: true);

        }

        private void CloseAreaDetector_Click(object sender, EventArgs e)
        {
            var page = (renderer?.Page ?? 0) + 1;
            var pageItems = template.ForPage(page);

            var consolidated = pageItems
                .Where(r => r.Retrieval == RetrievalKind.ConsolidatedLines)
                .ToList();

            // find closed rectangular areas
            var closed = ClosedAreaDetector.FindClosedAreas(consolidated, page);

            // create or reuse system section
            var sysAreas = SystemSectionManager.GetOrCreate(template, page, RetrievalKind.ClosedArea, doc.PageSizes[page - 1]);
            SystemSectionManager.Clear(template, page, RetrievalKind.ClosedArea);

            // add closed areas
            foreach (var item in closed)
            {
                item.ParentId = sysAreas.Id;
                pageItems.Add(item);
            }

            overlay.SetTemplate(template);
            RebuildChildrenList();
            RebuildOutlineTree(selectId: null, ensureVisible: true);

        }

        private void AtAfterSelect(object sender, TreeViewEventArgs e)
        {
            if (e.Node?.Tag is RectEntity r)
            {
                SelectItemInList(r);
            }
        }
    }
}
