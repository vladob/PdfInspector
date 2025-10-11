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
            _outlineTree.NodeMouseDoubleClick += (_, e) =>
            {
                if (e.Node?.Tag is RectEntity r)
                {
                    // center view not supported via PdfiumViewer, but we can select it in overlay
                    // Not exposing selection setter now; could add a method to OverlayControl to select by Id.
                    _props.SelectedObject = r;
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

        /*
        private FlowLayoutPanel BuildToolbarOld()
        {
            var top = new FlowLayoutPanel 
            { 
                Dock = DockStyle.Top, 
                Height = 60, 
                Padding = new Padding(6, 4, 6, 2),
                AutoSize = false,
                WrapContents = false,
                AutoScroll = true
            };

            void Tight(Control c)
            {
                c.Margin = new Padding(3, 4, 3, 2);
                if (c is Button b) { b.AutoSize = false; b.Height = 24; b.Width = 100; }
                if (c is ComboBox cb) { cb.Height = 28; }
                if (c is TextBox tb) { tb.Height = 28; }
                if (c is Label l) { l.AutoSize = true; }
            }

            // File buttons
            var openBtn = new Button { Text = "Open PDF" }; openBtn.Click += OpenBtn_Click;
            var loadTpl = new Button { Text = "Load Template" }; loadTpl.Click += LoadTpl_Click;
            var saveTpl = new Button { Text = "Save Template" }; saveTpl.Click += SaveTpl_Click;

            // Modes
            _rbSections = new RadioButton { Text = "Sections", AutoSize = true };
            _rbElements = new RadioButton { Text = "Elements", AutoSize = true, Checked = true };
            var orphanChk = new CheckBox { Text = "Allow orphan elements", Checked = true, AutoSize = true };
            orphanChk.CheckedChanged += (_, __) =>
            {
                _overlay.AllowOrphanElements = orphanChk.Checked;
                // If we’re in Elements mode and disallowing orphans, auto-activate a section if present
                if (!orphanChk.Checked && _overlay.Mode == OverlayControl.EditorMode.Elements)
                    _overlay.SetMode(OverlayControl.EditorMode.Elements);
            };

            _rbSections.CheckedChanged += (_, __) =>
            {
                _overlay.Mode = _rbSections.Checked ? OverlayControl.EditorMode.Sections : OverlayControl.EditorMode.Elements;
                if (_overlay.Mode == OverlayControl.EditorMode.Sections)
                {
                    if (_rbSections.Checked) _overlay.SetMode(OverlayControl.EditorMode.Sections);
                    // Clear active section & selection; elements hidden
                    _overlay.SetActiveSection(null);
                }
                _overlay.Invalidate();
            };
            _rbElements.CheckedChanged += (_, __) =>
            {
                if (_rbElements.Checked) _overlay.SetMode(OverlayControl.EditorMode.Elements);
                _overlay.Mode = _rbElements.Checked ? OverlayControl.EditorMode.Elements : OverlayControl.EditorMode.Sections;
                _overlay.Invalidate();
            };

            // Section picker
            _sectionPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Enabled = true };
            _sectionPicker.SelectedIndexChanged += (_, __) =>
            {
                var item = _sectionPicker.SelectedItem as SectionItem;
                _overlay.SetActiveSection(item?.Id);
            };

            // Nav
            _btnFirst = new Button { Text = "<<" }; _btnFirst.Click += (_, __) => SetPage(0);
            _btnPrev = new Button { Text = "<" }; _btnPrev.Click += (_, __) => SetPage(Math.Max(0, _renderer.Page - 1));
            _tbPage = new TextBox { Width = 40, TextAlign = HorizontalAlignment.Center, Text = "1" };
            _tbPage.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && _doc != null)
                {
                    if (int.TryParse(_tbPage.Text, out var p))
                    {
                        p = Math.Clamp(p, 1, _doc.PageCount);
                        SetPage(p - 1);
                    }
                }
            };
            _lblTotal = new Label { Text = "of 0", AutoSize = true, Padding = new Padding(3, 8, 3, 0) };
            _btnNext = new Button { Text = ">" }; _btnNext.Click += (_, __) => { if (_doc != null) SetPage(Math.Min(_doc.PageCount - 1, _renderer.Page + 1)); };
            _btnLast = new Button { Text = ">>" }; _btnLast.Click += (_, __) => { if (_doc != null) SetPage(_doc.PageCount - 1); };

            // Zoom
            _btnZoomOut = new Button { Text = "-" }; _btnZoomOut.Click += (_, __) => { _renderer.ZoomMode = PdfViewerZoomMode.FitBest; _renderer.Zoom = Math.Max(0.1, _renderer.Zoom - 0.1); UpdateZoomUi(); };
            _tbZoomPct = new TextBox { Width = 50, Text = "100%", TextAlign = HorizontalAlignment.Center };
            _tbZoomPct.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    var t = _tbZoomPct.Text.Trim().TrimEnd('%');
                    if (double.TryParse(t, out var pct))
                    {
                        _renderer.ZoomMode = PdfViewerZoomMode.FitBest;
                        _renderer.Zoom = Math.Clamp(pct / 100.0, 0.1, 8.0);
                        UpdateZoomUi();
                    }
                }
            };
            _btnZoomIn = new Button { Text = "+" }; _btnZoomIn.Click += (_, __) => { _renderer.ZoomMode = PdfViewerZoomMode.FitBest; _renderer.Zoom = Math.Min(8.0, _renderer.Zoom + 0.1); UpdateZoomUi(); };

            _fitCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
            _fitCombo.Items.AddRange(new object[] { "Fit Width", "Fit Height", "Fit Best"});
            _fitCombo.SelectedIndex = 0;
            _fitCombo.SelectedIndexChanged += (_, __) =>
            {
                switch (_fitCombo.SelectedIndex)
                {
                    case 0: _renderer.ZoomMode = PdfViewerZoomMode.FitWidth; break;
                    case 1: _renderer.ZoomMode = PdfViewerZoomMode.FitHeight; break;
                    case 2: _renderer.ZoomMode = PdfViewerZoomMode.FitBest; break;
                   // case 3: _renderer.ZoomMode = PdfViewerZoomMode.FitBest; _renderer.Zoom = 1.0; break;
                }
                UpdateZoomUi();
            };

            // Theme (kept)
            var themeLbl = new Label { Text = "Theme:", AutoSize = true, Padding = new Padding(4, 4, 0, 0) };
            var themeCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
            themeCombo.Items.AddRange(Enum.GetNames(typeof(OverlayControl.Theme)));
            themeCombo.SelectedIndex = 0;
            themeCombo.SelectedIndexChanged += (_, __) =>
            {
                _overlay.CurrentTheme = Enum.Parse<OverlayControl.Theme>((string)themeCombo.SelectedItem!);
                _overlay.Invalidate();
            };

            // Layout toolbar
            top.Controls.Add(openBtn);
            top.Controls.Add(loadTpl);
            top.Controls.Add(saveTpl);
            top.Controls.Add(orphanChk);

            top.Controls.Add(new Label { Text = "  Mode:", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
            top.Controls.Add(_rbSections);
            top.Controls.Add(_rbElements);

            top.Controls.Add(new Label { Text = "  Section:", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
            top.Controls.Add(_sectionPicker);

            top.Controls.Add(new Label { Text = "  Page:", AutoSize = true, Padding = new Padding(12, 8, 0, 0) });
            top.Controls.Add(_btnFirst);
            top.Controls.Add(_btnPrev);
            top.Controls.Add(_tbPage);
            top.Controls.Add(_lblTotal);
            top.Controls.Add(_btnNext);
            top.Controls.Add(_btnLast);

            top.Controls.Add(new Label { Text = "  Zoom:", AutoSize = true, Padding = new Padding(12, 8, 0, 0) });
            top.Controls.Add(_btnZoomOut);
            top.Controls.Add(_tbZoomPct);
            top.Controls.Add(_btnZoomIn);
            top.Controls.Add(_fitCombo);

            top.Controls.Add(themeLbl);
            top.Controls.Add(themeCombo);

            Tight(openBtn); Tight(loadTpl); Tight(saveTpl);
            Tight(_rbSections); Tight(_rbElements);
            Tight(_sectionPicker);
            Tight(_btnFirst); Tight(_btnPrev); Tight(_btnNext); Tight(_btnLast);
            _btnFirst.Width = _btnPrev.Width = _btnNext.Width = _btnLast.Width = _btnZoomOut.Width = _btnZoomIn.Width = 35;
            Tight(_tbPage); Tight(_lblTotal);
            Tight(_fitCombo);
            // (If you kept the zoom %-box/buttons, call Tight on them too)
            Tight(themeLbl); Tight(themeCombo);

            return top;
        }
        */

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
            _rbSections = new RadioButton { Text = "Sections", AutoSize = true };
            _rbElements = new RadioButton { Text = "Elements", AutoSize = true, Checked = true };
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

        private void OpenBtn_ClickOld(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog { Filter = "PDF files|*.pdf" };
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                _doc?.Dispose();
                _doc = PdfDocument.Load(ofd.FileName);
                _renderer.Load(_doc);
                _renderer.Page = 0;
                _overlay.SetDocument(_doc);
                RefreshPageUi();
                RefreshSectionPicker();
                RebuildOutlineTree();
                RebuildChildrenList();

                _overlay.Focus();
            }
        }

        private void LoadTpl_ClickOld(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog { Filter = "Template JSON|*.json" };
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                var json = File.ReadAllText(ofd.FileName);
                _template = JsonSerializer.Deserialize<TemplateModel>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                }) ?? new TemplateModel();

                _overlay.SetTemplate(_template);
                RefreshSectionPicker();
                RebuildOutlineTree();
                RebuildChildrenList();

                _overlay.Focus();
            }
        }

        private void SaveTpl_ClickOld(object? sender, EventArgs e)
        {
            using var sfd = new SaveFileDialog { Filter = "Template JSON|*.json", FileName = "template.json" };
            if (sfd.ShowDialog() == DialogResult.OK)
            {
                var json = JsonSerializer.Serialize(_template, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(sfd.FileName, json);
            }
            RefreshSectionPicker();
            RebuildOutlineTree();
            RebuildChildrenList();

        }

        private void OpenPdfMenu_Click()
        {
            using var ofd = new OpenFileDialog { Filter = "PDF files|*.pdf" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            _doc?.Dispose();
            _doc = PdfDocument.Load(ofd.FileName);
            _renderer.Load(_doc);
            _renderer.Page = 0;
            _overlay.SetDocument(_doc);

            RefreshPageUi();
            RefreshSectionPicker();
            RebuildOutlineTree();
            RebuildChildrenList();
            UpdateUiEnabled(true);     // enable toolbar now that a PDF is loaded
            _overlay.Focus();
        }

        private void LoadTplMenu_Click()
        {
            using var ofd = new OpenFileDialog { Filter = "Template JSON|*.json" };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            var json = File.ReadAllText(ofd.FileName);
            _template = JsonSerializer.Deserialize<TemplateModel>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            }) ?? new TemplateModel();

            _overlay.SetTemplate(_template);
            RefreshSectionPicker();
            RebuildOutlineTree();
            RebuildChildrenList();
            _overlay.Focus();
        }

        private void SaveTplMenu_Click()
        {
            using var sfd = new SaveFileDialog { Filter = "Template JSON|*.json", FileName = "template.json" };
            if (sfd.ShowDialog() != DialogResult.OK) return;
            var json = JsonSerializer.Serialize(_template, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(sfd.FileName, json);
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
            RebuildOutlineTree();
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
            if (_renderer.ZoomMode == PdfViewerZoomMode.FitBest)
                _tbZoomPct.Text = $"{Math.Round(_renderer.Zoom * 100)}%";
            else
            {
                // Show an approximate effective zoom for Fit modes
                _tbZoomPct.Text = "Fit";
            }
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

        private void RebuildOutlineTree()
        {
            if (_outlineTree == null) return;
            _outlineTree.BeginUpdate();
            _outlineTree.Nodes.Clear();

            var all = _overlay.GetAllOnCurrentPage();

            // Sections first
            var sections = all.Where(x => x.Type == RectType.Section).OrderBy(x => x.Name).ToList();
            foreach (var s in sections)
            {
                var node = new TreeNode($"Section: {s.Name}") { Tag = s };
                var kids = all.Where(x => x.ParentId == s.Id)
                              .OrderBy(x => x.Type).ThenBy(x => x.Name);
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

    }
}
