using System.Globalization;
using System.Text;

namespace DndAi.Core.Combat;

/// <summary>The shapes of an area of effect on the grid: a sphere or cylinder (a circle seen from above), a cone, a line and a cube.</summary>
public enum AreaShape
{
    Circle,
    Cone,
    Line,
    Cube,
}

/// <summary>
/// A point on the board, in squares: whole numbers are the corners between squares, a half the middle of a square's edge or of
/// the square itself.
/// </summary>
public readonly record struct BoardPoint(double X, double Y)
{
    public static BoardPoint Center(GridPos pos) => new(pos.Col + 0.5, pos.Row + 0.5);

    public double DistanceTo(BoardPoint other) => Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));

    /// <summary>
    /// Where a shape starts when the mouse is at (x, y). A circle or a cube: the nearest corner between squares, as the rules
    /// for grids say. A cone: the nearest corner, edge middle or square middle, so it can open from a caster's edge or
    /// corner. A line: the middle of the square pressed or of one of its edges, never a corner, so a line five feet wide
    /// covers one row of squares and not half of two.
    /// </summary>
    public static BoardPoint Snap(AreaShape shape, double x, double y)
    {
        switch (shape)
        {
            case AreaShape.Circle or AreaShape.Cube:
                return new(Math.Round(x, MidpointRounding.AwayFromZero), Math.Round(y, MidpointRounding.AwayFromZero));
            case AreaShape.Cone:
                return new(Math.Round(x * 2, MidpointRounding.AwayFromZero) / 2, Math.Round(y * 2, MidpointRounding.AwayFromZero) / 2);
            default:
            {
                var col = Math.Floor(x);
                var row = Math.Floor(y);
                BoardPoint[] candidates =
                [
                    new(col + 0.5, row + 0.5), new(col, row + 0.5), new(col + 1, row + 0.5), new(col + 0.5, row), new(col + 0.5, row + 1),
                ];
                var mouse = new BoardPoint(x, y);
                return candidates.MinBy(c => c.DistanceTo(mouse));
            }
        }
    }
}

/// <summary>
/// An area of effect laid on the board: its shape, its size in feet (a sphere's radius, a cone's or a line's length, a cube's
/// side), where it starts and toward where it points. A square is in it when its middle is (about half the square or more,
/// the usual way to play areas on a grid), so the board can say who it reaches.
/// </summary>
public sealed record AreaTemplate(AreaShape Shape, int Feet, BoardPoint Origin, BoardPoint Toward)
{
    public const int FeetPerSquare = 5;

    /// <summary>A line's width in squares: five feet, as most spells have it.</summary>
    public const double LineWidth = 1;

    private const double Epsilon = 1e-6;

    /// <summary>The size in squares.</summary>
    public double Size => Math.Max(0, Feet) / (double)FeetPerSquare;

    /// <summary>Where it points, as a unit vector; east when the mouse is on the point itself.</summary>
    public (double X, double Y) Direction
    {
        get
        {
            var dx = Toward.X - Origin.X;
            var dy = Toward.Y - Origin.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            return length < Epsilon ? (1, 0) : (dx / length, dy / length);
        }
    }

    /// <summary>The side of its corner a cube grows toward: the mouse's side (right and down when the mouse is on the corner).</summary>
    private (int X, int Y) Quadrant => (Toward.X < Origin.X - Epsilon ? -1 : 1, Toward.Y < Origin.Y - Epsilon ? -1 : 1);

    public bool Covers(GridPos pos)
    {
        var center = BoardPoint.Center(pos);
        var wx = center.X - Origin.X;
        var wy = center.Y - Origin.Y;
        switch (Shape)
        {
            case AreaShape.Circle:
                return Math.Sqrt(wx * wx + wy * wy) <= Size + Epsilon;
            case AreaShape.Cube:
            {
                var (sx, sy) = Quadrant;
                return wx * sx > 0 && wx * sx < Size + Epsilon && wy * sy > 0 && wy * sy < Size + Epsilon;
            }
            case AreaShape.Cone:
            {
                // As wide at each point as that point is far from where it starts; the point itself is not in it.
                var (dx, dy) = Direction;
                var along = wx * dx + wy * dy;
                var across = Math.Abs(wx * dy - wy * dx);
                return along > Epsilon && along <= Size + Epsilon && across <= along / 2 + Epsilon;
            }
            case AreaShape.Line:
            {
                var (dx, dy) = Direction;
                var along = wx * dx + wy * dy;
                var across = Math.Abs(wx * dy - wy * dx);
                return along > Epsilon && along <= Size + Epsilon && across < LineWidth / 2 + Epsilon;
            }
            default:
                return false;
        }
    }

    /// <summary>The squares of a board this wide and high that it covers, row by row.</summary>
    public IReadOnlyList<GridPos> Squares(int width, int height)
    {
        var squares = new List<GridPos>();
        for (var row = 0; row < height; row++)
        {
            for (var col = 0; col < width; col++)
            {
                if (Covers(new GridPos(col, row)))
                    squares.Add(new GridPos(col, row));
            }
        }
        return squares;
    }

    /// <summary>Whether it reaches a token: any of the squares it stands on (a big creature's too).</summary>
    public bool Reaches(BoardToken token) => token.SquaresAt(token.Pos).Any(Covers);

    /// <summary>Its outline as path markup in pixels ("M x,y L ... Z"), for the board to draw over its squares.</summary>
    public string Outline(double cellSize)
    {
        string P(double x, double y) => Number(x * cellSize) + "," + Number(y * cellSize);
        var (dx, dy) = Direction;
        var (px, py) = (-dy, dx);
        var o = Origin;
        var l = Size;
        switch (Shape)
        {
            case AreaShape.Circle:
            {
                var r = Number(l * cellSize);
                return $"M {P(o.X - l, o.Y)} A {r},{r} 0 1 0 {P(o.X + l, o.Y)} A {r},{r} 0 1 0 {P(o.X - l, o.Y)} Z";
            }
            case AreaShape.Cube:
            {
                var (sx, sy) = Quadrant;
                return $"M {P(o.X, o.Y)} L {P(o.X + sx * l, o.Y)} L {P(o.X + sx * l, o.Y + sy * l)} L {P(o.X, o.Y + sy * l)} Z";
            }
            case AreaShape.Cone:
            {
                var (fx, fy) = (o.X + dx * l, o.Y + dy * l);
                return $"M {P(o.X, o.Y)} L {P(fx + px * l / 2, fy + py * l / 2)} L {P(fx - px * l / 2, fy - py * l / 2)} Z";
            }
            default:
            {
                var (hx, hy) = (px * LineWidth / 2, py * LineWidth / 2);
                var (fx, fy) = (o.X + dx * l, o.Y + dy * l);
                return $"M {P(o.X + hx, o.Y + hy)} L {P(fx + hx, fy + hy)} L {P(fx - hx, fy - hy)} L {P(o.X - hx, o.Y - hy)} Z";
            }
        }
    }

    /// <summary>Squares as path markup in pixels, one closed square each, for the board to shade.</summary>
    public static string SquaresPath(IEnumerable<GridPos> squares, double cellSize)
    {
        var text = new StringBuilder();
        var side = Number(cellSize);
        foreach (var square in squares)
        {
            if (text.Length > 0)
                text.Append(' ');
            text.Append('M').Append(Number(square.Col * cellSize)).Append(',').Append(Number(square.Row * cellSize))
                .Append(" h").Append(side).Append(" v").Append(side).Append(" h-").Append(side).Append(" Z");
        }
        return text.ToString();
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>"Esfera de 20 pies de radio", "Cono de 15 pies"...</summary>
    public string Name => Shape switch
    {
        AreaShape.Circle => $"Esfera de {Feet} pies de radio",
        AreaShape.Cone => $"Cono de {Feet} pies",
        AreaShape.Line => $"Línea de {Feet} pies",
        _ => $"Cubo de {Feet} pies",
    };

    /// <summary>Where it starts, in words the players and the DM find on the map: a square, the edge between two, or a corner.</summary>
    public string Where(int width, int height)
    {
        static bool Whole(double v) => Math.Abs(v - Math.Round(v)) < Epsilon;
        bool On(double col, double row) => col >= 0 && row >= 0 && col < width && row < height;
        static string Square(double col, double row) => new GridPos((int)col, (int)row).ToString();
        var (x, y) = (Origin.X, Origin.Y);
        if (Whole(x) && Whole(y))
        {
            var around = new[] { (x - 1, y - 1), (x, y - 1), (x - 1, y), (x, y) }.Where(s => On(s.Item1, s.Item2))
                .Select(s => Square(s.Item1, s.Item2)).ToList();
            return around.Count switch
            {
                0 => "fuera del mapa",
                1 => $"la esquina de {around[0]}",
                _ => $"la esquina entre {Join(around)}",
            };
        }
        if (Whole(x) || Whole(y))
        {
            var sides = (Whole(x) ? new[] { (x - 1, Math.Floor(y)), (x, Math.Floor(y)) } : [(Math.Floor(x), y - 1), (Math.Floor(x), y)])
                .Where(s => On(s.Item1, s.Item2)).Select(s => Square(s.Item1, s.Item2)).ToList();
            return sides.Count switch
            {
                0 => "fuera del mapa",
                1 => $"el borde de {sides[0]}",
                _ => $"el borde entre {sides[0]} y {sides[1]}",
            };
        }
        return Square(Math.Floor(x), Math.Floor(y));
    }

    /// <summary>"el noreste": where it points, one of the eight winds, north up the map. A cube: the side of its corner it fills.</summary>
    public string Heading
    {
        get
        {
            if (Shape == AreaShape.Cube)
            {
                return Quadrant switch
                {
                    (1, -1) => "el noreste",
                    (-1, -1) => "el noroeste",
                    (-1, 1) => "el suroeste",
                    _ => "el sureste",
                };
            }
            var (dx, dy) = Direction;
            var degrees = (Math.Atan2(-dy, dx) * 180 / Math.PI + 360) % 360;
            string[] winds = ["el este", "el noreste", "el norte", "el noroeste", "el oeste", "el suroeste", "el sur", "el sureste"];
            return winds[(int)Math.Round(degrees / 45) % 8];
        }
    }

    /// <summary>
    /// What it covers, in words: "Cono de 15 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo y Goblin 1."
    /// Only the tokens given count (a player's board leaves out the ones in the fog).
    /// </summary>
    public string Describe(int width, int height, IEnumerable<BoardToken> tokens)
    {
        var reached = tokens.Where(Reaches).Select(t => t.Name).ToList();
        var where = Shape == AreaShape.Circle
            ? $"centrada en {Where(width, height)}"
            : $"desde {Where(width, height)} hacia {Heading}";
        var who = reached.Count == 0 ? "no alcanza a nadie" : "alcanza a " + Join(reached);
        return $"{Name} {where}: {who}.";
    }

    /// <summary>"A, B y C".</summary>
    internal static string Join(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " y " + items[^1],
    };
}
