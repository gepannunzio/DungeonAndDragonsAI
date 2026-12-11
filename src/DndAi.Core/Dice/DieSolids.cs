using System.Globalization;

namespace DndAi.Core.Dice;

/// <summary>A point or a direction in the dice's space: x to the right, y up, z toward whoever looks.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 UnitX = new(1, 0, 0);
    public static readonly Vec3 UnitY = new(0, 1, 0);
    public static readonly Vec3 UnitZ = new(0, 0, 1);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);

    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);

    public static Vec3 operator /(Vec3 a, double k) => new(a.X / k, a.Y / k, a.Z / k);

    public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;

    public Vec3 Cross(Vec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    public double Length => Math.Sqrt(Dot(this));

    public Vec3 Normalized() => this / Length;
}

/// <summary>A turn in the dice's space, as a unit quaternion (the way 3D views take it).</summary>
public readonly record struct Rotation(double X, double Y, double Z, double W)
{
    public static readonly Rotation Identity = new(0, 0, 0, 1);

    /// <summary>A turn of <paramref name="degrees"/> about <paramref name="axis"/>, counterclockwise seen from the axis' tip.</summary>
    public static Rotation About(Vec3 axis, double degrees)
    {
        var a = axis.Normalized();
        var half = degrees * Math.PI / 360;
        var s = Math.Sin(half);
        return new(a.X * s, a.Y * s, a.Z * s, Math.Cos(half));
    }

    /// <summary>The shortest turn that takes one direction to another.</summary>
    public static Rotation Between(Vec3 from, Vec3 to)
    {
        var f = from.Normalized();
        var t = to.Normalized();
        var d = f.Dot(t);
        if (d < -0.999999)
            return About(Math.Abs(f.X) < 0.9 ? Vec3.UnitX.Cross(f) : Vec3.UnitY.Cross(f), 180);
        var c = f.Cross(t);
        return new Rotation(c.X, c.Y, c.Z, 1 + d).Normalized();
    }

    /// <summary>This turn, and then <paramref name="next"/>.</summary>
    public Rotation Then(Rotation next) => next.Times(this).Normalized();

    private Rotation Times(Rotation q) => new(
        W * q.X + X * q.W + Y * q.Z - Z * q.Y,
        W * q.Y - X * q.Z + Y * q.W + Z * q.X,
        W * q.Z + X * q.Y - Y * q.X + Z * q.W,
        W * q.W - X * q.X - Y * q.Y - Z * q.Z);

    public Rotation Normalized()
    {
        var n = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
        return new(X / n, Y / n, Z / n, W / n);
    }

    public Vec3 Apply(Vec3 v)
    {
        var u = new Vec3(X, Y, Z);
        var t = u.Cross(v) * 2;
        return v + t * W + u.Cross(t);
    }
}

/// <summary>
/// One face of a die: its corners counterclockwise seen from outside, its number, and how the number sits on it (<see cref="Up"/>
/// is where the number's top points). <see cref="Texture"/> places each corner on the face's square picture so the number,
/// drawn in the picture's middle, sits upright in the face's middle; <see cref="NumberSize"/> is how much of the picture's side
/// the face's inner circle spans, so the number fits.
/// </summary>
public sealed record DieFacet(int Number, IReadOnlyList<Vec3> Corners, Vec3 Normal, Vec3 Center, Vec3 Up,
    IReadOnlyList<(double U, double V)> Texture, double NumberSize)
{
    public string Label => Number.ToString(CultureInfo.InvariantCulture);

    /// <summary>A 6 or a 9 that could be read upside down: real dice underline them.</summary>
    public bool Underlined => Number is 6 or 9;
}

/// <summary>
/// The 3D dice the tray rolls: a tetrahedron (d4), cube (d6), octahedron (d8), pentagonal trapezohedron (d10), dodecahedron (d12)
/// and icosahedron (d20), each as big as the others (corners at distance 1 from the middle), with its numbers on the faces
/// (opposite faces add up to one more than the sides, as on real dice). <see cref="Resting"/> is the turn that shows a number to
/// whoever looks, upright.
/// </summary>
public sealed class DieSolid
{
    /// <summary>The dice that have a solid; any other (a d100) is drawn flat.</summary>
    public static readonly IReadOnlyList<int> Shapes = [4, 6, 8, 10, 12, 20];

    private static readonly Dictionary<int, DieSolid> Made = [];
    private static readonly object Gate = new();

    private DieSolid(int sides, IReadOnlyList<DieFacet> facets)
    {
        Sides = sides;
        Facets = facets;
    }

    public int Sides { get; }

    public IReadOnlyList<DieFacet> Facets { get; }

    /// <summary>The solid of a die with that many sides, made once; null for a die that has none.</summary>
    public static DieSolid? For(int sides)
    {
        if (!Shapes.Contains(sides))
            return null;
        lock (Gate)
        {
            if (!Made.TryGetValue(sides, out var solid))
                Made[sides] = solid = Make(sides);
            return solid;
        }
    }

    /// <summary>Whether every die of a roll can be shown as a solid with what fell on its face (not a d100, not a total typed in).</summary>
    public static bool CanShow(IReadOnlyList<DieFace> faces) =>
        faces.Count > 0 && faces.All(f => Shapes.Contains(f.Sides)
            && int.TryParse(f.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= f.Sides);

    public DieFacet FacetOf(int number) => Facets.First(f => f.Number == number);

    /// <summary>The turn that leaves the face with <paramref name="number"/> facing whoever looks (+z), its number upright (+y).</summary>
    public Rotation Resting(int number)
    {
        var facet = FacetOf(number);
        var toViewer = Rotation.Between(facet.Normal, Vec3.UnitZ);
        var up = toViewer.Apply(facet.Up);
        var twist = 90 - Math.Atan2(up.Y, up.X) * 180 / Math.PI;
        return toViewer.Then(Rotation.About(Vec3.UnitZ, twist));
    }

    private static readonly double Phi = (1 + Math.Sqrt(5)) / 2;

    private static DieSolid Make(int sides) => sides switch
    {
        4 => Solid(4, Corners([(1, 1, 1), (1, -1, -1), (-1, 1, -1), (-1, -1, 1)]),
            Corners([(-1, -1, -1), (-1, 1, 1), (1, -1, 1), (1, 1, -1)]), UpToCorner),
        6 => Solid(6, Corners([.. from x in Signs from y in Signs from z in Signs select (x, y, z)]),
            Corners([(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]), UpToEdge),
        8 => Solid(8, Corners([(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]),
            Corners([.. from x in Signs from y in Signs from z in Signs select (x, y, z)]), UpToCorner),
        10 => Trapezohedron(),
        12 => Solid(12, Dodecahedron(), Icosahedron(), UpToCorner),
        _ => Solid(20, Icosahedron(), Dodecahedron(), UpToCorner),
    };

    private static readonly double[] Signs = [1, -1];

    private static List<Vec3> Corners(IEnumerable<(double X, double Y, double Z)> points) =>
        points.Select(p => new Vec3(p.X, p.Y, p.Z)).ToList();

    private static List<Vec3> Icosahedron() =>
    [
        .. from a in Signs from b in Signs select new Vec3(0, a, b * Phi),
        .. from a in Signs from b in Signs select new Vec3(a, b * Phi, 0),
        .. from a in Signs from b in Signs select new Vec3(a * Phi, 0, b),
    ];

    // Turned to match the icosahedron above: each corner of one is the middle of a face of the other.
    private static List<Vec3> Dodecahedron() =>
    [
        .. from x in Signs from y in Signs from z in Signs select new Vec3(x, y, z),
        .. from a in Signs from b in Signs select new Vec3(0, a * Phi, b / Phi),
        .. from a in Signs from b in Signs select new Vec3(a / Phi, 0, b * Phi),
        .. from a in Signs from b in Signs select new Vec3(a * Phi, b / Phi, 0),
    ];

    private static Vec3 UpToCorner(IReadOnlyList<Vec3> corners, Vec3 center) => (corners[0] - center).Normalized();

    private static Vec3 UpToEdge(IReadOnlyList<Vec3> corners, Vec3 center) => ((corners[0] + corners[1]) / 2 - center).Normalized();

    /// <summary>
    /// A solid from its corners and the directions its faces look to: each face is made of the corners farthest along its
    /// direction (a convex solid), turned counterclockwise seen from outside.
    /// </summary>
    private static DieSolid Solid(int sides, List<Vec3> points, List<Vec3> normals, Func<IReadOnlyList<Vec3>, Vec3, Vec3> up)
    {
        var scale = points.Max(p => p.Length);
        points = points.Select(p => p / scale).ToList();
        var faces = normals.Select(n =>
        {
            var normal = n.Normalized();
            var far = points.Max(p => p.Dot(normal));
            var corners = points.Where(p => far - p.Dot(normal) < 1e-6).ToList();
            return (Normal: normal, Corners: Counterclockwise(corners, normal), Up: up);
        }).ToList();
        return Numbered(sides, faces);
    }

    /// <summary>
    /// The d10: two tips on the y axis and a zigzag of ten corners around the middle, high enough that every kite is flat.
    /// A face's number points to its tip.
    /// </summary>
    private static DieSolid Trapezohedron()
    {
        const double Zig = 0.11;
        var cos36 = Math.Cos(Math.PI / 5);
        var tip = Zig * (1 + cos36) / (1 - cos36);
        Vec3 Ring(int k) => new(Math.Cos(k * Math.PI / 5), k % 2 == 0 ? Zig : -Zig, -Math.Sin(k * Math.PI / 5));
        var top = new Vec3(0, tip, 0);
        var bottom = new Vec3(0, -tip, 0);
        var raw = new List<(Vec3 Normal, List<Vec3> Corners, Func<IReadOnlyList<Vec3>, Vec3, Vec3> Up)>();
        for (var i = 0; i < 5; i++)
        {
            List<Vec3> upper = [top, Ring(2 * i), Ring(2 * i + 1), Ring(2 * i + 2)];
            List<Vec3> lower = [bottom, Ring(2 * i + 1), Ring(2 * i + 2), Ring(2 * i + 3)];
            raw.Add((NormalOf(upper), upper, UpToCorner));
            raw.Add((NormalOf(lower), lower, UpToCorner));
        }
        var scale = new[] { top, bottom }.Concat(Enumerable.Range(0, 10).Select(Ring)).Max(p => p.Length);
        var faces = raw.Select(f =>
        {
            var corners = f.Corners.Select(p => p / scale).ToList();
            // The tip stays first, so the number points to it.
            var turned = Counterclockwise(corners, f.Normal);
            var tipAt = turned.IndexOf(corners[0]);
            return (f.Normal, Corners: turned.Skip(tipAt).Concat(turned.Take(tipAt)).ToList(), f.Up);
        }).ToList();
        return Numbered(10, faces);
    }

    private static Vec3 NormalOf(IReadOnlyList<Vec3> corners)
    {
        var center = corners.Aggregate((a, b) => a + b) / corners.Count;
        var n = (corners[1] - corners[0]).Cross(corners[2] - corners[0]).Normalized();
        // Outward: away from the solid's middle.
        return n.Dot(center) < 0 ? -n : n;
    }

    private static List<Vec3> Counterclockwise(List<Vec3> corners, Vec3 normal)
    {
        var center = corners.Aggregate((a, b) => a + b) / corners.Count;
        var e1 = (corners[0] - center).Normalized();
        var e2 = normal.Cross(e1);
        return corners.OrderBy(p => Angle(p - center)).ToList();

        double Angle(Vec3 d)
        {
            var a = Math.Atan2(d.Dot(e2), d.Dot(e1));
            return a < -1e-9 ? a + 2 * Math.PI : Math.Max(a, 0);
        }
    }

    /// <summary>
    /// Numbers the faces, top to bottom and then around: each face that has an opposite one shares the sum with it
    /// (1 and 20 on a d20), as on real dice.
    /// </summary>
    private static DieSolid Numbered(int sides, List<(Vec3 Normal, List<Vec3> Corners, Func<IReadOnlyList<Vec3>, Vec3, Vec3> Up)> faces)
    {
        var order = faces
            .OrderByDescending(f => Math.Round(f.Normal.Y, 6))
            .ThenBy(f => Math.Round(Math.Atan2(-f.Normal.Z, f.Normal.X), 6))
            .ToList();
        var numbers = new Dictionary<int, int>();
        var next = 1;
        for (var i = 0; i < order.Count; i++)
        {
            if (numbers.ContainsKey(i))
                continue;
            numbers[i] = next;
            var opposite = order.FindIndex(f => (f.Normal + order[i].Normal).Length < 1e-6);
            if (opposite >= 0 && !numbers.ContainsKey(opposite))
                numbers[opposite] = sides + 1 - next;
            next++;
            while (numbers.ContainsValue(next))
                next++;
        }
        var facets = order.Select((f, i) => Facet(numbers[i], f.Corners, f.Normal, f.Up)).OrderBy(f => f.Number).ToList();
        return new DieSolid(sides, facets);
    }

    private static DieFacet Facet(int number, List<Vec3> corners, Vec3 normal, Func<IReadOnlyList<Vec3>, Vec3, Vec3> upOf)
    {
        var center = corners.Aggregate((a, b) => a + b) / corners.Count;
        var up = upOf(corners, center);
        var right = up.Cross(normal);
        var reach = corners.Max(p => (p - center).Length);
        var texture = corners
            .Select(p => (Math.Clamp(0.5 + (p - center).Dot(right) / (2 * reach), 0, 1),
                Math.Clamp(0.5 - (p - center).Dot(up) / (2 * reach), 0, 1)))
            .ToList();
        // The inner circle: the nearest edge to the middle.
        var inner = corners.Select((p, i) => DistanceToLine(center, p, corners[(i + 1) % corners.Count])).Min();
        return new DieFacet(number, corners, normal, center, up, texture, inner / reach);
    }

    private static double DistanceToLine(Vec3 point, Vec3 a, Vec3 b)
    {
        var along = (b - a).Normalized();
        var d = point - a;
        return (d - along * d.Dot(along)).Length;
    }
}
