using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using DndAi.Core.Dice;
using Rotation = DndAi.Core.Dice.Rotation;

namespace DndAi.App.Views;

/// <summary>
/// The tray's dice as 3D solids (Core's <see cref="DieSolid"/>): they spin and hop while the tray rolls and land on what fell,
/// the number facing the player and upright, a little tilted as if on a table. A natural 20 turns gold, a natural 1 darkens and
/// a die that does not count is faint. Shown instead of the flat faces with the visual effects and «Dados en 3D» on, and only
/// for dice that can show what fell (<c>DiceTrayViewModel.CanShowSolids</c>).
/// </summary>
public sealed class Dice3DView : UserControl
{
    public static readonly DependencyProperty FacesProperty = DependencyProperty.Register(nameof(Faces), typeof(IReadOnlyList<DieFace>),
        typeof(Dice3DView), new PropertyMetadata(null, (d, _) => ((Dice3DView)d).OnFacesChanged()));

    public static readonly DependencyProperty IsRollingProperty = DependencyProperty.Register(nameof(IsRolling), typeof(bool),
        typeof(Dice3DView), new PropertyMetadata(false, (d, _) => ((Dice3DView)d).OnRollingChanged()));

    public IReadOnlyList<DieFace>? Faces
    {
        get => (IReadOnlyList<DieFace>?)GetValue(FacesProperty);
        set => SetValue(FacesProperty, value);
    }

    public bool IsRolling
    {
        get => (bool)GetValue(IsRollingProperty);
        set => SetValue(IsRollingProperty, value);
    }

    // The camera's horizontal angle; the dice are laid out this far apart (each is 2 across).
    private const double FieldOfView = 28;
    private const double Spacing = 2.4;
    // How far the die leans back, so the faces under the number show, as on a table (a d4 more, or it looks flat).
    private const double Tilt = 24;
    private const double TiltD4 = 36;
    private const double RowHeight = 84;

    private enum Look
    {
        Plain,
        Faint,
        Critical,
        Fumble,
    }

    private sealed class Die(int sides, Look look, ModelVisual3D visual, MatrixTransform3D rest, AxisAngleRotation3D spin,
        TranslateTransform3D hop, TranslateTransform3D place)
    {
        public int Sides { get; } = sides;
        public Look Look { get; set; } = look;
        public int Number { get; set; }
        public ModelVisual3D Visual { get; } = visual;
        public MatrixTransform3D Rest { get; } = rest;
        public AxisAngleRotation3D Spin { get; } = spin;
        public TranslateTransform3D Hop { get; } = hop;
        public TranslateTransform3D Place { get; } = place;
    }

    private readonly PerspectiveCamera _camera = new()
    {
        FieldOfView = FieldOfView,
        LookDirection = new Vector3D(0, 0, -1),
        UpDirection = new Vector3D(0, 1, 0),
        Position = new Point3D(0, 0, 12),
    };
    private readonly Viewport3D _viewport = new() { ClipToBounds = true, IsHitTestVisible = false };
    private readonly List<Die> _dice = [];
    private readonly Random _random = new();
    private bool _tumbling;

    public Dice3DView()
    {
        Height = RowHeight;
        Focusable = false;
        IsHitTestVisible = false;
        _viewport.Camera = _camera;
        _viewport.Children.Add(new ModelVisual3D { Content = Lights() });
        Content = _viewport;
        SizeChanged += (_, _) => Lay();
        // Hidden (the effects off, a d100) or gone: nothing spins; shown again, the dice show what the tray shows now.
        IsVisibleChanged += (_, _) => Sync(animate: false);
        Unloaded += (_, _) => StopTumbling();
    }

    private static Model3DGroup Lights()
    {
        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(Color.FromRgb(0x6C, 0x66, 0x5C)));
        // Candlelight from the upper left, and a faint fill from the other side.
        lights.Children.Add(new DirectionalLight(Color.FromRgb(0xEA, 0xE0, 0xCC), new Vector3D(0.45, -0.6, -1)));
        lights.Children.Add(new DirectionalLight(Color.FromRgb(0x38, 0x33, 0x2D), new Vector3D(-0.6, 0.35, -0.7)));
        lights.Freeze();
        return lights;
    }

    private void OnFacesChanged()
    {
        if (!IsVisible)
            return;
        if (IsRolling)
        {
            // While tumbling the faces flash by: only a different set of dice (advantage brings a second d20) changes anything.
            if (Rebuild())
                Tumble();
            return;
        }
        Sync(animate: true);
    }

    private void OnRollingChanged()
    {
        if (!IsVisible)
            return;
        if (IsRolling)
        {
            Rebuild();
            Tumble();
        }
        else
        {
            Sync(animate: true);
        }
    }

    /// <summary>The dice as the tray has them now: made again if they changed, each on its number and in its look.</summary>
    private void Sync(bool animate)
    {
        if (!IsVisible)
        {
            StopTumbling();
            return;
        }
        var rebuilt = Rebuild();
        if (IsRolling)
        {
            Tumble();
            return;
        }
        var faces = Faces ?? [];
        // Dice that were tumbling always land, also on the number they showed before.
        var tumbled = _tumbling;
        StopTumbling();
        for (var i = 0; i < _dice.Count && i < faces.Count; i++)
        {
            var die = _dice[i];
            var look = LookOf(faces[i]);
            if (look != die.Look)
            {
                die.Look = look;
                die.Visual.Content = ModelOf(die.Sides, look);
            }
            if (!int.TryParse(faces[i].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                || number < 1 || number > die.Sides)
                continue;
            var changed = rebuilt || tumbled || number != die.Number;
            die.Number = number;
            Land(die, number, animate && changed);
        }
    }

    /// <summary>Makes the dice again when their number or kinds changed; true when it did.</summary>
    private bool Rebuild()
    {
        var faces = Faces ?? [];
        if (faces.Count == _dice.Count && faces.Select(f => f.Sides).SequenceEqual(_dice.Select(d => d.Sides)))
            return false;
        foreach (var die in _dice)
            _viewport.Children.Remove(die.Visual);
        _dice.Clear();
        foreach (var face in faces)
        {
            if (DieSolid.For(face.Sides) is null)
                continue;
            var look = LookOf(face);
            var rest = new MatrixTransform3D();
            var spin = new AxisAngleRotation3D(RandomAxis(), 0);
            var hop = new TranslateTransform3D();
            var place = new TranslateTransform3D();
            var transform = new Transform3DGroup();
            transform.Children.Add(rest);
            transform.Children.Add(new RotateTransform3D(spin));
            transform.Children.Add(hop);
            transform.Children.Add(place);
            var visual = new ModelVisual3D { Content = ModelOf(face.Sides, look), Transform = transform };
            _viewport.Children.Add(visual);
            _dice.Add(new Die(face.Sides, look, visual, rest, spin, hop, place));
        }
        Height = _dice.Count > 5 ? RowHeight * 1.6 : RowHeight;
        Lay();
        return true;
    }

    /// <summary>One row of up to five dice, else two; the camera backs off until they all fit.</summary>
    private void Lay()
    {
        var count = _dice.Count;
        if (count == 0 || ActualWidth <= 0 || ActualHeight <= 0)
            return;
        var rows = count > 5 ? 2 : 1;
        var perRow = (int)Math.Ceiling(count / (double)rows);
        for (var i = 0; i < count; i++)
        {
            var row = i / perRow;
            var inRow = Math.Min(perRow, count - row * perRow);
            var column = i % perRow;
            _dice[i].Place.OffsetX = (column - (inRow - 1) / 2.0) * Spacing;
            _dice[i].Place.OffsetY = rows == 1 ? 0 : row == 0 ? Spacing / 2 : -Spacing / 2;
        }
        var tan = Math.Tan(FieldOfView * Math.PI / 360);
        var aspect = ActualWidth / ActualHeight;
        var distance = Math.Max(perRow * Spacing, rows * Spacing * aspect) * 1.05 / (2 * tan);
        _camera.Position = new Point3D(0, 0, distance + 1);
    }

    private void Tumble()
    {
        _tumbling = true;
        foreach (var die in _dice)
        {
            die.Spin.Axis = RandomAxis();
            die.Spin.BeginAnimation(AxisAngleRotation3D.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(_random.Next(240, 360))) { RepeatBehavior = RepeatBehavior.Forever });
            die.Hop.BeginAnimation(TranslateTransform3D.OffsetZProperty,
                new DoubleAnimation(0, 1.4, TimeSpan.FromMilliseconds(_random.Next(150, 210)))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                });
        }
    }

    private void StopTumbling()
    {
        if (!_tumbling)
            return;
        _tumbling = false;
        foreach (var die in _dice)
        {
            die.Spin.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
            die.Hop.BeginAnimation(TranslateTransform3D.OffsetZProperty, null);
        }
    }

    /// <summary>The die comes to rest on <paramref name="number"/>: it rolls a last turn and a half, slowing down, and bounces.</summary>
    private void Land(Die die, int number, bool animate)
    {
        var solid = DieSolid.For(die.Sides)!;
        var rest = solid.Resting(number)
            .Then(Rotation.About(Vec3.UnitZ, _random.Next(-8, 9)))
            .Then(Rotation.About(Vec3.UnitX, die.Sides == 4 ? -TiltD4 : -Tilt));
        die.Rest.Matrix = MatrixOf(rest);
        if (!animate)
        {
            die.Spin.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
            die.Spin.Angle = 0;
            die.Hop.BeginAnimation(TranslateTransform3D.OffsetZProperty, null);
            die.Hop.OffsetZ = 0;
            return;
        }
        var time = TimeSpan.FromMilliseconds(_random.Next(560, 700));
        die.Spin.Axis = RandomAxis();
        die.Spin.BeginAnimation(AxisAngleRotation3D.AngleProperty,
            new DoubleAnimation(360 + _random.Next(90, 270), 0, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        die.Hop.BeginAnimation(TranslateTransform3D.OffsetZProperty,
            new DoubleAnimation(1.6, 0, time) { EasingFunction = new BounceEase { Bounces = 2, Bounciness = 2.6, EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>The turn as a matrix: each row is where an axis goes, which is how WPF turns a point.</summary>
    private static Matrix3D MatrixOf(Rotation turn)
    {
        var x = turn.Apply(Vec3.UnitX);
        var y = turn.Apply(Vec3.UnitY);
        var z = turn.Apply(Vec3.UnitZ);
        return new Matrix3D(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
    }

    private Vector3D RandomAxis()
    {
        var axis = new Vector3D(_random.NextDouble() * 2 - 1, _random.NextDouble() * 2 - 1, _random.NextDouble() - 0.5);
        if (axis.Length < 0.2)
            axis = new Vector3D(1, 1, 0);
        axis.Normalize();
        return axis;
    }

    private static Look LookOf(DieFace face) =>
        !face.Kept ? Look.Faint : face.IsCritical ? Look.Critical : face.IsFumble ? Look.Fumble : Look.Plain;

    // --- The solids, made once per kind and look ------------------------------------------------------------------------------

    private static readonly Dictionary<(int Sides, Look Look), Model3DGroup> Models = [];
    private const int TextureSize = 128;

    private static Model3DGroup ModelOf(int sides, Look look)
    {
        if (Models.TryGetValue((sides, look), out var made))
            return made;
        var solid = DieSolid.For(sides)!;
        var colors = ColorsOf(look);
        var gloss = new SpecularMaterial(new SolidColorBrush(Color.FromArgb(look == Look.Faint ? (byte)0x20 : (byte)0x58, 0xFF, 0xF6, 0xE2)), 32);
        gloss.Freeze();
        var model = new Model3DGroup();
        foreach (var facet in solid.Facets)
        {
            var mesh = new MeshGeometry3D();
            foreach (var corner in facet.Corners)
            {
                mesh.Positions.Add(new Point3D(corner.X, corner.Y, corner.Z));
                mesh.Normals.Add(new Vector3D(facet.Normal.X, facet.Normal.Y, facet.Normal.Z));
            }
            foreach (var (u, v) in facet.Texture)
                mesh.TextureCoordinates.Add(new Point(u, v));
            for (var i = 1; i < facet.Corners.Count - 1; i++)
            {
                mesh.TriangleIndices.Add(0);
                mesh.TriangleIndices.Add(i);
                mesh.TriangleIndices.Add(i + 1);
            }
            mesh.Freeze();
            var material = new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(FaceBrush(facet, colors)));
            material.Children.Add(gloss);
            material.Freeze();
            model.Children.Add(new GeometryModel3D(mesh, material));
        }
        model.Freeze();
        Models[(sides, look)] = model;
        return model;
    }

    private static (Color Body, Color Ink, Color Edge) ColorsOf(Look look)
    {
        var body = ColorOf("DieBodyBrush", Color.FromRgb(0xF1, 0xE4, 0xC4));
        var ink = ColorOf("DieInkBrush", Color.FromRgb(0x8E, 0x2A, 0x1B));
        switch (look)
        {
            case Look.Critical:
                var gold = ColorOf("CriticalBrush", Color.FromRgb(0xC8, 0x96, 0x1E));
                body = Mix(body, gold, 0.6);
                ink = Mix(gold, Colors.Black, 0.6);
                break;
            case Look.Fumble:
                body = Mix(body, Colors.Black, 0.2);
                ink = ColorOf("FumbleBrush", Color.FromRgb(0x6E, 0x1A, 0x10));
                break;
        }
        var edge = Mix(body, Colors.Black, 0.22);
        if (look == Look.Faint)
        {
            body.A = 0x66;
            ink.A = 0x80;
            edge.A = 0x66;
        }
        return (body, ink, edge);
    }

    private static Color ColorOf(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) is SolidColorBrush brush ? brush.Color : fallback;

    private static Color Mix(Color a, Color b, double amount) => Color.FromArgb(a.A,
        (byte)Math.Round(a.R + (b.R - a.R) * amount), (byte)Math.Round(a.G + (b.G - a.G) * amount), (byte)Math.Round(a.B + (b.B - a.B) * amount));

    /// <summary>
    /// A face's picture: the die's color, a darker line along the face's edge (where it meets the next face), and its number in
    /// the middle, upright, a 6 or a 9 underlined. The face's corners sit on the picture where <see cref="DieFacet.Texture"/> says.
    /// </summary>
    private static ImageBrush FaceBrush(DieFacet facet, (Color Body, Color Ink, Color Edge) colors)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(colors.Body), null, new Rect(0, 0, TextureSize, TextureSize));
            var outline = new StreamGeometry();
            using (var figure = outline.Open())
            {
                var points = facet.Texture.Select(t => new Point(t.U * TextureSize, t.V * TextureSize)).ToList();
                figure.BeginFigure(points[0], false, true);
                figure.PolyLineTo(points.Skip(1).ToList(), true, true);
            }
            outline.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(colors.Edge), 7) { LineJoin = PenLineJoin.Round }, outline);

            var ink = new SolidColorBrush(colors.Ink);
            var font = Application.Current?.TryFindResource("NumberFont") as FontFamily ?? new FontFamily("Georgia");
            var size = facet.NumberSize * TextureSize * (facet.Label.Length > 1 ? 0.6 : 0.74);
            var text = new FormattedText(facet.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, ink, 1.0);
            var glyphs = text.BuildGeometry(new Point(0, 0));
            var bounds = glyphs.Bounds;
            if (!bounds.IsEmpty)
            {
                dc.PushTransform(new TranslateTransform(TextureSize / 2.0 - (bounds.Left + bounds.Width / 2),
                    TextureSize / 2.0 - (bounds.Top + bounds.Height / 2)));
                dc.DrawGeometry(ink, null, glyphs);
                if (facet.Underlined)
                    dc.DrawRectangle(ink, null, new Rect(bounds.Left + bounds.Width * 0.08, bounds.Bottom + size * 0.08, bounds.Width * 0.84,
                        Math.Max(2, size * 0.07)));
                dc.Pop();
            }
        }
        var bitmap = new RenderTargetBitmap(TextureSize, TextureSize, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        // Absolute: the texture coordinates are places on this square, not stretched to each face's own bounds.
        var brush = new ImageBrush(bitmap) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1) };
        brush.Freeze();
        return brush;
    }
}
