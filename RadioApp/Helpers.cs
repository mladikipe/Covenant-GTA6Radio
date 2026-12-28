using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using static Covenant.RadioInstaller;
namespace Covenant {
 public partial class Shell {
        static TextBlock T(string s, double size = 14, Brush brush = null) => new TextBlock
        {
            Text = s,
            FontFamily=Signature.Face,
            FontWeight=size>=16 || size<=11?FontWeights.SemiBold:FontWeights.Normal,
            FontSize=size<=11?size+1:size,
            Foreground = brush ?? white,
            Margin = new Thickness(0, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        static StackPanel Row(params UIElement[] items)
        {
            var p = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            foreach (var i in items)
                p.Children.Add(i);
            return p;
        }

        static DockPanel Pair(UIElement left, UIElement right)
        {
            var p = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            p.Children.Add(right);
            p.Children.Add(left);
            return p;
        }

        static Border Box(UIElement child, int pad = 18, int radius = 18) => new Border
        {
            Child = child,
            CornerRadius = new CornerRadius(radius),
            Background = panel,
            Padding = new Thickness(pad),
            BorderBrush = B("#13FFFFFF"),
            BorderThickness = new Thickness(1)
        };
        static TEl Space<TEl>(TEl v, double l = 0, double t = 0, double r = 0, double b = 0)
            where TEl : FrameworkElement
        {
            v.Margin = new Thickness(l, t, r, b);
            return v;
        }

        static double Clamp(double x, double min, double max) => Math.Max(min, Math.Min(max, x));
        static StackPanel Col(params UIElement[] items)
        {
            var p = new StackPanel();
            foreach (var i in items)
                p.Children.Add(i);
            return p;
        }

        static Border Surface(UIElement child, Brush bg, int radius = 13, int padding = 0, Brush border = null)
        {
            var frame = Box(child, padding, radius);
            frame.Background = bg;
            frame.BorderBrush = border ?? clear;
            frame.BorderThickness = new Thickness(border == null ? 0 : 1);
            return frame;
        }
}}
