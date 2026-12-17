using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace OyeClicky;

public enum CompanionState { Idle, Listening, Thinking, Speaking, Executing, Drawing, Error }

/// <summary>
/// Liquid-Glass WinUI 3 visual components, translucent cards, state orb, and capability badges.
/// </summary>
internal static class LiquidGlass
{
    public static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    public static SolidColorBrush Hex(string hex, byte alpha = 255) => new(Color.FromArgb(
        alpha,
        Convert.ToByte(hex.Substring(1, 2), 16),
        Convert.ToByte(hex.Substring(3, 2), 16),
        Convert.ToByte(hex.Substring(5, 2), 16)));

    public static Border Card(UIElement content, Thickness? padding = null, string? accentHex = null) => new() {
        Background = Brush(38, 255, 255, 255),
        BorderBrush = accentHex != null ? Hex(accentHex, 140) : Brush(68, 255, 255, 255),
        BorderThickness = new(1),
        CornerRadius = new(14),
        Padding = padding ?? new Thickness(12, 10, 12, 10),
        Child = content
    };

    public static Border Pill(string text, string accentHex = "#40E9FF") => new() {
        Background = Hex(accentHex, 34),
        BorderBrush = Hex(accentHex, 110),
        BorderThickness = new(1),
        CornerRadius = new(10),
        Padding = new(8, 2, 8, 3),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Hex(accentHex)
        }
    };

    public static StackPanel SectionHeader(string title, string? subtitle = null)
    {
        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(new TextBlock {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold
        });
        if (!string.IsNullOrWhiteSpace(subtitle)) {
            panel.Children.Add(new TextBlock {
                Text = subtitle,
                FontSize = 11.5,
                Opacity = 0.72,
                TextWrapping = TextWrapping.Wrap
            });
        }
        return panel;
    }

    public static (Grid Orb, Ellipse Core, Ellipse Halo) CreateOrb()
    {
        var halo = new Ellipse {
            Width = 34, Height = 34,
            Stroke = Hex("#40E9FF", 130),
            StrokeThickness = 2,
            Fill = Hex("#40E9FF", 24)
        };
        var core = new Ellipse {
            Width = 18, Height = 18,
            Fill = Hex("#40E9FF", 230),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var grid = new Grid {
            Width = 36, Height = 36,
            Children = { halo, core }
        };
        return (grid, core, halo);
    }

    public static string StateColor(CompanionState state) => state switch {
        CompanionState.Listening => "#49F093",
        CompanionState.Thinking => "#79A9FF",
        CompanionState.Speaking => "#40E9FF",
        CompanionState.Executing => "#FFF068",
        CompanionState.Drawing => "#C588FF",
        CompanionState.Error => "#FF6687",
        _ => "#62DCCB"
    };
}
