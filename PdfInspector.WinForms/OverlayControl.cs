using PdfInspector.Domain.Model;
using PdfiumViewer;
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PdfInspector.WinForms
{
    public class OverlayControl : Control
    {
        // --- Dependencies ---
        private readonly PdfRenderer _renderer;
        private PdfTemplate _template = new();

        // --- State ---
        public enum EditorMode { Sections, Elements }
        public EditorMode Mode { get; set; } = EditorMode.Elements;

        public string? ActiveSectionId { get; set; }

        // Selection
        private readonly HashSet<string> _selectionIds = [];

        // Interaction State
        private enum MouseState { Idle, Dragging, Resizing, Creating }
        private MouseState _mouseState = MouseState.Idle;
        private Point _dragStartScreen;
        private HandleHit _activeHandle = HandleHit.None;

        // Snapshot for Drag/Undo
        private Dictionary<string, Element>? _geometrySnapshot;
        private Element? _newlyCreatedElement;

        // Visual Constants
        private const int HandleSize = 8;
        private readonly Color _colSection = Color.RoyalBlue;
        private readonly Color _colElement = Color.ForestGreen;
        private readonly Color _colSystem = Color.Gray;
        private readonly Color _colSelection = Color.DeepSkyBlue;

        // Events
        public event Action<Element?>? SelectionChanged;
        public event Action? TemplateChanged;

        private HashSet<string> _hiddenIds = new();

        // Debug helper

        double lastZoom = -1;
        public int displX = 0;
        public int displY = 0;
        public int deltaY = 16;

        public OverlayControl(PdfRenderer renderer)
        {
            _renderer = renderer;

            // Standard double-buffering for flicker-free drawing
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;

            // Bind to Renderer events to stay in sync
            _renderer.Resize += (_, __) => Invalidate();
            _renderer.Scroll += (_, __) => Invalidate();
            _renderer.SizeChanged += (_, __) => Invalidate();
        }

        public void SetTemplate(PdfTemplate template)
        {
            _template = template ?? new PdfTemplate();
            _selectionIds.Clear();
            Invalidate();
        }

        public void SetMode(EditorMode mode)
        {
            Mode = mode;
            _selectionIds.Clear();
            SelectionChanged?.Invoke(null);
            Invalidate();
        }

        // --- CORE LOGIC: What are we looking at? ---

        private IEnumerable<Element> GetEntitiesForProcessingOld2()
        {
            if (_renderer.Document == null) return Enumerable.Empty<Element>();

            int currentPage = _renderer.Page + 1;

            // 1. User Defined Elements (Specific to this page)
            // These are your manual "Invoice Header", "Footer" sections
            TemplatePage pageData = _template.GetPage(currentPage);
            var userDefined = pageData.Elements;

            // 2. System Elements (Global Layers)
            // We look into the global containers, and pick only the children 
            // that belong to the current page.
            var systemItems = _template.SystemElements
                .SelectMany(container => container.Children)
                .Where(child => child.PageNumber == currentPage);

            // 3. Combine them
            var allItems = userDefined.Concat(systemItems);

            if (Mode == EditorMode.Sections)
            {
                // Show Containers (User Sections) AND the Raw System Items? 
                // Or maybe just User Sections?
                // Usually, when defining sections, you want to see the raw text to draw boxes around it.
                return allItems;
            }
            else // Elements Mode
            {
                // If strict hierarchy is enabled:
                if (string.IsNullOrEmpty(ActiveSectionId)) return Enumerable.Empty<Element>();

                // Find the active section (could be user-defined OR a global system container)
                Element? section = _template.FindById(ActiveSectionId);

                // If it's a global system section, we only want children on THIS page
                if (section != null && section.IsSystemContainer)
                {
                    return section.Children.Where(c => c.PageNumber == currentPage);
                }

                return section?.Children ?? Enumerable.Empty<Element>();
            }
        }

        private IEnumerable<Element> GetEntitiesForProcessingOld3()
        {
            if (_renderer.Document == null) return Enumerable.Empty<Element>();
            int currentPage = _renderer.Page + 1;

            // 1. Collect User Sections (Page Level)
            TemplatePage pageData = _template.GetPage(currentPage);
            var userSections = pageData.Elements;

            // 2. Collect System Items (Global Level, filtered by page)
            var systemItems = _template.SystemElements
                .SelectMany(c => c.Children)
                .Where(c => c.PageNumber == currentPage);

            // MODE: SECTIONS
            if (Mode == EditorMode.Sections)
            {
                // Show everything: User Containers + Raw System Items
                return userSections.Concat(systemItems);
            }

            // MODE: ELEMENTS (Drilling down)
            else
            {
                // Case A: A specific section is Active (Drill-down)
                if (!string.IsNullOrEmpty(ActiveSectionId))
                {
                    // Try finding in System (Global)
                    var sysContainer = _template.SystemElements.FirstOrDefault(x => x.Id == ActiveSectionId);
                    if (sysContainer != null)
                    {
                        // Return only children of this system layer on this page
                        return sysContainer.Children.Where(c => c.PageNumber == currentPage);
                    }

                    // Try finding in User (Page)
                    var userContainer = userSections.FirstOrDefault(x => x.Id == ActiveSectionId);
                    if (userContainer != null)
                    {
                        return userContainer.Children;
                    }
                }

                // Case B: No Active Section -> Show "Orphans" or Top-Level items so user can pick one.
                // This prevents the "Blank Screen" issue. 
                // We show the User Sections (so you can click them) + System Items (so you can group them).
                return userSections.Concat(systemItems);
            }
        }

        private IEnumerable<Element> GetEntitiesForProcessingOld4()
        {
            if (_renderer.Document == null) return Enumerable.Empty<Element>();
            int currentPage = _renderer.Page + 1;

            // 1. Collect User Sections (Page Level)
            TemplatePage pageData = _template.GetPage(currentPage);
            var userSections = pageData.Elements;

            // 2. Collect System Items (Global Level, filtered by page)
            var systemItems = _template.SystemElements
                .SelectMany(c => c.Children)
                .Where(c => c.PageNumber == currentPage);

            // 3. Combine
            var allItems = userSections.Concat(systemItems);

            // 4. FILTER BY VISIBILITY
            // This is the new, cleaner logic
            var visibleItems = allItems.Where(e => e.Visible);

            // 5. Apply Mode Filters
            if (Mode == EditorMode.Elements)
            {
                // In Elements mode, we usually focus on the Active Section.
                if (!string.IsNullOrEmpty(ActiveSectionId))
                {
                    // Only show items that are children of the active section (AND are visible)
                    // Note: We need to look up the parent in both User and System lists
                    var parent = _template.FindById(ActiveSectionId);

                    if (parent != null)
                    {
                        // Return children on this page that are visible
                        return parent.Children
                            .Where(c => c.PageNumber == currentPage && c.Visible);
                    }
                }

                // If no active section, fall back to showing all visible items (Orphans + System)
                // so the user isn't staring at a blank screen.
                return visibleItems;
            }

            // In Sections mode, we show everything that is visible
            return visibleItems;
        }

        private IEnumerable<Element> GetEntitiesForProcessing()
        {
            if (_renderer.Document == null) return Enumerable.Empty<Element>();
            int currentPage = _renderer.Page + 1;

            List<Element> result = new();

            // --- QUERY 1: System Layers (Global) ---
            // "SELECT * FROM SystemElements WHERE Visible = TRUE"
            var visibleLayers = _template.SystemElements.Where(layer => layer.Visible);

            foreach (var layer in visibleLayers)
            {
                // "SELECT * FROM Children WHERE Page = Current AND Visible = TRUE"
                // We know the parent is visible, so we just check the child's own flag.
                result.AddRange(layer.Children
                    .Where(c => c.PageNumber == currentPage && c.Visible));
            }

            // --- QUERY 2: User Structure (Page Level) ---
            // "SELECT * FROM PageElements WHERE Page = Current"
            // Note: TemplatePage doesn't have a Visible flag yet, but we assume the page itself is "active".
            var pageData = _template.GetPage(currentPage);

            // We need to act recursively here because User Sections can nest (Section -> Table -> Row).
            // But since you mentioned User Sections might span pages (conceptually), 
            // strictly speaking, the Element model puts them on a specific page.

            void CollectVisibleUserNodes(IEnumerable<Element> nodes)
            {
                foreach (var node in nodes)
                {
                    if (!node.Visible) continue; // Stop if this branch is hidden

                    // Add the container itself (so we can see the border of the section)
                    result.Add(node);

                    // Drill down
                    if (node.Children.Count > 0)
                    {
                        CollectVisibleUserNodes(node.Children);
                    }
                }
            }

            CollectVisibleUserNodes(pageData.Elements);

            return result;
        }

        /// <summary>
        /// Returns the list of elements that should be interactive/visible based on current Mode and ActiveSection.
        /// </summary>
        private IEnumerable<Element> GetEntitiesForProcessingOld()
        {
            if (_renderer.Document == null) return [];

            int pageNum = _renderer.Page + 1;
            TemplatePage pageData = _template.GetPage(pageNum); // Safe get

            if (Mode == EditorMode.Sections)
            {
                // In Section mode, we interact with top-level containers (Sections, Tables)
                // We filter for things that are actually containers.
                return pageData.Elements.Where(e => e.Type == ElementType.Section || e.Type == ElementType.Table);
            }
            else // Element Mode
            {
                // If no section is active, we can't edit children safely (or maybe we show orphans).
                // Assuming strict hierarchy for now:
                if (string.IsNullOrEmpty(ActiveSectionId)) return [];

                // Find the active section object
                Element? section = pageData.Elements.FirstOrDefault(e => e.Id == ActiveSectionId);


                // Return its children
                return section?.Children ?? Enumerable.Empty<Element>();
            }
        }

        private IEnumerable<Element> GetEntitiesForProcessingAllPages()
        {
            if (_renderer.Document == null) return [];

            int pageNum = _renderer.Page + 1;
            TemplatePage pageData = _template.GetPage(pageNum); // Safe get

            if (Mode == EditorMode.Sections)
            {
                // In Section mode, we interact with top-level containers (Sections, Tables)
                // We filter for things that are actually containers.
                return pageData.Elements.Where(e => e.Type == ElementType.Section || e.Type == ElementType.Table);
            }
            else // Element Mode
            {
                if (string.IsNullOrEmpty(ActiveSectionId)) return [];

                Element? activeSection = _template.FindById(ActiveSectionId);
                if (activeSection == null) return [];

                var elements = new List<Element>();

                foreach (TemplatePage tp in _template.Pages.Values)
                {
                    Element? systemSection = tp.Elements.FirstOrDefault(e => e.Name == activeSection.Name);
                    if (systemSection != null)
                    {
                        elements.AddRange(systemSection.Children);
                    }
                }
                return elements;
            }
        }

        public void SetHiddenElements(HashSet<string> hiddenIds)
        {
            _hiddenIds = hiddenIds;
            Invalidate();
        }

        // --- DRAWING ---

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_renderer.Document == null) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1. Draw Context (Ghosted/Dimmed Items)
            DrawContextLayer(g);

            // 2. Draw Active Items
//            IEnumerable<Element> DebugEntities = GetEntitiesForProcessing();


            foreach (Element el in GetEntitiesForProcessing())
            {
                bool isSelected = _selectionIds.Contains(el.Id);
                Rectangle screenRect = PdfToScreen(el);

                // Determine Color
                Color primary = Mode == EditorMode.Sections ? _colSection : _colElement;
                if (el.IsSystemContainer) primary = _colSystem;

                // Draw Fill
                using (SolidBrush brush = new(Color.FromArgb(isSelected ? 60 : 20, primary)))
                {
                    g.FillRectangle(brush, screenRect);
                }

                // Draw Border
                using (Pen pen = new(primary, isSelected ? 2 : 1))
                {
                    if (el.IsSystemContainer) pen.DashStyle = DashStyle.Dot;
                    g.DrawRectangle(pen, screenRect);
                }

                // Draw Handles if single selected
                if (isSelected && _selectionIds.Count == 1)
                {
                    DrawHandles(g, screenRect);
                }
            }
        }

        private void DrawContextLayer(Graphics g)
        {
            // If we are in Element mode, we want to dim everything OUTSIDE the Active Section
            // and maybe draw the outline of the Active Section.
            if (Mode == EditorMode.Elements && !string.IsNullOrEmpty(ActiveSectionId))
            {
                int pageNum = _renderer.Page + 1;
                Element? section = _template.GetPage(pageNum).Elements.FirstOrDefault(e => e.Id == ActiveSectionId);

                if (section != null)
                {
                    /*
                    Rectangle secRect = PdfToScreen(section);
                    Rectangle canvas = ClientRectangle;

                    // "Dim" the outside using a Region exclusion
                    using (Region region = new(canvas))
                    {
                        region.Exclude(secRect);
                        using SolidBrush brush = new(Color.FromArgb(100, Color.Black));
                        g.FillRegion(brush, region);
                    }

                    // Draw Section Outline
                    using Pen pen = new(Color.Gray, 1) { DashStyle = DashStyle.Dash };
                    g.DrawRectangle(pen, secRect);
                    // Use the Control's default font if CaptionFont is somehow missing
                    Font fontToUse = SystemFonts.CaptionFont ?? this.Font;
                    g.DrawString($"Editing: {section.Name}", fontToUse, Brushes.White, secRect.Left, secRect.Top - 16);
                    */
                }
            }

            // If in Section mode, maybe show "System" sections differently? 
            // (Already handled by GetEntitiesForProcessing logic implicitly)
        }

        private static void DrawHandles(Graphics g, Rectangle r)
        {
            foreach (Point p in GetHandlePoints(r))
            {
                g.FillRectangle(Brushes.White, p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize);
                g.DrawRectangle(Pens.Black, p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize);
            }
        }

        // --- INPUT / INTERACTION ---

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_renderer.Document == null) return;
            Focus(); // Ensure keyboard works

            if (e.Button == MouseButtons.Left)
            {
                // 1. Hit Test Handles (if single selection)
                if (_selectionIds.Count == 1)
                {
                    string singleId = _selectionIds.First();
                    Element? singleEl = GetEntitiesForProcessing().FirstOrDefault(x => x.Id == singleId);
                    if (singleEl != null)
                    {
                        Rectangle rect = PdfToScreen(singleEl);
                        HandleHit handle = HitTestHandles(rect, e.Location);
                        if (handle != HandleHit.None)
                        {
                            _mouseState = MouseState.Resizing;
                            _activeHandle = handle;
                            _dragStartScreen = e.Location;
                            CaptureGeometrySnapshot();
                            return;
                        }
                    }
                }

                // 2. Hit Test Elements (Body)
                Element? hitElement = HitTestBody(e.Location);

                if (hitElement != null)
                {
                    // Modify Selection
                    if (ModifierKeys == Keys.Control)
                    {
                        // Toggle
                        if (_selectionIds.Contains(hitElement.Id)) _selectionIds.Remove(hitElement.Id);
                        else _selectionIds.Add(hitElement.Id);
                    }
                    else if (!_selectionIds.Contains(hitElement.Id))
                    {
                        // Replace
                        _selectionIds.Clear();
                        _selectionIds.Add(hitElement.Id);
                    }

                    // Start Dragging
                    _mouseState = MouseState.Dragging;
                    _dragStartScreen = e.Location;
                    CaptureGeometrySnapshot();

                    // Notify
                    SelectionChanged?.Invoke(hitElement);
                    Invalidate();
                    return;
                }

                // 3. Click on Empty Space -> Create New
                StartCreatingElement(e.Location);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_renderer.Document == null) return;

            // Update Cursor
            if (_mouseState == MouseState.Idle)
            {
                SetCursorForPoint(e.Location);
            }

            // Process Actions
            if (_mouseState == MouseState.Dragging)
            {
                ApplyDrag(e.Location);
            }
            else if (_mouseState == MouseState.Resizing)
            {
                ApplyResize(e.Location);
            }
            else if (_mouseState == MouseState.Creating && _newlyCreatedElement != null)
            {
                // Creating is just resizing the SE handle effectively
                ApplyCreationResize(e.Location);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_mouseState != MouseState.Idle)
            {
                // Finalize
                if (_mouseState == MouseState.Creating && _newlyCreatedElement != null)
                {
                    // Check minimum size, delete if too small
                    if (_newlyCreatedElement.Width < 5 || _newlyCreatedElement.Height < 5)
                    {
                        DeleteElement(_newlyCreatedElement);
                        _selectionIds.Clear();
                    }
                    TemplateChanged?.Invoke();
                }
                else if (_mouseState == MouseState.Dragging || _mouseState == MouseState.Resizing)
                {
                    TemplateChanged?.Invoke();
                }

                _mouseState = MouseState.Idle;
                _geometrySnapshot = null;
                _newlyCreatedElement = null;
                _activeHandle = HandleHit.None;
                Invalidate();
            }
        }

        // --- MANIPULATION HELPERS ---

        private void StartCreatingElement(Point screenLoc)
        {
            // Verify we can create here
            if (Mode == EditorMode.Elements && string.IsNullOrEmpty(ActiveSectionId)) return;

            int pageNum = _renderer.Page + 1;
            PointF pdfLoc = ScreenToPdf(screenLoc);

            Element newEl = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = Mode == EditorMode.Sections ? "New Section" : "New Element",
                Type = Mode == EditorMode.Sections ? ElementType.Section : ElementType.Value,
                Left = pdfLoc.X,
                Right = pdfLoc.X + 10, // Default tiny width, will resize immediately
                Top = pdfLoc.Y,
                Bottom = pdfLoc.Y - 10,
                PageNumber = pageNum
            };

            // Add to Model
            /*
                        if (Mode == EditorMode.Sections)
                        {
                            _template.GetPage(pageNum).Elements.Add(newEl);
                        }
                        else
                        {
                            Element? section = _template.FindById(ActiveSectionId!);
                            if (section != null)
                            {
                                newEl.ParentId = section.Id;
                                section.Children.Add(newEl);
                            }
                        }
            */

            if (Mode == EditorMode.Sections)
            {
                // Add to User Page (Root)
                _template.GetPage(pageNum).Elements.Add(newEl);
                SelectElement(newEl);
            }
            else
            {
                // Add to Active Section
                if (string.IsNullOrEmpty(ActiveSectionId))
                {
                    // Fallback: Add to Page if no active section
                    _template.GetPage(pageNum).Elements.Add(newEl);
                }
                else
                {
                    var sectionUnderMouse = _template.GetPage(pageNum).Elements
                        .FirstOrDefault(s => s.Type == ElementType.Section && PdfToScreen(s).Contains(screenLoc));

                    if (sectionUnderMouse != null)
                    {
                        ActiveSectionId = sectionUnderMouse.Id;
                    }
                    // Find parent
                    var parent = _template.FindById(ActiveSectionId);
                    // Note: You might want to block adding to System Layers here
                    if (parent != null && !parent.IsSystemContainer)
                    {
                        newEl.ParentId = parent.Id;
                        parent.Children.Add(newEl);
                    }
                    else
                    {
                        // If parent is System (read-only) or null, fallback to Page
                        _template.GetPage(pageNum).Elements.Add(newEl);
                    }
                }
            }

            // Set State
            _newlyCreatedElement = newEl;
            _selectionIds.Clear();
            _selectionIds.Add(newEl.Id);
            _mouseState = MouseState.Creating;
            _dragStartScreen = screenLoc;

            // Force "Resizing" logic for creation
            _activeHandle = HandleHit.SE;
            _geometrySnapshot = new Dictionary<string, Element> { { newEl.Id, CloneElement(newEl) } };

            Invalidate();
        }

        private void DeleteElement(Element el)
        {
            int pageNum = _renderer.Page + 1;
            TemplatePage pageData = _template.GetPage(pageNum);

            if (el.ParentId == null)
            {
                pageData.Elements.Remove(el);
            }
            else
            {
                Element? parent = pageData.Elements.FirstOrDefault(p => p.Id == el.ParentId); // Or recursively find
                parent ??= _template.FindById(el.ParentId); // Fallback
                parent?.Children.Remove(el);
            }
        }

        private void ApplyDrag(Point currentScreen)
        {
            if (_geometrySnapshot == null) return;

            PointF deltaPdf = CalculatePdfDelta(_dragStartScreen, currentScreen);

            foreach (string id in _selectionIds)
            {
                if (!_geometrySnapshot.TryGetValue(id, out Element? orig)) continue;

                Element? current = FindVisibleElementById(id);
                if (current == null) continue;

                current.Left = orig.Left + deltaPdf.X;
                current.Right = orig.Right + deltaPdf.X;
                current.Top = orig.Top + deltaPdf.Y;
                current.Bottom = orig.Bottom + deltaPdf.Y;
            }
            Invalidate();
        }

        private void ApplyResize(Point currentScreen)
        {
            if (_geometrySnapshot == null || _selectionIds.Count != 1) return;

            string id = _selectionIds.First();
            if (!_geometrySnapshot.TryGetValue(id, out Element? orig)) return;
            Element? current = FindVisibleElementById(id);
            if (current == null) return;

            PointF deltaPdf = CalculatePdfDelta(_dragStartScreen, currentScreen);

            float L = orig.Left, R = orig.Right, T = orig.Top, B = orig.Bottom;

            switch (_activeHandle)
            {
                case HandleHit.E: R += deltaPdf.X; break;
                case HandleHit.W: L += deltaPdf.X; break;
                case HandleHit.N: T += deltaPdf.Y; break;
                case HandleHit.S: B += deltaPdf.Y; break;
                case HandleHit.SE: R += deltaPdf.X; B += deltaPdf.Y; break;
                case HandleHit.SW: L += deltaPdf.X; B += deltaPdf.Y; break;
                case HandleHit.NE: R += deltaPdf.X; T += deltaPdf.Y; break;
                case HandleHit.NW: L += deltaPdf.X; T += deltaPdf.Y; break;
            }

            // Normalization (flip if dragged past origin)
            current.Left = Math.Min(L, R);
            current.Right = Math.Max(L, R);
            current.Top = Math.Max(T, B);
            current.Bottom = Math.Min(T, B);

            Invalidate();
        }

        private void ApplyCreationResize(Point currentScreen)
        {
            // Same as Resize SE
            ApplyResize(currentScreen);
        }

        // --- HIT TESTING ---

        private enum HandleHit { None, N, S, E, W, NE, NW, SE, SW }

        private Element? HitTestBody(Point location)
        {
            // Reverse order to click top-most items first
            foreach (Element? el in GetEntitiesForProcessing().Reverse())
            {
                Rectangle rect = PdfToScreen(el);
                if (rect.Contains(location)) return el;
            }
            return null;
        }

        private static HandleHit HitTestHandles(Rectangle rect, Point pt)
        {
            foreach (Point p in GetHandlePoints(rect))
            {
                Rectangle r = new(p.X - HandleSize, p.Y - HandleSize, HandleSize * 2, HandleSize * 2); // Generous hit area
                if (r.Contains(pt))
                {
                    // Map point to direction (Simplified)
                    if (p.X == rect.Left && p.Y == rect.Top) return HandleHit.NW;
                    if (p.X == rect.Right && p.Y == rect.Top) return HandleHit.NE;
                    if (p.X == rect.Left && p.Y == rect.Bottom) return HandleHit.SW;
                    if (p.X == rect.Right && p.Y == rect.Bottom) return HandleHit.SE;
                    if (p.X == rect.Left) return HandleHit.W;
                    if (p.X == rect.Right) return HandleHit.E;
                    if (p.Y == rect.Top) return HandleHit.N;
                    if (p.Y == rect.Bottom) return HandleHit.S;
                }
            }
            return HandleHit.None;
        }

        private void SetCursorForPoint(Point pt)
        {
            if (_selectionIds.Count == 1)
            {
                Element? el = FindVisibleElementById(_selectionIds.First());
                if (el != null)
                {
                    HandleHit handle = HitTestHandles(PdfToScreen(el), pt);
                    if (handle != HandleHit.None)
                    {
                        Cursor = handle switch
                        {
                            HandleHit.NW or HandleHit.SE => Cursors.SizeNWSE,
                            HandleHit.NE or HandleHit.SW => Cursors.SizeNESW,
                            HandleHit.N or HandleHit.S => Cursors.SizeNS,
                            HandleHit.E or HandleHit.W => Cursors.SizeWE,
                            _ => Cursors.Default
                        };
                        return;
                    }
                }
            }

            Element? body = HitTestBody(pt);
            Cursor = body != null ? Cursors.SizeAll : Cursors.Cross; // Cross implies "Create"
        }

        // --- COORDINATE MATH ---

        private Rectangle GetPageBoundsOnScreen()
        {

            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];
            SizeF clientSize = _renderer.ClientSize;

            //SizeF pageSize = _renderer.DisplayRectangle.Size;

            /*
                        _ = _renderer.ZoomMode switch
                        {
                            PdfViewerZoomMode.FitWidth => _renderer.ClientSize.Width / pageSize.Width,
                            PdfViewerZoomMode.FitHeight => _renderer.ClientSize.Height / pageSize.Height,
                            PdfViewerZoomMode.FitBest => Math.Min(_renderer.ClientSize.Width / pageSize.Width, _renderer.ClientSize.Height / pageSize.Height),
                            _ => 1.0
                        };
            */
            double scale = _renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth  => (clientSize.Width - 15) / pageSize.Width,
                PdfViewerZoomMode.FitHeight => (clientSize.Height - 15) / pageSize.Height,
                PdfViewerZoomMode.FitBest   => Math.Min(clientSize.Width / pageSize.Width,clientSize.Height / pageSize.Height),
                _ => 1.0
            };

            // Apply NumericUpDown zoom factor
            //scale = _renderer.Zoom * scale;
            scale = _renderer.Zoom * scale; //* 0.985;

            double renderW = pageSize.Width * scale;
            double renderH = pageSize.Height * scale;

            // Horizontal: center when the page is narrower than the overlay;
            // otherwise (wider), let scrolling handle it (offset 0).
            double offsetX = (int)Math.Max(0, (this.Width - renderW) / 2) + displX;

            // Vertical: TOP-ALIGN to match PdfRenderer behavior when page is shorter than viewport.
            // (This fixes the visual mismatch you saw when zoom < 100% in FitWidth.)

            double offsetY = (int)7.5 + ((renderH + deltaY) * _renderer.Page);

            if (lastZoom != _renderer.Zoom)
            {
                Debug.Print($"GetPageBoundsOnScreen: pageSize=({pageSize.Width},{pageSize.Height}), scale={scale}, render=({renderW},{renderH}), offset=({offsetX},{offsetY})");
                lastZoom = _renderer.Zoom;
            }
            Rectangle ret = new((int)Math.Round(offsetX), (int)Math.Round(offsetY), (int)Math.Round(renderW), (int)Math.Round(renderH));
            return ret;
        }

        private PointF ScreenToPdf(Point pt)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // 1. Normalize (0.0 to 1.0)
            float nx = (pt.X - pb.Left) / (float)pb.Width;
            float ny = (pt.Y - pb.Top) / (float)pb.Height;

            // 2. Project to PDF Units
            float pdfX = nx * pageSize.Width;

            // 3. Invert Y-Axis (PDF 0,0 is Bottom-Left)
            float pdfY = (1 - ny) * pageSize.Height;

            return new PointF(pdfX, pdfY);
        }

        private Rectangle PdfToScreen(Element r)
        {
            Rectangle pb = GetPageBoundsOnScreen(); // This now returns the corrected rectangle
            SizeF pageSize = _renderer.Document!.PageSizes[r.PageNumber - 1];

            Rectangle ret = Rectangle.FromLTRB(
                (int)Math.Round((pb.Left + (r.Left / pageSize.Width) * pb.Width)),
                (int)Math.Round((pb.Top  + (1 - (r.Top / pageSize.Height)) * pb.Height + (r.PageNumber - 1) * pb.Height)),
                (int)Math.Round((pb.Left + (r.Right / pageSize.Width) * pb.Width)),
                (int)Math.Round((pb.Top  + (1 - (r.Bottom / pageSize.Height)) * pb.Height + (r.PageNumber - 1) * pb.Height))
            );
            return ret;
        }

        private PointF CalculatePdfDelta(Point startScreen, Point currentScreen)
        {
            PointF p1 = ScreenToPdf(startScreen);
            PointF p2 = ScreenToPdf(currentScreen);
            return new PointF(p2.X - p1.X, p2.Y - p1.Y);
        }

        // --- HELPERS ---

        private static List<Point> GetHandlePoints(Rectangle r)
        {
            int mx = r.Left + r.Width / 2;
            int my = r.Top + r.Height / 2;
            return
            [
                new Point(r.Left, r.Top), new Point(mx, r.Top), new Point(r.Right, r.Top),
                new Point(r.Right, my), new Point(r.Right, r.Bottom), new Point(mx, r.Bottom),
                new Point(r.Left, r.Bottom), new Point(r.Left, my)
            ];
        }

        private void CaptureGeometrySnapshot()
        {
            _geometrySnapshot = [];
            foreach (string id in _selectionIds)
            {
                Element? el = FindVisibleElementById(id);
                if (el != null) _geometrySnapshot[id] = CloneElement(el);
            }
        }

        private Element? FindVisibleElementById(string id)
        {
            return GetEntitiesForProcessing().FirstOrDefault(e => e.Id == id);
        }

        private static Element CloneElement(Element e)
        {
            return new Element
            {
                Id = e.Id, // Keep ID for matching
                Left = e.Left,
                Right = e.Right,
                Top = e.Top,
                Bottom = e.Bottom,
                Name = e.Name,
                Type = e.Type
            };
        }

        protected override bool IsInputKey(Keys keyData) => true; // Allow arrow keys if we add nudge support later

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && _selectionIds.Count > 0)
            {
                List<Element?> toDelete = [.. _selectionIds.Select(FindVisibleElementById).Where(x => x != null)];
                foreach (Element? el in toDelete) DeleteElement(el!);
                _selectionIds.Clear();
                SelectionChanged?.Invoke(null);
                TemplateChanged?.Invoke();
                Invalidate();
            }
            base.OnKeyDown(e);
        }

        public void SelectElementold(Element? el)
        {
            _selectionIds.Clear();
            if (el != null)
            {
                _selectionIds.Add(el.Id);

                // Optional: If the element is inside a section, 
                // automatically switch to Elements mode and activate that section?
                // This depends on your UX preference.
                if (!string.IsNullOrEmpty(el.ParentId))
                {
                    ActiveSectionId = el.ParentId;
                    Mode = EditorMode.Elements;
                }
                else if (el.Type == ElementType.Section)
                {
                    // If selecting a section, maybe switch to Section mode?
                    Mode = EditorMode.Sections;
                }
            }

            Invalidate();
        }

        public void SelectElement(Element? el)
        {
            _selectionIds.Clear();
            if (el != null)
            {
                _selectionIds.Add(el.Id);

                // LOGIC CHANGE: 
                // If we select a Container (Section/Table), make IT the active section.
                if (el.Type == ElementType.Section || el.Type == ElementType.Table)
                {
                    ActiveSectionId = el.Id;
                    // Mode = EditorMode.Elements; // Auto-switch to elements to edit inside
                }
                // If we select a Child, make its PARENT the active section.
                else if (!string.IsNullOrEmpty(el.ParentId))
                {
                    ActiveSectionId = el.ParentId;
                    //Mode = EditorMode.Elements;
                }
            }
            else
            {
                // Deselect -> Reset Active Section? 
                // Optional: Keep active section to allow drawing multiple items in it.
                // ActiveSectionId = null; 
            }

            Invalidate();
        }
    }
}