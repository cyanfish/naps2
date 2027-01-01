using NAPS2.Serialization;

// ReSharper disable AutoPropertyCanBeMadeGetOnly.Local

namespace NAPS2.Images.Transforms;

/// <summary>
/// Crops an image to the area between four corners and straightens that area into a rectangle. This takes the
/// perspective out of a photo of a page that was taken at an angle. It also crops to a page that isn't a rectangle on
/// the image for another reason (e.g. it's torn or crooked).
///
/// The corners are in pixels, where (0, 0) is the top left of the image and (width, height) is the bottom right. They
/// go clockwise, starting with the corner that becomes the top left of the result, and shouldn't have a dent (the
/// area must be convex). Any part of the area that's outside of the image is filled with white.
/// </summary>
[GeneratePropertyAccessors]
public record PerspectiveTransform : Transform
{
    /// <summary>
    /// Creates a transform that straightens the area between four corners to a size that gives the page its real
    /// proportions (a page that's seen at an angle looks shorter than it is) and that doesn't lose any detail of the
    /// image. The proportions are estimated from the perspective, assuming the image is an uncropped photo of a
    /// rectangular page; without any perspective they're those of the area as it is on the image.
    /// </summary>
    public static PerspectiveTransform FromCorners(
        double topLeftX, double topLeftY, double topRightX, double topRightY,
        double bottomRightX, double bottomRightY, double bottomLeftX, double bottomLeftY,
        int imageWidth, int imageHeight)
    {
        return FromCorners(
            new Quad(
                new(topLeftX, topLeftY), new(topRightX, topRightY),
                new(bottomRightX, bottomRightY), new(bottomLeftX, bottomLeftY)),
            imageWidth, imageHeight);
    }

    internal static PerspectiveTransform FromCorners(Quad corners, int imageWidth, int imageHeight)
    {
        var (width, height) = corners.GetNaturalSize(imageWidth, imageHeight);
        return new PerspectiveTransform(corners, width, height, imageWidth, imageHeight);
    }

    public PerspectiveTransform()
    {
    }

    /// <summary>
    /// Creates a transform that straightens the area between four corners to the given size. If the corners and the
    /// size are for an image with a known size, specify it as the original size. They're then scaled to match if the
    /// transform is performed on an image with another size (e.g. a thumbnail).
    /// </summary>
    public PerspectiveTransform(
        double topLeftX, double topLeftY, double topRightX, double topRightY,
        double bottomRightX, double bottomRightY, double bottomLeftX, double bottomLeftY,
        int width, int height, int? originalWidth = null, int? originalHeight = null)
    {
        TopLeftX = topLeftX;
        TopLeftY = topLeftY;
        TopRightX = topRightX;
        TopRightY = topRightY;
        BottomRightX = bottomRightX;
        BottomRightY = bottomRightY;
        BottomLeftX = bottomLeftX;
        BottomLeftY = bottomLeftY;
        Width = width;
        Height = height;
        OriginalWidth = originalWidth;
        OriginalHeight = originalHeight;
    }

    internal PerspectiveTransform(Quad corners, int width, int height, int? originalWidth = null,
        int? originalHeight = null)
        : this(
            corners.TopLeft.X, corners.TopLeft.Y, corners.TopRight.X, corners.TopRight.Y,
            corners.BottomRight.X, corners.BottomRight.Y, corners.BottomLeft.X, corners.BottomLeft.Y,
            width, height, originalWidth, originalHeight)
    {
    }

    public double TopLeftX { get; private set; }
    public double TopLeftY { get; private set; }
    public double TopRightX { get; private set; }
    public double TopRightY { get; private set; }
    public double BottomRightX { get; private set; }
    public double BottomRightY { get; private set; }
    public double BottomLeftX { get; private set; }
    public double BottomLeftY { get; private set; }

    public int Width { get; private set; }
    public int Height { get; private set; }

    public int? OriginalWidth { get; private set; }
    public int? OriginalHeight { get; private set; }

    internal Quad Corners => new(
        new(TopLeftX, TopLeftY), new(TopRightX, TopRightY),
        new(BottomRightX, BottomRightY), new(BottomLeftX, BottomLeftY));

    /// <summary>
    /// Gets the corners and the size of the result for an image with the given size, which can be different from the
    /// size of the image that the transform was created for.
    /// </summary>
    internal (Quad Corners, int Width, int Height) ScaleTo(int imageWidth, int imageHeight)
    {
        double xScale = imageWidth / (double) (OriginalWidth ?? imageWidth);
        double yScale = imageHeight / (double) (OriginalHeight ?? imageHeight);
        return (
            Corners.Scale(xScale, yScale),
            (int) Math.Max(Math.Round(Width * xScale), 1),
            (int) Math.Max(Math.Round(Height * yScale), 1));
    }

    public override bool IsNull =>
        Width <= 0 || Height <= 0 ||
        OriginalWidth == Width && OriginalHeight == Height && Corners == Quad.FromRect(0, 0, Width, Height);
}
