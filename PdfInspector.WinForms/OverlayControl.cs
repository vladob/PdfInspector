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

        // Debug helper

        double lastZoom = -1;
        public int displX = 0;
        public int displY = 0;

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

        /// <summary>
        /// Returns the list of elements that should be interactive/visible based on current Mode and ActiveSection.
        /// </summary>
        private IEnumerable<Element> GetEntitiesForProcessing()
        {
            if (_renderer.Document == null) return Enumerable.Empty<Element>();

            var pageNum = _renderer.Page + 1;
            var pageData = _template.GetPage(pageNum); // Safe get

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
                if (string.IsNullOrEmpty(ActiveSectionId)) return Enumerable.Empty<Element>();

                // Find the active section object
                var section = pageData.Elements.FirstOrDefault(e => e.Id == ActiveSectionId);

                // Return its children
                return section?.Children ?? Enumerable.Empty<Element>();
            }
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
            foreach (var el in GetEntitiesForProcessing())
            {
                bool isSelected = _selectionIds.Contains(el.Id);
                Rectangle screenRect = PdfToScreen(el);

                // Determine Color
                Color primary = Mode == EditorMode.Sections ? _colSection : _colElement;
                if (el.IsSystemContainer) primary = _colSystem;

                // Draw Fill
                using (var brush = new SolidBrush(Color.FromArgb(isSelected ? 60 : 20, primary)))
                {
                    g.FillRectangle(brush, screenRect);
                }

                // Draw Border
                using (var pen = new Pen(primary, isSelected ? 2 : 1))
                {
                    if (el.IsSystemContainer) pen.DashStyle = DashStyle.Dot;
                    g.DrawRectangle(pen, screenRect);
                }

                // Draw Label (optional, helps debug)
                // if (isSelected || Mode == EditorMode.Sections)
                //     g.DrawString(el.Name, Font, Brushes.Black, screenRect.Left, screenRect.Top - 15);

                // Draw Handles if single selected
                if (isSelected && _selectionIds.Count == 1)
                {
                    DrawHandles(g, screenRect);
                }
            }

            // 3. Draw Drag Selection Rect (if we added rubber band selection later)
        }

        private void DrawContextLayer(Graphics g)
        {
            // If we are in Element mode, we want to dim everything OUTSIDE the Active Section
            // and maybe draw the outline of the Active Section.
            if (Mode == EditorMode.Elements && !string.IsNullOrEmpty(ActiveSectionId))
            {
                var pageNum = _renderer.Page + 1;
                var section = _template.GetPage(pageNum).Elements.FirstOrDefault(e => e.Id == ActiveSectionId);

                if (section != null)
                {
                    Rectangle secRect = PdfToScreen(section);
                    Rectangle canvas = ClientRectangle;

                    // "Dim" the outside using a Region exclusion
                    using (Region region = new Region(canvas))
                    {
                        region.Exclude(secRect);
                        using (var brush = new SolidBrush(Color.FromArgb(100, Color.Black)))
                        {
                            g.FillRegion(brush, region);
                        }
                    }

                    // Draw Section Outline
                    using (var pen = new Pen(Color.Gray, 1) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawRectangle(pen, secRect);
                        g.DrawString($"Editing: {section.Name}", SystemFonts.CaptionFont, Brushes.White, secRect.Left, secRect.Top - 16);
                    }
                }
            }

            // If in Section mode, maybe show "System" sections differently? 
            // (Already handled by GetEntitiesForProcessing logic implicitly)
        }

        private void DrawHandles(Graphics g, Rectangle r)
        {
            foreach (var p in GetHandlePoints(r))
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
                    var singleId = _selectionIds.First();
                    var singleEl = GetEntitiesForProcessing().FirstOrDefault(x => x.Id == singleId);
                    if (singleEl != null)
                    {
                        var rect = PdfToScreen(singleEl);
                        var handle = HitTestHandles(rect, e.Location);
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
                var hitElement = HitTestBody(e.Location);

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

            var pageNum = _renderer.Page + 1;
            var pdfLoc = ScreenToPdf(screenLoc);

            var newEl = new Element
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
            if (Mode == EditorMode.Sections)
            {
                _template.GetPage(pageNum).Elements.Add(newEl);
            }
            else
            {
                var section = _template.FindById(ActiveSectionId!);
                if (section != null)
                {
                    newEl.ParentId = section.Id;
                    section.Children.Add(newEl);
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
            var pageNum = _renderer.Page + 1;
            var pageData = _template.GetPage(pageNum);

            if (el.ParentId == null)
            {
                pageData.Elements.Remove(el);
            }
            else
            {
                var parent = pageData.Elements.FirstOrDefault(p => p.Id == el.ParentId); // Or recursively find
                if (parent == null) parent = _template.FindById(el.ParentId); // Fallback
                parent?.Children.Remove(el);
            }
        }

        private void ApplyDrag(Point currentScreen)
        {
            if (_geometrySnapshot == null) return;

            var deltaPdf = CalculatePdfDelta(_dragStartScreen, currentScreen);

            foreach (var id in _selectionIds)
            {
                if (!_geometrySnapshot.TryGetValue(id, out var orig)) continue;

                var current = FindVisibleElementById(id);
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

            var id = _selectionIds.First();
            if (!_geometrySnapshot.TryGetValue(id, out var orig)) return;
            var current = FindVisibleElementById(id);
            if (current == null) return;

            var deltaPdf = CalculatePdfDelta(_dragStartScreen, currentScreen);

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
            foreach (var el in GetEntitiesForProcessing().Reverse())
            {
                var rect = PdfToScreen(el);
                if (rect.Contains(location)) return el;
            }
            return null;
        }

        private HandleHit HitTestHandles(Rectangle rect, Point pt)
        {
            foreach (var p in GetHandlePoints(rect))
            {
                var r = new Rectangle(p.X - HandleSize, p.Y - HandleSize, HandleSize * 2, HandleSize * 2); // Generous hit area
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
                var el = FindVisibleElementById(_selectionIds.First());
                if (el != null)
                {
                    var handle = HitTestHandles(PdfToScreen(el), pt);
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

            var body = HitTestBody(pt);
            Cursor = body != null ? Cursors.SizeAll : Cursors.Cross; // Cross implies "Create"
        }

        // --- COORDINATE MATH ---

        // --- COORDINATE MATH --------------------------------------------------

        private Rectangle GetPageBoundsOnScreenOld()
        {
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // 1. Calculate Actual Zoom
            // PdfiumViewer's Fit modes ignore the .Zoom property and calculate based on client size.
            // We must replicate that logic to know how big the page actually is on screen.
            double zoom = _renderer.Zoom;
            double viewportW = this.Width;
            double viewportH = this.Height;

            if (_renderer.ZoomMode == PdfViewerZoomMode.FitWidth)
            {
                zoom = viewportW / pageSize.Width;
            }
            else if (_renderer.ZoomMode == PdfViewerZoomMode.FitHeight)
            {
                zoom = viewportH / pageSize.Height;
            }
            else if (_renderer.ZoomMode == PdfViewerZoomMode.FitBest)
            {
                zoom = Math.Min(viewportW / pageSize.Width, viewportH / pageSize.Height);
            }

            int pxW = (int)(pageSize.Width * zoom);
            int pxH = (int)(pageSize.Height * zoom);

            // 2. Calculate Position (Center vs. Scroll)
            // If the page is smaller than the view, Pdfium centers it.
            // If larger, it aligns top-left and we must account for the scroll offset.

            int x, y;

            // Get scroll offset from parent (AutoScrollPosition returns negative values)
            Point scroll = _renderer.DisplayRectangle.Location;

            // Horizontal Alignment
            if (pxW < viewportW)
                x = (int)((viewportW - pxW) / 2); // Center
            else
                x = scroll.X; // Use scroll offset

            // Vertical Alignment
            if (pxH < viewportH)
                y = (int)((viewportH - pxH) / 2); // Center
            else
                y = scroll.Y; // Use scroll offset

            return new Rectangle(x, y, pxW, pxH);
        }

        private Rectangle GetPageBoundsOnScreen()
        {

            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            double scaleOrg = _renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth => _renderer.ClientSize.Width / pageSize.Width,
                PdfViewerZoomMode.FitHeight => _renderer.ClientSize.Height / pageSize.Height,
                PdfViewerZoomMode.FitBest => Math.Min(_renderer.ClientSize.Width / pageSize.Width, _renderer.ClientSize.Height / pageSize.Height),
                _ => 1.0
            };

            double scale = _renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth => (_renderer.ClientSize.Width - 16) / pageSize.Width,
                PdfViewerZoomMode.FitHeight => (_renderer.ClientSize.Height - 16) / pageSize.Height,
                PdfViewerZoomMode.FitBest => Math.Min(
                    _renderer.ClientSize.Width / pageSize.Width,
                    _renderer.ClientSize.Height / pageSize.Height),
                _ => 1.0
            };

            // Apply NumericUpDown zoom factor
            //scale = _renderer.Zoom * scale;
            scale = _renderer.Zoom * scale; //* 0.985;

            int renderW = (int)Math.Round(pageSize.Width * scale);
            int renderH = (int)Math.Round(pageSize.Height * scale);

            // Horizontal: center when the page is narrower than the overlay;
            // otherwise (wider), let scrolling handle it (offset 0).
            int offsetX = Math.Max(0, (this.Width - renderW) / 2) + displX;

            // Vertical: TOP-ALIGN to match PdfRenderer behavior when page is shorter than viewport.
            // (This fixes the visual mismatch you saw when zoom < 100% in FitWidth.)
            //int offsetY = displY;
            int offsetY = 6;

            if (lastZoom != _renderer.Zoom)
            {
                Debug.Print($"GetPageBoundsOnScreen: pageSize=({pageSize.Width},{pageSize.Height}), scale={scale}, render=({renderW},{renderH}), offset=({offsetX},{offsetY})");
                lastZoom = _renderer.Zoom;
            }
            return new Rectangle(offsetX, offsetY, renderW, renderH);
        }

        private PointF ScreenToPdf(Point pt)
        {
            var pb = GetPageBoundsOnScreen();
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // 1. Normalize (0.0 to 1.0)
            float nx = (pt.X - pb.Left) / (float)pb.Width;
            float ny = (pt.Y - pb.Top) / (float)pb.Height;

            // 2. Project to PDF Units
            float pdfX = nx * pageSize.Width;

            // 3. Invert Y-Axis (PDF 0,0 is Bottom-Left)
            float pdfY = (1 - ny) * pageSize.Height;

            return new PointF(pdfX, pdfY);
        }

        private PdfRect ScreenToPdf(Rectangle screenRect)
        {
            var pb = GetPageBoundsOnScreen();
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            float nx1 = (screenRect.Left - pb.Left) / (float)pb.Width;
            float ny1 = (screenRect.Top - pb.Top) / (float)pb.Height;
            float nx2 = (screenRect.Right - pb.Left) / (float)pb.Width;
            float ny2 = (screenRect.Bottom - pb.Top) / (float)pb.Height;

            float left = nx1 * pageSize.Width;
            float right = nx2 * pageSize.Width;
            float top = (1 - ny1) * pageSize.Height;
            float bottom = (1 - ny2) * pageSize.Height;

            return new PdfRect(left, top, right, bottom);
        }

        private Rectangle PdfToScreen(Element r)
        {
            var pb = GetPageBoundsOnScreen();
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            float nx1 = r.Left / pageSize.Width;
            float nx2 = r.Right / pageSize.Width;
            float ny1 = 1 - (r.Top / pageSize.Height);
            float ny2 = 1 - (r.Bottom / pageSize.Height);

            int x1 = (int)Math.Round(pb.Left + nx1 * pb.Width, 1);
            int x2 = (int)Math.Round(pb.Left + nx2 * pb.Width, 1);
            int y1 = (int)Math.Round(pb.Top + ny1 * pb.Height, 1);
            int y2 = (int)Math.Round(pb.Top + ny2 * pb.Height, 1);

            return Rectangle.FromLTRB(x1, y1, x2, y2);
        }

        private Rectangle PdfToScreenOld(Element el)
        {
            var bounds = GetRenderedPageBounds();
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // PDF: (0,0) is Bottom-Left. WinForms: (0,0) is Top-Left.
            // X matches normally.
            // Y needs inversion: PdfTop(High) -> ScreenTop(Low).

            double scaleX = bounds.Width / (double)pageSize.Width;
            double scaleY = bounds.Height / (double)pageSize.Height;

            int x = bounds.Left + (int)(el.Left * scaleX);
            int w = (int)((el.Right - el.Left) * scaleX);

            // PDF Y=Top is actually the visual Top, but mathematically the High number.
            // Screen Y = Bounds.Top + (PageHeight - PDF_Top) * Scale
            int y = bounds.Top + (int)((pageSize.Height - el.Top) * scaleY);
            int h = (int)((el.Top - el.Bottom) * scaleY);

            return new Rectangle(x, y, w, h);
        }

        private PointF ScreenToPdfOld(Point pt)
        {
            var bounds = GetRenderedPageBounds();
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            double scaleX = bounds.Width / (double)pageSize.Width;
            double scaleY = bounds.Height / (double)pageSize.Height;

            float pdfX = (float)((pt.X - bounds.Left) / scaleX);

            // Invert Y
            // ScreenY = Bounds.Top + (PageH - PdfY) * Scale
            // (ScreenY - Bounds.Top) / Scale = PageH - PdfY
            // PdfY = PageH - ((ScreenY - Bounds.Top) / Scale)
            float pdfY = (float)(pageSize.Height - ((pt.Y - bounds.Top) / scaleY));

            return new PointF(pdfX, pdfY);
        }

        private PointF CalculatePdfDelta(Point startScreen, Point currentScreen)
        {
            var p1 = ScreenToPdf(startScreen);
            var p2 = ScreenToPdf(currentScreen);
            return new PointF(p2.X - p1.X, p2.Y - p1.Y);
        }

        private Rectangle GetRenderedPageBounds()
        {
            // PdfRenderer logic: it fits/centers the page in the control area based on zoom.
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // Calculate available space
            int clientW = Width;
            int clientH = Height;

            // Apply Zoom to actual PDF dimensions
            // Note: PdfiumViewer's Zoom property is a multiplier (1.0 = 100%).
            double zoom = _renderer.Zoom;

            // We need to replicate logic of how PdfRenderer fits the image. 
            // Usually, it calculates a rectangle centered in the view.
            // For overlay purposes, we can cheat slightly if we assume the PdfRenderer is filling the client area properly.

            // However, PdfiumViewer usually has logic like:
            double docRatio = pageSize.Width / pageSize.Height;
            double clientRatio = (double)clientW / clientH;

            // Since PdfRenderer handles scrollbars, the "DisplayRectangle" of the renderer *is* the full virtual canvas.
            // But our OverlayControl is likely docked Fill *over* the Renderer? 
            // If Overlay is child of Renderer, its 0,0 is TopLeft of Renderer.

            // CRITICAL: The user code suggests Overlay is just a Control on top.
            // We should rely on Renderer.DisplayRectangle if possible, but PdfiumViewer hides internal logic.

            // Let's use the logic from the previous `GetPageBoundsOnScreen` but simplified.
            // In `FitWidth` mode, Width matches ClientWidth.

            double displayWidth = pageSize.Width * zoom;
            double displayHeight = pageSize.Height * zoom;

            int x = (clientW - (int)displayWidth) / 2;
            if (x < 0) x = 0; // Should handle scroll offset if not child

            // If Overlay is PARENTED to the Renderer, 0,0 moves with scroll.
            // If Overlay is ON TOP of Renderer (sibling), we need to subtract Renderer.AutoScrollPosition.
            // Assuming Overlay is Sibling and Transparent:

            // Correct approach for "Best Fit" centering:
            return new Rectangle(x, 0, (int)displayWidth, (int)displayHeight);

            // Note: This works best if Overlay is sized to the specific Page View, not the whole control.
            // If the user scrolls, the Overlay needs to scroll. 
            // In standard implementations, we treat Overlay as Full Screen and calculate offset.
        }

        // --- HELPERS ---

        private List<Point> GetHandlePoints(Rectangle r)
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
            _geometrySnapshot = new Dictionary<string, Element>();
            foreach (var id in _selectionIds)
            {
                var el = FindVisibleElementById(id);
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
                var toDelete = _selectionIds.Select(FindVisibleElementById).Where(x => x != null).ToList();
                foreach (var el in toDelete) DeleteElement(el!);
                _selectionIds.Clear();
                SelectionChanged?.Invoke(null);
                TemplateChanged?.Invoke();
                Invalidate();
            }
            base.OnKeyDown(e);
        }

        public void SelectElement(Element? el)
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
    }
}