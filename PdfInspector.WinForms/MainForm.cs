using PdfInspector.Core.Extraction;
using PdfInspector.Domain;
using PdfInspector.Domain.Analysis;
using PdfInspector.Domain.Model;
using PdfiumViewer;
using System.Data;
using System.Diagnostics;
using PdfDocument = PdfiumViewer.PdfDocument;

namespace PdfInspector.WinForms
{
    public partial class MainForm : Form
    {
        // private IText7Extractor text7Extractor = new IText7Extractor();
        private string? currentPdfPath;
        private readonly PdfRenderer renderer;
        private readonly OverlayControl overlay;
        private PdfDocument? doc;
        private PdfTemplate template = new();
        private readonly List<Element> _childrenBacking = [];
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
        readonly ShapePreloadOptions opts;

        public MainForm()
        {
            InitializeComponent();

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

            opts = new ShapePreloadOptions
            {
                CaptureThinBoxesAsLines = true,
                ConsolidateCollinearSegments = true,
                Visibility = ShapeVisibility.Visible, // Visible | Hidden | All
                Retrieval = ShapeRetrievalMode.All    // Rectangles | Lines | All
            };


            InitializeAditionalComponents();
            KeyPreview = true;
        }

        private void InitializeAditionalComponents()
        {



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
                if (e.KeyCode == Keys.Enter && doc != null && int.TryParse(tbPage.Text, out int p))
                    SetPage(Math.Clamp(p - 1, 0, doc.PageCount - 1));
            };

            miExit = new ToolStripMenuItem("E&xit", null, (_, __) => Close());

            AnchorServices.GetCurrentPageItems = () => GetAllElementsOnCurrentPage();
        }

        private void OnProperty_ValueChanged(object s, PropertyValueChangedEventArgs e)
        {
            // If ParentId changed, update ParentName
            if (props.SelectedObject is Element r && !string.IsNullOrEmpty(r.ParentId))
            {
                //r.ParentName = overlay.GetSectionById(r.ParentId!)?.Name;
                r.ParentName = FindSection(r.ParentId!)?.Name;
            }
            else if (props.SelectedObject is Element r2) r2.ParentName = null;
            overlay.Invalidate();
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
        }

        private void OnOverlay_SelectionChanged(Element? sel)
        {
            //_lastSelectedId = sel?.Id;

            if (sel != null)
            {
                sel.Props.Owner = sel;  // <-- critical for AnchorConverter

                sel.ParentName = !string.IsNullOrEmpty(sel.ParentId)
                    //? overlay.GetSectionById(sel.ParentId!)?.Name
                    ? FindSection(sel.ParentId!)?.Name
                    : null;
                props.SelectedObject = sel;
                if (sel.Type == ElementType.Section)
                {
                    RebuildChildrenList();
                }
            }
        }

        private void OnOverlay_TemplateChanged()
        {
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
        }

        private void OnNode_MouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node?.Tag is Element r)
                SelectItemInList(r);
        }

        private void OnChildren_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (lastselectedChiledrenIndex != lstChildren.SelectedIndex)
            {
                int i = lstChildren.SelectedIndex;
                lastselectedChiledrenIndex = i;
                if (i >= 0 && i < _childrenBacking.Count)
                    SelectItemInList(_childrenBacking[i]);
                lstChildren.SelectedIndex = i;
            }
        }

        private void OnOrphanChk_Changed(object sender, EventArgs e)
        {
            //overlay.AllowOrphanElements = orphanChk.Checked;
            if (!orphanChk.Checked && overlay.Mode == OverlayControl.EditorMode.Elements)
                overlay.SetMode(OverlayControl.EditorMode.Elements);
        }

        private void OnFitCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            renderer.ZoomMode = fitCombo.SelectedIndex switch
            {
                0 => PdfViewerZoomMode.FitHeight,
                1 => PdfViewerZoomMode.FitWidth,
                _ => PdfViewerZoomMode.FitHeight,
            };
            UpdateZoomUi();
        }

        private void OnThemeCombo_Changed(object sender, EventArgs e)
        {
            //overlay.CurrentTheme = Enum.Parse<OverlayControl.Theme>((string)themeCombo.SelectedItem!);
            overlay.Invalidate();
        }

        private void OpenPdfMenu_Click(object sender, EventArgs e)
        {
            using OpenFileDialog ofd = new() { Filter = "PDF files|*.pdf" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            fitCombo.SelectedIndex = 0; // FitHeight

            // --- START: Full State Reset ---

            template = new PdfTemplate();
            overlay.SetTemplate(template);
            //_preloadedShapes.Clear();
            _childrenBacking.Clear();
            //_lastSelectedId = null;
            lastselectedChiledrenIndex = -1;
            props.SelectedObject = null;

            // Keep UI and overlay perfectly in sync:
            rbSections.Checked = true;     // fires handler -> overlay.SetMode(Sections)
            rbElements.Checked = false;
            overlay.SetMode(OverlayControl.EditorMode.Sections);

            overlay.ActiveSectionId = null; // Clear the active section
            overlay.Invalidate();
            doc?.Dispose();
            overlay.SetMode(OverlayControl.EditorMode.Sections);

            // --- END: Full State Reset ---

            doc = PdfDocument.Load(ofd.FileName);
            currentPdfPath = ofd.FileName;
            renderer.Load(doc);
            renderer.Page = 0;

            TemplatePage templatePage = template.GetPage(1); // ensure page 1 exists
            templatePage.Size = doc.PageSizes[0];
            //overlay.SetDocument(doc);
            //overlay.SetDocument();

            RefreshPageUi();
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
            RebuildChildrenList();
            UpdateUiEnabled(true);     // enable toolbar now that a PDF is loaded
            overlay.Focus();
        }

        private void LoadTplMenu_Click(object sender, EventArgs e)
        {
            using OpenFileDialog ofd = new() { Filter = "Template JSON|*.json" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            string json = System.IO.File.ReadAllText(ofd.FileName);
            template = TemplateSerializer.LoadAuto(json);   // NEW: loads Preferred or Current

            overlay.SetTemplate(template);
            //RefreshSectionPicker();
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
            RebuildChildrenList();
            overlay.Focus();
        }

        private void SaveTplMenu_Click(object sender, EventArgs e)
        {
            using SaveFileDialog sfd = new() { Filter = "Template JSON|*.json", FileName = "template.json" };
            if (sfd.ShowDialog() != DialogResult.OK) return;

            // NEW: save hierarchical + enum names
            string json = TemplateSerializer.ToPreferredJson(template);
            System.IO.File.WriteAllText(sfd.FileName, json);
        }

        private void OnNumericZoomPct_ValueChanged(object sender, EventArgs e)
        {
            renderer.Zoom = (double)numericZoomPct.Value / 100.0;
            //renderer.Invalidate();
            overlay.Bounds = renderer.DisplayRectangle;
            overlay.Invalidate();
        }

        private void CloseApp(object sender, EventArgs e)
        {
            Close();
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
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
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
        }

        private void RebuildChildrenListOld()
        {
            if (lstChildren == null) return;
            lstChildren.BeginUpdate();
            lstChildren.Items.Clear();
            _childrenBacking.Clear();

            if (props.SelectedObject is Element sel && sel.Type == ElementType.Section)
            {
                //List<Element> all = overlay.GetAllOnCurrentPage();
                List<Element> all = GetAllElementsOnCurrentPage();
                List<Element> kids = [.. all.Where(x => x.ParentId == sel.Id).OrderByDescending(x => x.Top).ThenBy(x => x.Left)];

                foreach (Element? k in kids)
                {
                    _childrenBacking.Add(k);
                    lstChildren.Items.Add($"{k.Type}: {k.Name}");
                }
            }
            else
            {
                // Show ORPHANS when no section is selected (your point #3)
//                List<Element> pageAll = overlay.GetAllOnCurrentPage();
                List<Element> pageAll = GetAllElementsOnCurrentPage();
                List<Element> orphans = [.. pageAll.Where(x => x.Type != ElementType.Section && x.ParentId == null)
                                     .OrderByDescending(x => x.Top).ThenBy(x => x.Left)];

                if (orphans.Count == 0)
                {
                    lstChildren.Items.Add("(Select a Section to see its children)");
                }
                else
                {
                    foreach (Element? k in orphans)
                    {
                        _childrenBacking.Add(k);
                        lstChildren.Items.Add($"{k.Type}: {k.Name}");
                    }
                }
            }
            lstChildren.EndUpdate();
        }

        private void RebuildChildrenList()
        {
            if (lstChildren == null) return;
            lstChildren.BeginUpdate();
            lstChildren.Items.Clear();
            _childrenBacking.Clear();

            // 1. If a Section is selected, show its direct children
            if (props.SelectedObject is Element sel && sel.Type == ElementType.Section)
            {
                // Use the Children list directly from the model
                var kids = sel.Children.OrderByDescending(x => x.Top).ThenBy(x => x.Left);

                foreach (Element k in kids)
                {
                    _childrenBacking.Add(k);
                    lstChildren.Items.Add($"{k.Type}: {k.Name}");
                }
            }
            else
            {
                // 2. If no section selected, show "Orphans" (Top-level items that aren't Sections)
                var page = template.GetPage(renderer.Page + 1);

                // In the new Hierarchy, Orphans are simply root elements that are NOT sections
                var orphans = page.Elements
                                  .Where(x => x.Type != ElementType.Section)
                                  .OrderByDescending(x => x.Top).ThenBy(x => x.Left);

                if (!orphans.Any())
                {
                    lstChildren.Items.Add("(Select a Section to see its children)");
                }
                else
                {
                    foreach (Element k in orphans)
                    {
                        _childrenBacking.Add(k);
                        lstChildren.Items.Add($"{k.Type}: {k.Name}");
                    }
                }
            }
            lstChildren.EndUpdate();
        }

        private void SelectItemInList(Element r)
        {
            // Ensure we’re in Elements mode so dimming/selection behaves as intended
            if (!rbElements.Checked)
            {
                rbElements.Checked = true; // triggers SetMode(Elements) via handler
            }

            // Select on canvas and (if element) activate its parent section
            //overlay.SelectById(r.Id, ensureActiveSectionForElements: true);
            overlay.SelectElement(r);

            // Update property grid and section picker UI
            props.SelectedObject = r;
            //RefreshSectionPicker();   // reflects possibly changed ActiveSection
            overlay.Invalidate();
        }

        private void RebuildOutlineTreeOld(string? selectId = null, bool ensureVisible = false)
        {
            if (treeOutline == null || template == null) return;

            // Capture state before rebuild
            HashSet<string> expanded = CaptureExpandedNodeKeys(treeOutline);
            string? prevSelectedId = selectId ?? (treeOutline.SelectedNode?.Tag as Element)?.Id;
            string? prevTopKey = treeOutline.TopNode?.Name;

            treeOutline.BeginUpdate();
            treeOutline.Nodes.Clear();

            if (template.AcroFormFields.Any())
            {
                TreeNode acroNode = new("AcroForm Fields")
                {
                    // Wrap the dictionary in our new adapter
                    Tag = new DictionaryPropertyGridAdapter(template.AcroFormFields),

                    Name = "AcroFormNode",
                    ImageIndex = 2,
                    SelectedImageIndex = 2
                };
                treeOutline.Nodes.Add(acroNode);
            }

            TemplatePage currentPage = template.GetPage(renderer.Page + 1);
            if (currentPage.Barcodes.Count != 0)
            {
                TreeNode barcodesRootNode = new("Barcodes")
                {
                    Name = "BarcodesNode",
                    ImageIndex = 3, // Use a new icon
                    SelectedImageIndex = 3
                };

                foreach (DecodedBarcode barcode in currentPage.Barcodes)
                {
                    // Add a sub-node for each barcode
                    TreeNode barcodeNode = new($"QR: {barcode.BarcodeType}")
                    {
                        // Tag the node with the *decoded object* for the PropertyGrid
                        Tag = barcode.Decoded,
                        Name = barcode.CapturedText, // Use raw text as key
                        ImageIndex = 3,
                        SelectedImageIndex = 3
                    };
                    barcodesRootNode.Nodes.Add(barcodeNode);
                }
                treeOutline.Nodes.Add(barcodesRootNode);
            }

            List<Element> all = new List<Element>();
//            List<Element> all = overlay.GetAllOnCurrentPage();

            // Sections (top-level)
            List<Element> sections = [.. all.Where(x => x.Type == ElementType.Section)
                              .OrderByDescending(x => x.Top).ThenBy(x => x.Left)];

            foreach (Element? s in sections)
            {
                TreeNode secNode = new($"{s.Type}: {s.Name}") { Tag = s, Name = NodeKeyFor(s) };

                // Children in that section (placeholders/values/columns/etc.)
                IOrderedEnumerable<Element> kids = all.Where(x => x.ParentId == s.Id)
                              .OrderByDescending(x => x.Top).ThenBy(x => x.Left);
                foreach (Element? k in kids)
                    secNode.Nodes.Add(new TreeNode($"{k.Type}: {k.Name}") { Tag = k, Name = NodeKeyFor(k) });

                treeOutline.Nodes.Add(secNode);
            }

            // Orphans (optional group)
            List<Element> orphans = [.. all.Where(x => x.Type != ElementType.Section && x.ParentId == null)
                             .OrderBy(x => x.Type).ThenBy(x => x.Name)];
            if (orphans.Count > 0)
            {
                TreeNode root = new("Ungrouped") { Name = OrphansNodeKey };
                foreach (Element? k in orphans)
                    root.Nodes.Add(new TreeNode($"{k.Type}: {k.Name}") { Tag = k, Name = NodeKeyFor(k) });
                treeOutline.Nodes.Add(root);
            }

            // Restore expand/collapse
            RestoreExpandedNodeKeys(treeOutline, expanded);

            // Ensure parent expanded if selected node would be hidden in a collapsed branch
            TreeNode? nodeToSelect = null;
            if (!string.IsNullOrEmpty(prevSelectedId))
            {
                nodeToSelect = FindNode(treeOutline, n => (n.Tag as Element)?.Id == prevSelectedId);
                if (nodeToSelect != null)
                {
                    // Expand ancestors so it's visible
                    TreeNode p = nodeToSelect.Parent;
                    while (p != null) { p.Expand(); p = p.Parent; }
                    SelectChild(e => e.Id == prevSelectedId);
                }
            }

            if (nodeToSelect == null && !string.IsNullOrEmpty(prevTopKey))
            {
                nodeToSelect = FindNode(treeOutline, n => n.Name == prevTopKey);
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
                    TreeNode? top = FindNode(treeOutline, n => n.Name == prevTopKey);
                    if (top != null) treeOutline.TopNode = top;
                }
            }
            treeOutline.EndUpdate();
        }

        private void RebuildOutlineTree(string? selectId = null, bool ensureVisible = false)
        {
            if (treeOutline == null || template == null) return;

            var expanded = CaptureExpandedNodeKeys(treeOutline);
            var prevSelectedId = selectId ?? (treeOutline.SelectedNode?.Tag as Element)?.Id;

            treeOutline.BeginUpdate();
            treeOutline.Nodes.Clear();

            // 1. Document-Level Data
            if (template.AcroFormFields.Any())
            {
                var acroNode = new TreeNode("AcroForm Fields")
                {
                    Tag = new DictionaryPropertyGridAdapter(template.AcroFormFields),
                    ImageIndex = 2,
                    SelectedImageIndex = 2
                };
                treeOutline.Nodes.Add(acroNode);
            }

            // 2. Page Loop (Populate all pages)
            foreach (TemplatePage page in template.Pages.Values)
            {
                var pageNode = new TreeNode($"Page {page.Page}")
                {
                    Tag = page, // Optional: Tag with page object if needed
                    ImageIndex = 0,
                    SelectedImageIndex = 0
                };

                // A. Barcodes
                if (page.Barcodes.Count != 0)
                {
                    var barcodesRoot = new TreeNode("Barcodes")
                    {
                        ImageIndex = 3,
                        SelectedImageIndex = 3
                    };

                    foreach (var b in page.Barcodes)
                    {
                        var bNode = new TreeNode($"QR: {b.BarcodeType}") { Tag = b.Decoded };
                        barcodesRoot.Nodes.Add(bNode);
                    }
                    pageNode.Nodes.Add(barcodesRoot);
                }

                // B. Elements (Recursive)
                // We only iterate the top-level elements (e.g., System Sections)
                // and let the helper function handle the children.
                foreach (var element in page.Elements)
                {
                    AddElementNodeRecursively(pageNode.Nodes, element);
                }

                treeOutline.Nodes.Add(pageNode);
            }

            // Restore state logic...
            RestoreExpandedNodeKeys(treeOutline, expanded);
            // (Rest of your selection restoration logic)

            treeOutline.EndUpdate();
        }

        // --- The Recursive Helper ---
        private void AddElementNodeRecursively(TreeNodeCollection parentCollection, Element element)
        {
            var node = new TreeNode($"{element.Type}: {element.Name}")
            {
                Tag = element,
                Name = NodeKeyFor(element) // For state restoration
            };

            // Recursively add children
            if (element.Children.Count > 0)
            {
                foreach (var child in element.Children)
                {
                    AddElementNodeRecursively(node.Nodes, child);
                }
            }

            parentCollection.Add(node);
        }
        // --- Outline state helpers ---
        private static string NodeKeyFor(Element r) => $"{r.Type}:{r.Id}";
        private const string OrphansNodeKey = "OrphansRoot";

        private static HashSet<string> CaptureExpandedNodeKeys(System.Windows.Forms.TreeView tv)
        {
            HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);
            void Walk(TreeNode n)
            {
                if (n.IsExpanded && !string.IsNullOrEmpty(n.Name))
                    set.Add(n.Name);
                foreach (TreeNode c in n.Nodes) Walk(c);
            }
            foreach (TreeNode n in tv.Nodes) Walk(n);
            return set;
        }

        private static void RestoreExpandedNodeKeys(System.Windows.Forms.TreeView tv, HashSet<string> keys)
        {
            void Walk(TreeNode n)
            {
                if (!string.IsNullOrEmpty(n.Name) && keys.Contains(n.Name)) n.Expand();
                foreach (TreeNode c in n.Nodes) Walk(c);
            }
            foreach (TreeNode n in tv.Nodes) Walk(n);
        }

        private static TreeNode? FindNode(System.Windows.Forms.TreeView tv, Func<TreeNode, bool> match)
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

        private int FindChildIndex(Func<Element, bool> match)
        {
            for (int i = 0; i < _childrenBacking.Count; i++)
                if (match(_childrenBacking[i])) return i;
            return -1;
        }

        private bool SelectChild(Func<Element, bool> match, bool ensureVisible = true)
        {
            int i = FindChildIndex(match);
            if (i >= 0)
            {
                lastselectedChiledrenIndex = i;
                lstChildren.SelectedIndex = i; 
            }
            return true;
        }

        private void AtAfterSelect(object sender, TreeViewEventArgs e)
        {
            if (e.Node?.Tag == null)
            {
                props.SelectedObject = null;
                return;
            }

            object tag = e.Node.Tag;

            // Case 1: The node is an Element (your existing logic)
            if (tag is Element r)
            {
                SelectItemInList(r);
            }
            // Case 2: The node is the AcroForm dictionary or a Decoded Barcode object
            // (This includes IDictionary<string, string>, QrFakturaData, PayBySquareData, etc.)
            else
            {
                // Just show the object directly in the PropertyGrid
                props.SelectedObject = tag;
            }
        }

        private void TreeOutline_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete)
            {
                TreeNode node = treeOutline.SelectedNode;
                if (node?.Tag is Element re)
                {
                    // Remove from the underlying page list shown by the overlay
                    // Replace `overlay` with your OverlayControl instance name:
                    /*
                                        List<Element> pageList = overlay.GetAllOnCurrentPage();
                                        pageList.RemoveAll(r => r.Id == re.Id);
                    */
                    // If you want cascading delete for a section, also:
                    // pageList.RemoveAll(r => r.ParentId == re.Id);

                    // Update UI: remove node, clear props, and repaint overlay

                    // Find the list that contains this element
                    var page = template.GetPage(renderer.Page + 1);

                    if (string.IsNullOrEmpty(re.ParentId))
                    {
                        // It's a root element
                        page.Elements.Remove(re);
                    }
                    else
                    {
                        // It's a child, find the parent
                        var parent = GetAllElementsOnCurrentPage().FirstOrDefault(e => e.Id == re.ParentId);
                        parent?.Children.Remove(re);
                    }

                    node.Remove();
                    props.SelectedObject = null;
                    overlay.Invalidate();
                }

                e.Handled = true;          // mark handled
                e.SuppressKeyPress = true; // prevent the system beep
            }
        }

        private void ToolsMenu_Click(object sender, EventArgs e)
        {
            string message = string.Empty;

            if (doc != null && currentPdfPath != null)
            {
                ItemsCollector finder = new(template, renderer.Page + 1);

                if (sender == miPreloadTextsFromPdf)
                {
                    // 1. Configure
                    var options = new ExtractionOptions
                    {
                        ExtractTexts = true,
                        ExtractPaths = true,
                        DecodeBarcodes = true,
                        // ... other settings ...
                    };

                    // 2. Execute
                    using (var orchestrator = new ExtractionOrchestrator(currentPdfPath, options))
                    {
                        orchestrator.CaptureAll(template);
                    }

                    // 3. Refresh UI
                    RebuildOutlineTree(null, true);
                    overlay.Invalidate();

                    MessageBox.Show("Extraction Complete!");
                }
                else

                if (sender == miPreloadAll)
                {
                    Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    int textsCount = 0;
                    int shapesCount = 0;
                    int barcodesCount = 0;
                    int consolidatedLinesCount = 0;
                    int rectanglesFound = 0;

                    using (IText7Extractor text7Extractor = new(currentPdfPath))
                    {
                        System.Xml.Linq.XDocument? isdoc = text7Extractor.GetEmbeddedIsdoc();
                        template.AcroFormFields = text7Extractor.GetAcroFormFields();
                        for (int page = 1; page <= text7Extractor.pdf.GetNumberOfPages(); page++)
                        {
                            IReadOnlyList<TextSpan> spans = text7Extractor.CaptureTextSpans(page);
                            //Debug.WriteLine($"CaptureTextSpans page {page}: {watch.ElapsedMilliseconds} ms");

                            finder.GetTexts((List<TextSpan>)spans, page);
                            //Debug.WriteLine($"GetTexts page {page}: {watch.ElapsedMilliseconds} ms");
                            textsCount += spans.Count;

                            //List<CapturedShape> shapes = VectorExtractor.CaptureShapes(currentPdfPath, page);
                            //Debug.WriteLine($"CaptureShapes page {page}: {watch.ElapsedMilliseconds} ms");

                            //finder.GetShapes(shapes, page);
                            //Debug.WriteLine($"GetShapes page {page}: {watch.ElapsedMilliseconds} ms");
                            //shapesCount += shapes.Count;

                            text7Extractor.ExtractAllBarcodesFromPage(template, page);
                            //Debug.WriteLine($"ExtractAllBarcodesFromPage page {page}: {watch.ElapsedMilliseconds} ms");
                            barcodesCount += template.GetPage(page).Barcodes.Count;

                            consolidatedLinesCount += finder.ConsolidateLines(page);
                            //Debug.WriteLine($"ConsolidateLines page {page}: {watch.ElapsedMilliseconds} ms");

                            rectanglesFound += finder.FindRectangles(page);
                            //Debug.WriteLine($"FindRectangles page {page}: {watch.ElapsedMilliseconds} ms");

                        }
                    }

                    watch.Stop();
                    //Debug.WriteLine($"Finished: {watch.ElapsedMilliseconds} ms");
                    long elapsedMs = watch.ElapsedMilliseconds;
                    message += $"Texts found: {textsCount}" + System.Environment.NewLine;
                    message += $"Shapes found: {shapesCount}" + System.Environment.NewLine;
                    message += $"Barcodes found: {barcodesCount}" + System.Environment.NewLine;
                    message += $"Consolidated lines created: {consolidatedLinesCount}" + System.Environment.NewLine;
                    message += $"Closed areas found: {rectanglesFound}" + System.Environment.NewLine ;
                    message += $"Execution time {elapsedMs} ms";
                }
                RebuildOutlineTree(null, true);
                overlay.Invalidate();
            }
            else
            {
                message = "No PDF document is loaded.";
            }

            UiHelpers.ShowMessageBoxCentered(this, message, "PdfInspector");
            //Debug.WriteLine(message);
        }

        // Helper in MainForm to replicate the old "Get All" behavior
        private List<Element> GetAllElementsOnCurrentPage()
        {
            var page = template.GetPage(renderer.Page + 1);
            var flatList = new List<Element>();

            void AddRecursively(IEnumerable<Element> input)
            {
                foreach (var el in input)
                {
                    flatList.Add(el);
                    if (el.Children.Count > 0) AddRecursively(el.Children);
                }
            }

            AddRecursively(page.Elements);
            return flatList;
        }

        private Element? FindSection(string id)
        {
            var page = template.GetPage(renderer.Page + 1);
            // Assuming Sections are always at the root level:
            return page.Elements.FirstOrDefault(e => e.Id == id && e.Type == ElementType.Section);
        }
    }
}
