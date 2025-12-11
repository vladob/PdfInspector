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

        /// <summary>
        /// Returns the list of elements that should be interactive/visible based on current Mode and ActiveSection.
        /// </summary>
        private IEnumerable<Element> GetEntitiesForProcessing()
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
            IEnumerable<Element> DebugEntities = GetEntitiesForProcessing();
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
                int pageNum = _renderer.Page + 1;
                Element? section = _template.GetPage(pageNum).Elements.FirstOrDefault(e => e.Id == ActiveSectionId);

                if (section != null)
                {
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
            Rectangle ret = new Rectangle((int)Math.Round(offsetX), (int)Math.Round(offsetY), (int)Math.Round(renderW), (int)Math.Round(renderH));
            return ret;
        }

        private Rectangle GetPageBoundsOnScreenGeminiOld()
        {
            if (_renderer.Document == null) return Rectangle.Empty;

            var pageSize = _renderer.Document.PageSizes[_renderer.Page];

            // 1. Calculate the Scale (Zoom Factor)
            // PdfiumViewer's Zoom property is a multiplier. 1.0 = 100%.
            // However, in FitWidth/FitHeight modes, we must calculate the effective scale.

            double scale = 1.0;

            // The "Client" area we are drawing into
            double viewportW = this.Width;
            double viewportH = this.Height;

            switch (_renderer.ZoomMode)
            {
                case PdfViewerZoomMode.FitWidth:
                    scale = (viewportW - 16) / pageSize.Width; // -16 for potential scrollbar approximation
                                                               // If the calculated height fits, we might need to adjust, but usually FitWidth dictates scale.
                    break;
                case PdfViewerZoomMode.FitHeight:
                    scale = (viewportH - 16) / pageSize.Height;
                    break;
                case PdfViewerZoomMode.FitBest:
                    scale = Math.Min((viewportW - 16) / pageSize.Width, (viewportH - 16) / pageSize.Height);
                    break;
                default:
                    // For fixed zoom (e.g. 100%, 200%), use the .Zoom property
                    scale = _renderer.Zoom;
                    break;
            }

            // 2. Calculate the Pixel Dimensions of the Page
            int renderW = (int)(pageSize.Width * scale);
            int renderH = (int)(pageSize.Height * scale);

            // 3. Calculate Centering Offsets
            // If the rendered page is smaller than the viewport, PdfiumViewer centers it.
            // If it is larger, it aligns to Top/Left (0,0) and lets the parent container scroll.

            // NOTE: If OverlayControl is *inside* the scrolling container (parented to PdfRenderer), 
            // we don't handle scroll offsets here (they are handled by the parent's scrollbar).
            // If OverlayControl is sitting *on top* (sibling), we must account for AutoScrollPosition.

            int offsetX = 0;
            int offsetY = 0;

            if (renderW < viewportW)
            {
                offsetX = (int)((viewportW - renderW) / 2);
            }

            if (renderH < viewportH)
            {
                offsetY = (int)((viewportH - renderH) / 2);
            }

            // CRITICAL FIX: Removed the hardcoded '6' and 'displX'. 
            // If you find PdfiumViewer adds a specific padding (shadow/border), 
            // you might need a small constant (e.g. +2), but +6 usually implies a title bar diff.

            return new Rectangle(offsetX, offsetY, renderW, renderH);
        }

        private Rectangle GetPageBoundsOnScreenOld()
        {
            if (_renderer.Document == null) return Rectangle.Empty;

            var pageSize = _renderer.Document.PageSizes[_renderer.Page];
            var clientSize = _renderer.ClientSize;

            // 1. Calculate the Base Fit Scale
            // This represents the "100%" scale for the current mode.
            double fitScale = 1.0;

            // We subtract a small buffer (e.g. 16px) for scrollbars to ensure "Fit" doesn't trigger a scrollbar loop.
            int scrollbarW = 16;
            int scrollbarH = 16;

            switch (_renderer.ZoomMode)
            {
                case PdfViewerZoomMode.FitWidth:
                    fitScale = (double)(clientSize.Width - scrollbarW) / pageSize.Width;
                    break;
                case PdfViewerZoomMode.FitHeight:
                    fitScale = (double)(clientSize.Height - scrollbarH) / pageSize.Height;
                    break;
                case PdfViewerZoomMode.FitBest:
                    double wScale = (double)(clientSize.Width - scrollbarW) / pageSize.Width;
                    double hScale = (double)(clientSize.Height - scrollbarH) / pageSize.Height;
                    fitScale = Math.Min(wScale, hScale);
                    break;
                default:
                    // In Fixed mode, the base is 1:1
                    fitScale = 1.0;
                    break;
            }

            // 2. Apply the User's Zoom Multiplier
            // If Zoom is 100%, we use fitScale. If 50%, we use half of fitScale.
            double finalScale = fitScale * _renderer.Zoom;

            // 3. Calculate Rendered Dimensions
            int renderW = (int)(pageSize.Width * finalScale);
            int renderH = (int)(pageSize.Height * finalScale);

            // 4. Calculate Position (Center vs Scroll)
            // If smaller than viewport -> Center it.
            // If larger -> Align top-left (and assume parent handles scroll offset).

            int offsetX = Math.Max(0, (this.Width - renderW) / 2) + displX;
            int offsetY = 0;
/*
            if (renderW < clientSize.Width)
            {
                offsetX = (clientSize.Width - renderW) / 2;
            }
            else
            {
                // If the page is wider than the screen, it is scrolled.
                // We need to grab the current scroll offset.
                // PdfiumViewer often updates DisplayRectangle.X/Y to negative values representing scroll.
                offsetX = _renderer.DisplayRectangle.X;
            }
*/
            if (renderH < clientSize.Height)
            {
                offsetY = _renderer.DisplayRectangle.Y + 6;
            }
            else
            {
                offsetY = _renderer.DisplayRectangle.Y + 6;
            }

            return new Rectangle(offsetX, offsetY, renderW, renderH);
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

        /*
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
*/
        private Rectangle PdfToScreenOld(Element r)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];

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

        private Rectangle PdfToScreen(Element r)
        {
            Rectangle pb = GetPageBoundsOnScreen(); // This now returns the corrected rectangle
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // Standard normalization logic
            float nx1 = r.Left / pageSize.Width;
            float nx2 = r.Right / pageSize.Width;
            // Invert Y-Axis
            float ny1 = 1 - (r.Top / pageSize.Height);
            float ny2 = 1 - (r.Bottom / pageSize.Height);

            int x1 = (int)(pb.Left + nx1 * pb.Width);
            int x2 = (int)(pb.Left + nx2 * pb.Width);
            //int y1 = (int)(pb.Top + ny1 * pb.Height);
            //int y2 = (int)(pb.Top + ny2 * pb.Height);

            int y1 = (int)(pb.Top + ny1 * pb.Height + (r.PageNumber - 1) * pb.Height);
            int y2 = (int)(pb.Top + ny2 * pb.Height + (r.PageNumber - 1) * pb.Height);

            return Rectangle.FromLTRB(x1, y1, x2, y2);
        }

        private PointF CalculatePdfDelta(Point startScreen, Point currentScreen)
        {
            PointF p1 = ScreenToPdf(startScreen);
            PointF p2 = ScreenToPdf(currentScreen);
            return new PointF(p2.X - p1.X, p2.Y - p1.Y);
        }
/*
        private Rectangle GetRenderedPageBounds()
        {
            // PdfRenderer logic: it fits/centers the page in the control area based on zoom.
            var pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            // Calculate available space
            int clientW = Width;
            //int clientH = Height;

            // Apply Zoom to actual PDF dimensions
            // Note: PdfiumViewer's Zoom property is a multiplier (1.0 = 100%).
            double zoom = _renderer.Zoom;

            // We need to replicate logic of how PdfRenderer fits the image. 
            // Usually, it calculates a rectangle centered in the view.
            // For overlay purposes, we can cheat slightly if we assume the PdfRenderer is filling the client area properly.

            // However, PdfiumViewer usually has logic like:
            //double docRatio = pageSize.Width / pageSize.Height;
            //double clientRatio = (double)clientW / clientH;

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
*/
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