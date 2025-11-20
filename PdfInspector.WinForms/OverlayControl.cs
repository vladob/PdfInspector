using PdfInspector.Domain.Model;
using PdfiumViewer;
using System.Diagnostics;

namespace PdfInspector.WinForms
{
    public class OverlayControl : Control
    {
        private readonly PdfRenderer _renderer;
        private PdfTemplate _template = new();


        // elements cache
        private List<Element>? _cachedFlatList; 

        // ===== New: Modes & active section =====
        public enum EditorMode { Sections, Elements }
        public EditorMode Mode { get; set; } = EditorMode.Elements;

        // If set in Elements mode, only children of this Section are editable; others are shown but not selectable.
        public string? ActiveSectionId { get; set; }

        // Selection
        private readonly HashSet<string> _selectionIds = [];
        private Element? _primary;

        // Drag/resize state
        private HandleHit _activeHandle = HandleHit.None;
        private bool _dragging;
        private Point _dragStartScreen;
        private Dictionary<string, Element>? _geomSnapshot;

        // UI
        private const int HandlePx = 8;

        // THEME (kept from previous version)
        public enum Theme { Classic, Pastel, HighContrast }
        public Theme CurrentTheme { get; set; } = Theme.Classic;

        public event Action<Element?>? SelectionChanged; // null when multi or none
        public event Action? TemplateChanged;

        // Remember last edited/created section (for auto-activating)
        private string? _lastEditedSectionId;

        // Hybrid vs strict behavior for elements
        public bool AllowOrphanElements { get; set; } = true;

        // Debug helper
       
        double lastZoom = -1;

        public int displX = 0;
        public int displY = 0;
        //public double coefH = 1;
        //public double coefV = 1;

        // Helper to switch modes cleanly
        public void SetMode(EditorMode mode)
        {
            Mode = mode;
            if (Mode == EditorMode.Sections)
            {
                // editing containers, don't force an active section
                _selectionIds.Clear(); _primary = null;
                SelectionChanged?.Invoke(null);
            }
            else
            {
                // Elements mode: if we have sections and orphan elements are not allowed,
                // auto-select the last edited/created section (or the first one)
                List<Element> secs = GetSectionsOnCurrentPage();
                if (secs.Count > 0)
                {
                    Element pick = secs.FirstOrDefault(s => s.Id == _lastEditedSectionId) ?? secs.First();
                    SetActiveSection(pick.Id);
                }
            }
            Invalidate();
        }

        public OverlayControl(PdfRenderer renderer)
        {
            _renderer = renderer;

            _renderer.Margin = new Padding(0);

            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;

            MouseDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseUp += OnMouseUp;
            Resize += (_, __) => Invalidate();

            // track size/scroll/layout
            _renderer.Resize += (_, __) => SyncToRendererBounds();
            _renderer.Scroll += (_, __) => SyncToRendererBounds();
            _renderer.SizeChanged += (_, __) => SyncToRendererBounds();
            this.ParentChanged += (_, __) => SyncToRendererBounds();

            TabStop = true;
        }

        //public void SetDocument(PdfDocument doc) => Invalidate();
        public void SetDocument() => Invalidate();

        public void SetTemplate(PdfTemplate template)
        {
            _template = template ?? new PdfTemplate();
            _selectionIds.Clear(); _primary = null;
            SelectionChanged?.Invoke(null);
            Invalidate();
        }

        public IReadOnlyList<Element> SelectedEntities
        {
            get
            {
                int page = _renderer.Page + 1;
                return [.. _template.ForPage(page).Where(r => _selectionIds.Contains(r.Id))];
            }
        }

        // ===== Helpers for MainForm =====
        public List<Element> GetSectionsOnCurrentPage()
        {
            int page = _renderer.Page + 1;
            List<Element> sec = [.. _template.ForPage(page).Where(r => r.Type == ElementType.Section).OrderBy(r => r.Name)];
            return sec;
        }

        public void SetActiveSection(string? sectionId)
        {
            ActiveSectionId = sectionId;
            // Clear selection if it no longer fits the active section filter
            if (Mode == EditorMode.Elements && ActiveSectionId != null)
            {
                HashSet<string> allowed = [.. PageElementsFiltered().Select(r => r.Id)];
                if (_selectionIds.Any(id => !allowed.Contains(id)))
                {
                    _selectionIds.Clear(); _primary = null; SelectionChanged?.Invoke(null);
                }
            }
            Invalidate();
        }

        // Select programmatically (for outline)
        public void SelectById(string id, bool ensureActiveSectionForElements = true)
        {
            Element? r = _template.FindById(id);
            if (r == null) return;

            if (Mode == EditorMode.Elements && ensureActiveSectionForElements)
            {
                if (r.Type == ElementType.Section)
                    SetActiveSection(r.Id);
                else if (!string.IsNullOrEmpty(r.ParentId))
                    SetActiveSection(r.ParentId);
                // if r.ParentId is null (orphan), leave ActiveSection as-is
            }

            _selectionIds.Clear();
            _selectionIds.Add(id);
            _primary = r;
            SelectionChanged?.Invoke(_primary);
            Invalidate();
        }

        // ------------ Input ---------------------------------------------------

        protected override bool IsInputKey(Keys keyData) => true;

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_selectionIds.Count == 0) return;

            if (e.KeyCode == Keys.Delete)
            {
                List<Element> master = MasterListForCurrentPage();
                master.RemoveAll(r => _selectionIds.Contains(r.Id));
                _selectionIds.Clear(); _primary = null;
                SelectionChanged?.Invoke(null);
                TemplateChanged?.Invoke();
                Invalidate();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.D)
            {
                List<Element> master = MasterListForCurrentPage();
                List<Element> copies = [];
                foreach (Element r in SelectedEntities)
                {
                    Element copy = CloneRect(r);
                    OffsetAndRound(copy, 6, -6);
                    // EnsureUniqueName(master, copy);
                    EnsureUniqueNameScoped(master, copy);
                    master.Add(copy);
                    copies.Add(copy);
                }
                _selectionIds.Clear();
                foreach (Element c in copies) _selectionIds.Add(c.Id);
                _primary = copies.Count == 1 ? copies[0] : null;
                SelectionChanged?.Invoke(_primary);
                TemplateChanged?.Invoke();
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                _selectionIds.Clear(); _primary = null;
                SelectionChanged?.Invoke(null);
                Invalidate();
                e.Handled = true;
            }
        }

        private void OnMouseDown(object? sender, MouseEventArgs e)
        {
            if (_renderer.Document == null) return;
            Focus();

            (HandleHit hit, Element? hitRect) = HitTestFiltered(e.Location);

            // Multi-select (Shift-click)
            if ((ModifierKeys & Keys.Shift) == Keys.Shift)
            {
                if (hitRect != null)
                {
                    if (_selectionIds.Contains(hitRect.Id)) _selectionIds.Remove(hitRect.Id);
                    else _selectionIds.Add(hitRect.Id);

                    _primary = _selectionIds.Count == 1 ? SelectedEntities[0] : null;
                    SelectionChanged?.Invoke(_primary);
                    Invalidate();
                }
                return;
            }

            // Clicking an existing rect → select + start drag/resize
            if (hitRect != null)
            {
                if (Mode == EditorMode.Sections && hitRect.Type == ElementType.Section)
                    _lastEditedSectionId = hitRect.Id;

                if (!_selectionIds.Contains(hitRect.Id))
                {
                    _selectionIds.Clear();
                    _selectionIds.Add(hitRect.Id);
                }
                _primary = _selectionIds.Count == 1 ? hitRect : null;
                SelectionChanged?.Invoke(_primary);

                _activeHandle = hit;
                _dragging = hit != HandleHit.None;
                _dragStartScreen = e.Location;
                _geomSnapshot = SelectedEntities.DistinctBy(r => r.Id).ToDictionary(r => r.Id, r => CloneRect(r));

                Invalidate();
                return;
            }

            // Empty click: create a new entity depending on mode
            if (e.Button != MouseButtons.Left) return;

            int page = _renderer.Page + 1;
            PdfRect pdfPt = ScreenToPdf(new Rectangle(e.Location, new Size(1, 1)));

            // STRICT: in Elements mode with an active section and orphan elements disallowed,
            // refuse to start a new element outside the active section.
            if (Mode == EditorMode.Elements && !AllowOrphanElements && !string.IsNullOrEmpty(ActiveSectionId))
            {
                Element? sec = _template.FindById(ActiveSectionId!);
                if (sec != null)
                {
                    if (!(pdfPt.Left >= sec.Left && pdfPt.Left <= sec.Right &&
                          pdfPt.Bottom >= sec.Bottom && pdfPt.Bottom <= sec.Top))
                    {
                        // Outside active section → ignore click
                        return;
                    }
                }
            }

            ElementType newType = Mode == EditorMode.Sections ? ElementType.Section : ElementType.Placeholder;

            Element rNew = new()
            {
                Left = pdfPt.Left,
                Right = pdfPt.Left + 1,
                Bottom = pdfPt.Bottom - 1,
                Top = pdfPt.Bottom,
                Name = newType.ToString(),
                Type = newType,
                PageNumber = _renderer.Page + 1
            };

            if (newType == ElementType.Section)
            {
                _lastEditedSectionId = rNew.Id;
            }

            RoundToInt(rNew);

            // If we’re in strict Elements mode with an active section, clamp new rect to section
            if (Mode == EditorMode.Elements && !AllowOrphanElements && !string.IsNullOrEmpty(ActiveSectionId))
            {
                Element? sec = _template.FindById(ActiveSectionId!);
                if (sec != null)
                    ClampToSection(rNew, sec);
            }


            List<Element> master = MasterListForCurrentPage();
            // EnsureUniqueName(master, rNew);
            EnsureUniqueNameScoped(master, rNew);
            if (Mode == EditorMode.Elements && ActiveSectionId != null)
                rNew.ParentId = ActiveSectionId;
            master.Add(rNew);

            _selectionIds.Clear();
            _selectionIds.Add(rNew.Id);
            _primary = rNew; SelectionChanged?.Invoke(_primary);

            _activeHandle = HandleHit.SE;
            _dragging = true;
            _dragStartScreen = e.Location;
            _geomSnapshot = new Dictionary<string, Element> { [rNew.Id] = CloneRect(rNew) };

            TemplateChanged?.Invoke();
            Invalidate();
        }

        private void OnMouseMove(object? sender, MouseEventArgs e)
        {
            if (_renderer.Document == null) return;

            if (_dragging && _geomSnapshot != null && _selectionIds.Count > 0)
            {
                if (_activeHandle == HandleHit.Move || _selectionIds.Count > 1)
                    ApplyGroupMove(_geomSnapshot, _selectionIds, _dragStartScreen, e.Location);
                else
                {
                    string id = _selectionIds.First();
                    Element start = _geomSnapshot[id];
                    //var target = SelectedEntities.First(r => r.Id == id);
                    Element? target = _template.FindById(id);
                    if (target == null) return;


                    ApplyDragResize(target, start, _activeHandle, _dragStartScreen, e.Location);

                    // Keep new elements inside the active section while drawing
                    if (Mode == EditorMode.Elements)
                    {
                        Element? activeSec = GetActiveSection();
                        // BrandNew == true means we're in the very first draw/resize after creation
                        if (activeSec != null && target.BrandNew)
                        {
                            ClampToSection(target, activeSec);
                        }
                    }
                }

                TemplateChanged?.Invoke();
                Invalidate();
                return;
            }

            // cursor feedback
            //(HandleHit hit, Element? hitRect) = HitTestFiltered(e.Location);
            (HandleHit hit, Element? hitRect) = HitTestFiltered(e.Location);
            Cursor = hit switch
            {
                HandleHit.Move => Cursors.SizeAll,
                HandleHit.N or HandleHit.S => Cursors.SizeNS,
                HandleHit.E or HandleHit.W => Cursors.SizeWE,
                HandleHit.NE or HandleHit.SW => Cursors.SizeNESW,
                HandleHit.NW or HandleHit.SE => Cursors.SizeNWSE,
                _ => Cursors.Default
            };
        }

        private void OnMouseUp(object? sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                _activeHandle = HandleHit.None;
                _geomSnapshot = null;

                // Round all selected to integers
                foreach (Element r in SelectedEntities) RoundToInt(r);
                if (_primary == null)
                    return;

                if (_primary.BrandNew && (_primary.Width < _template.MinimalWidthNewItem || _primary.Height < _template.MinimalHeightNewItem))
                {
                    // Tiny new rect → delete
                    List<Element> master = MasterListForCurrentPage();
                    master.RemoveAll(r => r.Id == _primary.Id);
                    _selectionIds.Clear(); _primary = null;
                    SelectionChanged?.Invoke(null);
                }
                else if (_primary.BrandNew)
                {
                    // First time edit → clear flag
                    _primary.BrandNew = false;
                }

                // Auto-parent only in Elements mode (Sections mode edits containers)
                if (Mode == EditorMode.Elements)
                    AutoAssignParents();

                TemplateChanged?.Invoke();

                if (Mode == EditorMode.Elements && !string.IsNullOrEmpty(ActiveSectionId))
                {
                    HashSet<string> allowed = [.. PageElementsFiltered().Select(r => r.Id)];
                    if (_selectionIds.RemoveWhere(id => !allowed.Contains(id)) > 0)
                    {
                        _primary = _selectionIds.Count == 1 ? _template.FindById(_selectionIds.First()) : null;
                        SelectionChanged?.Invoke(_primary);
                    }
                }
                Invalidate();
            }
        }

        // ------------ Drawing -------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_renderer.Document == null) return;

            int page = _renderer.Page + 1;
            List<Element> all = _template.ForPage(page);

            if (Mode == EditorMode.Sections)
            {
                foreach (Element? sec in all.Where(r => r.Type == ElementType.Section))
                {
                    bool selected = _selectionIds.Contains(sec.Id);
                    DrawEntity(e.Graphics, sec, selected, drawHandles: selected && _selectionIds.Count == 1);
                }
                return;
            }

            // Elements mode
            // 1) Draw non-selectable section outlines
            foreach (Element? sec in all.Where(r => r.Type == ElementType.Section))
            {
                Rectangle rect = PdfToScreen(sec);
                using Pen thin = new(Color.Gray, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                e.Graphics.DrawRectangle(thin, rect);
                using Font font = new(FontFamily.GenericSansSerif, 8f);
                //e.Graphics.DrawString($"Section: {sec.Name}", font, Brushes.DimGray, rect.Left + 3, rect.Top + 3);
            }

            // 2) Dim outside active section (if any)
            if (!string.IsNullOrEmpty(ActiveSectionId))
            {
                Element? active = all.FirstOrDefault(x => x.Id == ActiveSectionId && x.Type == ElementType.Section);
                if (active != null)
                    DrawDimMaskOutside(e.Graphics, PdfToScreen(active));
            }

            // 3) Draw/select editable elements
            foreach (Element el in PageElementsFiltered())
            {
                bool selected = _selectionIds.Contains(el.Id);
                DrawEntity(e.Graphics, el, selected, drawHandles: selected && _selectionIds.Count == 1);
            }
        }

        private void DrawDimMaskOutside(Graphics g, Rectangle inner)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            using SolidBrush mask = new(Color.FromArgb(96, Color.Black));
            // top
            g.FillRectangle(mask, new Rectangle(pb.Left, pb.Top, pb.Width, inner.Top - pb.Top));
            // bottom
            g.FillRectangle(mask, new Rectangle(pb.Left, inner.Bottom, pb.Width, pb.Bottom - inner.Bottom));
            // left
            g.FillRectangle(mask, new Rectangle(pb.Left, inner.Top, inner.Left - pb.Left, inner.Height));
            // right
            g.FillRectangle(mask, new Rectangle(inner.Right, inner.Top, pb.Right - inner.Right, inner.Height));
        }

        private IEnumerable<Element> PageElementsFiltered()
        {
            int page = _renderer.Page + 1;
            List<Element> all = _template.ForPage(page);
            IEnumerable<Element> elems = all.Where(r => r.Type != ElementType.Section);
            if (!string.IsNullOrEmpty(ActiveSectionId))
                elems = elems.Where(r => r.ParentId == ActiveSectionId);
            return elems;
        }

        private void DrawEntity(Graphics g, Element r, bool selected, bool drawHandles)
        {
            Rectangle rect = PdfToScreen(r);
            (Color fillCol, Pen strokePen) = ColorsFor(r.Type, selected);

            using SolidBrush fill = new(Color.FromArgb(selected ? 96 : 64, fillCol));

            g.FillRectangle(fill, rect);
            g.DrawRectangle(strokePen, rect);

            if (drawHandles) DrawHandles(g, rect);
        }

        private (Color fill, Pen stroke) ColorsFor(ElementType t, bool selected)
        {
            if (CurrentTheme == Theme.Pastel)
            {
                return t switch
                {
                    ElementType.Section => (Color.MediumPurple, new Pen(Color.MediumPurple, selected ? 2f : 1.5f)),
                    ElementType.Table => (Color.MediumTurquoise, new Pen(Color.MediumTurquoise, selected ? 2f : 1.5f)),
                    ElementType.Placeholder => (Color.ForestGreen, new Pen(Color.ForestGreen, selected ? 2f : 1.5f)),
                    ElementType.Value => (Color.DodgerBlue, new Pen(Color.DodgerBlue, selected ? 2f : 1.5f)),
                    ElementType.MultilineValue => (Color.SteelBlue, new Pen(Color.SteelBlue, selected ? 2f : 1.5f)),
                    ElementType.ColumnHeader => (Color.OrangeRed, new Pen(Color.OrangeRed, selected ? 2f : 1.5f)),
                    ElementType.Column => (Color.DarkOrange, new Pen(Color.DarkOrange, selected ? 2f : 1.5f)),
                    ElementType.MultilineColumn => (Color.Sienna, new Pen(Color.Sienna, selected ? 2f : 1.5f)),
                    ElementType.VerticalLine => (Color.ForestGreen, new Pen(Color.ForestGreen, selected ? 2f : 1.5f)),
                    ElementType.HorizontalLine => (Color.DodgerBlue, new Pen(Color.DodgerBlue, selected ? 2f : 1.5f)),
                    _ => (Color.Gray, Pens.Gray)
                };
            }
            if (CurrentTheme == Theme.HighContrast)
                return (Color.Yellow, new Pen(Color.Black, selected ? 2.5f : 2f));

            // Classic
            return t switch
            {
                ElementType.Section => (Color.RoyalBlue, new Pen(Color.RoyalBlue, selected ? 2f : 1.5f)),
                ElementType.Table => (Color.MediumOrchid, new Pen(Color.MediumOrchid, selected ? 2f : 1.5f)),
                ElementType.Placeholder => (Color.LimeGreen, new Pen(Color.LimeGreen, selected ? 2f : 1.5f)),
                ElementType.Value => (Color.DeepSkyBlue, new Pen(Color.DeepSkyBlue, selected ? 2f : 1.5f)),
                ElementType.MultilineValue => (Color.SlateBlue, new Pen(Color.SlateBlue, selected ? 2f : 1.5f)),
                ElementType.ColumnHeader => (Color.OrangeRed, new Pen(Color.OrangeRed, selected ? 2f : 1.5f)),
                ElementType.Column => (Color.DarkOrange, new Pen(Color.DarkOrange, selected ? 2f : 1.5f)),
                ElementType.MultilineColumn => (Color.Chocolate, new Pen(Color.Chocolate, selected ? 2f : 1.5f)),
                ElementType.VerticalLine => (Color.LimeGreen, new Pen(Color.LimeGreen, selected ? 2f : 1.5f)),
                ElementType.HorizontalLine => (Color.DeepSkyBlue, new Pen(Color.DeepSkyBlue, selected ? 2f : 1.5f)),
                _ => (Color.Gray, Pens.Gray)
            };
        }

        private static void DrawHandles(Graphics g, Rectangle r)
        {
            foreach (Point p in HandlePoints(r))
                g.FillRectangle(Brushes.DeepSkyBlue, new Rectangle(p.X - HandlePx / 2, p.Y - HandlePx / 2, HandlePx, HandlePx));
        }

        // ------------ Hit testing & manipulation -----------------------------

        private enum HandleHit { None, Move, N, S, E, W, NE, NW, SE, SW }

        private (HandleHit hit, Element? rect) HitTestFiltered(Point screenPt)
        {
            int page = _renderer.Page + 1;
            List<Element> all = _template.ForPage(page);

            IEnumerable<Element> candidates;
            if (Mode == EditorMode.Sections)
                candidates = all.Where(r => r.Type == ElementType.Section);
            else
            {
                candidates = PageElementsFiltered();
            }

            foreach (Element? r in candidates.AsEnumerable().Reverse())
            {
                Rectangle rect = PdfToScreen(r);

                // Allow handles only for single selection (same UX as before)
                Point[] points = [.. HandlePoints(rect)];
                if (_selectionIds.Count <= 1)
                {
                    if (Near(screenPt, points[0])) return (HandleHit.NW, r);
                    if (Near(screenPt, points[1])) return (HandleHit.N, r);
                    if (Near(screenPt, points[2])) return (HandleHit.NE, r);
                    if (Near(screenPt, points[3])) return (HandleHit.W, r);
                    if (Near(screenPt, points[4])) return (HandleHit.E, r);
                    if (Near(screenPt, points[5])) return (HandleHit.SW, r);
                    if (Near(screenPt, points[6])) return (HandleHit.S, r);
                    if (Near(screenPt, points[7])) return (HandleHit.SE, r);
                }

                if (rect.Contains(screenPt)) return (HandleHit.Move, r);
            }
            return (HandleHit.None, null);
        }

        private static bool Near(Point p, Point c)
            => Math.Abs(p.X - c.X) <= HandlePx && Math.Abs(p.Y - c.Y) <= HandlePx;

        private static IEnumerable<Point> HandlePoints(Rectangle r)
        {
            yield return new Point(r.Left, r.Top);                  // NW
            yield return new Point(r.Left + r.Width / 2, r.Top);    // N
            yield return new Point(r.Right, r.Top);                 // NE
            yield return new Point(r.Left, r.Top + r.Height / 2);   // W
            yield return new Point(r.Right, r.Top + r.Height / 2);  // E
            yield return new Point(r.Left, r.Bottom);               // SW
            yield return new Point(r.Left + r.Width / 2, r.Bottom); // S
            yield return new Point(r.Right, r.Bottom);              // SE
        }

        private void ApplyGroupMove(Dictionary<string, Element> snapshot, HashSet<string> ids, Point startScr, Point curScr)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            float dxPdf = (float)((curScr.X - startScr.X) / (double)pb.Width * pageSize.Width);
            float dyPdf = (float)(-(curScr.Y - startScr.Y) / (double)pb.Height * pageSize.Height);

            foreach (string id in ids)
            {
                Element start = snapshot[id];
                //var target = SelectedEntities.First(r => r.Id == id);
                Element? target = _template.FindById(id);
                if (target == null) continue;

                target.Left = start.Left + dxPdf;
                target.Right = start.Right + dxPdf;
                target.Top = start.Top + dyPdf;
                target.Bottom = start.Bottom + dyPdf;

                // Keep items inside the active section while moving a group
                if (Mode == EditorMode.Elements && !string.IsNullOrEmpty(ActiveSectionId))
                {
                    Element? sec = GetSectionById(ActiveSectionId!);
                    if (sec != null && (target.ParentId == sec.Id || target.BrandNew))
                        ClampToSection(target, sec);
                }
            }
        }

        private void ApplyDragResize(Element target, Element start, HandleHit handle, Point startScr, Point curScr)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];
            float dxPdf = (float)((curScr.X - startScr.X) / (double)pb.Width * pageSize.Width);
            float dyPdf = (float)(-(curScr.Y - startScr.Y) / (double)pb.Height * pageSize.Height);

            float L = start.Left, R = start.Right, T = start.Top, B = start.Bottom;

            switch (handle)
            {
                case HandleHit.Move: L += dxPdf; R += dxPdf; T += dyPdf; B += dyPdf; break;
                case HandleHit.N: T += dyPdf; break;
                case HandleHit.S: B += dyPdf; break;
                case HandleHit.E: R += dxPdf; break;
                case HandleHit.W: L += dxPdf; break;
                case HandleHit.NE: T += dyPdf; R += dxPdf; break;
                case HandleHit.NW: T += dyPdf; L += dxPdf; break;
                case HandleHit.SE: B += dyPdf; R += dxPdf; break;
                case HandleHit.SW: B += dyPdf; L += dxPdf; break;
            }

            target.Left = Math.Min(L, R);
            target.Right = Math.Max(L, R);
            target.Bottom = Math.Min(B, T);
            target.Top = Math.Max(B, T);

            // Keep items inside the active section while editing (resize or move)
            if (Mode == EditorMode.Elements && !string.IsNullOrEmpty(ActiveSectionId))
            {
                Element? sec = GetSectionById(ActiveSectionId!);
                if (sec != null)
                {
                    // Clamp if this is the section’s child, or it’s a brand-new element being created
                    if (target.ParentId == sec.Id || target.BrandNew)
                        ClampToSection(target, sec);
                }
            }

        }

        private static Element CloneRect(Element r) =>
            new()
            {
                Left = r.Left,
                Right = r.Right,
                Top = r.Top,
                Bottom = r.Bottom,
                Name = r.Name,
                Type = r.Type,
                ParentId = r.ParentId,
                Props = new ElementProps
                {
                    Justification = r.Props.Justification,
                    Regex = r.Props.Regex,
                    ParseType = r.Props.ParseType,
                    ColumnIndex = r.Props.ColumnIndex
                },
                PageNumber = r.PageNumber
            };

        // ------------ Rounding, parenting, naming ----------------------------

        private static void RoundToInt(Element r)
        {
            r.Left = (float)Math.Round(r.Left, 1);
            r.Right = (float)Math.Round(r.Right, 1);
            r.Top = (float)Math.Round(r.Top, 1);
            r.Bottom = (float)Math.Round(r.Bottom, 1);
            // if (r.Props.Baseline.HasValue) r.Props.Baseline = (float)Math.Round(r.Props.Baseline.Value);
        }

        private static void OffsetAndRound(Element r, int dx, int dy)
        {
            r.Left += dx; r.Right += dx;
            r.Top += dy; r.Bottom += dy;
            RoundToInt(r);
        }

        private static void EnsureUniqueNameScoped(List<Element> pageList, Element r)
        {
            // Sections: unique among sections on this page
            if (r.Type == ElementType.Section)
            {
                string baseName = string.IsNullOrWhiteSpace(r.Name) ? "Section" : r.Name.Trim();
                string candidate = baseName; int i = 1;
                while (pageList.Any(x => !ReferenceEquals(x, r) && x.Type == ElementType.Section &&
                                         string.Equals(x.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                    candidate = $"{baseName}_{++i}";
                r.Name = candidate;
                return;
            }

            // Inside a Table: unique among siblings with the SAME ParentId (columns/headers)
            // Inside a Section: unique among siblings with the SAME ParentId (placeholders/values)
            string baseName2 = string.IsNullOrWhiteSpace(r.Name) ? r.Type.ToString() : r.Name.Trim();
            string parentId = r.ParentId ?? "__PAGE__ORPHANS__";
            string candidate2 = baseName2; int j = 1;

            while (pageList.Any(x => !ReferenceEquals(x, r) &&
                                     (x.ParentId ?? "__PAGE__ORPHANS__") == parentId &&
                                     string.Equals(x.Name, candidate2, StringComparison.OrdinalIgnoreCase)))
                candidate2 = $"{baseName2}_{++j}";

            r.Name = candidate2;
        }

        private void AutoAssignParents(Element? only = null)
        {
            int page = _renderer.Page + 1;
            List<Element> list = _template.ForPage(page);

            List<Element> containers = [.. list.Where(r => r.Type is ElementType.Section or ElementType.Table)];

            List<Element> targets = [.. list.Where(r => r.Type != ElementType.Section && r.Type != ElementType.Table && r.ParentId is null)];

            foreach (Element? child in targets)
            {
                Element? containing = containers
                    .Where(c => c.Contains(child))
                    .OrderBy(c => c.Width * c.Height)
                    .FirstOrDefault();

                if (containing != null)
                {
                    child.ParentId = containing.Id;
                    child.ParentName = containing?.Name;
                }
            }
        }

        // ------------ Mapping helpers (page bounds) --------------------------

        private List<Element> MasterListForCurrentPage()
        {
            int page = _renderer.Page + 1;
            return _template.ForPage(page); // the actual backing list used by painting
        }

        private Rectangle GetPageBoundsOnScreen()
        {

            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];
            /*
            double scaleOrg = _renderer.ZoomMode switch
            {
                PdfViewerZoomMode.FitWidth => _renderer.ClientSize.Width / pageSize.Width,
                PdfViewerZoomMode.FitHeight => _renderer.ClientSize.Height / pageSize.Height,
                PdfViewerZoomMode.FitBest => Math.Min(_renderer.ClientSize.Width / pageSize.Width,_renderer.ClientSize.Height / pageSize.Height),_ => 1.0
            };
            */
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

        private PdfRect ScreenToPdf(Rectangle screenRect)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            float nx1 = (screenRect.Left - pb.Left) / (float)pb.Width;
            float ny1 = (screenRect.Top - pb.Top) / (float)pb.Height;
            float nx2 = (screenRect.Right - pb.Left) / (float)pb.Width;
            float ny2 = (screenRect.Bottom - pb.Top) / (float)pb.Height;

            float left = nx1 * pageSize.Width;
            float right = nx2 * pageSize.Width;
            float top = (1 - ny1) * pageSize.Height;
            float bottom = (1 - ny2) * pageSize.Height;

            return new PdfRect(left, bottom, right - left, top - bottom);
        }

        private Rectangle PdfToScreen(Element r)
        {
            Rectangle pb = GetPageBoundsOnScreen();
            SizeF pageSize = _renderer.Document!.PageSizes[_renderer.Page];

            float nx1 = r.Left / pageSize.Width;
            float nx2 = r.Right / pageSize.Width;
            float ny1 = 1 - (r.Top / pageSize.Height);
            float ny2 = 1 - (r.Bottom / pageSize.Height);

            int x1 = (int)Math.Round(pb.Left + nx1 * pb.Width,1);
            int x2 = (int)Math.Round(pb.Left + nx2 * pb.Width,1);
            int y1 = (int)Math.Round(pb.Top + ny1 * pb.Height,1);
            int y2 = (int)Math.Round(pb.Top + ny2 * pb.Height,1);

            return Rectangle.FromLTRB(x1, y1, x2, y2);
        }

        private static void ClampToSection(Element r, Element sec)
        {
            // clamp coordinates to be within the section bounds
            r.Left = Math.Max(sec.Left, Math.Min(r.Left, sec.Right));
            r.Right = Math.Max(sec.Left, Math.Min(r.Right, sec.Right));
            r.Bottom = Math.Max(sec.Bottom, Math.Min(r.Bottom, sec.Top));
            r.Top = Math.Max(sec.Bottom, Math.Min(r.Top, sec.Top));

            // normalize
            r.Left = Math.Min(r.Left, r.Right);
            r.Right = Math.Max(r.Left, r.Right);
            r.Bottom = Math.Min(r.Bottom, r.Top);
            r.Top = Math.Max(r.Bottom, r.Top);
        }

        public List<Element> GetAllOnCurrentPageOld()
        {
            int page = _renderer.Page + 1;
            return _template.ForPage(page);
        }
        public List<Element> GetAllOnCurrentPage()
        {
            if (_template == null) return new List<Element>();

            // 1. Get the structured data from the Page object
            var page = _template.GetPage(_renderer.Page + 1);

            // 2. Flatten it for the Overlay
            var flatList = new List<Element>();
            if (page.Elements != null)
            {
                FlattenRecursive(page.Elements, flatList);
            }

            return flatList;
        }

        /// <summary>
        /// Recursively traverses the element tree and adds everything to a flat list.
        /// This ensures children are drawn ON TOP of parents (Z-Order).
        /// </summary>
        private void FlattenRecursive(IEnumerable<Element> elements, List<Element> target)
        {
            foreach (var el in elements)
            {
                // Add the parent first
                target.Add(el);

                // Then add children (so they appear "above" the parent in the list)
                if (el.Children != null && el.Children.Count > 0)
                {
                    FlattenRecursive(el.Children, target);
                }
            }
        }

        public Element? GetSectionById(string id)
        {
            int page = _renderer.Page + 1;
            return _template.ForPage(page).FirstOrDefault(x => x.Id == id && x.Type == ElementType.Section);
        }

        private Element? GetActiveSection()
        {
            if (string.IsNullOrEmpty(ActiveSectionId)) return null;
            return _template.FindById(ActiveSectionId!);
        }

        // in OverlayControl class
        private void SyncToRendererBounds()
        {
            // match the scrollable (virtual) area
            this.Bounds = _renderer.DisplayRectangle;
            // stay transparent and on top
            this.BackColor = Color.Transparent;
            this.BringToFront();
        }
    }
}
