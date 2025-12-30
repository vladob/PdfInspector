using iText.Layout.Renderer;
using PdfInspector.Domain.Model;
using PdfiumViewer;
using System;
using System.Data;
using System.Diagnostics;
using System.Drawing.Drawing2D;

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
        private enum HandleHit { None, N, S, E, W, NE, NW, SE, SW }

        // Snapshot for Drag/Undo
        private Dictionary<string, Element>? _geometrySnapshot;
        private Element? _newlyCreatedElement;

        // Maps Page Index (0-based) -> Screen Rectangle
        private Dictionary<int, Rectangle> _visiblePageBounds = [];

        // Visual Constants
        private const int HandleSize = 8;
        private readonly Color _colSection = Color.RoyalBlue;
        private readonly Color _colElement = Color.ForestGreen;
        private readonly Color _colSystem = Color.Gray;
        private readonly Color _colSelection = Color.DeepSkyBlue;

        // Events
        public event Action<Element?>? SelectionChanged;
        public event Action? TemplateChanged;

        double lastZoom = -1;

        // Constants for zooming and positioning
        public int displX = 0;
        public float constZoomX = 0.0f;
        public float coefZoomX = 0.0f;
        public float constZoomY = 0.0f;
        public float coefZoomY = 0.0f;
        public int scrDeltaY = -1;

        // Cache for per-page computed element lists and its lock
        private readonly object _cacheLock = new();                  // lock for thread-safety
        private Dictionary<int, List<Element>>? _pageCache;          // cached results, null = invalid


        private void Renderer_OnResize(object? sender, EventArgs e) => Invalidate();
        private void Renderer_OnScroll(object? sender, EventArgs e) => Invalidate();
        private void Renderer_OnSizeChanged(object? sender, EventArgs e) => Invalidate();

        public OverlayControl(PdfRenderer renderer)
        {
            _renderer = renderer;

            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Opaque, false);
            SetStyle(ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.AllPaintingInWmPaint, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.Transparent;

            // Standard double-buffering for flicker-free drawing
/*            
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
*/
            // Bind to Renderer events to stay in sync
            /*
                        _renderer.Resize += Renderer_OnResize;
                        _renderer.Scroll += Renderer_OnScroll;
                        _renderer.SizeChanged += Renderer_OnSizeChanged;
            */
            // Events
            _renderer.DisplayRectangleChanged += (s, e) => UpdateCacheAndRedraw();
            _renderer.ZoomChanged += (s, e) => UpdateCacheAndRedraw();
            _renderer.Scroll += (s, e) => UpdateCacheAndRedraw();
            _renderer.Resize += (s, e) => OnResize();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x20; // WS_EX_TRANSPARENT
                return cp;
            }
        }

        public void OnResize()
        {
            this.Bounds = _renderer.ClientRectangle;
            UpdateCacheAndRedraw();
        }

        public void SetTemplate(PdfTemplate template)
        {
            InvalidatePageCache();
            _template = template ?? new PdfTemplate();
            _selectionIds.Clear();
            Invalidate();
        }

        public void InvalidatePageCache()
        {
            lock (_cacheLock)
            {
                _pageCache = null;
            }
            if (IsHandleCreated)
                BeginInvoke((Action)(() => Invalidate()));
            else
                Invalidate();
        }

        public void InvalidatePageCacheForPage(int page)
        {
            lock (_cacheLock)
            {
                _pageCache?.Remove(page);
            }
            if (IsHandleCreated)
                BeginInvoke((Action)(() => Invalidate()));
            else
                Invalidate();
        }

        public void SetMode(EditorMode mode)
        {
            Mode = mode;
            _selectionIds.Clear();
            SelectionChanged?.Invoke(null);
            Invalidate();
        }

        public void UpdateCacheAndRedraw()
        {
            if (_renderer.Document == null) return;
            try
            {
                _visiblePageBounds.Clear();
                Rectangle clientRect = _renderer.ClientRectangle;

                // Optimization: In very large docs, this loop can be binary searched, 
                // but for <1000 pages, linear is fast enough.
                for (int i = 0; i < _renderer.Document.PageCount; i++)
                {
                    // Native call
                    Rectangle pageRect = PageScreenCoordinates(i);
                    if (pageRect.IntersectsWith(clientRect))
                    {
                        _visiblePageBounds[i] = pageRect;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Cache Update Error: {ex.Message}");
            }
            Invalidate();
        }

        private List<Element> GetEntitiesForProcessing(int page)
        {
            if (_renderer.Document == null) return [];
            //if (!_template.GetPage(page).Visible) return [];
            if (!_template.Pages.TryGetValue(page, out TemplatePage? pageObj) || !pageObj.Visible) return [];
//            if (!_template.Pages.TryGetValue(page, out TemplatePage? pageObj)) return [];
            // Try cached result

            lock (_cacheLock)
            {
                if (_pageCache != null && _pageCache.TryGetValue(page, out List<Element>? cached))
                {
                    return new List<Element>(cached);
                }
            }

            var result = new List<Element>();

            foreach (var layer in _template.SystemElements)
            {
                if (!layer.Visible || layer.Children == null) continue;
                foreach (var c in layer.Children)
                {
//                    if (c.Visible && c.PageNumber == page && pageObj.Visible) result.Add(c);
                    if (c.Visible && c.PageNumber == page) result.Add(c);
                }
            }

            // Cache the result for quick reuse until cache invalidated

            lock (_cacheLock)
            {
                if (_pageCache == null) _pageCache = new Dictionary<int, List<Element>>();
                _pageCache[page] = new List<Element>(result); // store a copy
            }

            return result;
        }

        private Rectangle PdfToScreen(Element r)
        {
            Rectangle ret = new(
                (int)Math.Round(constZoomX + r.Left * coefZoomX),
                (int)Math.Round(constZoomY - coefZoomY * (r.Top)),
                (int)Math.Round(r.Width * coefZoomX),
                (int)Math.Round(r.Height * coefZoomY)
            );
            return ret;
        }

        private Rectangle PageScreenCoordinates(int pageIndex)
        {
            SizeF pagesize = _renderer.Document!.PageSizes[pageIndex];
            return _renderer.BoundsFromPdf(new PdfRectangle(pageIndex, new RectangleF(new PointF(0, 0), new SizeF(pagesize.Width, pagesize.Height))));
        }

        private static void DrawHandles(Graphics g, Rectangle r)
        {
            foreach (Point p in GetHandlePoints(r))
            {
                g.FillRectangle(Brushes.White, p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize);
                g.DrawRectangle(Pens.Black, p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize);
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
            InvalidatePageCacheForPage(_renderer.Page);

            Invalidate();
        }

        private void DeleteElement(Element el)
        {
            int pageNum = el.PageNumber;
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
            InvalidatePageCacheForPage(pageNum - 1);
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

            Element? el = GetElementAtScreenPoint(pt);
            if (el != null)
            {
                if (_selectionIds.Count == 1 && _selectionIds.Contains(el.Id))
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

            if (el != null)
            {
                Cursor = Cursors.SizeAll;
            }
            else
            {
                Cursor = Cursors.Default;
            }
            return;
        }

        // --- COORDINATE MATH ---

        private Rectangle GetPageBoundsOnScreen(int pageIndex)
        {

            SizeF pageSize = _renderer.Document!.PageSizes[pageIndex];
            SizeF clientSize = _renderer.ClientSize;

            double scale = _renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth => (clientSize.Width - 15) / pageSize.Width,
                PdfViewerZoomMode.FitHeight => (clientSize.Height - 15) / pageSize.Height,
                PdfViewerZoomMode.FitBest => Math.Min(clientSize.Width / pageSize.Width, clientSize.Height / pageSize.Height),
                _ => 1.0
            };

            scale = _renderer.Zoom * scale; //* 0.985;

            double renderW = pageSize.Width * scale;
            double renderH = pageSize.Height * scale;

            // Horizontal: center when the page is narrower than the overlay;
            // otherwise (wider), let scrolling handle it (offset 0).
            double offsetX = (int)Math.Max(0, (this.Width - renderW) / 2) + displX;

            // Vertical: TOP-ALIGN to match PdfRenderer behavior when page is shorter than viewport.
            // (This fixes the visual mismatch you saw when zoom < 100% in FitWidth.)

            double offsetY = (int)7.5;

            if (lastZoom != _renderer.Zoom)
            {
                //Debug.Print($"GetPageBoundsOnScreen: pageSize=({pageSize.Width},{pageSize.Height}), scale={scale}, render=({renderW},{renderH}), offset=({offsetX},{offsetY})");
                lastZoom = _renderer.Zoom;
            }
            Rectangle ret = new((int)Math.Round(offsetX), (int)Math.Round(offsetY), (int)Math.Round(renderW), (int)Math.Round(renderH));
            return ret;
        }

        private PointF ScreenToPdf(Point pt)
        {
            Rectangle pb = GetPageBoundsOnScreen(_renderer.Page);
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

        private Element? GetElementAtScreenPoint(Point screenPoint)
        {
            /*
            if (_renderer.Document == null) return null;


            screenPoint.Offset(this.Bounds.Left, this.Bounds.Top);
            // 1. Find the Page under the mouse
            // This loop is very fast (Max ~10-20 iterations even for large screens)
            int pageIdx = -1;
            Rectangle pageScreenRect = Rectangle.Empty;

            for (int i = 0; i < _renderer.Document.PageCount; i++)
            {
                // Use your existing helper that calls BoundsFromPdf
                Rectangle r = PageScreenCoordinates(i);
                if (r.Contains(screenPoint))
                {
                    pageIdx = i;
                    pageScreenRect = r;
                    break;
                }
            }

            */

            if (_renderer.Document == null) return null;
            int pageIdx = -1;
            Rectangle pageScreenRect = Rectangle.Empty;

            // 1. Check against Cached Visible Pages
            // Since _visiblePageBounds are calculated using BoundsFromPdf,
            // they are ALREADY in "Viewport Coordinates".
            // No translation/offset is needed.
            foreach (var kvp in _visiblePageBounds)
            {
                if (kvp.Value.Contains(screenPoint))
                {
                    pageIdx = kvp.Key;
                    pageScreenRect = kvp.Value;
                    break;
                }
            }


            // If mouse is in the gray gap, return nothing
            if (pageIdx == -1) return null;

            // 2. Convert Screen Point -> PDF Point
            SizeF pageSize = _renderer.Document.PageSizes[pageIdx];

            // Normalize coordinates (0..1)
            float normX = (float)(screenPoint.X - pageScreenRect.X) / pageScreenRect.Width;
            float normY = (float)(screenPoint.Y - pageScreenRect.Y) / pageScreenRect.Height;

            // Map to PDF Units
            float mousePdfX = normX * pageSize.Width;

            // Y-Axis Flip:
            // Screen Y=0 (Top) -> PDF Y=Height (Top)
            // Screen Y=1 (Bottom) -> PDF Y=0 (Bottom)
            float mousePdfY = (1.0f - normY) * pageSize.Height;

            // 3. Find the Element (Query)
            // We filter elements on this specific page.
            // LastOrDefault implies "Z-Order Top" (if drawn in order, last is on top).
            // Note: In PDF coords, Top > Bottom.
            return GetEntitiesForProcessing(pageIdx + 1)
                .LastOrDefault(el =>
                    mousePdfX >= el.Left &&
                    mousePdfX <= el.Right &&
                    mousePdfY <= el.Top &&
                    mousePdfY >= el.Bottom
                );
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
            return _template.SystemElements.FirstOrDefault(e => e.Id == id);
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

        public void SelectElement(Element? el)
        {
            SelectElement(el, false);
        }

        public void SelectElement(Element? el, bool triggerEvent)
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
                }
                // If we select a Child, make its PARENT the active section.
                else if (!string.IsNullOrEmpty(el.ParentId))
                {
                    ActiveSectionId = el.ParentId;
                }
            }
            else
            {
                // Deselect -> Reset Active Section? 
                // Optional: Keep active section to allow drawing multiple items in it.
                ActiveSectionId = null; 
            }
            if (triggerEvent)
                SelectionChanged?.Invoke(el);
            Invalidate();
        }

        // --- Events ---

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_renderer.Document == null) return;
            if (_visiblePageBounds.Count == 0) UpdateCacheAndRedraw();
/*
            if (this.Height != _renderer.DisplayRectangle.Height)
            {
                this.Height = _renderer.DisplayRectangle.Height;
            }
 */
            base.OnPaint(e);

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle clientRectangle = _renderer.ClientRectangle;

            //Rectangle firstPageRectangle = PageScreenCoordinates(0);
            
            for (int i = 0; i < _renderer.Document.PageCount; i++)
            {
                Rectangle pageRectangle = PageScreenCoordinates(i);
                if (pageRectangle.Y < clientRectangle.Height && pageRectangle.Bottom > 0)
                {
                    SizeF pageSize = _renderer.Document!.PageSizes[i];
                    PdfRectangle pdfRectangle = new(i, new RectangleF(new PointF(0, 0), new SizeF(pageSize.Width, pageSize.Height)));

                    constZoomY = pageRectangle.Height + scrDeltaY - _renderer.DisplayRectangle.Y + pageRectangle.Y;
                    coefZoomY = pageRectangle.Height / (pdfRectangle.Bounds.Height);

                    constZoomX = pageRectangle.X;
                    coefZoomX = pageRectangle.Width / pdfRectangle.Bounds.Width;

                    Color primary = Mode == EditorMode.Sections ? _colSection : _colElement;

                    IEnumerable<Element> elements = GetEntitiesForProcessing(i + 1);
                    foreach (Element el in elements)
                    {
                        Rectangle screenRect = PdfToScreen(el);
                        bool isSelected = _selectionIds.Contains(el.Id);

                        // 1. Determine Settings (Configuration Phase)
                        int alpha = isSelected ? 60 : 20;
                        float width = isSelected ? 2 : 1;

                        // 2. Create, Draw, and DISPOSE (using block handles Dispose automatically)
                        using (SolidBrush brush = new(Color.FromArgb(alpha, primary)))
                        using (Pen pen = new(primary, width))
                        {
                            // Apply dash style if needed
                            if (el.IsSystemContainer) pen.DashStyle = DashStyle.Dot;

                            g.FillRectangle(brush, screenRect);
                            g.DrawRectangle(pen, screenRect);
                        }

                        // 3. Draw Handles (Logic Phase)
                        // Kept separate because handles use their own internal pens/brushes
                        if (isSelected && _selectionIds.Count == 1)
                        {
                            DrawHandles(g, screenRect);
                        }
                    }
                }
            }
            
/*
            foreach (var kvp in _visiblePageBounds)
            {
                int pageIdx = kvp.Key;
                Rectangle pageRect = kvp.Value;

                if (!e.ClipRectangle.IntersectsWith(pageRect)) continue;

                IEnumerable<Element> elements = GetEntitiesForProcessing(pageIdx + 1);

                SizeF pageSize = _renderer.Document!.PageSizes[pageIdx];
                PdfRectangle pdfRectangle = new(pageIdx, new RectangleF(new PointF(0, 0), new SizeF(pageSize.Width, pageSize.Height)));

                constZoomY = pageRect.Height + scrDeltaY - _renderer.DisplayRectangle.Y + pageRect.Y;
                coefZoomY = pageRect.Height / (pdfRectangle.Bounds.Height);

                constZoomX = pageRect.X;
                coefZoomX = pageRect.Width / pdfRectangle.Bounds.Width;

                foreach (Element el in elements)
                {
                    Rectangle screenRect = PdfToScreen(el);


                    bool isSelected = _selectionIds.Contains(el.Id);

                    Color primary = Mode == EditorMode.Sections ? _colSection : _colElement;
                    if (el.IsSystemContainer) primary = _colSystem;

                    int alpha = isSelected ? 60 : 20;
                    float width = isSelected ? 2 : 1;

                    using (SolidBrush brush = new(Color.FromArgb(alpha, primary)))
                    using (Pen pen = new(primary, width))
                    {
                        if (el.IsSystemContainer) pen.DashStyle = DashStyle.Dot;
                        g.FillRectangle(brush, screenRect);
                        g.DrawRectangle(pen, screenRect);
                    }

                    if (isSelected && _selectionIds.Count == 1)
                    {
                        DrawHandles(g, screenRect);
                    }
                }
            }
*/
        }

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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_renderer.Document == null) return;

            // 1. Check Handles (Priority #1)
            // Only if exactly one element is selected
            if (_selectionIds.Count == 1)
            {
                string id = _selectionIds.First();
                Element? selected = FindVisibleElementById(id);

                if (selected != null)
                {
                    // We must convert THIS ONE element to screen space to check handles
                    // (Handles are 8x8 pixels on screen, they don't exist in PDF space)
                    Rectangle screenRect = PdfToScreen(selected);

                    // Assuming you have a helper GetHandleAt(screenRect, mousePoint)
                    HandleHit hit = HitTestHandles(screenRect, e.Location);

                    if (hit != HandleHit.None)
                    {
                        _activeHandle = hit;
                        _mouseState = MouseState.Resizing;
                        _dragStartScreen = e.Location;

                        // Cache geometry for Undo/Redo or Delta calculation
                        CaptureGeometrySnapshot();
                        return; // Stop here, we found our action
                    }
                }
            }

            // 2. Check Body / New Selection (Priority #2)
            // If we missed handles, check if we clicked an element body using the optimized Inverse Hit Test
            Element? clickedElement = GetElementAtScreenPoint(e.Location);

            if (clickedElement != null)
            {
                // Logic for selection (handling Ctrl key for multiselect)
                if (ModifierKeys.HasFlag(Keys.Control))
                {
                    if (_selectionIds.Contains(clickedElement.Id))
                        _selectionIds.Remove(clickedElement.Id);
                    else
                        _selectionIds.Add(clickedElement.Id);
                }
                else
                {
                    // Standard click: Select only this one
                    if (!_selectionIds.Contains(clickedElement.Id))
                    {
                        SelectElement(clickedElement, true);
                    }
                }

                // Setup for Dragging (Moving)
                _mouseState = MouseState.Dragging;
                _dragStartScreen = e.Location;
                CaptureGeometrySnapshot();

                Invalidate();
                return;
            }

            // 3. Background Click (Priority #3)
            // Clear selection or Start Creation Rectangle
            if (!ModifierKeys.HasFlag(Keys.Control))
            {
                SelectElement(null); // Deselect all
            }

            _mouseState = MouseState.Creating;
            _dragStartScreen = e.Location;
            _newlyCreatedElement = null; // Will be created on MouseUp or Drag
            Invalidate();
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
                    //TemplateChanged?.Invoke();
                }

                _mouseState = MouseState.Idle;
                _geometrySnapshot = null;
                _newlyCreatedElement = null;
                _activeHandle = HandleHit.None;
                Invalidate();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Unsubscribe renderer events to avoid keeping this control alive via event handlers.
/*
                _renderer.Resize -= Renderer_OnResize;
                _renderer.Scroll -= Renderer_OnScroll;
                _renderer.SizeChanged -= Renderer_OnSizeChanged;
*/
                // Clear large references
                _geometrySnapshot = null;
                _newlyCreatedElement = null;
            }

            base.Dispose(disposing);
        }
    }
}