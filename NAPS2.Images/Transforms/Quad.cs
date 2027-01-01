namespace NAPS2.Images.Transforms;

/// <summary>
/// A point on an image in pixels, where (0, 0) is the top left of the image and the middle of the first pixel is
/// (0.5, 0.5).
/// </summary>
internal readonly record struct QuadPoint(double X, double Y)
{
    public static QuadPoint operator +(QuadPoint a, QuadPoint b) => new(a.X + b.X, a.Y + b.Y);

    public static QuadPoint operator -(QuadPoint a, QuadPoint b) => new(a.X - b.X, a.Y - b.Y);

    public double Length => Math.Sqrt(X * X + Y * Y);

    public double Cross(QuadPoint other) => X * other.Y - Y * other.X;

    public double DistanceTo(QuadPoint other) => (this - other).Length;
}

/// <summary>
/// The four corners of an area of an image (e.g. a page in a photo), clockwise from the top left.
/// </summary>
internal readonly record struct Quad(
    QuadPoint TopLeft,
    QuadPoint TopRight,
    QuadPoint BottomRight,
    QuadPoint BottomLeft)
{
    // The corners of a valid quad can't be flatter or sharper than this (the sine of about 11.5 degrees)
    private const double MIN_CORNER_SINE = 0.2;

    // A page is seen at an angle of about 75 degrees before its short direction is stretched by more than this
    private const double MAX_STRETCH = 4;

    // The focal length of a typical phone camera, as a fraction of the long side of the photo
    private const double DEFAULT_FOCAL_LENGTH = 0.8;
    private const double MIN_FOCAL_LENGTH = 0.5;
    private const double MAX_FOCAL_LENGTH = 2;

    // If the opposite sides are closer to parallel than this, the focal length can't be derived from them
    private const double MIN_PERSPECTIVE = 0.04;

    private const double MIN_ASPECT_RATIO = 0.05;
    private const double MAX_ASPECT_RATIO = 20;

    /// <summary>
    /// Gets the corners of a rectangle that's aligned to the image.
    /// </summary>
    public static Quad FromRect(double left, double top, double right, double bottom) =>
        new(new(left, top), new(right, top), new(right, bottom), new(left, bottom));

    /// <summary>
    /// Gets a corner by its index, clockwise from the top left.
    /// </summary>
    public QuadPoint this[int index] => index switch
    {
        0 => TopLeft,
        1 => TopRight,
        2 => BottomRight,
        3 => BottomLeft,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public double TopLength => TopLeft.DistanceTo(TopRight);
    public double RightLength => TopRight.DistanceTo(BottomRight);
    public double BottomLength => BottomRight.DistanceTo(BottomLeft);
    public double LeftLength => BottomLeft.DistanceTo(TopLeft);

    public double Left => Math.Min(Math.Min(TopLeft.X, TopRight.X), Math.Min(BottomRight.X, BottomLeft.X));
    public double Top => Math.Min(Math.Min(TopLeft.Y, TopRight.Y), Math.Min(BottomRight.Y, BottomLeft.Y));
    public double Right => Math.Max(Math.Max(TopLeft.X, TopRight.X), Math.Max(BottomRight.X, BottomLeft.X));
    public double Bottom => Math.Max(Math.Max(TopLeft.Y, TopRight.Y), Math.Max(BottomRight.Y, BottomLeft.Y));

    public QuadPoint Center => new(
        (TopLeft.X + TopRight.X + BottomRight.X + BottomLeft.X) / 4,
        (TopLeft.Y + TopRight.Y + BottomRight.Y + BottomLeft.Y) / 4);

    /// <summary>
    /// Whether this is a rectangle that's aligned to the image, with the corners in their usual places. Cropping to
    /// such a rectangle doesn't need any perspective correction.
    /// </summary>
    public bool IsRectangle =>
        // ReSharper disable CompareOfFloatsByEqualityOperator
        TopLeft.X == BottomLeft.X && TopRight.X == BottomRight.X &&
        TopLeft.Y == TopRight.Y && BottomLeft.Y == BottomRight.Y &&
        TopLeft.X < TopRight.X && TopLeft.Y < BottomLeft.Y;
    // ReSharper restore CompareOfFloatsByEqualityOperator

    /// <summary>
    /// Whether the corners can be those of a page: they go around clockwise without a dent, no side is shorter than
    /// the minimum, and no corner is nearly flat.
    /// </summary>
    public bool IsValid(double minSideLength)
    {
        for (int i = 0; i < 4; i++)
        {
            var a = this[(i + 1) % 4] - this[i];
            var b = this[(i + 2) % 4] - this[(i + 1) % 4];
            // The negated comparisons also reject NaN
            if (!(a.Length >= minSideLength) || !(b.Length >= minSideLength) ||
                !(a.Cross(b) >= MIN_CORNER_SINE * a.Length * b.Length))
            {
                return false;
            }
        }
        return true;
    }

    public Quad Scale(double xScale, double yScale) => new(
        new(TopLeft.X * xScale, TopLeft.Y * yScale),
        new(TopRight.X * xScale, TopRight.Y * yScale),
        new(BottomRight.X * xScale, BottomRight.Y * yScale),
        new(BottomLeft.X * xScale, BottomLeft.Y * yScale));

    public Quad Round() => new(
        new(Math.Round(TopLeft.X), Math.Round(TopLeft.Y)),
        new(Math.Round(TopRight.X), Math.Round(TopRight.Y)),
        new(Math.Round(BottomRight.X), Math.Round(BottomRight.Y)),
        new(Math.Round(BottomLeft.X), Math.Round(BottomLeft.Y)));

    /// <summary>
    /// Moves some of the corners by the same distance. If that would put any of them outside of the image, they all
    /// move less far, so the sides between them keep their direction.
    /// </summary>
    public Quad Move(bool topLeft, bool topRight, bool bottomRight, bool bottomLeft, double dx, double dy,
        double imageWidth, double imageHeight)
    {
        var moving = new[] { topLeft, topRight, bottomRight, bottomLeft };
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        for (int i = 0; i < 4; i++)
        {
            if (!moving[i]) continue;
            minX = Math.Min(minX, this[i].X);
            minY = Math.Min(minY, this[i].Y);
            maxX = Math.Max(maxX, this[i].X);
            maxY = Math.Max(maxY, this[i].Y);
        }
        if (minX > maxX)
        {
            return this;
        }
        // A corner that's already outside of the image can still only move towards it
        dx = Math.Max(Math.Min(dx, Math.Max(imageWidth - maxX, 0)), Math.Min(-minX, 0));
        dy = Math.Max(Math.Min(dy, Math.Max(imageHeight - maxY, 0)), Math.Min(-minY, 0));
        var delta = new QuadPoint(dx, dy);
        return new Quad(
            topLeft ? TopLeft + delta : TopLeft,
            topRight ? TopRight + delta : TopRight,
            bottomRight ? BottomRight + delta : BottomRight,
            bottomLeft ? BottomLeft + delta : BottomLeft);
    }

    /// <summary>
    /// Gets the mapping from places on the page (from 0 to 1 along its sides) to places on the image.
    /// </summary>
    public QuadMapping GetMapping()
    {
        // "Fundamentals of Texture Mapping and Image Warping", Paul Heckbert, 1989 (section 2.2.3, square to
        // quadrilateral)
        var d1 = TopRight - BottomRight;
        var d2 = BottomLeft - BottomRight;
        var sum = TopLeft - TopRight + BottomRight - BottomLeft;
        double den = d1.Cross(d2);
        if (den == 0)
        {
            den = 1e-9;
        }
        double g = sum.Cross(d2) / den;
        double h = d1.Cross(sum) / den;
        return new QuadMapping(
            TopRight.X - TopLeft.X + g * TopRight.X, BottomLeft.X - TopLeft.X + h * BottomLeft.X, TopLeft.X,
            TopRight.Y - TopLeft.Y + g * TopRight.Y, BottomLeft.Y - TopLeft.Y + h * BottomLeft.Y, TopLeft.Y,
            g, h);
    }

    /// <summary>
    /// Estimates how much wider than high the page really is, from its corners on an image with the given size.
    ///
    /// The far side of a page looks shorter than the near side, and a page that's seen at an angle looks less high.
    /// Given that the page is a rectangle, its real proportions (and the focal length of the camera) follow from how
    /// much the opposite sides converge. This assumes the lens was aimed at the middle of the image, so it's less
    /// accurate for a photo that has already been cropped.
    /// </summary>
    public double EstimateAspectRatio(double imageWidth, double imageHeight)
    {
        // "Whiteboard Scanning and Image Enhancement", Zhengyou Zhang and Li-Wei He, 2006 (section 3.4)
        Vector3 Ray(QuadPoint p) => new(p.X - imageWidth / 2, p.Y - imageHeight / 2, 1);
        Vector3 m1 = Ray(TopLeft), m2 = Ray(TopRight), m3 = Ray(BottomLeft), m4 = Ray(BottomRight);
        double k2 = m1.Cross(m4).Dot(m3) / m2.Cross(m4).Dot(m3);
        double k3 = m1.Cross(m4).Dot(m2) / m3.Cross(m4).Dot(m2);
        // The directions of the top and left sides of the page, up to the focal length
        var n2 = new Vector3(k2 * m2.X - m1.X, k2 * m2.Y - m1.Y, k2 * m2.Z - m1.Z);
        var n3 = new Vector3(k3 * m3.X - m1.X, k3 * m3.Y - m1.Y, k3 * m3.Z - m1.Z);

        // The focal length follows from the corners too, but only if the page is at an angle in both directions.
        // Otherwise (or if the result isn't plausible) we assume a typical camera.
        double longSide = Math.Max(imageWidth, imageHeight);
        double focalSquared = -(n2.X * n3.X + n2.Y * n3.Y) / (n2.Z * n3.Z);
        if (Math.Abs(n2.Z) < MIN_PERSPECTIVE || Math.Abs(n3.Z) < MIN_PERSPECTIVE ||
            !(focalSquared > Square(MIN_FOCAL_LENGTH * longSide) &&
              focalSquared < Square(MAX_FOCAL_LENGTH * longSide)))
        {
            focalSquared = Square(DEFAULT_FOCAL_LENGTH * longSide);
        }

        double ratio = Math.Sqrt(
            ((n2.X * n2.X + n2.Y * n2.Y) / focalSquared + n2.Z * n2.Z) /
            ((n3.X * n3.X + n3.Y * n3.Y) / focalSquared + n3.Z * n3.Z));
        if (!(ratio >= MIN_ASPECT_RATIO && ratio <= MAX_ASPECT_RATIO))
        {
            ratio = (TopLength + BottomLength) / (LeftLength + RightLength);
        }
        return ratio >= MIN_ASPECT_RATIO && ratio <= MAX_ASPECT_RATIO ? ratio : 1;
    }

    /// <summary>
    /// Gets the size in pixels to straighten the page to, so that it gets its real proportions and no detail of the
    /// image is lost.
    /// </summary>
    public (int Width, int Height) GetNaturalSize(double imageWidth, double imageHeight)
    {
        double width = Math.Max(TopLength, BottomLength);
        double height = Math.Max(LeftLength, RightLength);
        double aspectRatio = EstimateAspectRatio(imageWidth, imageHeight);
        // The direction in which the page is seen at an angle has to be stretched to get the real proportions
        if (width / aspectRatio > height)
        {
            height = Math.Min(width / aspectRatio, height * MAX_STRETCH);
        }
        else
        {
            width = Math.Min(height * aspectRatio, width * MAX_STRETCH);
        }
        return (ToSize(width), ToSize(height));
    }

    private static double Square(double value) => value * value;

    // The negated comparison also maps NaN to 1
    private static int ToSize(double value) => !(value >= 1) ? 1 : (int) Math.Min(Math.Round(value), int.MaxValue);

    private readonly record struct Vector3(double X, double Y, double Z)
    {
        public Vector3 Cross(Vector3 other) => new(
            Y * other.Z - Z * other.Y,
            Z * other.X - X * other.Z,
            X * other.Y - Y * other.X);

        public double Dot(Vector3 other) => X * other.X + Y * other.Y + Z * other.Z;
    }
}

/// <summary>
/// Maps places on a page (from 0 to 1 along its sides) to places on an image of that page. This is how a flat surface
/// looks through a lens, whatever the angle it's seen at.
/// </summary>
internal readonly record struct QuadMapping(
    double A, double B, double C,
    double D, double E, double F,
    double G, double H)
{
    public QuadPoint Map(double u, double v)
    {
        double w = G * u + H * v + 1;
        return new QuadPoint((A * u + B * v + C) / w, (D * u + E * v + F) / w);
    }
}
