using iText.Layout.Renderer;
using PdfiumViewer;

namespace PdfInspector.WinForms
{
    partial class MainForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            Menu = new MenuStrip();
            fileToolStripMenuItem = new ToolStripMenuItem();
            miOpenPdf = new ToolStripMenuItem();
            toolStripSeparator1 = new ToolStripSeparator();
            miLoadTpl = new ToolStripMenuItem();
            miSaveTpl = new ToolStripMenuItem();
            toolStripSeparator2 = new ToolStripSeparator();
            miExit = new ToolStripMenuItem();
            toolsToolStripMenuItem = new ToolStripMenuItem();
            miPreloadTextsFromPdf = new ToolStripMenuItem();
            miPreloadShapesFromPdf = new ToolStripMenuItem();
            toolStripSeparator3 = new ToolStripSeparator();
            miMergeCollinearLines = new ToolStripMenuItem();
            miCloseAreaDetector = new ToolStripMenuItem();
            toolStripSeparator4 = new ToolStripSeparator();
            miPreloadAll = new ToolStripMenuItem();
            toolStripSeparator5 = new ToolStripSeparator();
            miDecodeQRFromFile = new ToolStripMenuItem();
            Toolbar = new FlowLayoutPanel();
            lblMode = new Label();
            rbSections = new RadioButton();
            rbElements = new RadioButton();
            orphanChk = new CheckBox();
            lblPage = new Label();
            btnFirst = new Button();
            btnPrev = new Button();
            tbPage = new TextBox();
            lblTotal = new Label();
            btnNext = new Button();
            btnLast = new Button();
            lblZoom = new Label();
            fitCombo = new ComboBox();
            numericZoomPct = new NumericUpDown();
            lblTheme = new Label();
            themeCombo = new ComboBox();
            deltaScrY = new NumericUpDown();
            pdfDeltaY = new NumericUpDown();
            split = new SplitContainer();
            rightSplit = new SplitContainer();
            props = new PropertyGrid();
            tabs = new TabControl();
            tabStructure = new TabPage();
            treeOutline = new TreeView();
            tabLayers = new TabPage();
            treeLayers = new TreeView();
            tabChildren = new TabPage();
            lstChildren = new ListBox();
            Menu.SuspendLayout();
            Toolbar.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericZoomPct).BeginInit();
            ((System.ComponentModel.ISupportInitialize)deltaScrY).BeginInit();
            ((System.ComponentModel.ISupportInitialize)pdfDeltaY).BeginInit();
            ((System.ComponentModel.ISupportInitialize)split).BeginInit();
            split.Panel2.SuspendLayout();
            split.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)rightSplit).BeginInit();
            rightSplit.Panel1.SuspendLayout();
            rightSplit.Panel2.SuspendLayout();
            rightSplit.SuspendLayout();
            tabs.SuspendLayout();
            tabStructure.SuspendLayout();
            tabLayers.SuspendLayout();
            tabChildren.SuspendLayout();
            SuspendLayout();
            // 
            // Menu
            // 
            Menu.Items.AddRange(new ToolStripItem[] { fileToolStripMenuItem, toolsToolStripMenuItem });
            Menu.Location = new Point(0, 0);
            Menu.Name = "Menu";
            Menu.Size = new Size(1543, 24);
            Menu.TabIndex = 0;
            Menu.Text = "menuStrip1";
            // 
            // fileToolStripMenuItem
            // 
            fileToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { miOpenPdf, toolStripSeparator1, miLoadTpl, miSaveTpl, toolStripSeparator2, miExit });
            fileToolStripMenuItem.Name = "fileToolStripMenuItem";
            fileToolStripMenuItem.Size = new Size(37, 20);
            fileToolStripMenuItem.Text = "File";
            // 
            // miOpenPdf
            // 
            miOpenPdf.Name = "miOpenPdf";
            miOpenPdf.Size = new Size(160, 22);
            miOpenPdf.Text = "Open PDF...";
            miOpenPdf.Click += OpenPdfMenu_Click;
            // 
            // toolStripSeparator1
            // 
            toolStripSeparator1.Name = "toolStripSeparator1";
            toolStripSeparator1.Size = new Size(157, 6);
            // 
            // miLoadTpl
            // 
            miLoadTpl.Enabled = false;
            miLoadTpl.Name = "miLoadTpl";
            miLoadTpl.Size = new Size(160, 22);
            miLoadTpl.Text = "Load Template...";
            miLoadTpl.Click += LoadTplMenu_Click;
            // 
            // miSaveTpl
            // 
            miSaveTpl.Enabled = false;
            miSaveTpl.Name = "miSaveTpl";
            miSaveTpl.Size = new Size(160, 22);
            miSaveTpl.Text = "Save Template...";
            miSaveTpl.Click += SaveTplMenu_Click;
            // 
            // toolStripSeparator2
            // 
            toolStripSeparator2.Name = "toolStripSeparator2";
            toolStripSeparator2.Size = new Size(157, 6);
            // 
            // miExit
            // 
            miExit.Name = "miExit";
            miExit.Size = new Size(160, 22);
            miExit.Text = "Exit";
            miExit.Click += CloseApp;
            // 
            // toolsToolStripMenuItem
            // 
            toolsToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { miPreloadTextsFromPdf, miPreloadShapesFromPdf, toolStripSeparator3, miMergeCollinearLines, miCloseAreaDetector, toolStripSeparator4, miPreloadAll, toolStripSeparator5, miDecodeQRFromFile });
            toolsToolStripMenuItem.Name = "toolsToolStripMenuItem";
            toolsToolStripMenuItem.Size = new Size(46, 20);
            toolsToolStripMenuItem.Text = "Tools";
            // 
            // miPreloadTextsFromPdf
            // 
            miPreloadTextsFromPdf.Name = "miPreloadTextsFromPdf";
            miPreloadTextsFromPdf.Size = new Size(215, 22);
            miPreloadTextsFromPdf.Text = "Preload texts from PDF...";
            miPreloadTextsFromPdf.Click += ToolsMenu_Click;
            // 
            // miPreloadShapesFromPdf
            // 
            miPreloadShapesFromPdf.Name = "miPreloadShapesFromPdf";
            miPreloadShapesFromPdf.Size = new Size(215, 22);
            miPreloadShapesFromPdf.Text = "Preload shapes from PDF...";
            miPreloadShapesFromPdf.Click += ToolsMenu_Click;
            // 
            // toolStripSeparator3
            // 
            toolStripSeparator3.Name = "toolStripSeparator3";
            toolStripSeparator3.Size = new Size(212, 6);
            // 
            // miMergeCollinearLines
            // 
            miMergeCollinearLines.Name = "miMergeCollinearLines";
            miMergeCollinearLines.Size = new Size(215, 22);
            miMergeCollinearLines.Text = "Merge collinear lines";
            miMergeCollinearLines.Click += ToolsMenu_Click;
            // 
            // miCloseAreaDetector
            // 
            miCloseAreaDetector.Name = "miCloseAreaDetector";
            miCloseAreaDetector.Size = new Size(215, 22);
            miCloseAreaDetector.Text = "Close area detector";
            miCloseAreaDetector.Click += ToolsMenu_Click;
            // 
            // toolStripSeparator4
            // 
            toolStripSeparator4.Name = "toolStripSeparator4";
            toolStripSeparator4.Size = new Size(212, 6);
            // 
            // miPreloadAll
            // 
            miPreloadAll.Name = "miPreloadAll";
            miPreloadAll.Size = new Size(215, 22);
            miPreloadAll.Text = "Preload all";
            miPreloadAll.Click += ToolsMenu_Click;
            // 
            // toolStripSeparator5
            // 
            toolStripSeparator5.Name = "toolStripSeparator5";
            toolStripSeparator5.Size = new Size(212, 6);
            // 
            // miDecodeQRFromFile
            // 
            miDecodeQRFromFile.Name = "miDecodeQRFromFile";
            miDecodeQRFromFile.Size = new Size(215, 22);
            // 
            // Toolbar
            // 
            Toolbar.AutoSize = true;
            Toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Toolbar.Controls.Add(lblMode);
            Toolbar.Controls.Add(rbSections);
            Toolbar.Controls.Add(rbElements);
            Toolbar.Controls.Add(orphanChk);
            Toolbar.Controls.Add(lblPage);
            Toolbar.Controls.Add(btnFirst);
            Toolbar.Controls.Add(btnPrev);
            Toolbar.Controls.Add(tbPage);
            Toolbar.Controls.Add(lblTotal);
            Toolbar.Controls.Add(btnNext);
            Toolbar.Controls.Add(btnLast);
            Toolbar.Controls.Add(lblZoom);
            Toolbar.Controls.Add(fitCombo);
            Toolbar.Controls.Add(numericZoomPct);
            Toolbar.Controls.Add(lblTheme);
            Toolbar.Controls.Add(themeCombo);
            Toolbar.Controls.Add(deltaScrY);
            Toolbar.Controls.Add(pdfDeltaY);
            Toolbar.Dock = DockStyle.Top;
            Toolbar.Location = new Point(0, 24);
            Toolbar.Margin = new Padding(0);
            Toolbar.Name = "Toolbar";
            Toolbar.Padding = new Padding(6, 4, 6, 2);
            Toolbar.Size = new Size(1543, 37);
            Toolbar.TabIndex = 1;
            // 
            // lblMode
            // 
            lblMode.AutoSize = true;
            lblMode.Location = new Point(9, 6);
            lblMode.Margin = new Padding(3, 2, 3, 0);
            lblMode.Name = "lblMode";
            lblMode.Padding = new Padding(4, 6, 4, 0);
            lblMode.Size = new Size(49, 21);
            lblMode.TabIndex = 3;
            lblMode.Text = "Mode:";
            // 
            // rbSections
            // 
            rbSections.AutoSize = true;
            rbSections.Checked = true;
            rbSections.Location = new Point(64, 9);
            rbSections.Margin = new Padding(3, 5, 3, 3);
            rbSections.Name = "rbSections";
            rbSections.Size = new Size(69, 19);
            rbSections.TabIndex = 0;
            rbSections.TabStop = true;
            rbSections.Text = "Sections";
            rbSections.UseVisualStyleBackColor = true;
            // 
            // rbElements
            // 
            rbElements.AutoSize = true;
            rbElements.Location = new Point(139, 9);
            rbElements.Margin = new Padding(3, 5, 3, 3);
            rbElements.Name = "rbElements";
            rbElements.Size = new Size(73, 19);
            rbElements.TabIndex = 1;
            rbElements.TabStop = true;
            rbElements.Text = "Elements";
            rbElements.UseVisualStyleBackColor = true;
            // 
            // orphanChk
            // 
            orphanChk.AutoSize = true;
            orphanChk.Checked = true;
            orphanChk.CheckState = CheckState.Checked;
            orphanChk.Location = new Point(218, 9);
            orphanChk.Margin = new Padding(3, 5, 3, 3);
            orphanChk.Name = "orphanChk";
            orphanChk.Padding = new Padding(0, 2, 0, 0);
            orphanChk.Size = new Size(102, 21);
            orphanChk.TabIndex = 2;
            orphanChk.Text = "Allow orphans";
            orphanChk.UseVisualStyleBackColor = true;
            orphanChk.CheckedChanged += OnOrphanChk_Changed;
            // 
            // lblPage
            // 
            lblPage.AutoSize = true;
            lblPage.Location = new Point(326, 6);
            lblPage.Margin = new Padding(3, 2, 3, 0);
            lblPage.Name = "lblPage";
            lblPage.Padding = new Padding(4, 6, 4, 0);
            lblPage.Size = new Size(44, 21);
            lblPage.TabIndex = 4;
            lblPage.Text = "Page:";
            // 
            // btnFirst
            // 
            btnFirst.AutoSize = true;
            btnFirst.Location = new Point(376, 7);
            btnFirst.Name = "btnFirst";
            btnFirst.Size = new Size(33, 25);
            btnFirst.TabIndex = 5;
            btnFirst.Text = "<<";
            btnFirst.UseVisualStyleBackColor = true;
            // 
            // btnPrev
            // 
            btnPrev.AutoSize = true;
            btnPrev.Location = new Point(415, 7);
            btnPrev.Name = "btnPrev";
            btnPrev.Size = new Size(33, 25);
            btnPrev.TabIndex = 6;
            btnPrev.Text = "<";
            btnPrev.UseVisualStyleBackColor = true;
            // 
            // tbPage
            // 
            tbPage.Location = new Point(457, 8);
            tbPage.Margin = new Padding(6, 4, 6, 0);
            tbPage.Name = "tbPage";
            tbPage.Size = new Size(25, 23);
            tbPage.TabIndex = 7;
            tbPage.Text = "1";
            tbPage.TextAlign = HorizontalAlignment.Center;
            // 
            // lblTotal
            // 
            lblTotal.AutoSize = true;
            lblTotal.Location = new Point(491, 6);
            lblTotal.Margin = new Padding(3, 2, 3, 0);
            lblTotal.Name = "lblTotal";
            lblTotal.Padding = new Padding(4, 6, 4, 0);
            lblTotal.Size = new Size(35, 21);
            lblTotal.TabIndex = 15;
            lblTotal.Text = "of 0";
            // 
            // btnNext
            // 
            btnNext.AutoSize = true;
            btnNext.Location = new Point(532, 7);
            btnNext.Name = "btnNext";
            btnNext.Size = new Size(33, 25);
            btnNext.TabIndex = 8;
            btnNext.Text = ">";
            btnNext.UseVisualStyleBackColor = true;
            // 
            // btnLast
            // 
            btnLast.AutoSize = true;
            btnLast.Location = new Point(571, 7);
            btnLast.Name = "btnLast";
            btnLast.Size = new Size(33, 25);
            btnLast.TabIndex = 9;
            btnLast.Text = ">>";
            btnLast.UseVisualStyleBackColor = true;
            // 
            // lblZoom
            // 
            lblZoom.AutoSize = true;
            lblZoom.Location = new Point(610, 6);
            lblZoom.Margin = new Padding(3, 2, 3, 0);
            lblZoom.Name = "lblZoom";
            lblZoom.Padding = new Padding(4, 6, 4, 0);
            lblZoom.Size = new Size(31, 21);
            lblZoom.TabIndex = 11;
            lblZoom.Text = "Fit:";
            // 
            // fitCombo
            // 
            fitCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            fitCombo.FormattingEnabled = true;
            fitCombo.Items.AddRange(new object[] { "Fit Height", "Fit Width" });
            fitCombo.Location = new Point(647, 8);
            fitCombo.Margin = new Padding(3, 4, 3, 3);
            fitCombo.Name = "fitCombo";
            fitCombo.Size = new Size(100, 23);
            fitCombo.TabIndex = 12;
            fitCombo.SelectedIndexChanged += OnFitCombo_SelectedIndexChanged;
            // 
            // numericZoomPct
            // 
            numericZoomPct.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            numericZoomPct.Location = new Point(753, 7);
            numericZoomPct.Maximum = new decimal(new int[] { 200, 0, 0, 0 });
            numericZoomPct.Minimum = new decimal(new int[] { 20, 0, 0, 0 });
            numericZoomPct.Name = "numericZoomPct";
            numericZoomPct.Size = new Size(52, 23);
            numericZoomPct.TabIndex = 16;
            numericZoomPct.Value = new decimal(new int[] { 100, 0, 0, 0 });
            numericZoomPct.ValueChanged += OnNumericZoomPct_ValueChanged;
            // 
            // lblTheme
            // 
            lblTheme.AutoSize = true;
            lblTheme.Location = new Point(811, 6);
            lblTheme.Margin = new Padding(3, 2, 3, 0);
            lblTheme.Name = "lblTheme";
            lblTheme.Padding = new Padding(4, 6, 4, 0);
            lblTheme.Size = new Size(54, 21);
            lblTheme.TabIndex = 13;
            lblTheme.Text = "Theme:";
            // 
            // themeCombo
            // 
            themeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            themeCombo.FormattingEnabled = true;
            themeCombo.Location = new Point(871, 8);
            themeCombo.Margin = new Padding(3, 4, 3, 3);
            themeCombo.Name = "themeCombo";
            themeCombo.Size = new Size(100, 23);
            themeCombo.TabIndex = 14;
            themeCombo.SelectedIndexChanged += OnThemeCombo_Changed;
            // 
            // deltaScrY
            // 
            deltaScrY.Location = new Point(977, 7);
            deltaScrY.Maximum = new decimal(new int[] { 50, 0, 0, 0 });
            deltaScrY.Minimum = new decimal(new int[] { 50, 0, 0, int.MinValue });
            deltaScrY.Name = "deltaScrY";
            deltaScrY.Size = new Size(65, 23);
            deltaScrY.TabIndex = 17;
            deltaScrY.Value = new decimal(new int[] { 15, 0, 0, 0 });
            deltaScrY.ValueChanged += DeltaScrY_ValueChanged;
            // 
            // pdfDeltaY
            // 
            pdfDeltaY.Location = new Point(1048, 7);
            pdfDeltaY.Maximum = new decimal(new int[] { 50, 0, 0, 0 });
            pdfDeltaY.Minimum = new decimal(new int[] { 50, 0, 0, int.MinValue });
            pdfDeltaY.Name = "pdfDeltaY";
            pdfDeltaY.Size = new Size(65, 23);
            pdfDeltaY.TabIndex = 18;
            pdfDeltaY.ValueChanged += PdfDeltaY_ValueChanged;
            // 
            // split
            // 
            split.Dock = DockStyle.Fill;
            split.Location = new Point(0, 61);
            split.Name = "split";
            // 
            // split.Panel2
            // 
            split.Panel2.Controls.Add(rightSplit);
            split.Size = new Size(1543, 562);
            split.SplitterDistance = 1081;
            split.SplitterWidth = 5;
            split.TabIndex = 2;
            // 
            // rightSplit
            // 
            rightSplit.Dock = DockStyle.Fill;
            rightSplit.Location = new Point(0, 0);
            rightSplit.Name = "rightSplit";
            rightSplit.Orientation = Orientation.Horizontal;
            // 
            // rightSplit.Panel1
            // 
            rightSplit.Panel1.Controls.Add(props);
            // 
            // rightSplit.Panel2
            // 
            rightSplit.Panel2.Controls.Add(tabs);
            rightSplit.Size = new Size(457, 562);
            rightSplit.SplitterDistance = 350;
            rightSplit.TabIndex = 0;
            // 
            // props
            // 
            props.Dock = DockStyle.Fill;
            props.HelpVisible = false;
            props.Location = new Point(0, 0);
            props.Name = "props";
            props.Size = new Size(457, 350);
            props.TabIndex = 0;
            props.PropertyValueChanged += OnProperty_ValueChanged;
            // 
            // tabs
            // 
            tabs.Controls.Add(tabStructure);
            tabs.Controls.Add(tabLayers);
            tabs.Controls.Add(tabChildren);
            tabs.Dock = DockStyle.Fill;
            tabs.Location = new Point(0, 0);
            tabs.Name = "tabs";
            tabs.SelectedIndex = 0;
            tabs.Size = new Size(457, 208);
            tabs.TabIndex = 0;
            // 
            // tabStructure
            // 
            tabStructure.Controls.Add(treeOutline);
            tabStructure.Location = new Point(4, 24);
            tabStructure.Name = "tabStructure";
            tabStructure.Padding = new Padding(4);
            tabStructure.Size = new Size(449, 180);
            tabStructure.TabIndex = 1;
            tabStructure.Text = "Structure";
            tabStructure.UseVisualStyleBackColor = true;
            // 
            // treeOutline
            // 
            treeOutline.CheckBoxes = true;
            treeOutline.Dock = DockStyle.Fill;
            treeOutline.FullRowSelect = true;
            treeOutline.HideSelection = false;
            treeOutline.Location = new Point(4, 4);
            treeOutline.Name = "treeOutline";
            treeOutline.ShowNodeToolTips = true;
            treeOutline.Size = new Size(441, 172);
            treeOutline.TabIndex = 0;
            treeOutline.AfterCheck += TreeOutline_AfterCheck;
            treeOutline.AfterSelect += AtAfterSelect;
            treeOutline.NodeMouseClick += OnNode_MouseClick;
            treeOutline.KeyDown += TreeOutline_KeyDown;
            // 
            // tabLayers
            // 
            tabLayers.Controls.Add(treeLayers);
            tabLayers.Location = new Point(4, 24);
            tabLayers.Name = "tabLayers";
            tabLayers.Padding = new Padding(3);
            tabLayers.Size = new Size(449, 180);
            tabLayers.TabIndex = 2;
            tabLayers.Text = "Layers";
            tabLayers.UseVisualStyleBackColor = true;
            // 
            // treeLayers
            // 
            treeLayers.CheckBoxes = true;
            treeLayers.Dock = DockStyle.Fill;
            treeLayers.FullRowSelect = true;
            treeLayers.HideSelection = false;
            treeLayers.Location = new Point(3, 3);
            treeLayers.Name = "treeLayers";
            treeLayers.Size = new Size(443, 174);
            treeLayers.TabIndex = 0;
            treeLayers.AfterCheck += TreeLayers_AfterCheck;
            treeLayers.AfterSelect += TreeLayers_AfterSelect;
            // 
            // tabChildren
            // 
            tabChildren.Controls.Add(lstChildren);
            tabChildren.Location = new Point(4, 24);
            tabChildren.Name = "tabChildren";
            tabChildren.Padding = new Padding(4);
            tabChildren.Size = new Size(449, 180);
            tabChildren.TabIndex = 0;
            tabChildren.Text = "Children";
            tabChildren.UseVisualStyleBackColor = true;
            // 
            // lstChildren
            // 
            lstChildren.Dock = DockStyle.Fill;
            lstChildren.FormattingEnabled = true;
            lstChildren.IntegralHeight = false;
            lstChildren.ItemHeight = 15;
            lstChildren.Location = new Point(4, 4);
            lstChildren.Name = "lstChildren";
            lstChildren.SelectionMode = SelectionMode.MultiExtended;
            lstChildren.Size = new Size(441, 172);
            lstChildren.TabIndex = 0;
            lstChildren.SelectedIndexChanged += OnChildren_SelectedIndexChanged;
            // 
            // MainForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1543, 623);
            Controls.Add(split);
            Controls.Add(Toolbar);
            Controls.Add(Menu);
            MainMenuStrip = Menu;
            Name = "MainForm";
            Text = "PdfInspector - Editor";
            Menu.ResumeLayout(false);
            Menu.PerformLayout();
            Toolbar.ResumeLayout(false);
            Toolbar.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericZoomPct).EndInit();
            ((System.ComponentModel.ISupportInitialize)deltaScrY).EndInit();
            ((System.ComponentModel.ISupportInitialize)pdfDeltaY).EndInit();
            split.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)split).EndInit();
            split.ResumeLayout(false);
            rightSplit.Panel1.ResumeLayout(false);
            rightSplit.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)rightSplit).EndInit();
            rightSplit.ResumeLayout(false);
            tabs.ResumeLayout(false);
            tabStructure.ResumeLayout(false);
            tabLayers.ResumeLayout(false);
            tabChildren.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();


        }

        #endregion

        private MenuStrip Menu;
        private ToolStripMenuItem fileToolStripMenuItem;
        private ToolStripMenuItem miOpenPdf;
        private ToolStripSeparator toolStripSeparator1;
        private ToolStripMenuItem miLoadTpl;
        private ToolStripMenuItem miSaveTpl;
        private ToolStripSeparator toolStripSeparator2;
        private ToolStripMenuItem miExit;
        private FlowLayoutPanel Toolbar;
        private RadioButton rbSections;
        private RadioButton rbElements;
        private CheckBox orphanChk;
        private Label lblMode;
        private Label lblPage;
        private Button btnFirst;
        private Button btnPrev;
        private Label lblTotal;
        private Button btnNext;
        private Button btnLast;
        private Label lblZoom;
        private ComboBox fitCombo;
        private Label lblTheme;
        private ComboBox themeCombo;
        private SplitContainer split;
        private SplitContainer rightSplit;
        private PropertyGrid props;
        private TabControl tabs;
        private TabPage tabChildren;
        private TabPage tabStructure;
        private ListBox lstChildren;
        private TreeView treeOutline;
        private TextBox tbPage;
        private NumericUpDown numericZoomPct;
        private ToolStripMenuItem toolsToolStripMenuItem;
        private ToolStripMenuItem miPreloadTextsFromPdf;
        private ToolStripMenuItem miPreloadShapesFromPdf;
        private ToolStripSeparator toolStripSeparator3;
        private ToolStripMenuItem miMergeCollinearLines;
        private ToolStripMenuItem miCloseAreaDetector;
        private ToolStripSeparator toolStripSeparator4;
        private ToolStripMenuItem miPreloadAll;
        private ToolStripSeparator toolStripSeparator5;
        private ToolStripMenuItem miDecodeQRFromFile;
        private TabPage tabLayers;
        private TreeView treeLayers;
        private NumericUpDown deltaScrY;
        private NumericUpDown pdfDeltaY;
    }
}