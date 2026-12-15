using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CampusMidnight
{
    // one row of a list card (like the WinForms ListCard items)
    class ItemSpec
    {
        public string Title = "", Sub = "", Right = "", RightFg = "T2", Badge = "", BadgeBg = "AccSoft", BadgeFg = "AccText", Lead = "", Icon = "";
        public Color? Strip;
        public Color? RightColor;
        public Action Click;
        public bool Dim, Bold = true, Dot, Header, SubHeader;
        public string Comment = "";                 // a short note shown to the right of the title, in a chat bubble card (assignment comments)
        public string SubTail = "", SubTailFg = "Bad";   // a coloured last part of the second line (for example "Late")
        public string Glyph = "\uE787";            // the icon on a Header band (calendar by default)
        public bool Arrow;                          // a chevron at the far right edge
        public double Indent;                       // moves the row to the right (rows under a category)
        public string FileExt = "";                 // draws a small file icon with this label (PDF, DOC...)
        public Color FileColor = Colors.Gray;
    }

    static class PageKit
    {
        public static UIElement ListCard(string heading, string empty, List<ItemSpec> items)
        {
            StackPanel col = new StackPanel();
            if (!string.IsNullOrEmpty(heading))
            {
                TextBlock h = UI.Text(heading.ToUpperInvariant(), 11.5, "T3", true);
                h.Margin = new Thickness(2, 0, 0, 8);
                col.Children.Add(h);
            }
            if (items.Count == 0 && !string.IsNullOrEmpty(empty))
            {
                TextBlock e = UI.Wrap(empty, 13.5, "T3");
                e.Margin = new Thickness(2, 6, 0, 6);
                col.Children.Add(e);
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].SubHeader)
                {
                    // a category inside a school year: a small marker and an indented, quieter label
                    StackPanel sp = new StackPanel();
                    sp.Orientation = Orientation.Horizontal;
                    sp.Margin = new Thickness(14, 12, 0, 2);
                    // a little tag glyph in front of the category name
                    TextBlock mk = new TextBlock();
                    mk.Text = "\uE8EC";
                    mk.FontFamily = new FontFamily("Segoe MDL2 Assets");
                    mk.FontSize = 11;
                    mk.Margin = new Thickness(0, 1, 7, 0);
                    mk.VerticalAlignment = VerticalAlignment.Center;
                    mk.SetResourceReference(TextBlock.ForegroundProperty, "AccText");
                    sp.Children.Add(mk);
                    sp.Children.Add(UI.Text(items[i].Title.ToUpperInvariant(), 11, "T2", true));
                    col.Children.Add(sp);
                    continue;
                }
                if (items[i].Header)
                {
                    // a top-level group (a day, a school year): a soft band with an icon
                    Grid hg = UI.Cols(0, 1);
                    TextBlock fg0 = new TextBlock();
                    fg0.Text = items[i].Glyph;
                    fg0.FontFamily = new FontFamily("Segoe MDL2 Assets");
                    fg0.FontSize = 15;
                    fg0.VerticalAlignment = VerticalAlignment.Center;
                    fg0.Margin = new Thickness(0, 0, 10, 0);
                    fg0.SetResourceReference(TextBlock.ForegroundProperty, "AccText");
                    UI.At(hg, fg0, 0);
                    UI.At(hg, UI.Text(items[i].Title, 14, "T1", true), 1);
                    Border hb = new Border();
                    hb.CornerRadius = new CornerRadius(10);
                    hb.Padding = new Thickness(12, 9, 12, 9);
                    hb.Margin = new Thickness(0, i == 0 ? 0 : 16, 0, 4);
                    hb.SetResourceReference(Border.BackgroundProperty, "Bg3");
                    hb.Child = hg;
                    col.Children.Add(hb);
                    continue;
                }
                if (i > 0 && !items[i - 1].Header && !items[i - 1].SubHeader) col.Children.Add(Line());
                col.Children.Add(Row(items[i]));
            }
            return UI.Card(col, 18);
        }

        static Border Line()
        {
            return UI.HairLine(1, 1);
        }

        public static UIElement Row(ItemSpec it)
        {
            Grid g = UI.Cols(0, 1, 0, 0, 0);
            g.Margin = new Thickness(it.Indent, 7, 0, 7);
            int c = 0;
            if (it.Strip.HasValue)
            {
                Border s = new Border();
                s.Width = 4; s.CornerRadius = new CornerRadius(2);
                s.Background = new SolidColorBrush(it.Strip.Value);
                s.Margin = new Thickness(0, 2, 12, 2);
                UI.At(g, s, 0);
            }
            else if (it.FileExt.Length > 0)
            {
                // a page with a folded corner in the colour of the file type, with the label centred on it
                Color fc = it.FileColor;
                Grid fi = new Grid();
                fi.Width = 36; fi.Height = 44;
                fi.SnapsToDevicePixels = false;
                System.Windows.Shapes.Path pg = new System.Windows.Shapes.Path();
                pg.Data = Geometry.Parse("M5,0.5 H22 L35.5,14 V39 A4.5,4.5 0 0 1 31,43.5 H5 A4.5,4.5 0 0 1 0.5,39 V5 A4.5,4.5 0 0 1 5,0.5 Z");
                pg.Fill = new SolidColorBrush(Color.FromArgb(34, fc.R, fc.G, fc.B));
                pg.Stroke = new SolidColorBrush(Color.FromArgb(150, fc.R, fc.G, fc.B));
                pg.StrokeThickness = 1.4;
                pg.StrokeLineJoin = PenLineJoin.Round;
                fi.Children.Add(pg);
                System.Windows.Shapes.Path fold = new System.Windows.Shapes.Path();
                fold.Data = Geometry.Parse("M22,0.5 V9.5 A4.5,4.5 0 0 0 26.5,14 H35.5");
                fold.Stroke = new SolidColorBrush(Color.FromArgb(150, fc.R, fc.G, fc.B));
                fold.StrokeThickness = 1.4;
                fold.StrokeLineJoin = PenLineJoin.Round;
                fold.Fill = Brushes.Transparent;
                fi.Children.Add(fold);
                TextBlock ft = new TextBlock();
                ft.Text = it.FileExt;
                ft.FontSize = it.FileExt.Length > 3 ? 9 : 10.5;
                ft.FontWeight = FontWeights.Bold;
                ft.Foreground = new SolidColorBrush(fc);
                ft.HorizontalAlignment = HorizontalAlignment.Center;
                ft.VerticalAlignment = VerticalAlignment.Center;
                ft.Margin = new Thickness(0, 12, 0, 0);
                fi.Children.Add(ft);
                fi.LayoutTransform = new ScaleTransform(0.74, 0.74);   // the same drawing, just smaller
                fi.VerticalAlignment = VerticalAlignment.Center;
                fi.Margin = new Thickness(0, 0, 12, 0);
                UI.At(g, fi, 0);
            }
            else if (it.Lead.Length > 0 || it.Icon.Length > 0)
            {
                Border l = new Border();
                l.Width = 34; l.Height = 34; l.CornerRadius = new CornerRadius(9);
                l.SetResourceReference(Border.BackgroundProperty, "AccSoft");
                TextBlock lt = UI.Text(it.Icon.Length > 0 ? it.Icon : it.Lead, it.Icon.Length > 0 ? 16 : 13, "AccText", true);
                if (it.Icon.Length > 0) lt.FontFamily = new FontFamily("Segoe MDL2 Assets");
                lt.HorizontalAlignment = HorizontalAlignment.Center;
                lt.VerticalAlignment = VerticalAlignment.Center;
                l.Child = lt;
                l.Margin = new Thickness(0, 0, 12, 0);
                UI.At(g, l, 0);
            }
            else if (it.Dot)
            {
                Border dt = new Border();
                dt.Width = 9; dt.Height = 9; dt.CornerRadius = new CornerRadius(5);
                dt.SetResourceReference(Border.BackgroundProperty, "Acc");
                dt.Margin = new Thickness(0, 0, 12, 0);
                dt.VerticalAlignment = VerticalAlignment.Center;
                UI.At(g, dt, 0);
            }
            StackPanel mid = new StackPanel();
            mid.VerticalAlignment = VerticalAlignment.Center;
            TextBlock ttl = UI.Text(it.Title, 14, it.Dim ? "T3" : "T1", it.Bold && !it.Dim);
            mid.Children.Add(ttl);
            if (it.Sub.Length > 0 || it.SubTail.Length > 0)
            {
                TextBlock st = UI.Text(it.Sub, 12, "T3", false);
                if (it.SubTail.Length > 0)
                {
                    System.Windows.Documents.Run tail = new System.Windows.Documents.Run(it.SubTail);
                    tail.FontWeight = FontWeights.SemiBold;
                    tail.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, it.SubTailFg);
                    st.Inlines.Add(tail);
                }
                mid.Children.Add(st);
            }
            UI.At(g, mid, 1);
            if (it.Badge.Length > 0 || it.Comment.Length > 0)
            {
                // the comment's card sits in the right-hand part of the row, centred up and down like the grade, and is cut short when it is long
                StackPanel rc = new StackPanel();
                rc.Orientation = Orientation.Horizontal;
                rc.VerticalAlignment = VerticalAlignment.Center;
                if (it.Comment.Length > 0)
                {
                    Border cm = new Border();
                    cm.CornerRadius = new CornerRadius(7);
                    cm.Padding = new Thickness(7, 3, 8, 4);
                    cm.Margin = new Thickness(10, 0, 0, 0);
                    cm.MaxWidth = 230;
                    cm.VerticalAlignment = VerticalAlignment.Center;
                    cm.SetResourceReference(Border.BackgroundProperty, "Bg4");
                    StackPanel cs = new StackPanel();
                    cs.Orientation = Orientation.Horizontal;
                    TextBlock bub = new TextBlock();
                    bub.Text = "\uE8BD";
                    bub.FontFamily = new FontFamily("Segoe MDL2 Assets");
                    bub.FontSize = 11;
                    bub.VerticalAlignment = VerticalAlignment.Center;
                    bub.Margin = new Thickness(0, 1, 6, 0);
                    bub.SetResourceReference(TextBlock.ForegroundProperty, "T3");
                    cs.Children.Add(bub);
                    TextBlock ct = UI.Text(it.Comment, 11.5, "T2", false);
                    ct.FontStyle = FontStyles.Italic;
                    ct.TextTrimming = TextTrimming.CharacterEllipsis;
                    ct.MaxWidth = 185;
                    cs.Children.Add(ct);
                    cm.Child = cs;
                    cm.ToolTip = it.Comment;
                    rc.Children.Add(cm);
                }
                if (it.Badge.Length > 0)
                {
                    Border ch = UI.Chip(it.Badge, it.BadgeBg, it.BadgeFg);
                    ch.VerticalAlignment = VerticalAlignment.Center;
                    ch.Margin = new Thickness(10, 0, 0, 0);
                    rc.Children.Add(ch);
                }
                UI.At(g, rc, 2);
            }
            if (it.Right.Length > 0)
            {
                TextBlock r = UI.Text(it.Right, 13.5, it.RightFg, true);
                if (it.RightColor.HasValue) r.Foreground = new SolidColorBrush(it.RightColor.Value);
                r.VerticalAlignment = VerticalAlignment.Center;
                r.Margin = new Thickness(12, 0, 0, 0);
                r.TextTrimming = TextTrimming.None;
                UI.At(g, r, 3);
            }
            if (it.Arrow)
            {
                TextBlock ar = new TextBlock();
                ar.Text = "\uE76C";
                ar.FontFamily = new FontFamily("Segoe MDL2 Assets");
                ar.FontSize = 12;
                ar.VerticalAlignment = VerticalAlignment.Center;
                ar.Margin = new Thickness(12, 0, 2, 0);
                ar.SetResourceReference(TextBlock.ForegroundProperty, "T3");
                UI.At(g, ar, 4);
            }
            Border wrap = new Border();
            wrap.CornerRadius = new CornerRadius(9);
            wrap.Padding = new Thickness(6, 0, 6, 0);
            wrap.Background = Brushes.Transparent;
            wrap.Child = g;
            if (it.Click != null)
            {
                wrap.Cursor = Cursors.Hand;
                Action go = it.Click;
                wrap.MouseEnter += delegate { wrap.SetResourceReference(Border.BackgroundProperty, "Bg3"); };
                wrap.MouseLeave += delegate { wrap.Background = Brushes.Transparent; };
                wrap.MouseLeftButtonUp += delegate { go(); };
            }
            return wrap;
        }

        // a stat tile: big number, caption, optional progress ring
        public static UIElement Tile(string big, Color? bigColor, string label, double? ring)
        {
            Grid g = UI.Cols(1, 0);
            StackPanel p = new StackPanel();
            p.VerticalAlignment = VerticalAlignment.Center;
            TextBlock b = UI.Text(big, 28, "T1", true);
            if (bigColor.HasValue) b.Foreground = new SolidColorBrush(bigColor.Value);
            p.Children.Add(b);
            TextBlock l = UI.Wrap(label, 12.5, "T2");
            l.Margin = new Thickness(0, 3, 0, 0);
            p.Children.Add(l);
            UI.At(g, p, 0);
            if (ring.HasValue)
            {
                RingMeter r = new RingMeter();
                r.Width = 52; r.Height = 52; r.Thickness = 6; r.Margin = new Thickness(10, 0, 0, 0);
                r.Frac = ring.Value / 100.0;
                r.Fill = bigColor.HasValue ? bigColor.Value : Theme.Acc;
                r.Text = Math.Round(ring.Value) + "%";
                r.TextSize = 12;
                UI.At(g, r, 1);
            }
            Border card = UI.Card(g, 20);
            card.MinHeight = 100;
            return card;
        }

        // tiles in a row (4 wide when there is room, otherwise 2)
        public static UIElement TileRow(int width, params UIElement[] tiles)
        {
            System.Windows.Controls.Primitives.UniformGrid ug = new System.Windows.Controls.Primitives.UniformGrid();
            ug.Columns = width >= 900 ? 4 : 2;
            foreach (UIElement t in tiles) { ((FrameworkElement)t).Margin = new Thickness(0, 0, 16, 16); ug.Children.Add(t); }
            ug.Margin = new Thickness(0, 0, -16, 0);
            return ug;
        }

        // two cards side by side when wide, stacked when narrow
        public static UIElement Pair(int width, UIElement a, UIElement b)
        {
            if (width >= 860)
            {
                Grid g = UI.Cols(1, 1);
                ((FrameworkElement)a).Margin = new Thickness(0, 0, 8, 16);
                ((FrameworkElement)b).Margin = new Thickness(8, 0, 0, 16);
                UI.At(g, a, 0); UI.At(g, b, 1);
                return g;
            }
            StackPanel p = new StackPanel();
            ((FrameworkElement)a).Margin = new Thickness(0, 0, 0, 16);
            ((FrameworkElement)b).Margin = new Thickness(0, 0, 0, 16);
            p.Children.Add(a); p.Children.Add(b);
            return p;
        }

        public static UIElement Notice(string text, bool bad)
        {
            TextBlock t = UI.Wrap(text, 13.5, bad ? "Bad" : "T2");
            Border b = UI.Card(t, 16);
            b.SetResourceReference(Border.BackgroundProperty, bad ? "BadSoft" : "Bg3");
            b.Margin = new Thickness(0, 0, 0, 16);
            return b;
        }

        public static TextBlock Section(string text)
        {
            TextBlock t = UI.Text(text, 17, "T1", true);
            t.Margin = new Thickness(0, 22, 0, 12);
            return t;
        }
    }

    // a circular progress ring with optional text in the middle
    sealed class RingMeter : FrameworkElement
    {
        public double Frac, Thickness = 8, TextSize = 14, BigSize = 0;
        public Color Fill = Colors.White;
        public string Text = "", SubText = "";

        public static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(RingMeter),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        bool intro, introStarted;

        public RingMeter()
        {
            bool wantIntro = UI.Intro;
            Loaded += delegate
            {
                if (introStarted || !wantIntro) return;
                introStarted = true;
                intro = true;
                DoubleAnimation a = new DoubleAnimation(0, Frac, TimeSpan.FromMilliseconds(900));
                a.BeginTime = TimeSpan.FromMilliseconds(150);
                a.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                a.Completed += delegate { intro = false; InvalidateVisual(); };
                BeginAnimation(ShownProperty, a);
            };
        }

        protected override void OnRender(DrawingContext dc)
        {
            double d = Math.Min(ActualWidth, ActualHeight);
            double r = (d - Thickness) / 2;
            Point c = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Theme.Bg4), Thickness), c, r, r);
            double f = Math.Max(0, Math.Min(1, intro ? (double)GetValue(ShownProperty) : Frac));
            if (f > 0.004)
            {
                Color fc = Fill;
                if (Theme.Current == "Christmas" && (Fill == Theme.Acc || Fill == Theme.AccText)) fc = Theme.Acc2;   // the ring uses the other Christmas colour
                Pen arc = new Pen(new SolidColorBrush(fc), Thickness);
                arc.StartLineCap = PenLineCap.Round; arc.EndLineCap = PenLineCap.Round;
                if (f >= 0.999) dc.DrawEllipse(null, arc, c, r, r);
                else
                {
                    double a = f * 2 * Math.PI;
                    Point p0 = new Point(c.X, c.Y - r);
                    Point p1 = new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
                    StreamGeometry sg = new StreamGeometry();
                    using (StreamGeometryContext ctx = sg.Open())
                    {
                        ctx.BeginFigure(p0, false, false);
                        ctx.ArcTo(p1, new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise, true, false);
                    }
                    sg.Freeze();
                    dc.DrawGeometry(null, arc, sg);
                }
            }
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (Text.Length > 0)
            {
                double big = BigSize > 0 ? BigSize : TextSize;
                FormattedText ft = new FormattedText(Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI Semibold"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), big, new SolidColorBrush(Theme.T1), dpi);
                double y = c.Y - ft.Height / 2 - (SubText.Length > 0 ? 9 : 0);
                dc.DrawText(ft, new Point(c.X - ft.Width / 2, y));
                if (SubText.Length > 0)
                {
                    FormattedText st = new FormattedText(SubText, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12.5, new SolidColorBrush(Theme.T2), dpi);
                    dc.DrawText(st, new Point(c.X - st.Width / 2, y + ft.Height));
                }
            }
        }
    }
}
