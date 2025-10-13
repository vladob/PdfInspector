using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using PdfiumViewer;

namespace PdfInspector.WinForms
{
    public partial class MainForm : Form
    {
        // Menu
        private MenuStrip _menu = default!;
        private ToolStripMenuItem _miOpenPdf = default!;
        private ToolStripMenuItem _miLoadTpl = default!;
        private ToolStripMenuItem _miSaveTpl = default!;
        private ToolStripMenuItem _miExit = default!;

        // We’ll reuse existing toolbar controls (radios, page nav, section picker, fit combo, etc.)
        private PdfDocument? _doc;
        private PdfRenderer _renderer;
        private OverlayControl _overlay;
        private PropertyGrid _props;
        private TemplateModel _template = new();

        // UI: navigation/zoom/modes/sections
        private RadioButton _rbSections;
        private RadioButton _rbElements;
        private ComboBox _sectionPicker;
        private TextBox _tbPage;
        private Label _lblTotal;
        private Button _btnFirst, _btnPrev, _btnNext, _btnLast;
        private Button _btnZoomOut, _btnZoomIn;
        private TextBox _tbZoomPct;
        private ComboBox _fitCombo;

        // Layout: resizable property panel
        private SplitContainer _split;

        private ListBox _childrenList = default!;
        private TreeView _outlineTree = default!;

        public MainForm()
        {
            InitializeComponent();
            KeyPreview = true;
/*            
            // Menu
            BuildMenu();

            // Viewer
            _renderer = new PdfRenderer { Dock = DockStyle.Fill };
            //_renderer.ZoomMode = PdfViewerZoomMode.FitWidth;
            _renderer.ZoomMode = PdfViewerZoomMode.FitBest;   // was ActualSize
            _renderer.Page = 0;

            // Overlay
            _overlay = new OverlayControl(_renderer) { Dock = DockStyle.Fill };
            //            _overlay.SelectionChanged += sel => _props.SelectedObject = sel;
            _overlay.SelectionChanged += sel =>
            {
                if (sel != null && !string.IsNullOrEmpty(sel.ParentId))
                {
                    sel.ParentName = _overlay.GetSectionById(sel.ParentId!)?.Name;
                }
                else if (sel != null) sel.ParentName = null;

                _props.SelectedObject = sel;
                RebuildChildrenList();
            };

            _overlay.TemplateChanged += () =>
            {
                RefreshSectionPicker();
                RebuildChildrenList();
                RebuildOutlineTree();
            };

            // PropertyGrid on the right, resizable via SplitContainer
            _props = new PropertyGrid { Dock = DockStyle.Fill, HelpVisible = true };
            
            _props.PropertyValueChanged += (_, __) =>
            {
                // If ParentId changed, update ParentName
                if (_props.SelectedObject is RectEntity r && !string.IsNullOrEmpty(r.ParentId))
                {
                    r.ParentName = _overlay.GetSectionById(r.ParentId!)?.Name;
                }
                else if (_props.SelectedObject is RectEntity r2) r2.ParentName = null;
                _overlay.Invalidate();
                RebuildChildrenList();
                RebuildOutlineTree();
            };

            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                FixedPanel = FixedPanel.None,
                IsSplitterFixed = false,
                SplitterWidth = 5
            };
            _split.Panel1.Controls.Add(_renderer);
            _renderer.Controls.Add(_overlay);
            _overlay.BringToFront();
            //_split.Panel2.Controls.Add(_props);
            // Right side (Panel2) split: top = PropertyGrid, bottom = tabs
            var rightSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                FixedPanel = FixedPanel.None,
                IsSplitterFixed = false,
                SplitterWidth = 4
            };
            rightSplit.Panel1.Controls.Add(_props);



            // bottom tabs
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var tabChildren = new TabPage("Children") { Padding = new Padding(4) };
            var tabOutline = new TabPage("Outline") { Padding = new Padding(4) };
            var lstChildren = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            var treeOutline = new TreeView { Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true };

            tabChildren.Controls.Add(lstChildren);
            tabOutline.Controls.Add(treeOutline);
            tabs.TabPages.Add(tabChildren);
            tabs.TabPages.Add(tabOutline);

            _outlineTree = treeOutline;

            // Double-click in outline to select on canvas
            _outlineTree.NodeMouseDoubleClick += (_, e) =>
            {
                if (e.Node?.Tag is RectEntity r)
                {
                    // Ensure we’re in Elements mode so dimming/selection behaves as intended
                    if (!_rbElements.Checked)
                    {
                        _rbElements.Checked = true; // triggers SetMode(Elements) via handler
                    }

                    // Select on canvas and (if element) activate its parent section
                    _overlay.SelectById(r.Id, ensureActiveSectionForElements: true);

                    // Update property grid and section picker UI
                    _props.SelectedObject = r;
                    RefreshSectionPicker();   // reflects possibly changed ActiveSection
                    _overlay.Invalidate();
                }
            };

            rightSplit.Panel2.Controls.Add(tabs);

            // Swap into the main split’s Panel2
            _split.Panel2.Controls.Clear();
            _split.Panel2.Controls.Add(rightSplit);

            // Keep references for rebuild methods
            _childrenList = lstChildren;
            _outlineTree = treeOutline;

            _split.SplitterDistance = (int)(Screen.PrimaryScreen!.Bounds.Width * 0.7);

            // Toolbar
            var top = BuildToolbar();

            Controls.Add(_split);
            Controls.Add(top);

            Text = "PdfInspector - Editor";
            Width = 1500; Height = 950;

            // Start disabled
            UpdateUiEnabled(false);
*/
            AddElementsToForm();
            UpdateUiEnabled(false);
        }

        private void AddElementsToForm()
        {
            // Menu
            BuildMenu();

            // Viewer
            _renderer = new PdfRenderer { Dock = DockStyle.Fill };
            //_renderer.ZoomMode = PdfViewerZoomMode.FitWidth;
            _renderer.ZoomMode = PdfViewerZoomMode.FitBest;   // was ActualSize
            _renderer.Page = 0;

            // Overlay
            _overlay = new OverlayControl(_renderer) { Dock = DockStyle.Fill };
            //            _overlay.SelectionChanged += sel => _props.SelectedObject = sel;
            _overlay.SelectionChanged += sel =>
            {
                if (sel != null && !string.IsNullOrEmpty(sel.ParentId))
                {
                    sel.ParentName = _overlay.GetSectionById(sel.ParentId!)?.Name;
                }
                else if (sel != null) sel.ParentName = null;

                _props.SelectedObject = sel;
                RebuildChildrenList();
            };

            _overlay.TemplateChanged += () =>
            {
                RefreshSectionPicker();
                RebuildChildrenList();
//                RebuildOutlineTree();
                RebuildOutlineTree(selectId: (_props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            };

            // PropertyGrid on the right, resizable via SplitContainer
            _props = new PropertyGrid { Dock = DockStyle.Fill, HelpVisible = true };

            _props.PropertyValueChanged += (_, __) =>
            {
                // If ParentId changed, update ParentName
                if (_props.SelectedObject is RectEntity r && !string.IsNullOrEmpty(r.ParentId))
                {
                    r.ParentName = _overlay.GetSectionById(r.ParentId!)?.Name;
                }
                else if (_props.SelectedObject is RectEntity r2) r2.ParentName = null;
                _overlay.Invalidate();
                RebuildChildrenList();
//                RebuildOutlineTree();
                RebuildOutlineTree(selectId: (_props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            };

            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                FixedPanel = FixedPanel.None,
                IsSplitterFixed = false,
                SplitterWidth = 5
            };
            _split.Panel1.Controls.Add(_renderer);
            _renderer.Controls.Add(_overlay);
            _overlay.BringToFront();
            //_split.Panel2.Controls.Add(_props);
            // Right side (Panel2) split: top = PropertyGrid, bottom = tabs
            var rightSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                FixedPanel = FixedPanel.None,
                IsSplitterFixed = false,
                SplitterWidth = 4
            };
            rightSplit.Panel1.Controls.Add(_props);



            // bottom tabs
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var tabChildren = new TabPage("Children") { Padding = new Padding(4) };
            var tabOutline = new TabPage("Outline") { Padding = new Padding(4) };
            var lstChildren = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            var treeOutline = new TreeView { Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true };

            tabChildren.Controls.Add(lstChildren);
            tabOutline.Controls.Add(treeOutline);
            tabs.TabPages.Add(tabChildren);
            tabs.TabPages.Add(tabOutline);

            _outlineTree = treeOutline;

            // Double-click in outline to select on canvas
            _outlineTree.NodeMouseDoubleClick += (_, e) =>
            {
                if (e.Node?.Tag is RectEntity r)
                {
                    // Ensure we’re in Elements mode so dimming/selection behaves as intended
                    if (!_rbElements.Checked)
                    {
                        _rbElements.Checked = true; // triggers SetMode(Elements) via handler
                    }

                    // Select on canvas and (if element) activate its parent section
                    _overlay.SelectById(r.Id, ensureActiveSectionForElements: true);

                    // Update property grid and section picker UI
                    _props.SelectedObject = r;
                    RefreshSectionPicker();   // reflects possibly changed ActiveSection
                    _overlay.Invalidate();
                }
            };

            rightSplit.Panel2.Controls.Add(tabs);

            // Swap into the main split’s Panel2
            _split.Panel2.Controls.Clear();
            _split.Panel2.Controls.Add(rightSplit);

            // Keep references for rebuild methods
            _childrenList = lstChildren;
            _outlineTree = treeOutline;

            _split.SplitterDistance = (int)(Screen.PrimaryScreen!.Bounds.Width * 0.7);

            // Toolbar
            var top = BuildToolbar();

            Controls.Add(_split);
            Controls.Add(top);

            Text = "PdfInspector - Editor";
            Width = 1500; Height = 950;


        }

        private void BuildMenu()
        {
            _menu = new MenuStrip { Dock = DockStyle.Top };
            var mFile = new ToolStripMenuItem("&File");

            _miOpenPdf = new ToolStripMenuItem("&Open PDF...", null, (_, __) => OpenPdfMenu_Click());
            _miLoadTpl = new ToolStripMenuItem("&Load Template...", null, (_, __) => LoadTplMenu_Click());
            _miSaveTpl = new ToolStripMenuItem("&Save Template...", null, (_, __) => SaveTplMenu_Click());
            _miExit = new ToolStripMenuItem("E&xit", null, (_, __) => Close());

            mFile.DropDownItems.AddRange(new ToolStripItem[] { _miOpenPdf, new ToolStripSeparator(),
                                                       _miLoadTpl, _miSaveTpl, new ToolStripSeparator(),
                                                       _miExit });

            _menu.Items.Add(mFile);
            MainMenuStrip = _menu;
            Controls.Add(_menu);
        }

        private FlowLayoutPanel BuildToolbar()
        {
            var top = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Padding = new Padding(6, 4, 6, 2),
                AutoSize = true,                 // grows vertically as items wrap
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,             // allow 2+ rows when narrow
                AutoScroll = false               // menu+toolbar stay snug
            };

            void Tight(Control c)
            {
                c.Margin = new Padding(3, 3, 3, 2);
                switch (c)
                {
                    case Button b: b.AutoSize = false; b.Height = 26; break;
                    case TextBox tb: tb.Height = 26; break;
                    case ComboBox cb: cb.Height = 26; break;
                }
            }

            // == Modes ==
            _rbSections = new RadioButton { Text = "Sections", AutoSize = true, Checked = true };
            _rbElements = new RadioButton { Text = "Elements", AutoSize = true};
            _rbSections.CheckedChanged += (_, __) => { if (_rbSections.Checked) _overlay.SetMode(OverlayControl.EditorMode.Sections); };
            _rbElements.CheckedChanged += (_, __) => { if (_rbElements.Checked) _overlay.SetMode(OverlayControl.EditorMode.Elements); };

            // Orphan toggle (if you have it)
            var orphanChk = new CheckBox { Text = "Allow orphans", Checked = true, AutoSize = true };
            orphanChk.CheckedChanged += (_, __) =>
            {
                _overlay.AllowOrphanElements = orphanChk.Checked;
                if (!orphanChk.Checked && _overlay.Mode == OverlayControl.EditorMode.Elements)
                    _overlay.SetMode(OverlayControl.EditorMode.Elements);
            };

            // Section picker
            _sectionPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
            _sectionPicker.SelectedIndexChanged += (_, __) =>
            {
                var item = _sectionPicker.SelectedItem as SectionItem;
                _overlay.SetActiveSection(item?.Id);
            };

            // Page nav
            _btnFirst = new Button { Text = "<<" };
            _btnPrev = new Button { Text = "<" };
            _btnNext = new Button { Text = ">" };
            _btnLast = new Button { Text = ">>" };
            _tbPage = new TextBox { Width = 44, TextAlign = HorizontalAlignment.Center, Text = "1" };
            _lblTotal = new Label { AutoSize = true, Padding = new Padding(0, 6, 0, 0), Text = "of 0" };

            _btnFirst.Click += (_, __) => SetPage(0);
            _btnPrev.Click += (_, __) => { if (_doc != null) SetPage(Math.Max(0, _renderer.Page - 1)); };
            _btnNext.Click += (_, __) => { if (_doc != null) SetPage(Math.Min(_doc.PageCount - 1, _renderer.Page + 1)); };
            _btnLast.Click += (_, __) => { if (_doc != null) SetPage(_doc.PageCount - 1); };
            _tbPage.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && _doc != null && int.TryParse(_tbPage.Text, out var p))
                    SetPage(Math.Clamp(p - 1, 0, _doc.PageCount - 1));
            };

            // Fit selector
            _fitCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
            top.Controls.Add(_tbZoomPct);
            _fitCombo.Items.AddRange(new object[] { "Fit Width", "Fit Height", "Fit Best" });
            _fitCombo.SelectedIndex = 0;
            _fitCombo.SelectedIndexChanged += (_, __) =>
            {
                switch (_fitCombo.SelectedIndex)
                {
                    case 0: _renderer.ZoomMode = PdfViewerZoomMode.FitWidth; break;
                    case 1: _renderer.ZoomMode = PdfViewerZoomMode.FitHeight; break;
                    default: _renderer.ZoomMode = PdfViewerZoomMode.FitBest; break;
                }
                UpdateZoomUi();
            };

            // Theme (keep if you like)
            var themeLbl = new Label { Text = "Theme:", AutoSize = true, Padding = new Padding(8, 6, 0, 0) };
            var themeCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            themeCombo.Items.AddRange(Enum.GetNames(typeof(OverlayControl.Theme)));
            themeCombo.SelectedIndex = 0;
            themeCombo.SelectedIndexChanged += (_, __) =>
            {
                _overlay.CurrentTheme = Enum.Parse<OverlayControl.Theme>((string)themeCombo.SelectedItem!);
                _overlay.Invalidate();
            };

            // Add to toolbar (compact)
            var lblMode = new Label { Text = "Mode:", AutoSize = true, Padding = new Padding(8, 6, 4, 0) };
            var lblSect = new Label { Text = "Section:", AutoSize = true, Padding = new Padding(12, 6, 4, 0) };
            var lblPage = new Label { Text = "Page:", AutoSize = true, Padding = new Padding(12, 6, 4, 0) };
            var lblZoom = new Label { Text = "Fit:", AutoSize = true, Padding = new Padding(12, 6, 4, 0) };
            _tbZoomPct = new TextBox
            {
                Width = 64,
                ReadOnly = true,
                TabStop = false,
                TextAlign = HorizontalAlignment.Center,
                Text = "FitWidth"
            };

            Control[] all = {
                lblMode, _rbSections, _rbElements, orphanChk,
                lblSect, _sectionPicker,
                lblPage, _btnFirst, _btnPrev, _tbPage, _lblTotal, _btnNext, _btnLast,
                lblZoom, _fitCombo,
                themeLbl, themeCombo
            };
            foreach (var c in all) { Tight(c); top.Controls.Add(c); }

            return top;
        }

        // ---------- File actions ----------

        private void OpenPdfMenu_Click()
        {
            using var ofd = new OpenFileDialog { Filter = "PDF files|*.pdf" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            _doc?.Dispose();
            _doc = PdfDocument.Load(ofd.FileName);
            _renderer.Load(_doc);
            _renderer.Page = 0;
            _overlay.SetDocument(_doc);

            // Start fresh unless user loads a template
            _template = new TemplateModel();
            _overlay.SetTemplate(_template);

            RefreshPageUi();
            RefreshSectionPicker();
//            RebuildOutlineTree();
            RebuildOutlineTree(selectId: (_props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            RebuildChildrenList();
            UpdateUiEnabled(true);     // enable toolbar now that a PDF is loaded
            _overlay.Focus();
        }

        private void LoadTplMenu_Click()
        {
            using var ofd = new OpenFileDialog { Filter = "Template JSON|*.json" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            var json = System.IO.File.ReadAllText(ofd.FileName);
            _template = TemplateSerializer.LoadAuto(json);   // NEW: loads Preferred or Current

            _overlay.SetTemplate(_template);
            RefreshSectionPicker();
//            RebuildOutlineTree();
            RebuildOutlineTree(selectId: (_props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            RebuildChildrenList();
            _overlay.Focus();
        }

        private void SaveTplMenu_ClickOld()
        {
            using var sfd = new SaveFileDialog { Filter = "Template JSON|*.json", FileName = "template.json" };
            if (sfd.ShowDialog() != DialogResult.OK) return;


            var json = JsonSerializer.Serialize(_template, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(sfd.FileName, json);
        }

        private void SaveTplMenu_Click()
        {
            using var sfd = new SaveFileDialog { Filter = "Template JSON|*.json", FileName = "template.json" };
            if (sfd.ShowDialog() != DialogResult.OK) return;

            // NEW: save hierarchical + enum names
            var json = TemplateSerializer.ToPreferredJson(_template);
            System.IO.File.WriteAllText(sfd.FileName, json);
        }

        private void UpdateUiEnabled(bool pdfLoaded)
        {
            // Menu: allow Open always; others only when PDF is loaded (your choice)
            _miOpenPdf.Enabled = true;
            _miLoadTpl.Enabled = pdfLoaded;
            _miSaveTpl.Enabled = pdfLoaded;

            // Toolbar groups
            _rbSections.Enabled = pdfLoaded;
            _rbElements.Enabled = pdfLoaded;
            _sectionPicker.Enabled = pdfLoaded;   // will still be disabled if no sections exist
            _btnFirst.Enabled = pdfLoaded && _doc != null && _renderer.Page > 0;
            _btnPrev.Enabled = pdfLoaded && _doc != null && _renderer.Page > 0;
            _btnNext.Enabled = pdfLoaded && _doc != null && _renderer.Page < (_doc?.PageCount ?? 1) - 1;
            _btnLast.Enabled = pdfLoaded && _doc != null && _renderer.Page < (_doc?.PageCount ?? 1) - 1;
            _tbPage.Enabled = pdfLoaded;
            _fitCombo.Enabled = pdfLoaded;

            _overlay.SetMode(OverlayControl.EditorMode.Sections);
            // themeCombo etc. can always be enabled (pure UI), or tie them too if you prefer
        }

        // ---------- Navigation / Zoom ----------

        private void SetPage(int zeroBased)
        {
            if (_doc == null) return;
            zeroBased = Math.Clamp(zeroBased, 0, _doc.PageCount - 1);
            _renderer.Page = zeroBased;
            RefreshPageUi();
            RefreshSectionPicker();
//            RebuildOutlineTree();
            RebuildOutlineTree(selectId: (_props.SelectedObject as RectEntity)?.Id, ensureVisible: true);
            RebuildChildrenList();

            _overlay.Invalidate();
        }

        private void RefreshPageUi()
        {
            if (_doc == null)
            {
                _tbPage.Text = "1"; _lblTotal.Text = "of 0";
                _btnFirst.Enabled = _btnPrev.Enabled = _btnNext.Enabled = _btnLast.Enabled = false;
                return;
            }
            _tbPage.Text = (_renderer.Page + 1).ToString();
            _lblTotal.Text = $"of {_doc.PageCount}";
            _btnFirst.Enabled = _btnPrev.Enabled = _renderer.Page > 0;
            _btnNext.Enabled = _btnLast.Enabled = _renderer.Page < _doc.PageCount - 1;
            UpdateZoomUi();
        }

        private void UpdateZoomUi()
        {
            if (_tbZoomPct == null) return;

            _tbZoomPct.Text = _renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth => "FitWidth",
                PdfViewerZoomMode.FitHeight => "FitHeight",
                _ => "FitBest"
            };
        }

        private void RefreshSectionPicker()
        {
            _sectionPicker.BeginUpdate();
            _sectionPicker.Items.Clear();

            var secs = _overlay.GetSectionsOnCurrentPage();
            if (secs.Count == 0)
            {
                _sectionPicker.Enabled = true;
                _sectionPicker.Items.Add("(no sections)");
                _sectionPicker.SelectedIndex = 0;
                _overlay.SetActiveSection(null);
                _sectionPicker.EndUpdate();
                return;
            }

            _sectionPicker.Enabled = true;

            foreach (var s in secs)
                _sectionPicker.Items.Add(new SectionItem { Id = s.Id, Name = s.Name });

            // Try to keep same selection
            if (!string.IsNullOrEmpty(_overlay.ActiveSectionId))
            {
                for (int i = 0; i < _sectionPicker.Items.Count; i++)
                {
                    if (_sectionPicker.Items[i] is SectionItem si && si.Id == _overlay.ActiveSectionId)
                    {
                        _sectionPicker.SelectedIndex = i;
                        return;
                    }
                }
            }

            // Default to first
            _sectionPicker.SelectedIndex = 0;
            _overlay.SetActiveSection(((_sectionPicker.Items[0] as SectionItem)?.Id));
            _sectionPicker.EndUpdate();
        }

        private class SectionItem
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public override string ToString() => Name;
        }

        private void RebuildChildrenList()
        {
            if (_childrenList == null) return;
            _childrenList.BeginUpdate();
            _childrenList.Items.Clear();

            var sel = _props.SelectedObject as RectEntity;
            if (sel != null && sel.Type == RectType.Section)
            {
                var all = _overlay.GetAllOnCurrentPage();
                var kids = all.Where(x => x.ParentId == sel.Id).OrderBy(x => x.Type).ThenBy(x => x.Name);
                foreach (var k in kids)
                    _childrenList.Items.Add($"{k.Type}: {k.Name}  [{Math.Round(k.Left)},{Math.Round(k.Bottom)} - {Math.Round(k.Right)},{Math.Round(k.Top)}]");
            }
            else
            {
                _childrenList.Items.Add("(Select a Section to see its children)");
            }

            _childrenList.EndUpdate();
        }

        private void RebuildOutlineTreeOld()
        {
            if (_outlineTree == null) return;
            _outlineTree.BeginUpdate();
            _outlineTree.Nodes.Clear();

            var all = _overlay.GetAllOnCurrentPage();

            // Sections first
            var sections = all.Where(x => x.Type == RectType.Section).OrderByDescending(x => x.Top).ThenBy(x => x.Left).ToList();
            foreach (var s in sections)
            {
                //var node = new TreeNode($"Section: {s.Name}") { Tag = s };
                var node = new TreeNode($"{s.Type}: {s.Name}") { Tag = s };
                var kids = all.Where(x => x.ParentId == s.Id)
                              .OrderByDescending(x => x.Top).ThenBy(x => x.Left);
                foreach (var k in kids)
                {
                    node.Nodes.Add(new TreeNode($"{k.Type}: {k.Name}") { Tag = k });
                }
                _outlineTree.Nodes.Add(node);
            }

            // Ungrouped (orphans)
            var orphans = all.Where(x => x.Type != RectType.Section && x.ParentId == null)
                             .OrderBy(x => x.Type).ThenBy(x => x.Name).ToList();
            if (orphans.Count > 0)
            {
                var root = new TreeNode("Ungrouped");
                foreach (var k in orphans)
                    root.Nodes.Add(new TreeNode($"{k.Type}: {k.Name}") { Tag = k });
                _outlineTree.Nodes.Add(root);
            }

            _outlineTree.ExpandAll();
            _outlineTree.EndUpdate();
        }

        private void RebuildOutlineTree(string? selectId = null, bool ensureVisible = false)
        {
            if (_outlineTree == null) return;

            // Capture state before rebuild
            var expanded = CaptureExpandedNodeKeys(_outlineTree);
            var prevSelectedId = selectId ?? (_outlineTree.SelectedNode?.Tag as RectEntity)?.Id;
            var prevTopKey = _outlineTree.TopNode?.Name;

            _outlineTree.BeginUpdate();
            _outlineTree.Nodes.Clear();

            var all = _overlay.GetAllOnCurrentPage();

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

                _outlineTree.Nodes.Add(secNode);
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
                _outlineTree.Nodes.Add(root);
            }

            // Restore expand/collapse
            RestoreExpandedNodeKeys(_outlineTree, expanded);

            // Ensure parent expanded if selected node would be hidden in a collapsed branch
            TreeNode? nodeToSelect = null;
            if (!string.IsNullOrEmpty(prevSelectedId))
            {
                nodeToSelect = FindNode(_outlineTree, n => (n.Tag as RectEntity)?.Id == prevSelectedId);
                if (nodeToSelect != null)
                {
                    // Expand ancestors so it's visible
                    var p = nodeToSelect.Parent;
                    while (p != null) { p.Expand(); p = p.Parent; }
                }
            }

            // Select node
            if (nodeToSelect != null)
            {
                _outlineTree.SelectedNode = nodeToSelect;
                if (ensureVisible) nodeToSelect.EnsureVisible();
            }
            else
            {
                // Try to restore scroll/TopNode if selection not found
                if (!string.IsNullOrEmpty(prevTopKey))
                {
                    var top = FindNode(_outlineTree, n => n.Name == prevTopKey);
                    if (top != null) _outlineTree.TopNode = top;
                }
            }

            _outlineTree.EndUpdate();
        }


        // --- Outline state helpers ---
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

        private static string NodeKeyFor(RectEntity r) => $"{r.Type}:{r.Id}";
        private const string OrphansNodeKey = "OrphansRoot";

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


    }
}
