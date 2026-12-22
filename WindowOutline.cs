using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace YunxiuPet;

internal sealed class WindowOutline
{
    private readonly record struct Piece(Point Start, Point End, Point Vertex,
        double Angle, double Turn, double Length, bool Arc);

    private readonly List<Piece> pieces = new();
    public double Length { get; private set; }
    public IReadOnlyList<Point> Vertices { get; }

    public bool IsEnclosed => SignedArea(Vertices) > 0;

    public bool Contains(Point point)
    {
        bool inside = false;
        for (int i = 0; i < Vertices.Count; i++)
        {
            Point a = Vertices[i], b = Vertices[(i + 1) % Vertices.Count];
            if ((a.Y > point.Y) == (b.Y > point.Y)) continue;
            if (point.X < a.X + (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y))
                inside = !inside;
        }
        return inside;
    }

    public static WindowOutline? EnclosingBoundary(IReadOnlyList<Rect> rectangles, double radius, Point reference)
    {
        return TraversableBoundaries(rectangles, radius)
            .FirstOrDefault(path => path.IsEnclosed && path.Contains(reference));
    }

    public static WindowOutline NearestBoundary(IReadOnlyList<Rect> rectangles, double radius, Point reference, WindowOutline? previous = null)
    {
        var boundaries = TraversableBoundaries(rectangles, radius).ToArray();
        var enclosed = boundaries.FirstOrDefault(path => path.IsEnclosed && path.Contains(reference));
        if (enclosed != null) return enclosed;
        if (previous?.IsEnclosed == true)
        {
            // Match the old enclosed region across small changes to the window geometry.
            var overlap = boundaries.Where(path => path.IsEnclosed)
                .Select(path => (Path: path, Count: Enumerable.Range(0, 16)
                    .Count(i => path.Contains(previous.Sample(previous.Length * i / 16).Position))))
                .Where(candidate => candidate.Count > 0)
                .OrderByDescending(candidate => candidate.Count)
                .FirstOrDefault();
            if (overlap.Path != null) return overlap.Path;
        }
        return boundaries
            .MinBy(path => (path.Sample(path.Nearest(reference)).Position - reference).LengthSquared)
            ?? throw new InvalidOperationException("No traversable window boundary was found.");
    }

    private static IEnumerable<WindowOutline> TraversableBoundaries(IReadOnlyList<Rect> rectangles, double radius)
    {
        if (rectangles.Count == 0) return Enumerable.Empty<WindowOutline>();
        return TraceBoundaries(rectangles)
            .Where(vertices => SignedArea(vertices) < 0 ||
                (vertices.Max(p => p.X) - vertices.Min(p => p.X) >= 2 * radius &&
                 vertices.Max(p => p.Y) - vertices.Min(p => p.Y) >= 2 * radius))
            .Select(vertices => new WindowOutline(vertices, radius));
    }
    private WindowOutline(IReadOnlyList<Point> vertices, double radius)
    {
        Vertices = vertices;
        int count = Vertices.Count;
        var directions = new Vector[count];
        var normals = new Vector[count];
        var lengths = new double[count];
        var angles = new double[count];
        var turns = new double[count];

        for (int i = 0; i < count; i++)
        {
            Vector vector = Vertices[(i + 1) % count] - Vertices[i];
            lengths[i] = vector.Length;
            vector.Normalize();
            directions[i] = vector;
            normals[i] = new Vector(-vector.Y, vector.X);
            angles[i] = Math.Atan2(vector.Y, vector.X) * 180 / Math.PI + 180;
        }
        for (int i = 0; i < count; i++)
            turns[i] = Vector.CrossProduct(directions[i], directions[(i + 1) % count]) < 0 ? -90 : 90;

        for (int i = 0; i < count; i++)
        {
            int previous = (i + count - 1) % count;
            int next = (i + 1) % count;
            double trimStart = turns[previous] > 0 ? Math.Min(radius, lengths[i] / 2) : 0;
            double trimEnd = turns[i] > 0 ? Math.Min(radius, lengths[i] / 2) : 0;
            Point start = Vertices[i] + normals[i] * radius + directions[i] * trimStart;
            Point vertex = Vertices[next];
            Point end = vertex + normals[i] * radius - directions[i] * trimEnd;
            Add(new Piece(start, end, default, angles[i], 0, (end - start).Length, false));

            double nextTrim = turns[i] > 0 ? Math.Min(radius, lengths[next] / 2) : 0;
            Point nextStart = vertex + normals[next] * radius + directions[next] * nextTrim;
            bool convex = turns[i] < 0;
            double turnLength = convex ? radius * Math.PI / 2 : Math.Max(radius / 2, (nextStart - end).Length);
            Add(new Piece(end, nextStart, vertex, angles[i], turns[i], turnLength, convex));
        }
    }

    private void Add(Piece piece)
    {
        if (piece.Length <= .001) return;
        pieces.Add(piece);
        Length += piece.Length;
    }

    public (Point Position, double Angle) Sample(double distance)
    {
        distance = ((distance % Length) + Length) % Length;
        foreach (var piece in pieces)
        {
            if (distance <= piece.Length) return Sample(piece, distance / piece.Length);
            distance -= piece.Length;
        }
        return Sample(pieces[0], 0);
    }

    public double Nearest(Point point)
    {
        double best = double.PositiveInfinity, position = 0, offset = 0;
        foreach (var piece in pieces)
        {
            // Sample the curved and rotating corner pieces, project exactly on straight pieces.
            if (piece.Arc || piece.Turn != 0)
            {
                for (int i = 0; i <= 16; i++)
                    Consider(i / 16.0);
            }
            else
            {
                Vector displacement = piece.End - piece.Start;
                Consider(Math.Clamp(Vector.Multiply(point - piece.Start, displacement) /
                    displacement.LengthSquared, 0, 1));
            }
            offset += piece.Length;

            void Consider(double fraction)
            {
                double distance = (Sample(piece, fraction).Position - point).LengthSquared;
                if (distance >= best) return;
                best = distance;
                position = offset + fraction * piece.Length;
            }
        }
        return position;
    }

    private static (Point Position, double Angle) Sample(Piece piece, double fraction)
    {
        double angle = piece.Angle + piece.Turn * fraction;
        if (!piece.Arc)
            return (piece.Start + (piece.End - piece.Start) * fraction, angle);

        Vector radius = piece.Start - piece.Vertex;
        double radians = piece.Turn * fraction * Math.PI / 180;
        var rotated = new Vector(radius.X * Math.Cos(radians) - radius.Y * Math.Sin(radians),
            radius.X * Math.Sin(radians) + radius.Y * Math.Cos(radians));
        return (piece.Vertex + rotated, angle);
    }

    public static bool Connected(Rect a, Rect b)
    {
        double x = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        double y = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return x >= 0 && y >= 0 && (x > 0 || y > 0);
    }

    // The coordinate grid represents the exact union of axis-aligned window rectangles.
    // Grid edges shared by two occupied cells are interior seams and are discarded.
    private static IReadOnlyList<IReadOnlyList<Point>> TraceBoundaries(IReadOnlyList<Rect> rectangles)
    {
        double[] xs = rectangles.SelectMany(r => new[] { r.Left, r.Right }).Distinct().Order().ToArray();
        double[] ys = rectangles.SelectMany(r => new[] { r.Top, r.Bottom }).Distinct().Order().ToArray();
        var occupied = new bool[xs.Length - 1, ys.Length - 1];
        var xIndex = xs.Select((x, i) => (x, i)).ToDictionary(p => p.x, p => p.i);
        var yIndex = ys.Select((y, i) => (y, i)).ToDictionary(p => p.y, p => p.i);
        foreach (var r in rectangles)
            for (int x = xIndex[r.Left]; x < xIndex[r.Right]; x++)
                for (int y = yIndex[r.Top]; y < yIndex[r.Bottom]; y++)
                    occupied[x, y] = true;

        var edges = new Dictionary<Point, List<Point>>();
        bool Filled(int x, int y) => x >= 0 && y >= 0 &&
            x < occupied.GetLength(0) && y < occupied.GetLength(1) && occupied[x, y];
        void AddEdge(Point from, Point to)
        {
            if (!edges.TryGetValue(from, out var ends)) edges[from] = ends = new List<Point>();
            ends.Add(to);
        }

        for (int x = 0; x < occupied.GetLength(0); x++)
            for (int y = 0; y < occupied.GetLength(1); y++)
            {
                if (!occupied[x, y]) continue;
                var tl = new Point(xs[x], ys[y]);
                var tr = new Point(xs[x + 1], ys[y]);
                var bl = new Point(xs[x], ys[y + 1]);
                var br = new Point(xs[x + 1], ys[y + 1]);
                if (!Filled(x, y - 1)) AddEdge(tr, tl);
                if (!Filled(x, y + 1)) AddEdge(bl, br);
                if (!Filled(x - 1, y)) AddEdge(tl, bl);
                if (!Filled(x + 1, y)) AddEdge(br, tr);
            }

        var boundaries = new List<IReadOnlyList<Point>>();
        while (edges.Count > 0)
        {
            Point first = edges.Keys.First();
            Point current = first, previous = first;
            var loop = new List<Point>();
            do
            {
                loop.Add(current);
                var ends = edges[current];
                Point next = ends.Count == 1 ? ends[0] :
                    ends.MinBy(end => Vector.CrossProduct(current - previous, end - current));
                ends.Remove(next);
                if (ends.Count == 0) edges.Remove(current);
                previous = current;
                current = next;
            } while (current != first);

            var corners = loop.Where((p, i) =>
            {
                Point before = loop[(i + loop.Count - 1) % loop.Count];
                Point after = loop[(i + 1) % loop.Count];
                return Vector.CrossProduct(p - before, after - p) != 0;
            }).ToList();
            if (corners.Count >= 4) boundaries.Add(corners);
        }
        return boundaries;
    }

    private static double SignedArea(IReadOnlyList<Point> loop)
    {
        return loop.Select((p, i) =>
        {
            Point next = loop[(i + 1) % loop.Count];
            return p.X * next.Y - next.X * p.Y;
        }).Sum() / 2;
    }
}
