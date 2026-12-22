using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace CampusMidnight
{
    // The main window has no title bar: the app reaches the top edge, the empty parts of the top strip drag the window, and
    // Minimize, Maximize and Close sit in the top right corner.
    sealed partial class MainWindow
    {
        public const double CaptionH = 52;      // the height of the top bar, before zoom
        const double CaptionButtonW = 38;   // the same square as the app's own top bar buttons

        Grid windowHost;
        StackPanel captionButtons;
        TextBlock maxGlyph;

        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

        // called once from the constructor, with the grid that holds everything
        void InitChrome(Grid host)
        {
            windowHost = host;
            captionButtons = CaptionPanel();
            captionButtons.HorizontalAlignment = HorizontalAlignment.Right;
            captionButtons.VerticalAlignment = VerticalAlignment.Top;
            captionButtons.LayoutTransform = zoomT;
            host.Children.Insert(1, captionButtons);    // above the pages, under the snow
            StateChanged += delegate { ApplyChrome(); };
            SourceInitialized += delegate { ApplyChrome(); };
            ApplyChrome();
        }

        StackPanel CaptionPanel()
        {
            StackPanel p = new StackPanel();
            p.Orientation = Orientation.Horizontal;
            TextBlock g;
            p.Children.Add(CaptionButton("\uE921", "Minimize", false, delegate { SystemCommands.MinimizeWindow(this); }, out g));
            p.Children.Add(CaptionButton("\uE922", "Maximize", false, delegate
            {
                if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
                else SystemCommands.MaximizeWindow(this);
            }, out maxGlyph));
            p.Children.Add(CaptionButton("\uE8BB", "Close", true, delegate { Close(); }, out g));
            return p;
        }

        Border CaptionButton(string glyph, string name, bool close, Action go, out TextBlock icon)
        {
            TextBlock t = new TextBlock();
            t.Text = glyph;
            t.FontFamily = new FontFamily("Segoe MDL2 Assets");
            t.FontSize = 12;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.SetResourceReference(TextBlock.ForegroundProperty, "T1");
            icon = t;
            Border b = new Border();
            b.Width = CaptionButtonW; b.Height = 38;
            b.CornerRadius = new CornerRadius(9);
            b.Margin = new Thickness(2, (CaptionH - 38) / 2, close ? 8 : 0, 0);   // centred in the top bar
            b.Background = Brushes.Transparent;
            b.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Child = t;
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.MouseEnter += delegate
            {
                if (close) { b.Background = new SolidColorBrush(Color.FromRgb(196, 43, 28)); t.Foreground = Brushes.White; }
                else b.SetResourceReference(Border.BackgroundProperty, "Bg3");
            };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
                t.SetResourceReference(TextBlock.ForegroundProperty, "T1");
            };
            b.MouseLeftButtonUp += delegate { go(); };
            return b;
        }

        // full screen has no frame at all; otherwise a frame that can be resized, with the drag strip as tall as the top bar
        void ApplyChrome()
        {
            if (windowHost == null) return;
            if (fsOn)
            {
                WindowChrome.SetWindowChrome(this, null);
                windowHost.Margin = new Thickness(0);
                if (captionButtons != null) captionButtons.Visibility = Visibility.Collapsed;
                return;
            }
            WindowChrome wc = new WindowChrome();
            wc.CaptionHeight = CaptionH * cfg.Zoom - 6;     // the top 6 px resize the window
            wc.ResizeBorderThickness = new Thickness(6);
            wc.GlassFrameThickness = new Thickness(0, 0, 0, 1);   // keeps the window shadow
            wc.CornerRadius = new CornerRadius(0);
            wc.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(this, wc);
            captionButtons.Visibility = Visibility.Visible;
            bool max = WindowState == WindowState.Maximized;
            if (maxGlyph != null)
            {
                maxGlyph.Text = max ? "\uE923" : "\uE922";
                ((FrameworkElement)maxGlyph.Parent).ToolTip = max ? "Restore" : "Maximize";
            }
            // a maximized window reaches past the screen by its frame: keep the content inside
            double edge = 0;
            if (max)
            {
                double dpi = 1;
                try { dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; } catch (Exception) { }
                edge = (GetSystemMetrics(32) + GetSystemMetrics(92)) / Math.Max(1, dpi);    // frame plus padding
            }
            windowHost.Margin = new Thickness(edge);
        }

        // a control that sits in the top strip and must be clickable there
        static void Clickable(UIElement e)
        {
            if (e != null) WindowChrome.SetIsHitTestVisibleInChrome((IInputElement)e, true);
        }
    }
}
