using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lifestream.Client.Tests;
using Lifestream.Desktop.Controls;

namespace Lifestream.Desktop.Tests;

/// <summary>
/// 2.2 "Ruby": <see cref="Icon"/> draws Microsoft Fluent UI System Icons (MIT), generated into Controls/IconData.cs by tools/icons/generate-icon-data.py from
/// the SVGs saved in tools/icons/fluent and the kind-to-icon map tools/icons/fluent-map.json (docs/design-system.md 4.2).
/// </summary>
public sealed class IconTests
{
    private static readonly IconKind[] Kinds = Enum.GetValues<IconKind>().Where(k => k != IconKind.None).ToArray();

    [Fact]
    public void EveryKind_HasARegularAndAFilledDrawing_OnThe24Grid_ThatParseToNonEmptyBoundsInsideTheGrid()
    {
        var problems = StaHost.Run(() =>
        {
            var found = new List<string>();
            foreach (var kind in Kinds)
            {
                if (!IconData.All.TryGetValue(kind, out var arts) || arts.Length == 0 || arts[^1].Grid != 24)
                {
                    found.Add($"{kind}: no 24 px drawing");
                    continue;
                }

                if (!arts.Select(a => a.Grid).SequenceEqual(arts.Select(a => a.Grid).Order()) || arts.Any(a => a.Grid is not (16 or 20 or 24)))
                {
                    found.Add($"{kind}: grids {string.Join(",", arts.Select(a => a.Grid))} are not 16/20/24, smallest first");
                }

                foreach (var art in arts)
                {
                    foreach (var (variant, data) in new[] { ("regular", art.Regular), ("filled", art.Filled) })
                    {
                        var bounds = Geometry.Parse(data).Bounds;
                        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
                        {
                            found.Add($"{kind} {art.Grid} {variant}: empty");
                        }
                        else if (bounds.Left < -0.01 || bounds.Top < -0.01 || bounds.Right > art.Grid + 0.01 || bounds.Bottom > art.Grid + 0.01)
                        {
                            found.Add($"{kind} {art.Grid} {variant}: {bounds} leaves the 0..{art.Grid} box");
                        }
                    }

                    if (art.Regular == art.Filled)
                    {
                        found.Add($"{kind} {art.Grid}: the filled drawing is the regular one");
                    }
                }
            }

            return found;
        });

        Assert.Empty(problems);
    }

    [Fact]
    public void GeometryOf_IsFrozen_AndTheSameObjectEachTime()
    {
        var (frozen, same, nonZero) = StaHost.Run(() =>
        {
            var a = Icon.GeometryOf(IconKind.Drop);
            var filled = Icon.GeometryOf(IconKind.Drop, 16, filled: true);
            return (a.IsFrozen && filled.IsFrozen, ReferenceEquals(a, Icon.GeometryOf(IconKind.Drop)), PathGeometry.CreateFromGeometry(a).FillRule == FillRule.Nonzero);
        });

        Assert.True(frozen);
        Assert.True(same, "the geometry is parsed again on every call: it must be cached per kind");
        Assert.True(nonZero, "Fluent paths fill non-zero (the SVG default); even-odd punches holes into overlapping parts");
    }

    [Theory]
    [InlineData(13, 16)]
    [InlineData(14, 16)]
    [InlineData(16, 16)]
    [InlineData(18, 20)]
    [InlineData(20, 20)]
    [InlineData(32, 24)]
    public void Size_PicksTheSmallestFluentGridThatIsAtLeastAsLarge(double size, int grid)
    {
        Assert.Equal(grid, Icon.GridFor(IconKind.Home, size)); // home exists on 16, 20 and 24
        Assert.Equal(size <= 20 ? 20 : 24, Icon.GridFor(IconKind.Donor, size)); // person_heart has no 16 px drawing: 16 uses its 20
    }

    [Fact]
    public void Icon_DrawsInItsForeground_InsideItsBox_AtEverySizeTheAppUses_AndFilledDrawsMoreInk()
    {
        var results = StaHost.Run(() =>
        {
            var rows = new List<(double Size, int Regular, int Filled, bool Outside, bool RightColour)>();
            foreach (var size in new[] { 16.0, 18, 20, 32 })
            {
                var (regular, outsideA, colourA) = Ink(new Icon { Kind = IconKind.Home, Size = size, Foreground = Brushes.Red }, size);
                var (filled, outsideB, _) = Ink(new Icon { Kind = IconKind.Home, Size = size, Foreground = Brushes.Red, IsFilled = true }, size);
                rows.Add((size, regular, filled, outsideA || outsideB, colourA));
            }

            return rows;
        });

        foreach (var r in results)
        {
            Assert.True(r.Regular > r.Size, $"{r.Size}: the regular home icon drew {r.Regular} pixels");
            Assert.True(r.Filled > r.Regular * 1.3, $"{r.Size}: filled {r.Filled} pixels is not clearly heavier than regular {r.Regular}");
            Assert.False(r.Outside, $"{r.Size}: ink outside the icon's box");
            Assert.True(r.RightColour, $"{r.Size}: the ink is not the Foreground colour");
        }
    }

    [Fact]
    public void Icon_IsDecoration_HiddenFromAutomation_NotFocusable_NotHitTestable()
    {
        var (control, content, focusable, hit) = StaHost.Run(() =>
        {
            var icon = new Icon { Kind = IconKind.Search };
            var peer = UIElementAutomationPeer.CreatePeerForElement(icon);
            return (peer.IsControlElement(), peer.IsContentElement(), icon.Focusable, icon.IsHitTestVisible);
        });

        Assert.False(control);
        Assert.False(content);
        Assert.False(focusable);
        Assert.False(hit);
    }

    [Fact]
    public void TheMap_TheSavedSvgs_AndTheLicence_MatchTheGeneratedData()
    {
        var folder = RepoPaths.Find("tools/icons");
        using var map = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "fluent-map.json")));
        var version = $"{map.RootElement.GetProperty("package").GetString()}@{map.RootElement.GetProperty("version").GetString()}";
        Assert.Equal(IconData.Version, version);
        var kinds = map.RootElement.GetProperty("kinds").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        Assert.Equal(Kinds.Select(k => k.ToString()).Order(), kinds.Keys.Order());
        foreach (var kind in Kinds)
        {
            var name = kinds[kind.ToString()];
            Assert.Equal(name, IconData.FluentName[kind]);
            foreach (var art in IconData.All[kind])
            {
                foreach (var variant in new[] { "regular", "filled" })
                {
                    Assert.True(File.Exists(Path.Combine(folder, "fluent", $"{name}_{art.Grid}_{variant}.svg")), $"{kind}: {name}_{art.Grid}_{variant}.svg is not saved");
                }
            }
        }

        var licence = File.ReadAllText(Path.Combine(folder, "fluent", "LICENSE"));
        Assert.Contains("MIT License", licence, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) 2020 Microsoft Corporation", licence, StringComparison.Ordinal);
        Assert.Contains("tools/icons/fluent/LICENSE", File.ReadAllText(RepoPaths.Find("tools/icons/README.md")), StringComparison.Ordinal);
    }

    /// <summary>Counts the pixels an icon inks when centred in a box twice its size, whether any fall outside its own box, and whether the ink is its red.</summary>
    private static (int Ink, bool Outside, bool Red) Ink(Icon icon, double size)
    {
        var box = (int)size * 2;
        var offset = (int)size / 2;
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(offset, offset, 0, 0);
        var host = new System.Windows.Controls.Grid { Width = box, Height = box, Children = { icon } };
        host.Measure(new Size(box, box));
        host.Arrange(new Rect(0, 0, box, box));
        host.UpdateLayout();
        var bitmap = new RenderTargetBitmap(box, box, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        var pixels = new byte[box * box * 4];
        bitmap.CopyPixels(pixels, box * 4, 0);
        var ink = 0;
        var outside = false;
        var red = true;
        for (var y = 0; y < box; y++)
        {
            for (var x = 0; x < box; x++)
            {
                var i = ((y * box) + x) * 4;
                var alpha = pixels[i + 3];
                if (alpha < 64)
                {
                    continue;
                }

                ink++;
                outside |= x < offset || y < offset || x >= offset + size || y >= offset + size;
                red &= pixels[i + 2] >= alpha - 2 && pixels[i + 1] < 8 && pixels[i] < 8; // premultiplied BGRA: pure red keeps R equal to alpha
            }
        }

        return (ink, outside, red);
    }
}
