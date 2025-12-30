using PdfInspector.Core.Extraction;
using PdfInspector.Domain;
using PdfInspector.Domain.Model;
using PdfiumViewer;
using System.Data;
using PdfDocument = PdfiumViewer.PdfDocument;

namespace PdfInspector.WinForms
{
    public partial class MainForm : Form
    {
        // --- Dependencies ---
        private readonly PdfRenderer renderer;
        private PdfTemplate template = new();


        // private IText7Extractor text7Extractor = new IText7Extractor();
        private string? currentPdfPath;
        private readonly OverlayControl overlay;
        private PdfDocument? doc;

        private readonly List<Element> _childrenBacking = [];
        private int lastselectedChiledrenIndex = -1;

        private CancellationTokenSource? _backgroundCts;
        private bool _isUpdatingSelection = false;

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

            // 1. Container (Panel1) must NOT scroll
            split.Panel1.AutoScroll = false;

            // 2. Renderer fills the static panel
            // (It handles scrolling internally via its own scrollbars)
            renderer.Dock = DockStyle.Fill;
            //split.Panel1.Controls.Add(renderer);

            // 3. Overlay fills the static panel (sitting on top)
            overlay.Dock = DockStyle.Fill;
            //split.Panel1.Controls.Add(overlay);
            overlay.BringToFront();
        }

        private void CancelBackgroundWork()
        {
            try
            {
                _backgroundCts?.Cancel();
                _backgroundCts?.Dispose();
            }
            catch { /* swallow: best-effort */ }
            _backgroundCts = new CancellationTokenSource();
        }

        private void OnProperty_ValueChanged(object s, PropertyValueChangedEventArgs e)
        {
            // If ParentId changed, update ParentName
            if (props.SelectedObject is Element r && !string.IsNullOrEmpty(r.ParentId))
            {
                //r.ParentName = overlay.GetSectionById(r.ParentId!)?.Name;
                r.ParentName = FindSection(r.ParentId!)?.Name;
                overlay.InvalidatePageCacheForPage(r.PageNumber-1);
            }
            else if (props.SelectedObject is Element r2)
            { 
                r2.ParentName = null;
                overlay.InvalidatePageCacheForPage(r2.PageNumber - 1);
            }
            //overlay.InvalidatePageCache();
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
        }

        private void OnOverlay_SelectionChanged(Element? sel)
        {
            // If we are already handling a selection from the Tree, don't react to this echo.
            if (_isUpdatingSelection) return;

            _isUpdatingSelection = true; // LOCK
            try
            {
                if (sel != null)
                {
                    // 1. Determine which tree to update (Layers or Structure)
                    TreeView targetTree = tabs.SelectedTab == tabStructure ? treeOutline : treeLayers;

                    // 2. Find the node
                    // (Assumes you have a helper or logic to find the node by Tag/Id)
                    TreeNode? node = FindNodeByTag(targetTree.Nodes, sel);

                    // 3. Select it (This triggers AfterSelect!)
                    if (node != null)
                    {
                        targetTree.SelectedNode = node;
                        //targetTree.EnsureVisible(node);
                    }
                }
                else
                {
                    if (treeLayers.SelectedNode != null) treeLayers.SelectedNode = null;
                    if (treeOutline.SelectedNode != null) treeOutline.SelectedNode = null;
                }

                // 4. Update Property Grid directly here (since we suppressed the Tree event)
                UpdatePropertyGridForSelection(sel);
            }
            finally
            {
                _isUpdatingSelection = false; // UNLOCK
            }
        }

        // Helper to find node recursively (if you don't have one)
        private TreeNode? FindNodeByTag(TreeNodeCollection nodes, Element target)
        {
            foreach (TreeNode n in nodes)
            {
                if (n.Tag == target) return n;
                var found = FindNodeByTag(n.Nodes, target);
                if (found != null) return found;
            }
            return null;
        }

        private void OnOverlay_TemplateChanged()
        {
            RebuildChildrenList();
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
        }

        private void OnNode_MouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            /*
            if (e.Node?.Tag is Element r)
                SelectItemInList(r);
            */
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
            overlay.InvalidatePageCache();
            overlay.Invalidate();
        }

        private void OpenPdfMenu_Click(object sender, EventArgs e)
        {
            CancelBackgroundWork();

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
            overlay.InvalidatePageCache();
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
            RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
            RebuildChildrenList();
            overlay.InvalidatePageCache();
            overlay.Invalidate();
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
            UpdateZoomUi();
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
            //RebuildOutlineTree(selectId: (props.SelectedObject as Element)?.Id, ensureVisible: true);
            //RebuildChildrenList();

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
            if (renderer.Document != null && numericZoomPct != null)
            {
                renderer.Zoom = (double)numericZoomPct.Value / 100.0;
                overlay.Bounds = renderer.DisplayRectangle;
                //overlay.SetZoom();
                overlay.Invalidate();
            }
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
                IOrderedEnumerable<Element> kids = sel.Children.OrderByDescending(x => x.Top).ThenBy(x => x.Left);

                foreach (Element k in kids)
                {
                    _childrenBacking.Add(k);
                    lstChildren.Items.Add($"{k.Type}: {k.Name}");
                }
            }
            else
            {
                // 2. If no section selected, show "Orphans" (Top-level items that aren't Sections)
                TemplatePage page = template.GetPage(renderer.Page + 1);

                // In the new Hierarchy, Orphans are simply root elements that are NOT sections
                IOrderedEnumerable<Element> orphans = page.Elements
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
            // 1. Update the property grid immediately.
            // We do this FIRST so that if SetPage() triggers RebuildOutlineTree(),
            // it can find the correct ID to re-select in the tree.
            props.SelectedObject = r;

            // 2. Check for Page Jump
            // r.PageNumber is 1-based, renderer.Page is 0-based.
            int targetPageIndex = r.PageNumber - 1;

            // Safety check for valid page index
            if (doc != null && targetPageIndex >= 0 && targetPageIndex < doc.PageCount)
            {
                if (renderer.Page != targetPageIndex)
                {
                    // This will change the page, rebuild the tree, and re-select the node 
                    // (triggering this method again, but the second time the page will match).
                    SetPage(targetPageIndex);
                    return;
                }
            }

            // 3. Ensure we’re in Elements mode so dimming/selection behaves as intended
            if (!rbElements.Checked)
            {
                rbElements.Checked = true; // triggers SetMode(Elements) via handler
            }

            // 4. Select on canvas and (if element) activate its parent section
            //overlay.SelectById(r.Id, ensureActiveSectionForElements: true);
            overlay.SelectElement(r);

            // 5. Redraw
            // RefreshSectionPicker(); // Uncomment if you add the section picker back
            overlay.Invalidate();
        }

        // --- The Recursive Helper ---

        private void RebuildOutlineTree(string? selectId = null, bool ensureVisible = false)
        {
            // 1. REBUILD LAYERS (System Elements)
            RebuildLayerTree();

            // 2. REBUILD STRUCTURE (User Elements)
            if (treeOutline == null || template == null) return;

            // Capture state for Structure Tree
            var expandedState = CaptureExpandedNodeKeys(treeOutline);
            var idToSelect = selectId ?? (treeOutline.SelectedNode?.Tag as Element)?.Id;

            treeOutline.BeginUpdate();
            treeOutline.Nodes.Clear();

            // A. DOCUMENT ASSETS (Root Node)
            TreeNode docRoot = new("Document Assets") { ImageIndex = 2, SelectedImageIndex = 2 };

            // A1. AcroForm Fields
            if (template.AcroFormFields.Count > 0)
            {
                TreeNode formsNode = new($"AcroForms ({template.AcroFormFields.Count})")
                {
                    Tag = template.AcroFormFields, // Selectable in PropertyGrid
                    ImageIndex = 5, // Input icon
                    SelectedImageIndex = 5
                };
                // Optional: Add individual fields as children
                foreach (var kvp in template.AcroFormFields)
                {
                    formsNode.Nodes.Add(new TreeNode($"{kvp.Key}: {kvp.Value}"));
                }
                docRoot.Nodes.Add(formsNode);
            }

            // A2. Embedded Files (You'll need to extract these to a list in PdfTemplate first)
            // assuming template.EmbeddedFiles is a List<string> or similar
            /* if (template.EmbeddedFiles.Count > 0)
            {
                TreeNode filesNode = new TreeNode($"Attachments ({template.EmbeddedFiles.Count})");
                docRoot.Nodes.Add(filesNode);
            }
            */

            // Only add Document Root if it has children
            if (docRoot.Nodes.Count > 0)
            {
                treeOutline.Nodes.Add(docRoot);
                docRoot.Expand();
            }

            // Only add USER Defined Pages
            foreach (var page in template.Pages.Values.OrderBy(p => p.Page))
            {
                // Skip pages that have no user elements (optional)
                if (page.Elements.Count == 0 && page.Barcodes.Count == 0) continue;

                TreeNode pageNode = new($"Page {page.Page}")
                {
                    Tag = page,
                    Checked = true // Page visibility logic if you implement it
                };

                foreach (Element element in page.Elements)
                {
                    AddElementNodeRecursively(pageNode.Nodes, element);
                }
                treeOutline.Nodes.Add(pageNode);
            }

            RestoreExpandedNodeKeys(treeOutline, expandedState);
            // ... Restore selection logic ...
            treeOutline.EndUpdate();
        }

        private void RebuildLayerTree()
        {
            if (treeLayers == null || template == null) return;
            treeLayers.BeginUpdate();
            treeLayers.Nodes.Clear();

            foreach (var sysElem in template.SystemElements)
            {
                TreeNode layerNode = new($"{sysElem.Name} ({sysElem.Children.Count})")
                {
                    Tag = sysElem,
                    Checked = sysElem.Visible
                };

                // Group by Page
                var childrenByPage = sysElem.Children.GroupBy(c => c.PageNumber).OrderBy(g => g.Key);

                foreach (var pageGroup in childrenByPage)
                {
                    var page = template.GetPage(pageGroup.Key);
                    var pageNode = new TreeNode($"Page {pageGroup.Key}")
                    {
                        Tag = page,
                        Checked = page.Visible
                    };

                    // Sort Spatially
                    var sorted = pageGroup.OrderByDescending(c => c.Top).ThenBy(c => c.Left);

                    foreach (var child in sorted)
                    {
                        TreeNode childNode = new($"{child.Name}")
                        {
                            Tag = child,
                            Checked = child.Visible
                        };
                        pageNode.Nodes.Add(childNode);
                    }
                    layerNode.Nodes.Add(pageNode);
                }
                treeLayers.Nodes.Add(layerNode);
            }
            treeLayers.EndUpdate();
        }

        private static void AddElementNodeRecursively(TreeNodeCollection parentCollection, Element element)
        {
            TreeNode node = new($"{element.Type}: {element.Name}")
            {
                Tag = element,
                Name = NodeKeyFor(element), // For state restoration
                Checked = element.Visible
            };

            // Recursively add children
            if (element.Children.Count > 0)
            {
                foreach (Element child in element.Children)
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
                    // 1. Try to find the Parent Container (System or User)
                    Element? parent = null;

                    if (!string.IsNullOrEmpty(re.ParentId))
                    {
                        // Look in System Elements first
                        parent = template.SystemElements.FirstOrDefault(x => x.Id == re.ParentId);

                        // Then look in Page Elements (User defined)
                        if (parent == null)
                        {
                            // We need to look across all pages or just current? 
                            // Safe to look at current page first.
                            var page = template.GetPage(renderer.Page + 1);
                            parent = page.Elements.FirstOrDefault(x => x.Id == re.ParentId);
                        }
                    }

                    // 2. Remove from Parent
                    if (parent != null)
                    {
                        parent.Children.Remove(re);
                    }
                    else
                    {
                        // It's a Root Element (User Section on a Page)
                        var page = template.GetPage(re.PageNumber);
                        page.Elements.Remove(re);
                    }

                    // 3. UI Updates
                    node.Remove();
                    props.SelectedObject = null;
                    overlay.InvalidatePageCache();
                    overlay.Invalidate();

                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            }
        }

        private void ToolsMenu_Click(object sender, EventArgs e)
        {
            //string message = string.Empty;

            if (doc != null && currentPdfPath != null)
            {
                //ItemsCollector finder = new(template, renderer.Page + 1);

                if (sender == miPreloadTextsFromPdf)
                {
                    // 1. Configure
                    ExtractionOptions options = new()
                    {
                        ExtractTexts = true,
                        ExtractPaths = true,
                        DecodeBarcodes = true,
                        // ... other settings ...
                    };

                    // 2. Execute
                    using (ExtractionOrchestrator orchestrator = new(currentPdfPath, options))
                    {
                        orchestrator.CaptureAll(template);
                    }

                    // 3. Refresh UI
                    RebuildOutlineTree(null, true);
                    tabs.SelectedTab = tabLayers; // Switch to Layers tab to see new items
                    //MessageBox.Show("Extraction Complete!");
                }
                else
                {
                    RebuildOutlineTree(null, true);
                }
                overlay.InvalidatePageCache();
                overlay.Invalidate();
            }
            else
            {
                //message = "No PDF document is loaded.";
            }

            //UiHelpers.ShowMessageBoxCentered(this, message, "PdfInspector");
            //Debug.WriteLine(message);
        }

        // Helper in MainForm to replicate the old "Get All" behavior
        private List<Element> GetAllElementsOnCurrentPage()
        {
            TemplatePage page = template.GetPage(renderer.Page + 1);
            List<Element> elements = [];
            List<Element> flatList = elements;

            void AddRecursively(IEnumerable<Element> input)
            {
                foreach (Element el in input)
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
            TemplatePage page = template.GetPage(renderer.Page + 1);
            // Assuming Sections are always at the root level:
            return page.Elements.FirstOrDefault(e => e.Id == id && e.Type == ElementType.Section);
        }

        // Event Handler
        private void TreeOutline_AfterCheck(object? sender, TreeViewEventArgs e)
        {
            // Prevent recursive loop during updates
            treeOutline.AfterCheck -= TreeOutline_AfterCheck;

            try
            {
                if (e.Node != null && e.Node.Tag is Element el)
                {
                    el.Visible = e.Node.Checked;
                }
            }
            finally
            {
                treeOutline.AfterCheck += TreeOutline_AfterCheck;
            }

            // 3. Refresh Overlay
            overlay.InvalidatePageCache();
            overlay.Invalidate();
        }

        private static void PropagateCheckState(TreeNode parent, bool checkState)
        {
            foreach (TreeNode child in parent.Nodes)
            {
                child.Checked = checkState;

                if (child.Tag is Element childEl)
                {
                    childEl.Visible = checkState;
                }

                // Recurse (e.g., Layer -> Page -> Item)
                if (child.Nodes.Count > 0)
                {
                    PropagateCheckState(child, checkState);
                }
            }
        }

        private static void SetChildrenChecked(TreeNode node, bool isChecked)
        {
            foreach (TreeNode child in node.Nodes)
            {
                child.Checked = isChecked;
                SetChildrenChecked(child, isChecked);
            }
        }

        private static void CollectHiddenIds(TreeNodeCollection nodes, HashSet<string> hiddenIds)
        {
            foreach (TreeNode node in nodes)
            {
                // If unchecked and it represents an element, add ID
                if (!node.Checked && node.Tag is Element el)
                {
                    hiddenIds.Add(el.Id);
                }
                // If it's a System Section container and unchecked, we might want to hide all its children 
                // (This is handled implicitly if children are unchecked via SetChildrenChecked, 
                // but explicit handling is safer if we lazy-load).

                CollectHiddenIds(node.Nodes, hiddenIds);
            }
        }

        private void TreeLayers_AfterCheck(object? sender, TreeViewEventArgs e)
        {
            // Remove handler to prevent recursive "echo" events if we modify nodes
            treeLayers.AfterCheck -= TreeLayers_AfterCheck;

            try
            {
                if (e.Node?.Tag is Element el)
                {
                    // Update Model
                    el.Visible = e.Node.Checked;
                }
                else if (e.Node?.Tag is TemplatePage tp)
                {
                    // Update Model
                    tp.Visible = e.Node.Checked;
                }
            }
            finally
            {
                treeLayers.AfterCheck += TreeLayers_AfterCheck;
            }

            // Force redraw to see changes
            //overlay.Invalidate();
            overlay.InvalidatePageCache();
        }

        private void TreeLayers_AfterSelect(object? sender, TreeViewEventArgs e)
        {
            // If this event was triggered by OnOverlay_SelectionChanged, STOP.
            // We don't need to tell the Overlay to select it, because the Overlay 
            // is the one that told *us* to select it!
            if (_isUpdatingSelection) return;

            if (e.Node?.Tag is Element el)
            {
                // 1. Update Property Grid
                UpdatePropertyGridForSelection(el);

                // 2. Tell Overlay to highlight (Only happens if User clicked the Tree)
                overlay.SelectElement(el);
            }
            else if (e.Node?.Tag is Element systemSection && systemSection.IsSystemContainer)
            {
                props.SelectedObject = systemSection;
                overlay.SelectElement(null);
            }
        }

        private void UpdatePropertyGridForSelection(Element? el)
        {
            if (el == null)
            {
                props.SelectedObject = null;
                return;
            }

            // LOGIC: If it has Barcode Data, show the specific decoded object (e.g. PayBySquareData).
            // This restores the view you had in "Barcodes.png".
            if (el.BarcodeData != null)
            {
                if (el.BarcodeData.Decoded != null)
                {
                    // Show the high-level business object (IBAN, Amount, etc.)
                    props.SelectedObject = el.BarcodeData.Decoded;
                }
                else
                {
                    // Show the raw barcode info (Text, Type) if decoding failed/wasn't structured
                    props.SelectedObject = el.BarcodeData;
                }
            }
            else
            {
                // It's a normal element (Line, Rect, Text) -> Show Element properties
                props.SelectedObject = el;
            }
        }

        private void DeltaScrY_ValueChanged(object sender, EventArgs e)
        {
            //overlay.scrDeltaY = (int)deltaScrY.Value;
            overlay.Invalidate();
        }

        private void PdfDeltaY_ValueChanged(object sender, EventArgs e)
        {
            //overlay.pdfDeltaY = (int)pdfDeltaY.Value;
            overlay.Invalidate();
        }
    }
}
